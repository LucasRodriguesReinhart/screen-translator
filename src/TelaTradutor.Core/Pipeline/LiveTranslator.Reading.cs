using System.Diagnostics;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// A leitura: acompanhar a pagina que rola, ler so o que falta e mostrar cada pedaco assim que fica pronto. Os modelos rodam em outra
/// thread; enquanto isso o ciclo continua olhando a tela. Todo lugar guardado (linhas, trechos) se refere ao quadro _linesFrame.
/// </summary>
public sealed partial class LiveTranslator
{
    private readonly ScrollMap _map = new();
    /// <summary>A pagina rolou desde o comeco da ultima leitura.</summary>
    private bool _followed;
    /// <summary>A pagina rolou, e pode faltar ler o que apareceu; quando foi o ultimo movimento, e desde quando falta.</summary>
    private bool _scrolled;
    private long _scrolledAt, _owedAt;
    /// <summary>Quanto a pagina andou desde o quadro que esta sendo lido.</summary>
    private int _shift;
    /// <summary>Leituras seguidas largadas no meio, porque a tela ja era outra.</summary>
    private int _givenUp;

    /// <summary>Sem rolar por este tempo, a pagina parou: antes, cada quadro traria so um fio de texto novo, cortado.</summary>
    private const int SettleMs = 50;
    /// <summary>Quem rola sem parar tambem le: com isto de texto novo na tela, ou esperando ha este tempo, le andando.</summary>
    private const double OwedShare = 0.4;
    private const int OwedMs = 450;
    /// <summary>Enquanto um modelo roda, de quanto em quanto tempo olhar a tela: rolando, a cada quadro.</summary>
    private const int WatchMs = 50, MovingMs = 200;
    private const int MaxGivenUp = 2;

    /// <summary>A que velocidade a pagina anda (pontos por milissegundo), e quanto a leitura leva ate mostrar a primeira leva.</summary>
    private double _speed, _readMs = 300;

    private bool Moving => Environment.TickCount64 - _scrolledAt < MovingMs;

    /// <summary>
    /// A pagina rolou desde o quadro de _linesFrame? Entao o que ja estava traduzido vai junto, na hora, e so fica faltando ler o
    /// que apareceu. False = nao foi rolagem, e nada mudou aqui.
    /// </summary>
    private bool Follow(PixelBuffer frame)
    {
        if (_map.Frame is not { } before) return false;
        foreach (var place in _dropped) _map.Owe(place);
        var own = _frameSource == null ? OwnWindows() : null;
        int down = _map.Follow(frame, _area, own);
        if (down == 0) return false;
        _dropped.Clear();
        long now = Environment.TickCount64;
        if (!_scrolled) _owedAt = now;
        double speed = Math.Abs(down) / (double)Math.Max(1, now - _scrolledAt);
        _speed = Moving ? (_speed + speed) / 2 : 0;
        (_scrolled, _followed, _scrolledAt, _shift) = (true, true, now, _shift + down);
        _changes.See(frame, _area, own);

        var carried = new Carried(before, frame, _area, down);
        _lines = Keep(_lines, carried);
        int had = _blocks.Count;
        _blocks.RemoveAll(block =>
        {
            var lines = block.Lines.Select(carried.Place).ToList();
            int moved = lines.Where((l, i) => l != null && l != block.Lines[i]).Count();
            if (lines.Contains(null) || moved != 0 && moved != lines.Count) return true;
            if (moved == 0) return false;
            bool look = !ScrollMap.Same(before, frame, block.Room, down);
            if (block.Behind is { } known && !ScrollMap.Same(before, frame, known.Box, down)) block.Behind = null;
            block.Move(down, lines!);
            if (look) ReadLook(frame, block);
            ApplyOwnership(block);
            return false;
        });
        _linesFrame = frame;
        if (had == 0) return true;
        _dirty = false;
        ArrangeAndPublish();
        return true;
    }

    /// <summary>As linhas que continuam na tela, onde estao agora. O lugar das que nao da para acompanhar (cortadas na beira) fica por ler.</summary>
    private List<OcrLine> Keep(List<OcrLine> lines, Carried carried)
    {
        var kept = new List<OcrLine>(lines.Count);
        foreach (var line in lines)
            if (carried.Place(line) is { } there) kept.Add(there);
            else _map.Owe(line.Bounds.Offset(0, carried.Down).Inflate(0, line.Tall / 4));
        return kept;
    }

    /// <summary>Onde foi parar cada linha de um quadro noutro em que a pagina rolou.</summary>
    private sealed class Carried(PixelBuffer before, PixelBuffer now, RectI area, int down)
    {
        private readonly Dictionary<OcrLine, OcrLine?> _places = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Balloon, Balloon> _balloons = new(ReferenceEqualityComparer.Instance);
        public int Down => down;

        /// <summary>
        /// Null = nao esta mais la inteira, ou nunca esteve: a linha na beira da tela podia estar cortada quando foi lida. A folga em volta
        /// diz que nao apareceu mais nada dela.
        /// </summary>
        public OcrLine? Place(OcrLine line)
        {
            if (_places.TryGetValue(line, out var known)) return known;
            var around = line.Bounds.Inflate(4, Math.Max(3, line.Tall / 4));
            return _places[line] = ScrollMap.Same(before, now, around, 0) ? line
                : down != 0 && around.Y >= area.Y && around.Bottom <= area.Bottom && ScrollMap.Same(before, now, around, down) ? line.Moved(down, Place(line.Balloon)) : null;
        }

        private Balloon? Place(Balloon? balloon) => balloon == null ? null
            : _balloons.TryGetValue(balloon, out var moved) ? moved : _balloons[balloon] = balloon.Moved(down);
    }

    /// <summary>
    /// Depois de rolar: o que ler agora, junto com o que mais mudou, ou null se ainda vale esperar a pagina parar.
    /// </summary>
    private FrameChange? LeftToRead(FrameChange change)
    {
        var bands = _map.Owed();
        long now = Environment.TickCount64;
        if (bands.Count > 0 && !change.Any && now - _scrolledAt < SettleMs)
        {
            // Depressa demais: quando a leitura acabasse, quase tudo ja teria passado.
            bool late = _speed * _readMs > _area.H / 2;
            if (late || now - _owedAt < OwedMs && bands.Sum(b => b.H) < _area.H * OwedShare) return null;
        }
        _scrolled = false;
        return bands.Count == 0 ? change : new FrameChange(Math.Max(change.ChangedFraction, 0.001), change.Bands.Concat(bands).ToList());
    }

    /// <summary>
    /// Espera o modelo que roda em outra thread sem largar a tela: a traducao que chega aparece, e a pagina que rola e acompanhada.
    /// </summary>
    private T Await<T>(Task<T> work)
    {
        while (!work.IsCompleted)
        {
            if (Moving && (FrameWait ?? (_capture is { CanWait: true } capture ? capture.Wait : null)) is { } wait) wait(SliceMs);
            else _wake.Wait(Moving ? SliceMs : WatchMs);
            if (work.IsCompleted) break;
            // A resposta que ja chegou so vale depois de olhar a tela: a fala dela pode ter continuado.
            bool arrived = _arrived;
            _arrived = false;
            if (CaptureFrame() is { } fresh) Look(fresh);
            if (arrived) ShowArrived();
        }
        return work.GetAwaiter().GetResult();
    }

    private Task<T> Start<T>(Func<T> work)
    {
        var task = Task.Run(work);
        _work = task;
        task.ContinueWith(_ => Wake(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return task;
    }

    /// <summary>O modelo que esta rodando: ninguem mais pode mexer no motor ate ele terminar.</summary>
    private Task _work = Task.CompletedTask;

    /// <summary>Um quadro que chegou no meio da leitura.</summary>
    private void Look(PixelBuffer fresh)
    {
        (_frame, _unseen, _frameAt) = (fresh, true, Environment.TickCount64);
        if (Follow(fresh)) _unseen = false;
    }

    private void ReadChanges(FrameChange change, CancellationToken ct)
    {
        try { Read(change, ct); }
        finally
        {
            // Falhou ou foi desligado no meio: o motor so volta a ser de outro quando o modelo para.
            ((IAsyncResult)_work).AsyncWaitHandle.WaitOne();
        }
    }

    private void Read(FrameChange change, CancellationToken ct)
    {
        var frame = _frame!;
        long seen = _frameAt, began = Stopwatch.GetTimestamp();

        // 1) Tira o que ja nao confere com a tela. Numa troca grande (pagina) some na hora;
        //    em mudancas locais espera a releitura para nao piscar.
        var previous = _blocks.ToList();
        _blocks.RemoveAll(b => HasChanged(frame, b));
        _dirty |= _blocks.Count != previous.Count;
        if (change.ChangedFraction > 0.3 && _blocks.Count != previous.Count) ArrangeAndPublish();

        foreach (var b in _blocks) b.Rereading = !StillThere(b);

        // 2) Decide onde reler.
        var regions = PlanRegions(change);
        var rois = regions.SelectMany(r => r.Need).ToList();
        // Casa de grade com os mesmos pixels fica, mesmo dentro da faixa: so a casa sob o
        // cursor e lida de novo (a grade usa as casas mantidas como ancoras).
        var linesFrame = _linesFrame;
        bool sameSize = linesFrame != null && linesFrame.Width == frame.Width && linesFrame.Height == frame.Height;
        var kept = _lines.Where(l => !rois.Any(r => r.Intersects(Core(l))) ||
            (l.GridCell && sameSize && linesFrame!.HashRegion(l.Bounds) == frame.HashRegion(l.Bounds))).ToList();
        // Daqui em diante os lugares guardados sao os deste quadro; se a pagina rolar durante a leitura, eles vao junto.
        (_lines, _linesFrame, _shift) = (kept, frame, 0);
        if (_map.Frame != frame) _map.See(frame, _area);
        foreach (var roi in rois) _map.Paid(roi);
        bool followed = _followed;
        _followed = false;

        var engine = _engine!;
        var options = _options;
        var watch = Stopwatch.StartNew();
        var work = engine.DetectionWork;
        var plan = Await(Start(() =>
        {
            var boxes = new List<DetectedBox>();
            foreach (var region in regions)
            {
                ct.ThrowIfCancellationRequested();
                foreach (var box in engine.Detect(frame, region.Look, options))
                    if (region.Need.Any(n => n.Intersects(Core(box.Box.Bounds))) && !boxes.Any(other => other.Box.Bounds.IoU(box.Box.Bounds) > 0.5)) boxes.Add(box);
            }
            // Pedaco de uma linha mantida, cortado na borda do recorte, nao e linha nova.
            var pending = boxes.Where(b => !kept.Any(l => l.Bounds.IoU(b.Box.Bounds) > 0.4 ||
                l.Bounds.Intersect(b.Box.Bounds).Area > b.Box.Bounds.Area * 0.5)).ToList();
            return ReadingPlan.Order(pending, _area, engine.Stretch, b => engine.Knows(frame, b));
        }));
        // Em que balao esta cada linha se ve sem saber o que esta escrito nela: fica pronto enquanto a primeira leva e lida.
        var places = kept.Select(l => l.Bounds).Concat(plan.SelectMany(p => p).Select(b => b.Box.Bounds.Intersect(frame.Bounds))).ToList();
        var balloons = Task.Run(() => Balloon.Find(frame, places).Select((b, i) => (Place: places[i], Balloon: b)).DistinctBy(p => p.Place).ToDictionary(p => p.Place, p => p.Balloon));
        _diagnostics.Record(Stage.Detect, watch.Elapsed.TotalMilliseconds);
        RecordWork(engine.DetectionWork - work, Stage.DetectPrepare, Stage.DetectRun, Stage.DetectDecode, Counter.DetectRuns, Counter.DetectSlowRuns);

        // 3) Le em levas: enquanto uma e mostrada, a seguinte ja esta sendo lida.
        watch.Restart();
        work = engine.RecognitionWork;
        var timings = new OcrTimings();
        var read = new List<OcrLine>();
        var doubtful = new List<OcrLine>();
        Task<List<OcrLine>> Next(int i) => Start(() => engine.Recognize(frame, plan[i], options, timings, ct));
        var reading = plan.Count > 0 ? Next(0) : null;
        for (int i = 0; i < plan.Count; i++)
        {
            if (Gone(frame, plan.Skip(i)))
            {
                // O que falta ja nao esta na tela: ler agora so atrasaria a tela nova.
                Await(reading!);
                _dropped.Add(_area);
                _givenUp++;
                Settle(frame, kept.Concat(read).ToList(), balloons, previous, followed || _followed, last: true);
                return;
            }
            var lines = Await(reading!);
            bool last = i == plan.Count - 1;
            bool ask = lines.Any(l => l.Owes) && engine.ExtrasNow(options);
            if (i == 0) _readMs = (_readMs + Stopwatch.GetElapsedTime(began).TotalMilliseconds) / 2;
            if (!last) reading = Next(i + 1);
            // O que ainda vai passar pelos modelos das outras escritas espera: sem eles, um texto em coreano sairia como rabisco.
            (ask ? doubtful : read).AddRange(lines);
            if (last && doubtful.Count == 0 || ask || KanaGrid.Suspects(read)) continue;
            if (!Settle(frame, kept.Concat(read).ToList(), balloons, previous, followed || _followed, last: false)) return;
            if (CaptureFrame() is { } now) Look(now);
            DropChanged();
            UpdateTranslations();
            if (!_dirty) continue;
            _dirty = false;
            ArrangeAndPublish();
        }
        // Os das outras escritas, e as casas das grades de letras, que se releem uma a uma: tambem e reconhecimento.
        var all = Await(Start(() => engine.SplitGrids(frame, kept.Concat(engine.Consult(frame, read.Concat(doubtful).ToList(), options, ct)).ToList(), options, ct)));
        _diagnostics.Record(Stage.Recognize, watch.Elapsed.TotalMilliseconds);
        RecordWork(engine.RecognitionWork - work, Stage.RecognizePrepare, Stage.RecognizeRun, Stage.RecognizeDecode, Counter.RecognizeRuns, Counter.RecognizeSlowRuns);
        _diagnostics.Count(Counter.LinesRead, timings.Recognized);
        _diagnostics.Count(Counter.CacheHits, timings.CacheHits);
        _givenUp = 0;
        Settle(frame, all, balloons, previous, followed || _followed, last: true);

        // 4) A tela pode ter mudado durante a leitura: nada atrasado e exibido.
        //    O quadro novo fica guardado e sera comparado no proximo passo.
        if (CaptureFrame() is { } fresh) Look(fresh);
        var latest = _unseen ? _frame : null;
        foreach (var b in _blocks)
            // Nada novo ao lado enquanto lia: a fala ja estava parada desde que o quadro foi capturado.
            if (b.GrewAt != 0 && b.GrewAt >= seen && (latest == null || !GrewSince(_linesFrame, latest, b))) b.GrewAt = seen;
            // Apareceram letras ao lado de um trecho novo enquanto ele era lido: e o primeiro pedaco de uma fala.
            else if (b.GrewAt == 0 && latest != null && b.State == BlockState.Recognized && _settings.WaitForTyping && !followed && !_followed &&
                     !previous.Contains(b) && FreshLetters.Appeared(_linesFrame, latest, b)) b.GrewAt = b.GrowingSince = Environment.TickCount64;
        DropChanged();
    }

    /// <summary>Tira os trechos que ja nao estao no quadro que chegou durante a leitura: o lugar deles e lido na proxima.</summary>
    private void DropChanged()
    {
        if (!_unseen) return;
        foreach (var b in _blocks.Where(b => HasChanged(_frame!, b)).ToList())
        {
            _blocks.Remove(b);
            _dropped.Add(RectI.FromEdges(_area.X, b.Bounds.Y - 24, _area.Right, b.Bounds.Bottom + 24).Intersect(_area));
        }
    }

    /// <summary>A tela mudou tanto que quase nada do que falta ler continua nela?</summary>
    private bool Gone(PixelBuffer frame, IEnumerable<List<DetectedBox>> left)
    {
        if (!_unseen && _linesFrame == frame || _givenUp >= MaxGivenUp || _frame!.Width != frame.Width || _frame.Height != frame.Height) return false;
        int all = 0, gone = 0;
        foreach (var box in left.SelectMany(c => c))
        {
            var place = box.Box.Bounds.Intersect(frame.Bounds);
            var print = frame.Thumbprint(place);
            bool Still(int down) => _area.Contains(place.Offset(0, down)) && PixelBuffer.ThumbDifference(print, _frame.Thumbprint(place.Offset(0, down))) <= Changed;
            all++;
            if (!Still(0) && !(_shift != 0 && Still(_shift))) gone++;
        }
        return gone * 10 >= all * 7;
    }

    /// <summary>
    /// Poe na tela de agora as linhas lidas em <paramref name="frame"/> e refaz os trechos. False = nao e para mostrar nada: abriu uma
    /// janela sensivel, e a pagina pinta antes de trocar o titulo.
    /// </summary>
    private bool Settle(PixelBuffer frame, List<OcrLine> lines, Task<Dictionary<RectI, Balloon?>> balloons, List<TextBlock> previous, bool followed, bool last)
    {
        if (!last && PausedBySensitive()) return false;
        var found = balloons.GetAwaiter().GetResult();
        foreach (var line in lines) line.Balloon = line.Vertical || line.GridCell ? null : found.GetValueOrDefault(line.Bounds);
        _lines = _linesFrame == frame ? lines : Keep(lines, new Carried(frame, _linesFrame!, _area, _shift));
        Rebuild(_linesFrame!, previous, followed, last);
        return true;
    }

    /// <summary>Com a tela parada: as linhas que ficaram devendo passam agora pelos modelos das outras escritas.</summary>
    private void ConsultLater(CancellationToken ct)
    {
        if (_linesFrame is not { } frame || !_lines.Any(l => l.Owes)) return;
        var (engine, options, lines) = (_engine!, _options, _lines);
        var asked = engine.Consult(frame, lines, options, ct);
        if (!asked.Where((l, i) => l.Text != lines[i].Text).Any()) { _lines = asked; return; }
        _lines = asked;
        Rebuild(frame, _blocks.ToList(), followed: false, last: true);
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

    /// <summary>Quanto da miniatura de um texto pode mudar sem que ele tenha mudado.</summary>
    private const double Changed = 0.12;

    private static bool HasChanged(PixelBuffer frame, TextBlock block) =>
        PixelBuffer.ThumbDifference(block.Thumbprint, frame.Thumbprint(block.Bounds)) > Changed;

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
    /// Metade central da altura de uma linha. Linhas vizinhas (casas de uma grade, por
    /// exemplo) se tocam por 1 ou 2 px: sem isso, a faixa crescia de vizinha em vizinha
    /// ate cobrir a tela inteira e cada passo do cursor relia tudo.
    /// </summary>
    private static RectI Core(RectI r) => r.Inflate(0, -r.H / 4);

    /// <summary>
    /// O mesmo, para uma linha ja lida. Um pedaco de desenho lido como letra vale pela caixa inteira: senao, o texto que aparece depois
    /// em cima dele seria tomado por um pedaco dele, e nunca seria lido.
    /// </summary>
    private RectI Core(OcrLine line) => line.GridCell || line.Confidence >= _settings.MinConfidence && line.Text.Any(char.IsLetterOrDigit) ? Core(line.Bounds) : line.Bounds;

    /// <summary>Um pedaco da tela a reler. O detector olha <paramref name="Look"/>, que e maior; so vale o que ele achar em <paramref name="Need"/>.</summary>
    private readonly record struct Region(RectI Look, List<RectI> Need);

    /// <summary>
    /// O que reler. Na placa de video, faixas da largura da area com alturas em degraus de 256 px: poucos formatos, que ficam compilados.
    /// No processador cada pedaco vai do tamanho que tem, com uma folga: num recorte justo demais o detector ve pior.
    /// </summary>
    private List<Region> PlanRegions(FrameChange change)
    {
        var whole = new List<Region> { new(_area, [_area]) };
        if (change.ChangedFraction > 0.45 || _lines.Count == 0) return whole;
        bool tight = _engine!.AnyShape;

        RectI Fit(RectI r)
        {
            int step = tight ? 32 : 256, around = tight ? 32 : 0;
            int h = Math.Min(_area.H, (r.H + around * 2 + step - 1) / step * step), w = tight ? Math.Min(_area.W, (r.W + around * 2 + step - 1) / step * step) : _area.W;
            return new RectI(Math.Clamp(r.X - (w - r.W) / 2, _area.X, _area.Right - w), Math.Clamp(r.Y - (h - r.H) / 2, _area.Y, _area.Bottom - h), w, h);
        }

        var regions = new List<Region>();
        foreach (var band in change.Bands)
        {
            // Uma linha conhecida entra inteira, ou nao entra.
            var need = band.Intersect(_area);
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var line in _lines)
                {
                    var place = line.Bounds.Inflate(8, 8).Intersect(_area);
                    if (!Core(line).Intersects(need) || need.Contains(line.Bounds.Intersect(_area))) continue;
                    need = need.Union(place);
                    grew = true;
                }
            }
            if (!need.IsEmpty) regions.Add(new(Fit(need), [need]));
        }
        for (bool joined = true; joined;)
        {
            joined = false;
            for (int i = 0; i < regions.Count && !joined; i++)
                for (int j = i + 1; j < regions.Count && !joined; j++)
                {
                    var need = regions[i].Need.Concat(regions[j].Need).ToList();
                    var both = Fit(need.Aggregate((a, b) => a.Union(b)));
                    // Encostadas, ou quase tao grandes separadas quanto juntas.
                    if (both.Area > (regions[i].Look.Area + regions[j].Look.Area) * 1.1) continue;
                    regions[i] = new(both, need);
                    regions.RemoveAt(j);
                    joined = true;
                }
        }
        return regions.Sum(r => r.Look.Area) > _area.Area * 0.65 ? whole : regions.OrderBy(r => r.Look.Y).ToList();
    }

    /// <param name="before">Os trechos que havia antes desta leitura: um texto que cresceu cresceu em relacao a eles.</param>
    /// <param name="followed">A pagina rolou desde a leitura anterior: nada esta sendo digitado, e o papel em volta de um texto pode ter aparecido mais.</param>
    /// <param name="last">A leitura acabou. Se nao, o trecho antigo que ainda nao foi relido continua na tela.</param>
    private void Rebuild(PixelBuffer frame, List<TextBlock> before, bool followed, bool last)
    {
        var old = _blocks;
        TextGrouper.Measure(frame, _lines);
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
                match.Rereading = false;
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
                bool mayGrow = _settings.WaitForTyping && !followed && !before.Any(o => TypingGate.IsCounter(o, block));
                if (mayGrow && block.State != BlockState.Rejected &&
                    before.FirstOrDefault(o => !used.Contains(o.Id) && TypingGate.IsGrowth(o, block)) is { } shorter)
                {
                    block.GrewAt = Environment.TickCount64;
                    block.GrowingSince = shorter.GrowingSince != 0 ? shorter.GrowingSince : block.GrewAt;
                    if (_refiner?.Fast == true && TypingGate.Continues(shorter, block))
                        // A leitura de uma letra solta ("e" para え) nao e a legenda do comeco da fala.
                        (block.Typed, block.Held, block.HeldAt) = (true, shorter.ReadingOnly ? null : shorter.Caption, block.GrewAt);
                    _game.Corners.Remember(block);
                }
                else if (mayGrow && block.State == BlockState.Recognized && _game.Corners.IsFirstPiece(block))
                    block.GrewAt = block.GrowingSince = Environment.TickCount64;
                else if (followed && block.State != BlockState.Rejected &&
                         before.FirstOrDefault(o => !used.Contains(o.Id) && o.Caption != null && !o.ReadingOnly && TypingGate.IsGrowth(o, block)) is { } part)
                    (block.Held, block.HeldAt) = (part.Caption, Environment.TickCount64);
            }
            var thumb = frame.Thumbprint(item.Bounds);
            // A aparencia so e lida de novo quando algo nela mudou: um video atras do texto nao faz a legenda piscar.
            if (match == null || match.Bounds != placedAt || followed && last || PixelBuffer.ThumbDifference(item.Thumbprint, thumb, LookTolerance) > 0)
                ReadLook(frame, item);
            item.Thumbprint = thumb;
            ApplyOwnership(item);
            result.Add(item);
        }
        if (!last) result.AddRange(old.Where(o => !used.Contains(o.Id) && !result.Any(b => b.Bounds.Intersects(o.Bounds))));
        _blocks = result;
        _dirty = true;
    }
}
