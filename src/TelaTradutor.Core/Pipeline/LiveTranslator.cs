using System.Diagnostics;
using System.Text;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// Ciclo ao vivo: capturar, perceber mudancas, ler apenas o que mudou, traduzir e
/// posicionar. Todo o estado das regioes pertence a uma unica thread.
/// </summary>
public sealed class LiveTranslator : IAsyncDisposable
{
    private readonly AppSettings _settings;
    private readonly OcrHost _ocrHost;
    private readonly ITextMeasurer _measurer;
    private readonly DiagnosticsService _diagnostics;
    private readonly TranslationService _translation;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly ChangeDetector _changes = new();
    private Task? _loop;

    private ScreenCaptureService? _capture;
    private MonitorInfo? _monitor;
    private PixelBuffer? _frame;
    private RectI _area;
    private List<OcrLine> _lines = new();
    /// <summary>Quadro em que _lines foi lido (para saber quais casas de grade nao mudaram).</summary>
    private PixelBuffer? _linesFrame;
    private List<TextBlock> _blocks = new();
    private OcrEngine? _engine;
    private OcrOptions _options = new();
    private bool _dirty;
    private string _lastPublished = "";
    /// <summary>Quando a mudanca que esta sendo lida foi vista.</summary>
    private long _changeStamp;
    /// <summary>Por trecho novo: quando a mudanca que o trouxe foi vista, ate a legenda dele sair.</summary>
    private readonly Dictionary<long, long> _awaited = new();
    private readonly TranslationTiming _timing = new();
    /// <summary>O motor esta arrumando sessoes em segundo plano.</summary>
    private bool _tending;
    /// <summary>O quadro guardado ainda nao passou pela comparacao.</summary>
    private bool _unseen;
    /// <summary>
    /// Faixas dos trechos tirados porque a tela mudou durante a leitura. O quadro que os derrubou pode nunca ser comparado
    /// (o seguinte toma o lugar dele): se a tela ja voltou ao que era, so estas faixas dizem que falta reler.
    /// </summary>
    private readonly List<RectI> _dropped = new();
    /// <summary>Quando conferir de novo em que monitor ler, e com que tamanho.</summary>
    private long _screenCheckAt;
    private long _frameAt, _quietSince;
    /// <summary>Leituras seguidas em que os textos nao mudaram (fundo animado).</summary>
    private int _calmReads;
    /// <summary>Milissegundos ate algum trecho que esta sendo digitado ficar pronto.</summary>
    private int _typingWait;
    /// <summary>O ultimo passo nao achou quadro novo nenhum: a tela esta quieta.</summary>
    private bool _quiet;
    /// <summary>Chegou traducao desde a ultima vez que o ciclo olhou.</summary>
    private volatile bool _arrived;

    public event Action<Snapshot>? Updated;

    private readonly GameContext _game;
    private readonly GameWatcher _watcher;
    /// <summary>Segunda etapa, com a IA; null = nao ha.</summary>
    private readonly ContextRefiner? _refiner;
    /// <summary>Ultima TranslationService.Revision conferida contra o que esta na tela.</summary>
    private int _revision;

    /// <summary>Quadros simulados (testes sem tela): substitui a captura e a consulta ao Windows.</summary>
    private readonly Func<PixelBuffer?>? _frameSource;
    private readonly MonitorInfo? _testMonitor;
    /// <summary>Com quadros simulados: a espera por quadro novo (ScreenCaptureService.Wait). null = de tempos em tempos.</summary>
    public Func<int, ScreenSignal>? FrameWait { get; init; }
    /// <summary>Com quadros simulados: o monitor de agora, que pode mudar no meio da sessao. null = o de sempre.</summary>
    public Func<MonitorInfo>? MonitorNow { get; init; }
    /// <summary>Com quadros simulados: o motivo de a janela da frente ser sensivel agora, ou null. null = pergunta ao Windows.</summary>
    public Func<string?>? SensitiveNow { get; init; }

    public LiveTranslator(AppSettings settings, OcrHost ocrHost, ITranslationProvider provider,
        LruCache<string, TranslationResult> translationCache, ITextMeasurer measurer, DiagnosticsService diagnostics,
        Func<PixelBuffer?>? frameSource = null, MonitorInfo? testMonitor = null, GameContext? game = null,
        ContextRefiner? refiner = null, ITranslationProvider? second = null)
    {
        _refiner = refiner;
        _game = game ?? new GameContext();
        _watcher = new GameWatcher(_game);
        _frameSource = frameSource;
        _testMonitor = testMonitor;
        _settings = settings;
        _ocrHost = ocrHost;
        _measurer = measurer;
        _diagnostics = diagnostics;
        var source = settings.SourceLanguage == "auto" ? null : settings.SourceLanguage;
        // Lotes menores em paralelo: as primeiras legendas aparecem antes.
        _translation = new TranslationService(provider, source, settings.TargetLanguage, translationCache, concurrency: 3, game: _game, second: second, improve: settings.OnlineRefine);
        _translation.Changed += Arrived;
        _translation.BatchTimed += (ms, _) =>
        {
            diagnostics.Record(Stage.Translate, ms);
            if (_timing.Arrived(ms, Environment.TickCount64)) diagnostics.Record(Stage.TranslateAfterPause, ms);
        };
    }

    // Thread propria do comeco ao fim: o ciclo passa a maior parte do tempo parado, esperando a tela.
    public void Start() => _loop ??= Task.Factory.StartNew(Run, CancellationToken.None,
        TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Arrived()
    {
        _arrived = true;
        Wake();
    }

    /// <summary>A legenda rapida tambem nao espera a leitura que vem a seguir. Ver ShowArrived.</summary>
    private void RefinerAnswered()
    {
        if (_refiner!.Fast) _arrived = true;
        Wake();
    }

    private void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { }
        catch (ObjectDisposedException) { }
    }

    private void Run()
    {
        var ct = _cts.Token;
        bool owned = false;
        try
        {
            Publish(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
            _ocrHost.Gate.Wait(ct);
            owned = true;
            Prepare(ct);
            if (_refiner != null)
            {
                _refiner.Enter(_settings.TargetLanguage, _translation.SourceOf, _translation.WritesNames);
                _refiner.Changed += RefinerAnswered;
            }

            int consecutiveErrors = 0;
            while (!ct.IsCancellationRequested)
            {
                int delay = _settings.IntervalMs;
                try
                {
                    delay = Step(ct);
                    consecutiveErrors = 0;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    consecutiveErrors++;
                    // A mensagem do sistema, tecnica e as vezes em ingles, fica so no registro.
                    _diagnostics.Log("Falha no ciclo", ex);
                    Clear();
                    Publish(Compose(EngineState.Error, "Falha ao ler a tela. " + (ex is CaptureFailed && !_settings.ForceGdiCapture
                        ? "Tente a captura alternativa em Ajustes > Captura." : "Veja o registro em Diagnóstico."), Array.Empty<Caption>(), new()));
                    delay = Math.Min(5000, 500 * consecutiveErrors);
                }
                Rest(delay, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _diagnostics.Log("Falha ao iniciar", ex);
            Publish(Snapshot.Idle(EngineState.Error, "Não foi possível iniciar o reconhecimento de texto. " + (IsDiskFull(ex)
                ? "Falta espaço no disco para os modelos de leitura." : "Veja o registro em Diagnóstico.")));
        }
        finally
        {
            _capture?.Dispose();
            _capture = null;
            _frame = null;
            if (owned && _refiner != null)
            {
                // Antes de soltar a vez: a sessao seguinte usa o mesmo.
                _refiner.Changed -= RefinerAnswered;
                _refiner.Leave();
            }
            if (owned) _ocrHost.Gate.Release();
        }
    }

    /// <summary>Fatia da espera pela tela, que nao da para interromper: e o atraso maximo ao ligar para uma traducao.</summary>
    private const int SliceMs = 15;

    /// <summary>
    /// Descansa ate o proximo passo, no maximo <paramref name="delay"/>. Traducao que chega acorda na
    /// hora. Com a tela quieta, um quadro novo tambem acorda, e a fala nova nao espera o intervalo; se
    /// o ultimo passo recebeu quadro (jogo que apresenta sem parar, texto mudando), vale o ritmo de sempre.
    /// </summary>
    private void Rest(int delay, CancellationToken ct)
    {
        var wait = FrameWait ?? (_capture is { CanWait: true } capture ? capture.Wait : null);
        if (!_quiet || wait == null)
        {
            _wake.Wait(delay, ct);
            return;
        }
        var watch = Stopwatch.StartNew();
        while (delay - watch.ElapsedMilliseconds is > 0 and var left)
        {
            if (_wake.Wait(0, ct)) return;
            int slice = (int)Math.Min(left, SliceMs);
            long before = watch.ElapsedMilliseconds;
            var signal = wait(slice);
            if (signal == ScreenSignal.Frame) return;
            // Cursor andando (ate mil avisos por segundo) ou video fora da area: gasta o resto da fatia parado.
            if (signal == ScreenSignal.Irrelevant && before + slice - watch.ElapsedMilliseconds is > 0 and var rest && _wake.Wait((int)rest, ct)) return;
        }
    }

    private sealed class CaptureFailed(Exception cause) : Exception(cause.Message, cause);

    private static bool IsDiskFull(Exception ex) => ex is IOException && (ex.HResult & 0xFFFF) is 39 or 112;

    private PixelBuffer? CaptureFrame()
    {
        try { return _frameSource != null ? _frameSource() : _capture!.Capture(); }
        catch (Exception ex) { throw new CaptureFailed(ex); }
    }

    /// <summary>
    /// Uma mudanca nestes retangulos pode ser texto novo? Nao, se fica fora da area lida ou dentro de uma
    /// janela do proprio programa.
    /// </summary>
    public static bool Touches(IReadOnlyList<RectI> changed, RectI area, Func<IReadOnlyList<RectI>> ownWindows)
    {
        var inside = changed.Select(r => r.Intersect(area)).Where(r => !r.IsEmpty).ToList();
        if (inside.Count == 0) return false;
        var own = ownWindows();
        return !inside.All(r => own.Any(w => w.Contains(r)));
    }

    private void Prepare(CancellationToken ct)
    {
        if (_frameSource != null)
        {
            _monitor = _testMonitor ?? new MonitorInfo("TESTE", new RectI(0, 0, 1280, 720), true, 1.0);
            (_engine, _options) = _ocrHost.Ready(_settings, _monitor, ct);
            _engine.ClearCache();
            _changes.Reset();
            return;
        }
        _monitor = MonitorToRead();
        _capture = OpenCapture(_monitor);
        (_engine, _options) = _ocrHost.Ready(_settings, _monitor, ct);
        _engine.ClearCache();
        _changes.Reset();
    }

    private ScreenCaptureService OpenCapture(MonitorInfo monitor) =>
        new(monitor, _diagnostics.Log, _settings.ForceGdiCapture) { Matters = changed => Touches(changed, _area, OwnWindows) };

    private MonitorInfo MonitorToRead() => MonitorFor(_settings, _monitor, DesktopInfo.Monitors(),
        _settings.CaptureMode == CaptureMode.Window && FindWindow() is { } window ? Win32.VisibleBounds(window) : null);

    /// <summary>
    /// Em que monitor ler agora: o que tem a maior parte da janela escolhida (empatou, ou ela esta minimizada ou fechada:
    /// o de antes) ou, sem janela, o das preferencias.
    /// </summary>
    public static MonitorInfo MonitorFor(AppSettings s, MonitorInfo? current, IReadOnlyList<MonitorInfo> monitors, RectI? window)
    {
        // Durante a troca de modo o Windows pode dizer, por um instante, que nao ha monitor nenhum.
        if (monitors.Count == 0 && current != null) return current;
        var usual = (s.CaptureMode == CaptureMode.Window ? monitors.FirstOrDefault(m => m.DeviceName == current?.DeviceName) : null) ?? PickMonitor(s, monitors);
        if (window is not { } w) return usual;
        var most = monitors.MaxBy(m => m.Bounds.Intersect(w).Area)!;
        return most.Bounds.Intersect(w).Area > usual.Bounds.Intersect(w).Area ? most : usual;
    }

    /// <summary>
    /// O jogo pode mudar a resolucao ou a janela ir para outro monitor com a traducao ligada: confere de tempos em tempos
    /// (<paramref name="now"/> = ja) e, se mudou, recomeca a leitura ali. Devolve se mudou.
    /// </summary>
    private bool FollowScreen(bool now, CancellationToken ct)
    {
        long time = Environment.TickCount64;
        if (!now && time < _screenCheckAt || _frameSource != null && MonitorNow == null) return false;
        _screenCheckAt = time + ScreenCheckMs;
        var next = _frameSource != null ? MonitorNow!() : MonitorToRead();
        if (next == _monitor) return false;
        _diagnostics.Log($"A tela mudou: lendo agora {next.Bounds.W}x{next.Bounds.H}, escala {next.Scale * 100:F0}%.");
        Clear();
        (_monitor, _area, _frame, _unseen) = (next, default, null, false);
        if (_frameSource == null)
        {
            _capture?.Dispose();
            _capture = OpenCapture(next);
        }
        (_engine, _options) = _ocrHost.Ready(_settings, next, ct);
        return true;
    }

    private const int ScreenCheckMs = 1000;

    /// <summary>Monitor escolhido nas preferencias, ou o principal.</summary>
    public static MonitorInfo PickMonitor(AppSettings s, IReadOnlyList<MonitorInfo> monitors) =>
        monitors.FirstOrDefault(m => m.DeviceName == s.MonitorDevice) ?? monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];

    public static OcrOptions BuildOptions(AppSettings s, MonitorInfo? monitor)
    {
        OcrScript? forced = s.SourceLanguage switch
        {
            "auto" => null,
            "ko" => OcrScript.Korean,
            "ru" or "uk" or "be" => OcrScript.Cyrillic,
            "ar" or "fa" or "ur" => OcrScript.Arabic,
            _ => OcrScript.Universal,
        };
        return new OcrOptions
        {
            DetBoxThreshold = s.Sensitivity,
            // Custa uma deteccao a mais; desligada sem GPU (ver Prepare).
            DenoiseDetect = s.Profile != PerformanceProfile.Performance,
            VerticalText = s.VerticalText,
            MaxDetectSide = s.Profile == PerformanceProfile.Performance ? 1600 : 2560,
            ForcedScript = forced,
            ThrottleExtras = true,
            ExtraScripts = forced == null && s.ExtraScripts
                ? new[] { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic }
                : Array.Empty<OcrScript>(),
        };
    }

    // ---------------------------------------------------------------- ciclo

    private int Step(CancellationToken ct)
    {
        int interval = _settings.IntervalMs;
        _quiet = false;
        _ocrHost.Shrink();

        if (PausedBySensitive()) return Math.Max(500, interval);

        FollowScreen(now: false, ct);
        if (ResolveArea(out var problem) is not { } area)
        {
            Clear();
            Publish(Compose(EngineState.Paused, problem!, Array.Empty<Caption>(), new()));
            return 800;
        }
        if (area != _area)
        {
            Clear();
            _area = area;
        }

        var watch = Stopwatch.StartNew();
        var fresh = CaptureFrame();
        // So conta captura que trouxe quadro: a consulta vazia, quase de graca, esconderia o custo dela.
        if (fresh != null) _diagnostics.Record(Stage.Capture, watch.Elapsed.TotalMilliseconds);
        if (fresh != null && _capture?.FrameAgeMs is { } age) _diagnostics.Record(Stage.FrameAge, age);
        if (fresh != null) { _frame = fresh; _unseen = true; _frameAt = Environment.TickCount64; }
        if (_frame == null) return interval;
        if ((_frame.Width != _monitor!.Bounds.W || _frame.Height != _monitor.Bounds.H) && FollowScreen(now: true, ct)) return 1;

        // Tela parada: a captura nao entrega quadro novo e nao ha o que comparar.
        bool compare = _unseen || !_changes.HasReference, reread = false;
        var change = compare
            ? _changes.Compare(_frame, _area, _frameSource == null ? OwnWindows() : null)
            : ChangeDetector.None;
        _unseen = false;
        if (_dropped.Count > 0)
        {
            change = new FrameChange(Math.Max(change.ChangedFraction, 0.001), change.Bands.Concat(_dropped).ToList());
            _dropped.Clear();
        }
        if (change.Any) _quietSince = Environment.TickCount64;
        else if (_engine!.ExtrasDeferred && Environment.TickCount64 - _quietSince > 1600)
        {
            // A tela parou e sobrou texto sem passar pelos modelos de outras escritas: rele uma vez.
            _quietSince = Environment.TickCount64;
            change = new FrameChange(1, new List<RectI> { _area });
            reread = true;
        }
        _quiet = !compare && !reread;
        if (change.Any)
        {
            _changeStamp = Stopwatch.GetTimestamp();
            if (_arrived) ShowArrived();
            var before = _blocks.Select(b => b.Text).ToHashSet();
            ReadChanges(change, ct);
            // A pagina pinta antes de trocar o titulo: o que foi lido nesse meio tempo nao pode ir ao tradutor.
            if (PausedBySensitive()) return Math.Max(500, interval);
            _calmReads = before.SetEquals(_blocks.Select(b => b.Text)) ? _calmReads + 1 : 0;
        }
        // Tela parada, ou so o fundo se mexendo: o motor aproveita para preparar, em segundo
        // plano, o caminho rapido dos formatos de entrada mais usados.
        bool calm = !change.Any || _calmReads >= CalmAfter;
        if (_ocrHost.Recover(_settings, _monitor, calm, ct) is { } recovered) (_engine, _options) = recovered;
        else if (calm)
        {
            bool busy = !_engine!.Tend().IsCompleted;
            if (_tending && !busy) _diagnostics.Note("Formatos prontos", _engine.Sessions);
            _tending = busy;
        }

        _arrived = false;
        var arrived = _timing.Take();
        UpdateTranslations();

        if (_dirty)
        {
            _dirty = false;
            ArrangeAndPublish();
            if (arrived is { } at) _diagnostics.Record(Stage.TranslationShown, Environment.TickCount64 - at);
        }
        else
        {
            ArrangeAndPublish(onlyIfStatusChanged: true);
        }
        // Enquanto a tela esta mudando, olha com mais frequencia. Se so o fundo se mexe e os
        // textos continuam os mesmos, da um respiro para a placa de video e o jogo.
        int next = change.Any ? (_calmReads >= CalmAfter ? Math.Max(interval, CalmDelayMs) : Math.Min(interval, 100)) : interval;
        return _typingWait > 0 ? Math.Min(next, _typingWait) : next;
    }

    private bool PausedBySensitive()
    {
        if (!_settings.PauseOnSensitive || (SensitiveNow != null ? SensitiveNow() : SensitiveForeground()) is not { } sensitive) return false;
        Clear();
        Publish(Compose(EngineState.Paused, $"Pausado: janela sensível em foco ({sensitive}).", Array.Empty<Caption>(), new()));
        return true;
    }

    private const int CalmAfter = 4, CalmDelayMs = 220;

    /// <summary>
    /// A tela mudou de novo e ha traducao pronta: ela aparece ja, sem esperar a leitura que vem a
    /// seguir. So aplica: nenhum trecho sai daqui (a leitura precisa deles para reconhecer a mesma
    /// frase e a fala que cresce) e a fila do tradutor fica como esta.
    /// </summary>
    private void ShowArrived()
    {
        UpdateTranslations(beforeReading: true);
        if (!_dirty) return;
        _dirty = false;
        ArrangeAndPublish();
        if (_timing.Take() is { } at) _diagnostics.Record(Stage.TranslationShown, Environment.TickCount64 - at);
    }

    /// <summary>
    /// O trecho continua na tela como foi lido, sem letras novas ao lado? Texto direto sobre video nunca
    /// passa (nao da para separar letra nova de fundo mexendo): ele espera a leitura.
    /// </summary>
    private bool StillThere(TextBlock block) => !HasChanged(_frame!, block) && _linesFrame != null && !GrewSince(_linesFrame, _frame!, block);

    private void ReadChanges(FrameChange change, CancellationToken ct)
    {
        var frame = _frame!;

        // 1) Tira o que ja nao confere com a tela. Numa troca grande (pagina, rolagem)
        //    some na hora; em mudancas locais espera a releitura para nao piscar.
        var previous = _blocks.ToList();
        _blocks.RemoveAll(b => HasChanged(frame, b));
        _dirty |= _blocks.Count != previous.Count;
        if (change.ChangedFraction > 0.3 && _blocks.Count != previous.Count) ArrangeAndPublish();

        // 2) Decide onde reler.
        var rois = PlanRegions(change);
        var watch = Stopwatch.StartNew();
        var work = _engine!.DetectionWork;
        var boxes = new List<DetectedBox>();
        foreach (var roi in rois)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var box in _engine!.Detect(frame, roi, _options))
                if (!boxes.Any(other => other.Box.Bounds.IoU(box.Box.Bounds) > 0.5)) boxes.Add(box);
        }
        _diagnostics.Record(Stage.Detect, watch.Elapsed.TotalMilliseconds);
        RecordWork(_engine.DetectionWork - work, Stage.DetectPrepare, Stage.DetectRun, Stage.DetectDecode, Counter.DetectRuns, Counter.DetectSlowRuns);

        // Casa de grade com os mesmos pixels fica, mesmo dentro da faixa: so a casa sob o
        // cursor e lida de novo (a grade usa as casas mantidas como ancoras).
        var linesFrame = _linesFrame;
        bool sameSize = linesFrame != null && linesFrame.Width == frame.Width && linesFrame.Height == frame.Height;
        var kept = _lines.Where(l => !rois.Any(r => r.Intersects(Core(l.Bounds))) ||
            (l.GridCell && sameSize && linesFrame!.HashRegion(l.Bounds) == frame.HashRegion(l.Bounds))).ToList();
        // Pedaco de uma linha mantida, cortado na borda da faixa, nao e linha nova.
        var pendingBoxes = boxes.Where(b => !kept.Any(l => l.Bounds.IoU(b.Box.Bounds) > 0.4 ||
            l.Bounds.Intersect(b.Box.Bounds).Area > b.Box.Bounds.Area * 0.5)).ToList();
        watch.Restart();
        work = _engine.RecognitionWork;
        var timings = new OcrTimings();
        var read = _engine!.Recognize(frame, pendingBoxes, _options, timings, ct);
        // A releitura das casas de grade de kana tambem e reconhecimento: entra na conta.
        _lines = _engine!.SplitGrids(frame, kept.Concat(read).ToList(), _options, ct);
        _linesFrame = frame;
        _diagnostics.Record(Stage.Recognize, watch.Elapsed.TotalMilliseconds);
        RecordWork(_engine.RecognitionWork - work, Stage.RecognizePrepare, Stage.RecognizeRun, Stage.RecognizeDecode, Counter.RecognizeRuns, Counter.RecognizeSlowRuns);
        _diagnostics.Count(Counter.LinesRead, timings.Recognized);
        _diagnostics.Count(Counter.CacheHits, timings.CacheHits);
        Rebuild(frame, previous);

        // 3) A tela pode ter mudado durante a leitura: nada atrasado e exibido.
        //    O quadro novo fica guardado e sera comparado no proximo passo.
        var latest = CaptureFrame();
        foreach (var b in _blocks)
            // Nada novo ao lado enquanto lia: a fala ja estava parada desde que o quadro foi capturado.
            if (b.GrewAt != 0 && b.GrewAt >= _frameAt && (latest == null || !GrewSince(frame, latest, b))) b.GrewAt = _frameAt;
            // Apareceram letras ao lado de um trecho novo enquanto ele era lido: e o primeiro pedaco de uma fala.
            else if (b.GrewAt == 0 && latest != null && b.State == BlockState.Recognized && _settings.WaitForTyping &&
                     !previous.Contains(b) && FreshLetters.Appeared(frame, latest, b)) b.GrewAt = b.GrowingSince = Environment.TickCount64;
        if (latest != null)
        {
            _frame = latest;
            _unseen = true;
            _frameAt = Environment.TickCount64;
            foreach (var b in _blocks.Where(b => HasChanged(latest, b)).ToList())
            {
                _blocks.Remove(b);
                _dropped.Add(RectI.FromEdges(_area.X, b.Bounds.Y - 24, _area.Right, b.Bounds.Bottom + 24).Intersect(_area));
            }
        }
    }

    /// <summary>Onde foi o tempo dos modelos nesta leitura (so quando algum rodou).</summary>
    private void RecordWork(ModelWork work, Stage prepare, Stage run, Stage decode, Counter runs, Counter slowRuns)
    {
        if (work.Runs == 0) return;
        _diagnostics.Record(prepare, work.PrepareMs);
        _diagnostics.Record(run, work.RunMs);
        _diagnostics.Record(decode, work.DecodeMs);
        _diagnostics.Count(runs, work.Runs);
        _diagnostics.Count(slowRuns, work.SlowRuns);
    }

    private static bool HasChanged(PixelBuffer frame, TextBlock block) =>
        PixelBuffer.ThumbDifference(block.Thumbprint, frame.Thumbprint(block.Bounds)) > 0.12;

    /// <summary>Apareceram letras depois do fim do trecho (a direita ou na linha de baixo)?</summary>
    private static bool GrewSince(PixelBuffer before, PixelBuffer now, TextBlock b)
    {
        if (before.Width != now.Width || before.Height != now.Height) return true;
        int h = Math.Max(8, b.LineHeight);
        var around = RectI.FromEdges(b.Bounds.X, b.Bounds.Y, b.Bounds.Right + h * 3, b.Bounds.Bottom + h * 2);
        if (b.Vertical) around = RectI.FromEdges(b.Bounds.X - h * 2, b.Bounds.Y, b.Bounds.Right, b.Bounds.Bottom + h * 3);
        return before.HashRegion(around) != now.HashRegion(around);
    }

    /// <summary>
    /// Animacoes do proprio TelaTradutor nao contam como mudanca de tela. So valem as
    /// janelas que estao mesmo por cima: com um jogo na frente, a area volta a contar.
    /// </summary>
    private List<RectI> OwnWindows()
    {
        var list = new List<RectI>();
        int ox = _monitor!.Bounds.X, oy = _monitor.Bounds.Y;
        foreach (var (r, topmost) in DesktopInfo.OwnWindows())
        {
            // A barra compacta fica sempre no topo e tem cantos transparentes: basta o centro.
            var inner = r.Inflate(-r.W / 8, -r.H / 4);
            bool onTop = IsOwn(r.CenterX, r.CenterY) &&
                (topmost || IsOwn(inner.X, inner.Y) && IsOwn(inner.Right - 1, inner.Bottom - 1));
            if (onTop) list.Add(r.Offset(-ox, -oy));
        }
        return list;
    }

    /// <summary>
    /// Metade central da altura de uma linha. Linhas vizinhas (casas de uma grade, por
    /// exemplo) se tocam por 1 ou 2 px: sem isso, a faixa crescia de vizinha em vizinha
    /// ate cobrir a tela inteira e cada passo do cursor relia tudo.
    /// </summary>
    private static RectI Core(RectI r) => r.Inflate(0, -r.H / 4);

    /// <summary>Faixas a reler, com alturas em degraus de 256 px (formatos estaveis na GPU).</summary>
    private List<RectI> PlanRegions(FrameChange change)
    {
        if (change.ChangedFraction > 0.45 || _lines.Count == 0) return new List<RectI> { _area };

        var bands = new List<RectI>(change.Bands);
        for (int i = 0; i < bands.Count; i++)
        {
            var band = bands[i];
            bool grew;
            do
            {
                grew = false;
                foreach (var line in _lines)
                {
                    if (!Core(line.Bounds).Intersects(band) || (line.Bounds.Y >= band.Y && line.Bounds.Bottom <= band.Bottom)) continue;
                    band = RectI.FromEdges(band.X, Math.Min(band.Y, line.Bounds.Y - 8), band.Right, Math.Max(band.Bottom, line.Bounds.Bottom + 8));
                    grew = true;
                }
            } while (grew);

            int height = (band.H + 255) / 256 * 256;
            if (height >= _area.H * 3 / 4) return new List<RectI> { _area };
            int y = Math.Clamp(band.Y - (height - band.H) / 2, _area.Y, _area.Bottom - height);
            bands[i] = new RectI(_area.X, y, _area.W, height);
        }

        var merged = new List<RectI>();
        foreach (var band in bands.OrderBy(b => b.Y))
        {
            if (merged.Count > 0 && band.Y <= merged[^1].Bottom) merged[^1] = merged[^1].Union(band);
            else merged.Add(band);
        }
        if (merged.Sum(m => m.H) > _area.H * 0.6) return new List<RectI> { _area };
        // Uma faixa fundida pode voltar a ter altura "estranha": arredonda de novo.
        return merged.Select(m =>
        {
            int h = Math.Min(_area.H, (m.H + 255) / 256 * 256);
            return new RectI(m.X, Math.Clamp(m.Y, _area.Y, _area.Bottom - h), m.W, h);
        }).ToList();
    }

    private void Rebuild(PixelBuffer frame, List<TextBlock> old)
    {
        TextGrouper.Look(frame, _lines);
        var next = _game.Labels.Group(_lines, (a, b) => LanguageGuess.Differ(a.Text, b.Text, _settings.TargetLanguage));
        var result = new List<TextBlock>(next.Count);
        var used = new HashSet<long>();

        foreach (var block in next)
        {
            // Mesma frase no mesmo lugar mantem o identificador e a traducao (sem piscar).
            var match = old.FirstOrDefault(o => !used.Contains(o.Id) && o.Text == block.Text && o.Bounds.IoU(block.Bounds) > 0.5);
            TextBlock item;
            var placedAt = match?.Bounds;
            if (match != null)
            {
                used.Add(match.Id);
                match.Bounds = block.Bounds;
                match.Lines = block.Lines;
                match.LineHeight = block.LineHeight;
                match.Balloon = block.Balloon;
                match.Recheck |= match.Speaker != block.Speaker || match.IsLabel != block.IsLabel;
                (match.Speaker, match.IsLabel) = (block.Speaker, block.IsLabel);
                item = match;
            }
            else
            {
                item = block;
                _awaited[block.Id] = _changeStamp;
                if (TextFilters.RejectReason(block, _settings.MinConfidence) is { } reason) Reject(block, reason);
                else if (TextFilters.GuessLanguage(block.Text) == BaseLanguage(_settings.TargetLanguage)
                         && BaseLanguage(_settings.TargetLanguage) is "ko" or "ru" or "ar" or "ja")
                    Reject(block, TargetReason);
                item.Uncertain = TextFilters.IsUncertain(block);
                if (block.ReadingOnly && block.State != BlockState.Rejected && !_settings.ShowReading)
                    Reject(block, "Letra solta (leitura desligada em Ajustes)");
                bool mayGrow = _settings.WaitForTyping && !old.Any(o => TypingGate.IsCounter(o, block));
                if (mayGrow && block.State != BlockState.Rejected &&
                    old.FirstOrDefault(o => !used.Contains(o.Id) && TypingGate.IsGrowth(o, block)) is { } shorter)
                {
                    block.GrewAt = Environment.TickCount64;
                    block.GrowingSince = shorter.GrowingSince != 0 ? shorter.GrowingSince : block.GrewAt;
                    if (_refiner?.Fast == true && TypingGate.Continues(shorter, block))
                        // A leitura de uma letra solta ("e" para え) nao e a legenda do comeco da fala.
                        (block.Typed, block.Held) = (true, shorter.ReadingOnly ? null : shorter.Caption);
                    _game.Corners.Remember(block);
                }
                else if (mayGrow && block.State == BlockState.Recognized && _game.Corners.IsFirstPiece(block))
                    block.GrewAt = block.GrowingSince = Environment.TickCount64;
            }
            var thumb = frame.Thumbprint(item.Bounds);
            // A aparencia so e lida de novo quando algo nela mudou: um video atras do texto nao faz a legenda piscar.
            if (match == null || match.Bounds != placedAt || PixelBuffer.ThumbDifference(item.Thumbprint, thumb, LookTolerance) > 0)
                ReadLook(frame, item);
            item.Thumbprint = thumb;
            ApplyOwnership(item);
            result.Add(item);
        }
        _blocks = result;
        _dirty = true;
    }

    private static void Reject(TextBlock block, string reason)
    {
        block.State = BlockState.Rejected;
        block.Reason = reason;
        // O que e recusado (janela sensivel, por exemplo) nao continua esperando o tradutor.
        block.AwaitsTranslator = false;
    }

    private static bool IsOwn(int x, int y) => DesktopInfo.WindowAt(x, y).ProcessId == Environment.ProcessId;

    private const string TypingReason = "Esperando a fala terminar de aparecer";
    private const string CoveredReason = "Fora da janela escolhida";
    private const string OwnReason = "Janela do próprio TelaTradutor";
    private const string ExcludedReason = "Programa que nunca é traduzido";
    private const string SensitiveReason = "Janela sensível";
    private const string CutReason = "Cortado pela janela do TelaTradutor";

    /// <summary>Respeita a janela escolhida e a lista de aplicativos excluidos.</summary>
    private void ApplyOwnership(TextBlock block)
    {
        if (_frameSource != null) return;
        var (root, pid) = DesktopInfo.WindowAt(_monitor!.Bounds.X + block.Bounds.CenterX, _monitor.Bounds.Y + block.Bounds.CenterY);
        string? reason = null;
        if (pid == Environment.ProcessId) reason = OwnReason;
        else if (pid != 0 && _settings.ExcludedProcesses.Any(p => Matches(DesktopInfo.ProcessName(pid), p))) reason = ExcludedReason;
        // Ao lado do jogo ela nao pausa nada, mas o texto dela tambem nao vai para o tradutor.
        else if (_settings.PauseOnSensitive && pid != 0 && SensitiveWord(_settings, Win32.Title(root)) != null) reason = SensitiveReason;
        else if (_settings.CaptureMode == CaptureMode.Window && root != FindWindow()) reason = CoveredReason;
        else if (TextFilters.CutProbes(block).Any(p => IsOwn(_monitor.Bounds.X + p.X, _monitor.Bounds.Y + p.Y))) reason = CutReason;

        if (reason != null)
        {
            Reject(block, reason);
            block.Translation = null;
        }
        else if (block.Reason is CoveredReason or OwnReason or ExcludedReason or SensitiveReason or CutReason)
        {
            block.State = BlockState.Recognized;
            block.Reason = null;
        }
    }

    private static bool Matches(string process, string pattern)
    {
        pattern = pattern.Trim();
        if (pattern.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) pattern = pattern[..^4];
        return pattern.Length > 0 && process.Equals(pattern, StringComparison.OrdinalIgnoreCase);
    }

    private string? SensitiveForeground()
    {
        if (_frameSource != null) return null;
        var hwnd = Win32.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return null;
        var title = Win32.Title(hwnd);
        var process = DesktopInfo.ProcessName(pid);
        if (_settings.ExcludedProcesses.Any(p => Matches(process, p))) return process;
        return SensitiveWord(_settings, title) is { } word ? $"título contém \"{word}\"" : null;
    }

    /// <summary>A palavra que faz deste titulo o de uma janela sensivel, ou null.</summary>
    public static string? SensitiveWord(AppSettings s, string title) =>
        s.SensitiveTitles.FirstOrDefault(w => w.Trim().Length > 1 && ContainsWord(title, w.Trim()));

    public static bool ContainsWord(string title, string word)
    {
        for (int i = title.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0;
             i = title.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            bool start = i == 0 || !char.IsLetter(title[i - 1]);
            int end = i + word.Length;
            if (start && (end == title.Length || !char.IsLetter(title[end]))) return true;
        }
        return false;
    }

    private IntPtr _windowHandle;

    private IntPtr? FindWindow()
    {
        if (_windowHandle != IntPtr.Zero && Win32.IsWindow(_windowHandle)) return _windowHandle;
        var match = DesktopInfo.Find(_settings.WindowProcess, _settings.WindowTitle);
        _windowHandle = match?.Handle ?? IntPtr.Zero;
        return match?.Handle;
    }

    /// <summary>Area analisada, em pixels do monitor capturado.</summary>
    private RectI? ResolveArea(out string? problem)
    {
        problem = null;
        var full = new RectI(0, 0, _monitor!.Bounds.W, _monitor.Bounds.H);
        switch (_settings.CaptureMode)
        {
            case CaptureMode.Window:
                if (FindWindow() is not { } hwnd) { problem = "A janela escolhida não está aberta."; return null; }
                if (Win32.IsIconic(hwnd)) { problem = "A janela escolhida está minimizada."; return null; }
                var local = Win32.VisibleBounds(hwnd).Offset(-_monitor.Bounds.X, -_monitor.Bounds.Y).Intersect(full);
                if (local.W < 64 || local.H < 64) { problem = "A janela escolhida está fora do monitor capturado."; return null; }
                return local;
            case CaptureMode.Region when _settings.Region is { } r:
                var region = new RectI(r[0], r[1], r[2], r[3]).Intersect(full);
                if (region.W < 64 || region.H < 64) { problem = "A região selecionada não cabe neste monitor."; return null; }
                return region;
            default:
                return full;
        }
    }

    // ---------------------------------------------------------------- traducao

    private static string BaseLanguage(string code) => code.Split('-')[0].ToLowerInvariant();

    private static string Comparable(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormKC))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    /// <summary>Palavra curta em kana (nome, botao): traducao com a leitura, ex. "Voce (kimi)".</summary>
    private string WithReading(string original, string translation)
    {
        if (!_settings.ShowReading || !Kana.IsShortKanaWord(original)) return translation;
        var reading = Kana.Romaji(original.Trim());
        return Comparable(reading) == Comparable(translation) ? translation : $"{translation} ({reading})";
    }

    private const string EmptyReason = "O tradutor devolveu uma resposta vazia";
    private const string SameReason = "A tradução é igual ao original";
    private const string TargetReason = "Já está no idioma de destino";

    /// <summary>O jogo e o dono da janela escolhida ou, no modo tela, da janela em primeiro plano.</summary>
    private void WatchGame(long now)
    {
        if (_frameSource != null) return;
        Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out uint pid);
        if (_settings.CaptureMode == CaptureMode.Window)
        {
            // Com o proprio programa na frente a pessoa pode ter aberto outro perfil para editar: nao o troca.
            if (pid == Environment.ProcessId && _game.Current != null) return;
            Win32.GetWindowThreadProcessId(_windowHandle, out pid);
            if (pid != 0) _game.Open(GameName(pid, _settings.WindowProcess));
            return;
        }
        var process = pid == 0 || pid == Environment.ProcessId ? "" : DesktopInfo.ProcessName(pid);
        if (_settings.ExcludedProcesses.Any(p => Matches(process, p))) process = "";
        _watcher.See(process.Length == 0 ? "" : GameName(pid, process), now);
    }

    private (uint Pid, string Process, string Name) _named;

    /// <summary>Consulta o caminho do executavel uma vez por janela, nao a cada ciclo.</summary>
    private string GameName(uint pid, string process)
    {
        if (_named.Pid != pid || _named.Process != process) _named = (pid, process, GameWatcher.NameFor(process, DesktopInfo.ProcessPath(pid)));
        return _named.Name;
    }

    /// <summary>
    /// So volta a ser traduzido o que ja tinha sido: recusado por outro motivo (privacidade, leitura
    /// ruim) nunca vai ao tradutor por causa de um termo novo.
    /// </summary>
    private bool NeedsRecheck(TextBlock block) => block.Recheck && !block.ReadingOnly &&
        (block.State == BlockState.Translated || block.Reason is EmptyReason or SameReason ||
         block.Reason == TargetReason && TextFilters.GuessLanguage(block.Text) != BaseLanguage(_settings.TargetLanguage));

    /// <summary>A legenda do tradutor, sem a leitura.</summary>
    private string Plain(TextBlock block, TranslationResult result) =>
        !result.Pinned && BaseLanguage(_settings.TargetLanguage) == "pt" && _game.GenderOf(block.Speaker) == Gender.Feminine
            ? SpeakerGender.Feminine(result.Text) : result.Text;

    /// <summary>Por que a resposta do tradutor nao serve de legenda, ou null se serve.</summary>
    private string? Useless(string text, TranslationResult result) =>
        string.IsNullOrWhiteSpace(result.Text) ? EmptyReason
        : Comparable(result.Text) == Comparable(text) ? SameReason
        : result.DetectedLanguage != null && BaseLanguage(result.DetectedLanguage) == BaseLanguage(_settings.TargetLanguage) ? TargetReason : null;

    /// <summary>A fala continuou enquanto era lida: o que se leu dela e so um pedaco.</summary>
    private bool WentOn(TextBlock block) => _unseen && _settings.WaitForTyping && block.State != BlockState.Translated && _linesFrame != null &&
        FreshLetters.Appeared(_linesFrame, _frame!, block);

    /// <summary>Poe a legenda na fala, como a pessoa vai ver, e na conversa.</summary>
    private void Show(TextBlock block, string plain, bool pinned, long now)
    {
        block.State = BlockState.Translated;
        block.Plain = plain;
        block.Translation = pinned ? plain : WithReading(block.Text, plain);
        block.Reason = null;
        _game.Dialogue.Add(block, plain, _game.Current?.Key, now);
        _dirty = true;
    }

    /// <summary>
    /// A segunda etapa: a IA refaz as falas que dependem do que veio antes. Aqui so se mostra o que ja esta pronto; o ciclo
    /// nunca espera por ela.
    /// </summary>
    private void Refine(long now, bool beforeReading)
    {
        if (_refiner == null) return;
        bool fast = _refiner.Fast;
        if (beforeReading && !fast) return;
        var speeches = _blocks.Where(b => b.State != BlockState.Rejected && b.Reason != TypingReason).ToList();
        foreach (var (block, text) in _refiner.Look(speeches, !fast ? null : beforeReading ? StillThere : b => !WentOn(b))) Show(block, text, pinned: false, now);
    }

    /// <summary>
    /// Traduz sozinhas as palavras que parecem nome, so quando nao ha nada da tela esperando: a
    /// legenda nunca divide a vez com isto.
    /// </summary>
    private void LearnNames(List<(string Text, double Priority)> wanted)
    {
        // Decidido antes de comecar: as palavras que esperam vao juntas, num pedido so. Com a reserva
        // respondendo elas nao vao: a resposta dela nao serve e gastaria a cota do dia.
        bool idle = wanted.Count == 0 && _translation.Health == ServiceHealth.Online && !_translation.UsingBackup;
        foreach (var word in _game.Unanswered())
        {
            var text = TextFilters.ForTranslation(word);
            // A reserva nao segue a regra de maiusculas que separa nome de palavra comum.
            if (_translation.TryGetCached(text, out var result)) { if (!result.FromBackup) _game.Answer(word, result.Text); }
            else if (idle) wanted.Add((text, 0));
        }
    }

    /// <summary>Texto com numeros e ja com traducao pronta: nao ha o que esperar.</summary>
    private bool IsKnownCounter(TextBlock block) => block.Text.Any(char.IsDigit) && _translation.TryGetCached(ForTranslation(block.Text), out _);

    private string ForTranslation(string original)
    {
        var text = TextFilters.ForTranslation(original);
        if (TextFilters.IsCapitals(TextFilters.CleanForTranslation(original))) _game.NoteCapitals(text);
        return text;
    }

    private void UpdateTranslations(bool beforeReading = false)
    {
        WatchGame(Environment.TickCount64);
        if (_translation.Revision != _revision)
        {
            _revision = _translation.Revision;
            foreach (var b in _blocks) b.Recheck = true;
        }
        _refiner?.Hear(_blocks);
        var wanted = new List<(string Text, double Priority)>();
        _typingWait = 0;
        long now = Environment.TickCount64;
        foreach (var block in _blocks)
        {
            if (block.State is BlockState.Rejected or BlockState.Translated && !block.AwaitsTranslator && !NeedsRecheck(block)) continue;
            if (beforeReading && !StillThere(block)) continue;
            if (TypingGate.Remaining(block, now) is > 0 and var left && !IsKnownCounter(block))
            {
                _typingWait = _typingWait == 0 ? left : Math.Min(_typingWait, left);
                if (block.Reason != TypingReason) { block.Reason = TypingReason; _dirty = true; }
                _translation.Expect();
                continue;
            }
            if (block.Reason == TypingReason) { block.Reason = null; _dirty = true; }
            if (block.ReadingOnly)
            {
                // Letra solta: a leitura e local, nada vai pela internet.
                block.State = BlockState.Translated;
                block.Translation = TextFilters.Reading(block.Text);
                block.SourceLanguage = "ja";
                _dirty = true;
                continue;
            }
            var text = ForTranslation(block.Text);
            _game.Observe(text, block.IsLabel);
            if (_translation.TryGetCached(text, out var result))
            {
                // A traducao do pedaco nao aparece: o proximo passo ja le o resto.
                if (WentOn(block)) continue;
                block.Recheck = false;
                var useless = Useless(text, result);
                bool fast = _refiner?.Fast == true;
                // "Ja esta em portugues", e nada no texto desmente: a da IA seria o mesmo texto com outras palavras.
                bool readable = fast && useless == TargetReason && TextFilters.GuessLanguage(text) == null && !EnglishWords.IsEnglish(text);
                if (!result.Pinned && !readable && (block.State == BlockState.Translated || useless != null || fast) &&
                    _refiner?.Kept(block, useless != null) is { } kept)
                {
                    // A legenda ja e a da IA: nem a resposta do tradutor nem a falta dela a derrubam. Dele fica a lingua.
                    bool shown = block.AwaitsTranslator && block.State == BlockState.Translated && block.Plain == kept;
                    if (block.AwaitsTranslator || block.State != BlockState.Translated) block.SourceLanguage = result.DetectedLanguage;
                    // Ja na tela e na conversa: posta de novo, tomaria o lugar da cena que comecou depois dela.
                    if (!shown) Show(block, kept, pinned: false, now);
                }
                else if (useless != null)
                {
                    if (useless == EmptyReason) _diagnostics.Log($"O tradutor devolveu resposta vazia para um trecho de {text.Length} caracteres.");
                    Reject(block, useless);
                }
                else
                {
                    block.SourceLanguage = result.DetectedLanguage;
                    Show(block, Plain(block, result), result.Pinned, now);
                    _refiner?.TranslatorShown(text);
                }
                block.AwaitsTranslator = false;
                _dirty = true;
                continue;
            }
            // Escritas nao latinas primeiro; depois textos maiores.
            double priority = (TextFilters.GuessLanguage(block.Text) != null ? 1000 : 0) + block.LineHeight + Math.Min(block.Text.Length, 200) / 10.0;
            wanted.Add((text, priority));
            // A legenda que ja esta na tela fica como esta ate a nova chegar: nada pisca.
            if (block.State == BlockState.Translated) continue;
            if (block.Held != null && now - block.GrewAt > TypingGate.MaxHeldMs) { block.Held = null; _dirty = true; }

            bool pending = _translation.IsPending(text);
            var state = pending ? BlockState.Translating
                : _translation.Health is ServiceHealth.Offline or ServiceHealth.RateLimited or ServiceHealth.BadCredentials ? BlockState.Failed
                : BlockState.Translating;
            if (block.State != state)
            {
                block.State = state;
                block.Reason = state == BlockState.Failed ? _translation.LastError : null;
                _dirty = true;
            }
        }
        Refine(now, beforeReading);
        if (beforeReading) return;
        LearnNames(wanted);
        _translation.SetWanted(wanted.OrderByDescending(w => w.Priority).Select(w => w.Text).ToList());
    }

    /// <summary>"Traduzir de novo" para um texto do historico (RegionReport.Original). Ver TranslationService.RetranslateAsync.</summary>
    public Task<string?> RetranslateAsync(string original, CancellationToken ct = default)
    {
        var text = ForTranslation(original);
        // A pessoa quer ver a outra traducao, e nao a da IA de novo: primeiro a do tradutor, que a da IA escondia.
        if (_refiner?.Drop(text) is { } ours)
            return _translation.RevealAsync(text, r => Useless(text, r) == null && !CaptionChoice.SameLetters(r.Text, ours), ct);
        return _translation.RetranslateAsync(text, ct);
    }

    // ---------------------------------------------------------------- exibicao

    private void Clear()
    {
        _capture?.Forget();
        _dropped.Clear();
        bool had = _blocks.Count > 0;
        _blocks = new();
        _lines = new();
        _linesFrame = null;
        _changes.Reset();
        _translation.SetWanted(Array.Empty<string>());
        _refiner?.Look(_blocks);
        if (had) _lastPublished = "";
    }

    private void ArrangeAndPublish(bool onlyIfStatusChanged = false)
    {
        if (onlyIfStatusChanged)
        {
            var key = StatusKey();
            if (key == _lastPublished) return;
        }
        var watch = Stopwatch.StartNew();
        var options = new LayoutOptions
        {
            Mode = _settings.Display,
            FontScale = _settings.FontScale,
            FixedFontPx = _settings.FixedFontSize,
            MinFontPx = _settings.MinFontSize,
            DpiScale = _monitor!.Scale,
            ShowOriginal = _settings.ShowOriginal,
            MatchLook = _settings.MatchColors,
        };
        var layout = LayoutEngine.Arrange(_area, _blocks, _measurer, options);
        if ((_linesFrame ?? _frame) is { } behind) Back(layout.Captions, _blocks, behind);
        _diagnostics.Record(Stage.Layout, watch.Elapsed.TotalMilliseconds);
        // Da mudanca na tela ate a legenda, trecho por trecho: cada legenda que sai pela
        // primeira vez conta o seu proprio tempo, sem esperar as outras.
        var held = _blocks.Where(b => b.Held != null && b.State != BlockState.Translated).Select(b => b.Id).ToList();
        foreach (var caption in layout.Captions)
            if (!held.Contains(caption.BlockId) && _awaited.Remove(caption.BlockId, out long seen))
                _diagnostics.Record(Stage.Total, Stopwatch.GetElapsedTime(seen).TotalMilliseconds);
        if (_awaited.Count > 0)
        {
            var alive = _blocks.Select(b => b.Id).ToHashSet();
            foreach (long id in _awaited.Keys.Where(id => !alive.Contains(id)).ToList()) _awaited.Remove(id);
        }

        var message = _translation.LastError ?? (_blocks.Count == 0 ? "Procurando textos na tela..." : "Cada texto que aparecer ganha uma legenda.");
        _lastPublished = StatusKey();
        Publish(Compose(_translation.Pending > 0 ? EngineState.Processing : EngineState.Running, message, layout.Captions, layout.NotShown));
    }

    /// <summary>Le na tela a aparencia de um texto, para a traducao dele sair igual.</summary>
    public static void ReadLook(PixelBuffer frame, TextBlock block)
    {
        var texts = block.Lines.Select(l => l.Text).ToList();
        TextLook look;
        if (block.Leans)
        {
            var straight = frame.Straighten(block.Lines.Select(l => l.Box).ToList(), out var rows);
            look = TextLook.Of(straight, rows.Aggregate((a, b) => a.Union(b)), rows, block.LineHeight, false, texts, shout: true) with { Room = block.Bounds, Inset = 0 };
        }
        else look = TextLook.Of(frame, block.Bounds, block.Lines.Select(l => l.Bounds).ToList(), block.LineHeight, block.Vertical, texts);
        (block.Background, block.Foreground, block.Outline, block.Weight, block.Room, block.Inset, block.Behind) = (look.Background, look.Foreground, look.Outline, look.Weight, look.Room, look.Inset, null);
        (block.Letter, block.Stem, block.Contrast) = (look.Letter, look.Stem, look.Contrast);
    }

    /// <summary>Da a cada legenda o fundo que ha atras dela, sem as letras do original.</summary>
    public static void Back(List<Caption> captions, IReadOnlyList<TextBlock> blocks, PixelBuffer frame)
    {
        var owners = blocks.ToDictionary(b => b.Id);
        for (int i = 0; i < captions.Count; i++)
        {
            var caption = captions[i];
            if (!owners.TryGetValue(caption.BlockId, out var block)) continue;
            bool paper = caption.Paper != null;
            if (block.Behind is not { } known || known.Box != caption.Box || known.Paper != paper)
            {
                // O leitor as vezes deixa uma letra de fora; mais longe que isso do original, a tela fica como esta.
                var text = block.Bounds.Inflate(block.LineHeight * 3 / 5, block.LineHeight / 6);
                block.Behind = (caption.Box, paper, Backdrop.Behind(frame, caption.Box, block.LineHeight, block.Foreground, block.Outline, text, caption.Paper));
            }
            var colors = block.Behind!.Value.Colors;
            captions[i] = caption with { Behind = colors, Outline = caption.Outline >= 0 || paper ? caption.Outline : colors.Rim(block.Foreground) };
        }
    }

    private const int LookTolerance = 10;

    private string StatusKey() => $"{_translation.Health}|{_translation.Pending > 0}|{_translation.LastError}|{_blocks.Count}|{_capture?.FailedRecently}|{_ocrHost.Degraded}|{_translation.Downloading?.Share:F2}";

    private Snapshot Compose(EngineState state, string message, IReadOnlyList<Caption> captions, Dictionary<long, string> notShown)
    {
        var shown = captions.Select(c => c.BlockId).ToHashSet();
        var blocks = _blocks.Where(b => b.Reason != OwnReason).ToList();
        return new Snapshot
        {
            State = state,
            Message = message,
            Monitor = _monitor,
            Target = _settings.TargetLanguage,
            Captions = captions,
            Regions = blocks.Select(b => new RegionReport(b.Id, b.Bounds, b.Text, b.Translation,
                Snapshot.StatusName(b, shown.Contains(b.Id), notShown.ContainsKey(b.Id)),
                notShown.GetValueOrDefault(b.Id) ?? b.Reason, b.Confidence, b.SourceLanguage)).ToList(),
            Lines = _lines.Count(l => l.Text.Length > 0 && !_blocks.Any(b => b.Reason == OwnReason && b.Lines.Contains(l))),
            Blocks = blocks.Count,
            Translated = blocks.Count(b => b.State == BlockState.Translated),
            Displayed = captions.Count,
            NotShown = notShown.Count,
            Rejected = blocks.Count(b => b.State == BlockState.Rejected),
            Pending = blocks.Count(b => b.State == BlockState.Translating),
            Failed = blocks.Count(b => b.State == BlockState.Failed),
            CaptureStatus = _capture?.Backend ?? "-",
            CaptureFailures = _capture?.Failures ?? 0,
            CaptureUnstable = _capture?.FailedRecently ?? false,
            ReadingOnCpu = _ocrHost.Degraded,
            Translator = _translation.Health,
            TranslatorName = _translation.ProviderName,
            TranslatorError = _translation.LastError,
            Downloading = _translation.Downloading,
            Device = _engine == null ? "" : $"{(_engine.UsingGpu ? "GPU (DirectML)" : "CPU")}, modelo {(_engine.Profile switch { OcrProfile.Fast => "rápido", OcrProfile.Balanced => "equilibrado", _ => "preciso" })}",
        };
    }

    private void Publish(Snapshot snapshot)
    {
        if (_cts.IsCancellationRequested) return;
        try { Updated?.Invoke(snapshot); }
        catch (Exception ex) { _diagnostics.Log("Falha ao atualizar a interface", ex); }
    }

    /// <summary>Cor de fundo ao redor do texto e cor do proprio texto.</summary>
    public static (int Background, int Foreground) SampleColors(PixelBuffer frame, RectI bounds)
    {
        const int fallbackBack = 0x101214, fallbackFore = 0xF2F5F4;
        var outer = bounds.Inflate(3, 3).Intersect(frame.Bounds);
        if (outer.IsEmpty) return (fallbackBack, fallbackFore);

        var ring = new List<(int L, int Rgb)>();
        int step = Math.Max(1, (outer.W + outer.H) / 120);
        void Add(int x, int y)
        {
            int i = (y * frame.Width + x) * 4;
            ring.Add((frame.Luma(x, y), frame.Data[i + 2] << 16 | frame.Data[i + 1] << 8 | frame.Data[i]));
        }
        for (int x = outer.X; x < outer.Right; x += step) { Add(x, outer.Y); Add(x, outer.Bottom - 1); }
        for (int y = outer.Y; y < outer.Bottom; y += step) { Add(outer.X, y); Add(outer.Right - 1, y); }
        ring.Sort((a, b) => a.L.CompareTo(b.L));
        var middle = ring[ring.Count / 2];

        // Texto: o pixel interno que mais contrasta com o fundo.
        var inner = bounds.Intersect(frame.Bounds);
        int best = 0, bestRgb = 0;
        int sx = Math.Max(1, inner.W / 60), sy = Math.Max(1, inner.H / 20);
        for (int y = inner.Y; y < inner.Bottom; y += sy)
        {
            for (int x = inner.X; x < inner.Right; x += sx)
            {
                int diff = Math.Abs(frame.Luma(x, y) - middle.L);
                if (diff <= best) continue;
                best = diff;
                int i = (y * frame.Width + x) * 4;
                bestRgb = frame.Data[i + 2] << 16 | frame.Data[i + 1] << 8 | frame.Data[i];
            }
        }
        return best >= 120 ? (middle.Rgb, bestRgb) : (middle.Rgb, middle.L > 128 ? 0x101214 : 0xFFFFFF);
    }

    public async ValueTask DisposeAsync()
    {
        _translation.Changed -= Arrived;
        _cts.Cancel();
        if (_loop != null)
        {
            try { await _loop.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (TimeoutException) { _diagnostics.Log("O ciclo demorou para encerrar."); }
        }
        await _translation.DisposeAsync().ConfigureAwait(false);
        if (_loop is { IsCompleted: true })
        {
            _cts.Dispose();
            _wake.Dispose();
        }
    }
}
