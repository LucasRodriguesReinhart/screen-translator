using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using OcrBench;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Cenarios do ciclo ao vivo com quadros simulados: nada aparece na tela e nada vai
/// para a internet (tradutor falso). Uso: --offline [cenario,...]
/// </summary>
public static class Offline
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
        })
        {
            if (only != null && !only.Contains(id)) continue;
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
        public volatile PixelBuffer? Frame;

        public Session(PixelBuffer first, FakeProvider? provider = null, OcrHost? host = null)
        {
            Frame = first;
            var settings = new AppSettings { PauseOnSensitive = false, IntervalMs = 150 };
            var monitor = new MonitorInfo("TESTE", new RectI(0, 0, first.Width, first.Height), true, 1.0);
            _live = new LiveTranslator(settings, host ?? _ocr, provider ?? new FakeProvider(), new(4000), new WpfTextMeasurer("pt-BR"),
                _diagnostics, () => Frame, monitor);
            _live.Updated += s => { lock (_gate) _latest = s; };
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
            throw new Exception($"tempo esgotado esperando {what}; trechos={last.Blocks} exibidos={last.Displayed}");
        }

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
        host.Preload(new AppSettings { PauseOnSensitive = false, IntervalMs = 150 }, monitor, CancellationToken.None);
        Console.WriteLine($"   carga ao abrir: {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        using var run = new Session(frame, host: host);
        run.Wait(s => s.Displayed >= 6 && s.Pending == 0, 30000, "primeira tela");
        long first = watch.ElapsedMilliseconds;
        Console.WriteLine($"   do ligar ate as legendas: {first} ms");
        Assert(first < 2000, $"ligar depois da carga ainda demora {first} ms");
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
