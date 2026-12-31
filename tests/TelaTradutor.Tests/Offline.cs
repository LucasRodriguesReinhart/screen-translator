using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using OcrBench;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Reading;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Cenarios do ciclo ao vivo com quadros simulados: nada aparece na tela e nada vai
/// para a internet (tradutor falso). Uso: --offline [cenario,...]
/// </summary>
public static partial class Offline
{
    private static string _root = "";
    private static OcrHost _ocr = null!;
    private static DiagnosticsService _diagnostics = null!;

    public static int Run(string[] args)
    {
        _root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(_root, "models"))) _root = Path.GetDirectoryName(_root.TrimEnd('\\'))!;
        var only = args.SkipWhile(a => a != "--offline").Skip(1).FirstOrDefault()?.Split(',');
        _diagnostics = new DiagnosticsService(Path.Combine(Path.GetTempPath(), "tt-offline-logs"));
        _ocr = new OcrHost(Path.Combine(_root, "models"), _diagnostics);
        int failures = 0;
        foreach (var (id, name, body) in new (string, string, Action)[]
        {
            ("legenda", "Legenda trocando com textos fixos na mesma faixa", Subtitles),
            ("nome", "Tela de nome com o cursor andando", NameScreen),
            ("paginas", "Troca rapida de paginas", Pages),
            ("precarga", "Ligar depois da carga feita ao abrir o programa", Preloaded),
            ("digitado", "Dialogo de jogo digitado letra a letra", Typed),
            ("contador", "Placar e vida mudando de valor", Counters),
            ("ritmo", "Contador rapido e contador que ganha um digito", FastCounters),
            ("movel", "Legendas inteiras sobre cenario em movimento", MovingScenery),
            ("placa", "Nome em letra pequena sobre a fala", Nameplates),
            ("rotulo", "Nome e fala com a mesma altura de letra", Speakers),
            ("nomes", "Termo novo com a fala na tela", LiveTerm),
            ("varios", "Seis nomes novos de uma vez", ManyNames),
            ("ia", "A IA rapida, lenta, caida ou quebrada", Refined),
            ("ia-muda", "O que muda com a fala da IA na tela: correcao, nome aprendido, caixa que some", RefinedChanges),
            ("rapida", "Legenda rapida: a IA mostra, e a legenda dela fica quando a do tradutor chega", FastCaption),
            ("rapida-cenas", "Legenda rapida: registro que rola, pausa no meio da fala, grito e conversa, Traduzir de novo", FastScenes),
            ("rapida-tempo", "Legenda rapida: tempo ate a primeira legenda e ate a que fica, ligada e desligada", FastTimes),
            ("parado", "Tela parada: custo de ficar ligado", Idle),
            ("animado", "Fundo animado com textos fixos", Animated),
            ("pagina", "Leitor: a foto de uma pagina de livro vira texto corrido", BookPage),
            ("sozinha", "Uma palavra sozinha numa tela lisa", Alone),
            ("rolagem", "Ler um site: abrir a pagina e rolar", ReadingAlong),
            ("quieta", "Tela parada, e uma fala nova aparece", QuietThenSpeech),
            ("cursor", "Cursor e janelas alheias com a tela de leitura parada", PointerOnly),
            ("pronta", "Traducao que chega com o fundo em movimento", ReadyWhileMoving),
            ("entrada", "Fala que clareia ou desliza ate o lugar", FadeIn),
            ("piscada", "A tela pisca durante a leitura e volta ao que era", Flash),
            ("titulo", "Janela sensivel que so troca o titulo depois de pintar", LateTitle),
            ("resolucao", "O jogo muda a resolucao com a traducao ligada", NewResolution),
            ("queda", "A placa de video falha no meio da leitura", GpuFalls),
            ("sessoes", "Sessoes proprias e medicoes novas do ciclo", OfflineSpeed.Run),
        })
        {
            // A medida leva tres minutos e nao confere nada que "rapida" ja nao confira: so quando pedida pelo nome.
            if (only == null ? id == "rapida-tempo" : !only.Contains(id)) continue;
            Console.WriteLine($"\n=== {name}");
            try { body(); Console.WriteLine("RESULTADO: aprovado"); }
            catch (Exception ex) { failures++; Console.WriteLine("RESULTADO: REPROVADO - " + ex.Message); }
        }
        Console.WriteLine("\n" + _diagnostics.Report());
        _ocr.Dispose();
        return failures == 0 ? 0 : 1;
    }

    private sealed class Session : IDisposable
    {
        private readonly LiveTranslator _live;
        private readonly object _gate = new();
        private Snapshot _latest = Snapshot.Idle(EngineState.Off, "");
        private volatile PixelBuffer _frame;
        public readonly List<Snapshot> History = new();
        /// <summary>Com likeDxgi, a tela de mentira que a captura de verdade le.</summary>
        public readonly FakeDesktop Desktop = new();
        /// <summary>Chamado na thread do ciclo, logo depois de cada publicacao.</summary>
        public Action<Snapshot>? Published;

        public PixelBuffer Frame
        {
            get => _frame;
            set { _frame = value; Desktop.Present(value); }
        }

        public Session(PixelBuffer first, ITranslationProvider? provider = null, OcrHost? host = null, int interval = 150, bool likeDxgi = false, string source = "auto", GameContext? game = null,
            bool waits = true, Func<IReadOnlyList<RectI>, bool>? matters = null, bool waitForTyping = true, ContextRefiner? refiner = null,
            Func<PixelBuffer?>? screen = null, Func<MonitorInfo>? monitorNow = null, Func<string?>? sensitive = null)
        {
            _frame = first;
            Desktop.Present(first);
            // Como a captura real: sem quadro novo, devolve null, e a espera acorda quando ele chega.
            var capture = new ScreenCaptureService(Desktop.Dxgi, Desktop.Gdi, _diagnostics.Log, () => Environment.TickCount64) { Matters = matters };
            var settings = new AppSettings { PauseOnSensitive = sensitive != null, IntervalMs = interval, SourceLanguage = source, WaitForTyping = waitForTyping };
            var monitor = new MonitorInfo("TESTE", new RectI(0, 0, first.Width, first.Height), true, 1.0);
            _live = new LiveTranslator(settings, host ?? _ocr, provider ?? new FakeProvider(), new(4000), new WpfTextMeasurer("pt-BR"),
                _diagnostics, likeDxgi ? capture.Capture : screen ?? (() => _frame), monitor, game, refiner)
            { FrameWait = likeDxgi && waits ? capture.Wait : null, MonitorNow = monitorNow, SensitiveNow = sensitive };
            _live.Updated += s => { lock (_gate) _latest = s; lock (History) History.Add(s); Published?.Invoke(s); };
            _live.Start();
        }

        public Snapshot Latest { get { lock (_gate) return _latest; } }

        public Snapshot Wait(Func<Snapshot, bool> ready, int timeoutMs, string what)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                var s = Latest;
                if (s.State == EngineState.Error) throw new Exception("erro do motor: " + s.Message);
                if (ready(s)) return s;
                Thread.Sleep(10);
            }
            var last = Latest;
            throw new Exception($"tempo esgotado esperando {what}; trechos={last.Blocks} exibidos={last.Displayed}: " +
                string.Join(" | ", last.Regions.Select(r => $"{r.Original} {r.Bounds} [{r.Status}{(r.Reason == null ? "" : ", " + r.Reason)}]")));
        }

        /// <summary>"Traduzir de novo", como o Historico pede.</summary>
        public string? Again(string original) => _live.RetranslateAsync(original).GetAwaiter().GetResult();

        public void Dispose() => _live.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private static PixelBuffer Draw(int w, int h, Action<Graphics> paint)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            paint(g);
        }
        return TestPages.ToBuffer(bmp);
    }

    private static void Text(Graphics g, string text, float px, Color color, int x, int y, string font = "Segoe UI")
    {
        using var f = new Font(font, px, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        g.DrawString(text, f, b, x, y);
    }

    private static readonly string[] Lines =
    {
        "I will never give up on my dream.", "The train leaves at seven o'clock tonight.",
        "Where did you hide the ancient map?", "We should wait for the storm to pass.",
    };

    private static PixelBuffer GameFrame(int subtitle) => Draw(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
        Text(g, "体力がなくなりました", 26, Color.OrangeRed, 900, 30, "Yu Gothic UI");
        // Textos fixos na mesma faixa da legenda (o caso que gera releitura a toa).
        Text(g, "HP 120 / 300", 20, Color.White, 30, 590);
        Text(g, "Press E to open the door", 20, Color.White, 980, 590);
        Text(g, "Menu  Save  Load  Options", 18, Color.Silver, 30, 660);
        Text(g, Lines[subtitle % Lines.Length], 30, Color.White, 330, 600);
    });

    private static void Subtitles()
    {
        using var run = new Session(GameFrame(0));
        run.Wait(s => s.Displayed >= 6 && s.Pending == 0, 60000, "primeira tela");
        var before = _diagnostics.Stats(Stage.Recognize);
        var delays = new List<long>();
        int stale = 0;
        for (int i = 1; i <= 8; i++)
        {
            var key = Lines[i % Lines.Length].Split(' ')[2];
            var watch = Stopwatch.StartNew();
            run.Frame = GameFrame(i);
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(key)), 10000, "legenda " + key);
            delays.Add(watch.ElapsedMilliseconds);
            Thread.Sleep(400);
            var s = run.Latest;
            stale += s.Captions.Count(c => Lines.Where(l => !l.Contains(key)).Any(l => c.Text.Contains(l.Split(' ')[2])));
            Assert(s.Displayed >= 6, $"textos fixos sumiram (exibidos {s.Displayed})");
        }
        var rec = _diagnostics.Stats(Stage.Recognize)!;
        delays.Sort();
        Console.WriteLine($"   atraso ate a nova legenda: mediana {delays[delays.Count / 2]} ms, maximo {delays[^1]} ms");
        Console.WriteLine($"   leitura por mudanca: media {rec.Mean:F0} ms, p50 {rec.P50:F0} ms (amostras {rec.Count - (before?.Count ?? 0)})");
        Equal(0, stale, "legendas antigas");
    }

    private static void NameScreen()
    {
        var path = Path.Combine(_root, ".tools", "kana", "nome.png");
        if (!File.Exists(path)) { Console.WriteLine("   (sem a captura local; pulado)"); return; }
        using var original = new Bitmap(path);
        var baseFrame = TestPages.ToBuffer(original);
        using var run = new Session(baseFrame);
        var watch = Stopwatch.StartNew();
        var first = run.Wait(s => s.Captions.Count(c => c.Badge) >= 75 && s.Pending == 0, 60000, "selos");
        Console.WriteLine($"   primeira leitura: {watch.ElapsedMilliseconds} ms, selos {first.Captions.Count(c => c.Badge)}");
        // Cursor: realce amarelo anda de casa em casa (como no jogo).
        var times = new List<long>();
        int minBadges = int.MaxValue;
        for (int step = 0; step < 6; step++)
        {
            var frame = new PixelBuffer(baseFrame.Width, baseFrame.Height, (byte[])baseFrame.Data.Clone());
            int x0 = 277 + step * 55, y0 = 341;
            for (int y = y0; y < y0 + 44; y++)
                for (int x = x0; x < x0 + 44; x++)
                {
                    int i = (y * frame.Width + x) * 4;
                    frame.Data[i] = (byte)(frame.Data[i] / 2); frame.Data[i + 1] = (byte)Math.Min(255, frame.Data[i + 1] + 60); frame.Data[i + 2] = (byte)Math.Min(255, frame.Data[i + 2] + 60);
                }
            var t = Stopwatch.StartNew();
            run.Frame = frame;
            Thread.Sleep(900);
            times.Add(t.ElapsedMilliseconds);
            minBadges = Math.Min(minBadges, run.Latest.Captions.Count(c => c.Badge));
        }
        var rec = _diagnostics.Stats(Stage.Recognize)!;
        Console.WriteLine($"   com o cursor andando: menor numero de selos {minBadges}; leitura por mudanca p50 {rec.P50:F0} ms");
        Assert(minBadges >= 75, "selos sumiram com o cursor andando");
    }

    private static void Preloaded()
    {
        // Motor novo, como ao abrir o programa.
        using var host = new OcrHost(Path.Combine(_root, "models"), _diagnostics);
        var frame = GameFrame(0);
        var monitor = new MonitorInfo("TESTE", new RectI(0, 0, frame.Width, frame.Height), true, 1.0);
        var watch = Stopwatch.StartNew();
        OverlayText.WarmUp("pt-BR");
        Console.WriteLine($"   letras abertas: {watch.ElapsedMilliseconds} ms");
        host.Preload(new AppSettings { PauseOnSensitive = false, IntervalMs = 150 }, monitor, CancellationToken.None);
        Console.WriteLine($"   carga ao abrir: {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        using var run = new Session(frame, host: host);
        run.Wait(s => s.Displayed >= 6 && s.Pending == 0, 30000, "primeira tela");
        long first = watch.ElapsedMilliseconds;
        Console.WriteLine($"   do ligar ate as legendas: {first} ms");
        Assert(first < 2000, $"ligar depois da carga ainda demora {first} ms");
    }

    private static PixelBuffer DialogueFrame(string name, string text) => Draw(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(36, 44, 64));
        using var box = new SolidBrush(Color.FromArgb(14, 16, 30));
        g.FillRectangle(box, 40, 500, 1200, 190);
        Text(g, name, 26, Color.Gold, 70, 515, "Yu Gothic UI");
        // Quebra como um RPG: 24 letras por linha.
        for (int i = 0; i * 24 < text.Length; i++)
            Text(g, text.Substring(i * 24, Math.Min(24, text.Length - i * 24)), 34, Color.White, 70, 560 + i * 52, "Yu Gothic UI");
    });

    /// <summary>Falas que aparecem letra a letra: so a fala completa deve ir ao tradutor.</summary>
    private static void Typed()
    {
        var provider = new FakeProvider { DelayMs = 250 };
        using var run = new Session(DialogueFrame("ユウタ", ""), provider, interval: 100, likeDxgi: true);
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(600);
        var speeches = new[]
        {
            "昨日の夜、あの森で不思議な光を見たんだ。君も一緒に行ってみないか？",
            "もちろん行くよ。でも危ないから、先生には内緒にしておこう。",
            "わかった。じゃあ明日の朝、駅の前で待っているね。",
        };
        int partial = 0, requests = 0, flashes = 0;
        var halves = new List<int>();
        var delays = new List<long>();
        foreach (var speech in speeches)
        {
            int before = partial + flashes;
            lock (provider.Batches) provider.Batches.Clear();
            lock (run.History) run.History.Clear();
            for (int n = 1; n <= speech.Length; n++)
            {
                run.Frame = DialogueFrame("ユウタ", speech[..n]);
                Thread.Sleep(45);
            }
            var watch = Stopwatch.StartNew();
            string ending = speech[^6..^1];
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(ending)), 8000, "fala completa");
            delays.Add(watch.ElapsedMilliseconds);
            Thread.Sleep(500);
            List<string> sent;
            lock (provider.Batches) sent = provider.Batches.SelectMany(b => b).Where(t => t != "ユウタ").ToList();
            requests += sent.Count;
            partial += sent.Count(t => !t.Contains(ending));
            List<Snapshot> seen;
            lock (run.History) seen = run.History.ToList();
            var shown = seen.SelectMany(s => s.Captions).Select(c => c.Text).Where(t => !t.Contains("ユウタ")).Distinct().ToList();
            // A legenda da fala anterior ainda aparece ate a primeira leitura desta: nao e um pedaco dela.
            var last = speech == speeches[0] ? null : speeches[Array.IndexOf(speeches, speech) - 1][^6..^1];
            flashes += shown.Count(t => !t.Contains(ending) && (last == null || !t.Contains(last)));
            halves.Add(partial + flashes - before);
        }
        delays.Sort();
        Console.WriteLine($"   {speeches.Length} falas: {requests} pedidos ao tradutor, {partial} de falas pela metade; {flashes} legendas pela metade na tela");
        Console.WriteLine($"   da ultima letra ate a legenda completa: mediana {delays[delays.Count / 2]} ms, maximo {delays[^1]} ms");
        Assert(requests <= 4 && partial <= 1, $"pedidos demais: {requests}, {partial} pela metade");
        Equal(0, halves.Skip(1).Sum(), "pedidos e legendas pela metade a partir da segunda fala");
    }

    /// <summary>
    /// Os ciclos gastos pelo processo. O tempo de CPU do Windows anda de 15,6 em 15,6 ms, conforme quem estava rodando
    /// naquele instante: com o programa quase parado, a conta dele e sorte.
    /// </summary>
    private static double CpuPercent(int milliseconds, Action? during = null)
    {
        double rate = CyclesPerMs.Value;
        QueryProcessCycleTime(-1, out ulong before);
        var watch = Stopwatch.StartNew();
        if (during != null) during(); else Thread.Sleep(milliseconds);
        QueryProcessCycleTime(-1, out ulong after);
        return (after - before) / rate / watch.Elapsed.TotalMilliseconds * 100;
    }

    /// <summary>Quantos ciclos cabem num milissegundo desta maquina. O maior de varios: quem foi interrompido conta menos.</summary>
    private static readonly Lazy<double> CyclesPerMs = new(() => Enumerable.Range(0, 12).Max(_ =>
    {
        QueryThreadCycleTime(-2, out ulong before);
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalMilliseconds < 5) { }
        double passed = watch.Elapsed.TotalMilliseconds;
        QueryThreadCycleTime(-2, out ulong after);
        return (after - before) / passed;
    }));

    [DllImport("kernel32.dll")] private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    private static PixelBuffer Wide(int offset) => Draw(1920, 1080, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        using var b = new SolidBrush(Color.FromArgb(60, 90, 140));
        if (offset >= 0)
            for (int i = 0; i < 6; i++) g.FillEllipse(b, (offset * 9 + i * 330) % 1900, 300 + i * 70, 60, 60);
        Text(g, "Quest: find the lost sword", 28, Color.Gold, 40, 40);
        Text(g, "Press E to open the door", 26, Color.White, 1400, 900);
        Text(g, Lines[0], 34, Color.White, 500, 940);
    });

    private static void Idle()
    {
        using var run = new Session(Wide(-1), interval: 100, likeDxgi: true);
        run.Wait(s => s.Displayed >= 3 && s.Pending == 0, 60000, "primeira tela");
        // Logo que a tela para, o motor prepara sessoes em segundo plano, uma vez so; depois disso, nada.
        var windows = Enumerable.Range(0, 6).Select(_ => CpuPercent(5000)).ToList();
        Console.WriteLine($"   CPU com a tela parada, a cada 5 s: {string.Join("  ", windows.Select(w => w.ToString("F1")))} (% de um nucleo)");
        // A media dos ultimos 15 s, e nao a janela do meio: uma sessao sendo recriada de tempos em tempos gastaria so numa delas.
        double rest = windows.Skip(3).Average();
        Assert(rest <= 0.30, $"com a tela parada o programa devia ficar perto de 0: {rest:F2}%");
    }

    /// <summary>O caminho inteiro da foto no Leitor: linhas lidas de verdade, paragrafos refeitos e o nome do capitulo separado.</summary>
    private static void BookPage()
    {
        string[] first = { "Alice was beginning to get very tired of sitting", "by her sister on the bank, and of having nothing", "to do: once or twice she had peeped into the book", "her sister was reading." };
        string[] second = { "There was nothing so very remarkable in that;", "nor did Alice think it so very much out of the", "way to hear the Rabbit say to itself." };
        var page = Draw(1100, 1000, g =>
        {
            g.Clear(Color.FromArgb(250, 247, 240));
            using var title = new Font("Georgia", 44, FontStyle.Bold, GraphicsUnit.Pixel);
            using var body = new Font("Georgia", 34, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(Color.FromArgb(40, 36, 32));
            g.DrawString("Down the Rabbit-Hole", title, ink, 120, 90);
            for (int i = 0; i < first.Length; i++) g.DrawString(first[i], body, ink, i == 0 ? 160 : 110, 230 + i * 52);
            for (int i = 0; i < second.Length; i++) g.DrawString(second[i], body, ink, i == 0 ? 160 : 110, 230 + (i + first.Length) * 52);
        });
        var settings = new AppSettings { SourceLanguage = "en" };
        var monitor = new MonitorInfo("TESTE", new RectI(0, 0, page.Width, page.Height), true, 1.0);
        foreach (bool busy in new[] { false, true })
        {
            var watch = Stopwatch.StartNew();
            var book = PageText.Read(_ocr.ReadImage(page, settings, monitor, busy, default), "pagina");
            Console.WriteLine($"   {(busy ? "com a tela sendo traduzida" : "com o motor livre")}: {watch.ElapsedMilliseconds} ms");
            foreach (var piece in book.Pieces) Console.WriteLine($"   [{piece.Kind}] {piece.Text}");
            Equal("Title Body Body", string.Join(' ', book.Pieces.Select(p => p.Kind)), "partes da pagina");
            Equal("Down the Rabbit-Hole", book.Pieces[0].Text);
            Equal(string.Join(' ', first), book.Pieces[1].Text);
            Equal(string.Join(' ', second), book.Pieces[2].Text);
        }
    }

    private static void Animated()
    {
        foreach (var source in new[] { "auto", "en" }) Animated(source);
    }

    private static void Animated(string source)
    {
        var frames = Enumerable.Range(0, 60).Select(Wide).ToList();
        using var run = new Session(frames[0], interval: 100, likeDxgi: true, source: source);
        run.Wait(s => s.Displayed >= 3 && s.Pending == 0, 60000, "primeira tela");
        int before = _diagnostics.Counted(Stage.Detect);
        int minimum = int.MaxValue;
        double cpu = CpuPercent(0, () =>
        {
            for (int i = 0; i < 240; i++) { run.Frame = frames[i % 60]; Thread.Sleep(33); minimum = Math.Min(minimum, run.Latest.Displayed); }
        });
        Console.WriteLine($"   CPU com fundo animado (idioma {source}): {cpu:F1}% de um nucleo; {_diagnostics.Counted(Stage.Detect) - before} leituras em 8 s; minimo de legendas {minimum}");
        Assert(minimum >= 3, "legendas fixas piscaram");
    }

    private static void Pages()
    {
        var pages = TestPages.All().Select(p => p.Image).ToList();
        PixelBuffer Fit(PixelBuffer p)
        {
            var f = new PixelBuffer(1280, 720);
            Array.Fill(f.Data, (byte)255);
            for (int y = 0; y < Math.Min(720, p.Height); y++)
                Buffer.BlockCopy(p.Data, y * p.Width * 4, f.Data, y * 1280 * 4, Math.Min(1280, p.Width) * 4);
            return f;
        }
        var frames = pages.Select(Fit).ToList();
        using var run = new Session(frames[0], new FakeProvider { DelayMs = 400 });
        run.Wait(s => s.Displayed > 0, 60000, "primeira pagina");
        for (int i = 0; i < 20; i++) { run.Frame = frames[i % frames.Count]; Thread.Sleep(120 + i * 23 % 200); }
        run.Frame = frames[3];
        var watch = Stopwatch.StartNew();
        var s = run.Wait(x => x.Pending == 0 && x.Displayed >= 15 && x.Regions.All(r => r.Original.Length > 0), 30000, "pagina final");
        Thread.Sleep(1500);
        s = run.Latest;
        Console.WriteLine($"   pagina final pronta em {watch.ElapsedMilliseconds} ms; trechos {s.Blocks}, exibidos {s.Displayed}");
        Assert(!s.Regions.Any(r => r.Original.Contains("今日") || r.Original.Contains("伝説")), "texto de outra pagina na tela final");
    }
}
