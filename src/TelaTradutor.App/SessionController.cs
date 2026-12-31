using System.Net.Http;
using System.Windows.Threading;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.App;

/// <summary>Da a partida no motor com estas preferencias; os retratos do que ele le saem por "publish". Descartar o que volta o encerra.</summary>
internal delegate IAsyncDisposable EngineStart(AppSettings settings, Action<Snapshot> publish);

/// <summary>Liga e desliga a traducao e leva os resultados para a camada e a janela.</summary>
public sealed class SessionController : IAsyncDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsService _settings;
    private readonly HttpClient _http = TranslationHttp.Create(MainWindow.Product.Replace(' ', '/'));
    /// <summary>So para baixar idiomas: um arquivo de 30 MB leva mais que o prazo de um pedido de traducao.</summary>
    private readonly HttpClient _downloads;
    /// <summary>O tradutor deste computador, um para o programa inteiro.</summary>
    public LocalEngine Local { get; }
    private readonly LruCache<string, TranslationResult> _cache = new(8000);
    private readonly TranslationMemory _memory;
    private bool _remembered;
    private OcrHost? _ocr;
    private readonly EngineStart _start;
    private IAsyncDisposable? _live;
    private OverlayWindow? _overlay;
    private AppSettings? _running;
    private Task _closing = Task.CompletedTask;
    private Task _preload = Task.CompletedTask;
    private readonly CancellationTokenSource _preloadCancel = new();
    private Snapshot? _latest;
    private bool _renderQueued;
    private int _generation;

    /// <summary>Perfil do jogo, nomes e correcoes; Changed chega na thread da interface.</summary>
    public GameContext Game { get; }

    /// <summary>A IA que refaz falas com contexto: estado, instalacao e teste para a pagina; Changed chega na thread da interface.</summary>
    public IAiControl Ai { get; }
    private readonly AiControl _ai;
    private bool _restarting;

    public DiagnosticsService Diagnostics { get; }
    public bool IsOn => _live != null;
    private bool _captionsHidden;

    /// <summary>Esconde so as legendas: a leitura continua e elas voltam na hora.</summary>
    public bool CaptionsHidden
    {
        get => _captionsHidden;
        set
        {
            if (value == _captionsHidden) return;
            _captionsHidden = value;
            if (value) _overlay?.ClearNow();
            else if (_live != null) Apply(Current);
        }
    }

    public Snapshot Current { get; private set; } = Snapshot.Idle(EngineState.Off, "Ligue para traduzir a tela.");
    public event Action<Snapshot>? Changed;

    /// <summary>O servico em uso agora; nulo com a traducao desligada.</summary>
    public ProviderKind? Provider => IsOn ? _running!.Provider : null;

    /// <summary>Com "start" os testes trocam o motor de verdade (captura, modelos, internet) por um de mentira, e com "ai", o que a pagina mostra da IA.</summary>
    internal SessionController(Dispatcher dispatcher, SettingsService settings, DiagnosticsService diagnostics, EngineStart? start = null, IAiControl? ai = null)
    {
        _start = start ?? StartEngine;
        _dispatcher = dispatcher;
        _settings = settings;
        Diagnostics = diagnostics;
        // Tudo o que e da pessoa fica junto das preferencias dela: com elas em outra pasta (testes), nada de verdade e tocado.
        _downloads = new HttpClient(TranslationHttp.CreateHandler()) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _downloads.DefaultRequestHeaders.UserAgent.ParseAdd(MainWindow.Product.Replace(' ', '/'));
        Local = new LocalEngine(new LanguagePackStore(System.IO.Path.Combine(settings.LocalFolder, "idiomas"), _downloads, () => ModelStore.ResolveLanguages(settings.LocalFolder)));
        _memory = new TranslationMemory(System.IO.Path.Combine(settings.LocalFolder, TranslationMemory.FileName));
        var ui = new DispatcherSynchronizationContext(dispatcher);
        Game = new GameContext(new ProfileStore(System.IO.Path.Combine(settings.Folder, "perfis")), ui);
        _ai = new AiControl(settings, Game, diagnostics, new AiControlOptions(System.IO.Path.Combine(settings.LocalFolder, "ia"))
        {
            Ui = ui, LogPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(diagnostics.LogPath)!, "ia-servidor.log"),
            LogOn = () => settings.Current.KeepLog,
        });
        void Follow() => diagnostics.ToDisk = settings.Current.KeepLog;
        Follow();
        settings.Saved += Follow;
        Ai = ai ?? _ai;
    }

    /// <summary>
    /// Carrega os modelos e aquece a placa de video em segundo plano ao abrir a janela
    /// (tudo local, nada vai para a internet). Ao ligar, a leitura comeca na hora. Vale tambem quando a janela volta para
    /// a frente depois de um tempo desligada, com os modelos ja fora da memoria.
    /// </summary>
    public void Preload()
    {
        if (_live != null || !_preload.IsCompleted || _ocr is { Loaded: true }) return;
        var settings = _settings.Current.Clone();
        _ocr ??= new OcrHost(ModelStore.Resolve, Diagnostics);
        var ocr = _ocr;
        var ct = _preloadCancel.Token;
        _preload = Task.Run(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                OverlayText.WarmUp(settings.TargetLanguage);
                ocr.Preload(settings, LiveTranslator.PickMonitor(settings, DesktopInfo.Monitors()), ct);
                Diagnostics.Log($"Reconhecimento carregado antes de ligar em {watch.ElapsedMilliseconds} ms.");
                if (settings.Provider == ProviderKind.Local)
                    Local.WarmUpAsync(settings.SourceLanguage == "auto" ? null : settings.SourceLanguage, settings.TargetLanguage, ct).Wait(ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Diagnostics.Log("Falha ao pré-carregar o reconhecimento", ex); }
        });
    }

    /// <summary>O texto de uma imagem aberta no Leitor, em qualquer lingua que o programa le.</summary>
    internal Task<List<OcrLine>> ReadImageAsync(PixelBuffer image, CancellationToken ct)
    {
        var settings = _settings.Current.Clone();
        (settings.SourceLanguage, settings.ExtraScripts, settings.VerticalText) = ("auto", true, true);
        var ocr = _ocr ??= new OcrHost(ModelStore.Resolve, Diagnostics);
        bool busy = _live != null;
        return Task.Run(() => ocr.ReadImage(image, settings, LiveTranslator.PickMonitor(settings, DesktopInfo.Monitors()), busy, ct), ct);
    }

    public void TurnOn()
    {
        if (_live != null) return;
        var settings = _settings.Current.Clone();
        try
        {
            int generation = ++_generation;
            _live = _start(settings, snapshot => Receive(generation, snapshot));
            _running = settings;
            Set(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
            _ai.TranslationOn();
        }
        catch (Exception ex)
        {
            Diagnostics.Log("Não foi possível ligar", ex);
            Set(Snapshot.Idle(EngineState.Error, ex.Message));
        }
    }

    private IAsyncDisposable StartEngine(AppSettings settings, Action<Snapshot> publish)
    {
        var provider = ProviderFactory.Create(settings, _http, Local);
        _ocr ??= new OcrHost(ModelStore.Resolve, Diagnostics);
        _overlay ??= new OverlayWindow();
        if (!_overlay.ExcludedFromCapture)
            throw new InvalidOperationException("O Windows não permitiu excluir as legendas da captura (exige Windows 10 versão 2004 ou mais nova).");

        Remember(settings.RememberTranslations);
        var live = new LiveTranslator(settings, _ocr, provider, _cache, new WpfTextMeasurer(settings.TargetLanguage), Diagnostics, game: Game, refiner: _ai.Refiner, second: ProviderFactory.Second(settings, _http));
        live.Updated += publish;
        live.Start();
        return live;
    }

    /// <summary>Le as traducoes guardadas na primeira vez; desligada a opcao, apaga o arquivo.</summary>
    private void Remember(bool enabled)
    {
        if (enabled && !_remembered) Diagnostics.Log($"Traduções guardadas: {_memory.Load(_cache)} carregadas.");
        else if (!enabled) DeleteMemory();
        _remembered = enabled;
    }

    private bool DeleteMemory()
    {
        bool gone = _memory.Delete();
        if (!gone) Diagnostics.Log("As traduções guardadas não foram apagadas: outro programa está usando o arquivo.");
        return gone;
    }

    /// <summary>Apaga as traducoes guardadas no disco e na memoria. False = o arquivo continua no disco, preso por outro programa.</summary>
    public bool Forget()
    {
        bool gone = DeleteMemory();
        _cache.Clear();
        Game.Forget();
        _ai.Refiner.Forget();
        return gone;
    }

    /// <summary>"Traduzir de novo" um texto do historico: devolve a traducao nova, ou null com a traducao desligada.</summary>
    public Task<string?> RetranslateAsync(string original) => _live is LiveTranslator live ? live.RetranslateAsync(original) : Task.FromResult<string?>(null);

    /// <summary>As legendas somem na hora; o encerramento dos servicos segue em segundo plano.</summary>
    public void TurnOff()
    {
        var live = _live;
        if (live == null) return;
        _live = null;
        _generation++;
        _latest = null;
        _overlay?.ClearNow();
        if (!_restarting) _ai.TranslationOff();
        Set(Snapshot.Idle(EngineState.Off, "Tradução desligada."));
        bool restarting = _restarting;
        _closing = Task.Run(async () =>
        {
            try { await live.DisposeAsync(); }
            catch (Exception ex) { Diagnostics.Log("Falha ao encerrar", ex); }
            // Desligado, os idiomas saem da memoria. Religar os abre de novo em menos de meio segundo.
            if (!restarting && _live == null) Local.Rest();
        });
    }

    public void Restart()
    {
        if (!IsOn) return;
        Hold();
        Resume();
    }

    /// <summary>Para a leitura por um instante, ate Resume. O servidor da IA leva mais de 10 s para ficar pronto: ele continua de pe.</summary>
    public void Hold()
    {
        _restarting = true;
        TurnOff();
        _restarting = false;
    }

    /// <summary>Liga de novo depois de Hold; se nao der, a IA tambem desliga.</summary>
    public void Resume()
    {
        TurnOn();
        if (!IsOn) _ai.TranslationOff();
    }

    private void Receive(int generation, Snapshot snapshot)
    {
        // Chamado pela thread de trabalho: agrupa atualizacoes e descarta as antigas.
        _dispatcher.BeginInvoke(() =>
        {
            if (generation != _generation) return;
            _latest = snapshot;
            if (_renderQueued) return;
            _renderQueued = true;
            _dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                _renderQueued = false;
                if (_latest is { } latest && _live != null) Apply(latest);
            });
        });
    }

    private void Apply(Snapshot snapshot)
    {
        try
        {
            if (snapshot.Captions.Count > 0 && snapshot.Monitor != null && !_captionsHidden)
            {
                _overlay!.Cover(snapshot.Monitor.Bounds);
                _overlay.Render(snapshot.Captions, CaptionStyle.From(_running!), _running!.AnimateCaptions && Motion.Enabled);
            }
            else _overlay?.ClearNow();
        }
        catch (Exception ex)
        {
            Diagnostics.Log("Falha ao desenhar as legendas", ex);
        }
        Set(snapshot);
    }

    private void Set(Snapshot snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(snapshot);
    }

    public async ValueTask DisposeAsync()
    {
        TurnOff();
        _preloadCancel.Cancel();
        var ai = _ai.DisposeAsync().AsTask();
        try { await _preload.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (TimeoutException) { }
        _overlay?.Dispose();
        _overlay = null;
        await ai.ConfigureAwait(false);
        try { await _closing.WaitAsync(TimeSpan.FromSeconds(12)).ConfigureAwait(false); }
        catch (TimeoutException) { }
        if (_remembered && _settings.Current.RememberTranslations)
        {
            try { _memory.Save(_cache); }
            catch (Exception ex) { Diagnostics.Log("Não foi possível guardar as traduções", ex); }
        }
        // So libera os modelos se nenhuma sessao ainda estiver usando.
        if (_ocr != null && _ocr.Gate.Wait(TimeSpan.FromSeconds(2))) _ocr.Dispose();
        Local.Dispose();
        _downloads.Dispose();
        _http.Dispose();
    }
}
