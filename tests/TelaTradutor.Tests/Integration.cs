using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using OcrBench;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;
using TelaTradutor.Tests.Render;
using static TelaTradutor.Tests.Program;
using CaptureMode = TelaTradutor.Core.CaptureMode;
using RectI = TelaTradutor.Core.RectI;

namespace TelaTradutor.Tests;

/// <summary>Cenarios na tela real. So o conteudo da janela de teste e lido e traduzido.</summary>
public static class Integration
{
    private static readonly StringBuilder Report = new();
    private static string _root = "", _shots = "", _pages = "";
    private static Process _page = null!;
    private static Application _app = null!;
    private static OcrHost _ocr = null!;
    private static DiagnosticsService _diagnostics = null!;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    private static void Log(string line)
    {
        Console.WriteLine(line);
        Report.AppendLine(line);
    }

    public static int Run(string[] args)
    {
        _root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(_root, "models"))) _root = Path.GetDirectoryName(_root.TrimEnd('\\'))!;
        _shots = Path.Combine(_root, "docs", "evidencias");
        _pages = Path.Combine(_root, ".tools", "testpages");
        Directory.CreateDirectory(_shots);
        Directory.CreateDirectory(_pages);
        foreach (var p in TestPages.All()) Save(p.Image, Path.Combine(_pages, p.Name + ".png"));

        var only = args.SkipWhile(a => a != "--only").Skip(1).FirstOrDefault()?.Split(',');
        _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exit = 1;
        _app.Startup += async (_, _) =>
        {
            try { exit = await Task.Run(() => Scenarios(only)); }
            catch (Exception ex) { Log("ERRO GERAL: " + ex); }
            _app.Shutdown();
        };
        _app.Run();
        File.WriteAllText(Path.Combine(_shots, "resultado-integracao" + (only == null ? "" : "-" + string.Join("-", only)) + ".txt"), Report.ToString());
        return exit;
    }

    private static int Scenarios(string[]? only)
    {
        _diagnostics = new DiagnosticsService(Path.Combine(_root, ".tools", "testlogs"));
        _ocr = new OcrHost(Path.Combine(_root, "models"), _diagnostics);
        _page = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--page")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
        })!;
        Command("blank");
        Thread.Sleep(1500);

        int failures = 0;
        var all = new (string Id, string Name, Action Body)[]
        {
            ("captura", "Captura DXGI e GDI", CaptureScenario),
            ("camada", "Camada: fora da captura e transparente ao mouse", OverlayScenario),
            ("japones", "B. Imagens com texto japones (OCR + traducao real + posicao)", JapaneseScenario),
            ("navegador", "A. Textos em ingles (tradutor deste computador)", EnglishScenario),
            ("leitura", "Livro e quadrinho, do ponto na tela a legenda (tradutor deste computador)", ReadingScenario),
            ("muitos", "F. Tela com 100 textos", ManyScenario),
            ("video", "C. Legendas que mudam sobre fundo em movimento", VideoScenario),
            ("jogo", "D. Aplicativo grafico animado", GameScenario),
            ("escala", "E. Conteudo ampliado 125% e 150% (simulado)", ScaleScenario),
            ("trocas", "G. Mudancas rapidas de pagina", RapidScenario),
            ("estabilidade", "H. Ligar e desligar repetidamente", StabilityScenario),
            ("nome", "Tela de digitar nome (grade de letras japonesas)", NameEntryScenario),
            ("reserva", "Tradutor principal fora do ar: a reserva gratuita assume", BackupScenario),
            ("coberta", "Texto coberto pela metade por outra janela: nada some sem motivo", CoveredScenario),
            // Opcionais (so com --only): leem a tela inteira ou abrem o navegador.
            ("telainteira", "Tela inteira, sem envio para fora", FullScreenScenario),
            ("grade", "B. Fotos reais de placas japonesas, tela densa", DenseScenario),
        };
        foreach (var (id, name, body) in all)
        {
            if (only != null ? !only.Contains(id) : id is "telainteira" or "grade") continue;
            Log($"\n=== {name}");
            try { body(); Log("RESULTADO: aprovado"); }
            catch (Exception ex) { failures++; Log("RESULTADO: REPROVADO - " + ex.Message); }
        }

        Log("\n=== Tempos medidos nesta execucao\n" + _diagnostics.Report());
        _page.StandardInput.WriteLine("exit");
        _page.WaitForExit(3000);
        if (!_page.HasExited) _page.Kill();
        _ocr.Dispose();
        Log($"\nCenarios reprovados: {failures}");
        return failures == 0 ? 0 : 1;
    }

    private static void Command(string command)
    {
        _page.StandardInput.WriteLine(command);
        _page.StandardInput.Flush();
        var answer = _page.StandardOutput.ReadLine();
        if (answer != "done") throw new Exception("janela de teste nao respondeu: " + answer);
    }

    private static IntPtr PageWindow()
    {
        var w = DesktopInfo.Windows().FirstOrDefault(w => w.Title == TestPageHost.Title)
                ?? throw new Exception("janela de teste nao encontrada");
        return w.Handle;
    }

    private static MonitorInfo Primary => DesktopInfo.Monitors().First(m => m.Primary);

    // ------------------------------------------------------------ sessao

    private sealed class Session : IDisposable
    {
        private readonly LiveTranslator _live;
        private readonly object _gate = new();
        public readonly List<(long At, Snapshot Snapshot)> History = new();
        public Snapshot Latest { get { lock (_gate) return History.Count > 0 ? History[^1].Snapshot : Snapshot.Idle(EngineState.Off, ""); } }

        public Session(ITranslationProvider provider, Action<AppSettings>? configure = null)
        {
            var settings = new AppSettings
            {
                CaptureMode = CaptureMode.Window,
                WindowTitle = TestPageHost.Title,
                WindowProcess = _page.ProcessName,
                MonitorDevice = Primary.DeviceName,
                PauseOnSensitive = false,
            };
            configure?.Invoke(settings);
            _live = new LiveTranslator(settings, _ocr, provider, new(2000), new WpfTextMeasurer(settings.TargetLanguage), _diagnostics);
            _live.Updated += s => { lock (_gate) History.Add((Environment.TickCount64, s)); };
            _live.Start();
        }

        public List<(long At, Snapshot Snapshot)> Copy() { lock (_gate) return History.ToList(); }

        public Snapshot Wait(Func<Snapshot, bool> ready, int timeoutMs, string what)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                var s = Latest;
                if (s.State == EngineState.Error) throw new Exception("erro do motor: " + s.Message);
                if (ready(s)) return s;
                Thread.Sleep(20);
            }
            var last = Latest;
            throw new Exception($"tempo esgotado esperando {what}; estado={last.State} '{last.Message}' blocos={last.Blocks} traduzidos={last.Translated} falhas={last.Failed}");
        }

        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _live.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static bool Settled(Snapshot s) => s.Blocks > 0 && s.Pending == 0 && s.Failed == 0 && s.State == EngineState.Running;

    private static Snapshot WaitSettled(Session session, int minBlocks, int timeout = 20000)
    {
        var s = session.Wait(x => Settled(x) && x.Blocks >= minBlocks, timeout, $">= {minBlocks} trechos prontos");
        Thread.Sleep(700);
        return session.Latest;
    }

    /// <summary>Origem da janela de teste em coordenadas do monitor.</summary>
    private static RectI PageArea() => Win32.VisibleBounds(PageWindow()).Offset(-Primary.Bounds.X, -Primary.Bounds.Y);

    private static void Describe(Snapshot s, bool texts = true)
    {
        Log($"   linhas={s.Lines} trechos={s.Blocks} traduzidos={s.Translated} exibidos={s.Displayed} sem-espaco={s.NotShown} rejeitados={s.Rejected} falhas={s.Failed}");
        Log($"   captura={s.CaptureStatus} {s.Device} tradutor={s.TranslatorName}");
        if (!texts) return;
        foreach (var r in s.Regions.OrderBy(r => r.Bounds.Y).ThenBy(r => r.Bounds.X))
        {
            var c = s.Captions.FirstOrDefault(c => c.BlockId == r.Id);
            var where = c == null ? "" : $" -> [{c.Box.X},{c.Box.Y} {c.Box.W}x{c.Box.H}]{(c.Replaces ? " no lugar" : " abaixo/acima")}";
            Log($"   [{r.Bounds.X},{r.Bounds.Y} {r.Bounds.W}x{r.Bounds.H}] {r.Status}: {r.Original} | {r.Translation ?? r.Reason}{where}");
        }
    }

    /// <summary>Toda legenda fica junto do original, sem sobrepor outra.</summary>
    private static void CheckPositions(Snapshot s, RectI area)
    {
        var captions = s.Captions;
        for (int i = 0; i < captions.Count; i++)
        {
            var c = captions[i];
            Assert(area.Contains(c.Box), $"legenda fora da area analisada: {c.Box}");
            int gapX = Math.Max(0, Math.Max(c.Source.X - c.Box.Right, c.Box.X - c.Source.Right));
            int gapY = Math.Max(0, Math.Max(c.Source.Y - c.Box.Bottom, c.Box.Y - c.Source.Bottom));
            Assert(gapX <= 4 && gapY <= 4, $"legenda afastada do original ({gapX},{gapY}px): {c.Text}");
            for (int j = i + 1; j < captions.Count; j++)
                Assert(!c.Box.Intersects(captions[j].Box), $"legendas sobrepostas: '{c.Text}' e '{captions[j].Text}'");
        }
    }

    // ------------------------------------------------------------ imagens

    private static void Save(PixelBuffer image, string path)
    {
        using var bitmap = new Bitmap(image.Width, image.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        Marshal.Copy(image.Data, 0, data.Scan0, image.Width * image.Height * 4);
        bitmap.UnlockBits(data);
        bitmap.Save(path, ImageFormat.Png);
    }

    private static PixelBuffer Screen() => new GdiCapturer(Primary.Bounds).Copy();

    /// <summary>Mostra as legendas numa camada fotografavel, so para registrar a evidencia.</summary>
    private static void Evidence(Snapshot s, string name)
    {
        OverlayWindow? overlay = null;
        _app.Dispatcher.Invoke(() =>
        {
            overlay = new OverlayWindow(excludeFromCapture: false);
            overlay.Cover(Primary.Bounds);
            overlay.Render(s.Captions, new CaptionStyle(1));
        });
        Thread.Sleep(500);
        Save(Screen().Crop(PageArea()), Path.Combine(_shots, name + ".png"));
        _app.Dispatcher.Invoke(() => overlay!.Dispose());
        Thread.Sleep(200);
        Log("   evidencia: docs/evidencias/" + name + ".png");
    }

    // ------------------------------------------------------------ cenarios

    private static void CaptureScenario()
    {
        Command("english");
        Thread.Sleep(600);
        var monitor = Primary;
        using var dxgi = new DxgiCapturer(monitor.DeviceName);
        var watch = Stopwatch.StartNew();
        PixelBuffer? first = null;
        while (first == null && watch.ElapsedMilliseconds < 3000)
        {
            Command("english"); // provoca uma nova apresentacao na tela
            if (dxgi.Acquire(500) is { Image: true }) first = dxgi.Copy();
        }
        var a = first ?? throw new Exception("DXGI nao entregou quadro");
        Log($"   DXGI {a.Width}x{a.Height} em {watch.ElapsedMilliseconds} ms (primeiro quadro)");
        watch.Restart();
        var b = Screen();
        Log($"   GDI  {b.Width}x{b.Height} em {watch.ElapsedMilliseconds} ms");
        Equal(monitor.Bounds.W, a.Width, "largura");
        var area = PageArea();
        Log($"   janela de teste em [{area.X},{area.Y} {area.W}x{area.H}], escala do monitor {monitor.Scale:P0}");
        int different = 0, samples = 0;
        for (int y = area.Y; y < area.Bottom; y += 7)
            for (int x = area.X; x < area.Right; x += 7, samples++)
                if (Math.Abs(a.Luma(x, y) - b.Luma(x, y)) > 8) different++;
        Log($"   DXGI x GDI: {(double)different / samples:P2} de amostras diferentes");
        Assert(different < samples / 100, "as duas capturas divergem");
    }

    private static void OverlayScenario()
    {
        Command("blank");
        Thread.Sleep(500);
        var area = PageArea();
        var box = new RectI(area.X + 200, area.Y + 200, 400, 80);
        OverlayWindow? overlay = null;
        _app.Dispatcher.Invoke(() =>
        {
            overlay = new OverlayWindow();
            overlay.Cover(Primary.Bounds);
            overlay.Render(new[] { new Caption(1, box, "LEGENDA DE TESTE", 24, true, box, 0xC00000, 0xFFFFFF, false) }, new CaptionStyle(1));
        });
        try
        {
            Thread.Sleep(700);
            Assert(overlay!.ExcludedFromCapture, "SetWindowDisplayAffinity falhou");
            using var capture = new ScreenCaptureService(Primary, Log);
            var live = capture.Capture()!;
            for (int k = 0; k < 20; k++) { Command("blank"); live = capture.Capture() ?? live; Thread.Sleep(20); }
            Log("   captura ativa: " + capture.Backend);
            foreach (var (name, frame) in new[] { ("DXGI", live), ("GDI", Screen()) })
            {
                int red = 0;
                for (int y = box.Y; y < box.Bottom; y += 2)
                    for (int x = box.X; x < box.Right; x += 2)
                    {
                        int i = (y * frame.Width + x) * 4;
                        if (frame.Data[i + 2] > 150 && frame.Data[i + 1] < 60 && frame.Data[i] < 60) red++;
                    }
                Log($"   {name}: pixels da legenda na captura = {red}");
                Equal(0, red, "a camada apareceu na captura " + name);
            }
            var (root, _) = DesktopInfo.WindowAt(Primary.Bounds.X + box.CenterX, Primary.Bounds.Y + box.CenterY);
            Log($"   janela que recebe o clique no centro da legenda: '{Win32.Title(root)}'");
            Equal(PageWindow(), root, "o clique deve atravessar a camada");

            // Controle: a mesma camada, sem a exclusao, precisa aparecer na captura
            // (prova de que ela e de fato desenhada e do que a exclusao evita).
            OverlayWindow? visible = null;
            _app.Dispatcher.Invoke(() =>
            {
                overlay!.ClearNow();
                visible = new OverlayWindow(excludeFromCapture: false);
                visible.Cover(Primary.Bounds);
                visible.Render(new[] { new Caption(1, box, "LEGENDA DE TESTE", 24, true, box, 0xC00000, 0xFFFFFF, false) }, new CaptionStyle(1));
            });
            Thread.Sleep(500);
            var control = Screen();
            int at = ((box.Y + 5) * control.Width + box.X + 5) * 4;
            Log($"   controle sem exclusao: pixel da legenda = {control.Data[at + 2]:X2}{control.Data[at + 1]:X2}{control.Data[at]:X2}");
            var outside = ((box.Bottom + 40) * control.Width + box.X) * 4;
            Assert(control.Data[at + 2] > 150 && control.Data[at + 1] < 60, "a camada nao foi desenhada");
            Assert(control.Data[outside + 1] > 240, "a area sem legenda deveria ser transparente");
            var (under, _) = DesktopInfo.WindowAt(Primary.Bounds.X + box.CenterX, Primary.Bounds.Y + box.CenterY);
            _app.Dispatcher.Invoke(() => visible!.Dispose());
            Equal(PageWindow(), under, "o clique deve atravessar a camada visivel");
        }
        finally { _app.Dispatcher.Invoke(() => overlay!.Dispose()); }
    }

    private static void JapaneseScenario()
    {
        var google = new GoogleWebProvider(Http);
        var problems = new List<string>();
        foreach (var name in new[] { "ja_interface", "ja_imagem", "ja_vertical", "latim", "outros" })
        {
            var truth = TestPages.All().Single(p => p.Name == name).Truth;
            Command("blank");
            Thread.Sleep(300);
            using var session = new Session(google);
            session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
            var area = PageArea();
            var watch = Stopwatch.StartNew();
            Command($"image {Path.Combine(_pages, name + ".png")}");
            session.Wait(s => Settled(s) && s.Translated > 0, 30000, "traducoes");
            long first = watch.ElapsedMilliseconds;
            var snapshot = WaitSettled(session, 1);
            Log($"-- {name}: primeira traducao completa em {first} ms");
            Describe(snapshot, texts: true);

            // Cada texto do gabarito precisa ter um trecho no lugar certo, com legenda.
            int covered = 0, captioned = 0;
            foreach (var t in truth)
            {
                var screenBox = t.Box.Offset(area.X, area.Y);
                var regions = snapshot.Regions.Where(r => screenBox.CoveredBy(r.Bounds.Inflate(6, 6)) > 0.6 || r.Bounds.CoveredBy(screenBox.Inflate(10, 10)) > 0.6).ToList();
                if (regions.Count > 0) covered++;
                if (regions.Any(r => r.Status == "Exibido")) captioned++;
            }
            Log($"   gabarito: {covered}/{truth.Count} textos localizados na posicao, {captioned}/{truth.Count} com legenda exibida");
            CheckPositions(snapshot, area);
            Evidence(snapshot, name);
            if (covered < truth.Count) problems.Add($"{name}: {truth.Count - covered} textos nao localizados");
        }
        Assert(problems.Count == 0, string.Join("; ", problems));
    }

    /// <summary>O tradutor que vem ligado, com o idioma que vai com o programa.</summary>
    private static LocalProvider Local => _local ??= new(new LocalEngine(new LanguagePackStore(Path.Combine(_root, ".tools", "idiomas"), Http, () => Path.Combine(_root, "models", "idiomas"))), null, "pt-BR");
    private static LocalProvider? _local;

    private static void ReadingScenario()
    {
        foreach (var (name, texts, scene) in new[] { ("livro", 7, ReadingScene.Book(night: false)), ("livro-noite", 7, ReadingScene.Book(night: true)), ("quadrinho", 5, ReadingScene.Comic()) })
        {
            var path = Path.Combine(_pages, "leitura-" + name + ".png");
            _app.Dispatcher.Invoke(() => Save(ReadingScene.Frame(GameScene.Bitmap(ReadingScene.Width, ReadingScene.Height, scene.Draw)), path));
            Command("blank");
            Thread.Sleep(300);
            using var session = new Session(Local);
            session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
            var watch = Stopwatch.StartNew();
            Command("image " + path);
            session.Wait(s => Settled(s) && s.Translated >= texts - 1, 30000, "a pagina traduzida");
            Log($"-- {name}: pagina traduzida em {watch.ElapsedMilliseconds} ms");
            var snapshot = WaitSettled(session, texts - 1);
            Describe(snapshot);
            CheckPositions(snapshot, PageArea());
            Evidence(snapshot, "tela-" + name);
            Assert(snapshot.Blocks == texts, $"{name}: {snapshot.Blocks} trechos, e a pagina tem {texts}");
            Assert(snapshot.Captions.All(c => c.Replaces), name + ": legenda fora do lugar do original");
        }
    }

    private static void EnglishScenario()
    {
        Command("blank");
        using var session = new Session(Local);
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        var watch = Stopwatch.StartNew();
        Command("english");
        session.Wait(s => Settled(s) && s.Translated == 5, 20000, "5 traducoes");
        Log($"   5 frases lidas, traduzidas e posicionadas em {watch.ElapsedMilliseconds} ms apos a troca de conteudo");
        var s = WaitSettled(session, 5);
        Describe(s);
        Equal(5, s.Displayed, "exibidas");
        CheckPositions(s, PageArea());

        // Estabilidade: tela parada nao gera novas leituras nem pisca.
        int before = session.Copy().Count;
        var ids = s.Captions.Select(c => c.BlockId).ToHashSet();
        Thread.Sleep(3000);
        var after = session.Latest;
        Log($"   3 s com a tela parada: {session.Copy().Count - before} atualizacoes");
        Assert(after.Captions.Select(c => c.BlockId).ToHashSet().SetEquals(ids), "legendas mudaram com a tela parada");

        // A evidencia usa uma camada fotografavel: so depois das medicoes de estabilidade.
        Evidence(after, "ingles");
        Command("english");
        Thread.Sleep(1500);
        session.Wait(x => x.Captions.Count == 5, 10000, "legendas de volta");

        // Conteudo removido: legendas somem.
        watch.Restart();
        Command("blank");
        session.Wait(x => x.Captions.Count == 0 && x.Blocks == 0, 5000, "remocao das legendas");
        Log($"   legendas removidas {watch.ElapsedMilliseconds} ms depois de o texto sumir");
    }

    private static void ManyScenario()
    {
        Command("blank");
        using var session = new Session(new FakeProvider());
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        var watch = Stopwatch.StartNew();
        Command("many");
        session.Wait(s => Settled(s) && s.Translated >= 90, 30000, "traducoes");
        Log($"   pronto em {watch.ElapsedMilliseconds} ms");
        var s = WaitSettled(session, 90);
        Describe(s, texts: false);
        Log($"   100 textos na tela; cobertura de exibicao = {s.Displayed}%");
        Equal(s.Translated, s.Displayed + s.NotShown, "toda traducao tem destino registrado");
        Assert(s.Lines >= 98, "linhas detectadas " + s.Lines);
        Assert(s.Displayed >= 95, "exibidas " + s.Displayed);
        CheckPositions(s, PageArea());
        // Cada legenda corresponde ao seu proprio texto.
        Assert(s.Captions.All(c => s.Regions.Any(r => r.Id == c.BlockId && c.Text.StartsWith("pt:" + r.Original))), "texto trocado");
        Evidence(s, "muitos");
    }

    private static void VideoScenario()
    {
        Command("blank");
        using var session = new Session(new FakeProvider());
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        var surfaceTexts = new[] { "dream", "train", "map", "storm" };
        var times = new List<long>();
        int stale = 0, frames = 0, gaps = 0;
        var process = Process.GetCurrentProcess();
        var cpu0 = process.TotalProcessorTime;
        var total = Stopwatch.StartNew();
        for (int i = 0; i < 8; i++)
        {
            var expected = surfaceTexts[i % 4];
            long changedAt = Environment.TickCount64;
            Command($"subtitle {i % 4}");
            session.Wait(s => s.Captions.Any(c => c.Text.Contains(expected)), 8000, "legenda " + expected);
            times.Add(Environment.TickCount64 - changedAt);
            var hold = Stopwatch.StartNew();
            while (hold.ElapsedMilliseconds < 1800)
            {
                var s = session.Latest;
                frames++;
                if (!s.Captions.Any(c => c.Text.Contains(expected))) gaps++;
                if (s.Captions.Any(c => surfaceTexts.Where(t => t != expected).Any(c.Text.Contains))) stale++;
                Thread.Sleep(30);
            }
        }
        process.Refresh();
        double cpu = (process.TotalProcessorTime - cpu0).TotalMilliseconds / total.ElapsedMilliseconds / Environment.ProcessorCount * 100;
        times.Sort();
        Log($"   atraso ate a nova legenda (ms): mediana {times[times.Count / 2]}, maximo {times[^1]}");
        Log($"   amostras com legenda antiga: {stale}/{frames}; sem a legenda atual apos aparecer: {gaps}/{frames}");
        Log($"   CPU do programa durante video: {cpu:F1}% do total ({Environment.ProcessorCount} threads); memoria {process.WorkingSet64 / 1048576} MB");
        Equal(0, stale, "legendas antigas");
        Assert(gaps <= frames / 10, "legenda piscando demais");
    }

    private static void GameScenario()
    {
        Command("blank");
        using var session = new Session(new FakeProvider());
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        Command("game");
        session.Wait(s => s.Captions.Count >= 3, 10000, "3 legendas do jogo");
        Thread.Sleep(1000);
        int samples = 0, missing = 0;
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 6000)
        {
            samples++;
            if (session.Latest.Captions.Count < 3) missing++;
            Thread.Sleep(50);
        }
        var snapshot = session.Latest;
        Describe(snapshot);
        Log($"   amostras com menos de 3 legendas durante a animacao: {missing}/{samples}");
        Assert(missing <= samples / 10, "legendas instaveis sobre a animacao");
        Assert(snapshot.Regions.Any(r => r.Original.Contains("体力")), "texto japones do jogo");
        CheckPositions(snapshot, PageArea());
        var c = snapshot.Captions[0];
        var (root, _) = DesktopInfo.WindowAt(Primary.Bounds.X + c.Box.CenterX, Primary.Bounds.Y + c.Box.CenterY);
        Equal(PageWindow(), root, "o clique deve chegar ao jogo");
        Evidence(snapshot, "jogo");
    }

    private static void ScaleScenario()
    {
        foreach (var zoom in new[] { "1.25", "1.5" })
        {
            Command("blank");
            using var session = new Session(new FakeProvider());
            session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
            Command("scale " + zoom);
            session.Wait(s => Settled(s) && s.Translated == 5, 15000, "traducoes");
            var s = WaitSettled(session, 5);
            var area = PageArea();
            CheckPositions(s, area);
            double z = double.Parse(zoom, System.Globalization.CultureInfo.InvariantCulture);
            // A linha i foi desenhada em y = (50 + i*80) * zoom.
            var ordered = s.Regions.OrderBy(r => r.Bounds.Y).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                int expected = area.Y + (int)((50 + i * 80) * z);
                Assert(Math.Abs(ordered[i].Bounds.Y - expected) < 16 * z, $"zoom {zoom}: trecho {i} em y={ordered[i].Bounds.Y}, esperado ~{expected}");
            }
            Log($"   {zoom}x: {s.Displayed}/5 legendas junto aos originais");
            Evidence(s, "escala-" + zoom.Replace(".", ""));
        }
        Log("   (a escala do Windows desta maquina nao foi alterada; 125% e 150% reais precisam de teste manual)");
    }

    private static void RapidScenario()
    {
        Command("blank");
        var provider = new FakeProvider { DelayMs = 600 };
        using var session = new Session(provider);
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        var pages = new[] { "english", "many", "game", "blank" };
        for (int i = 0; i < 24; i++)
        {
            Command(pages[i % pages.Length]);
            Thread.Sleep(200 + i * 37 % 300);
        }
        Command("english");
        long at = Environment.TickCount64;
        session.Wait(s => Settled(s) && s.Translated == 5 && s.Blocks == 5, 20000, "pagina final");
        Thread.Sleep(2000);
        var final = session.Latest;
        Describe(final, texts: false);
        Equal(5, final.Captions.Count, "so as legendas da pagina final");
        Assert(final.Captions.All(c => final.Regions.Any(r => r.Id == c.BlockId && TestPageHostEnglish(r.Original))), "sobrou texto de outra pagina");
        var wrong = session.Copy().Where(h => h.At > at + 1500 && h.Snapshot.Captions.Count > 0)
            .Count(h => h.Snapshot.Regions.Any(r => !TestPageHostEnglish(r.Original)));
        Equal(0, wrong, "atualizacoes atrasadas de outra pagina");
    }

    private static bool TestPageHostEnglish(string text) =>
        new[] { "quick brown", "changes have been", "restart the computer", "uses cookies", "latest version" }.Any(text.Contains);

    private static void StabilityScenario()
    {
        Command("english");
        var process = Process.GetCurrentProcess();
        var memory = new List<long>();
        var handles = new List<int>();
        for (int i = 0; i < 25; i++)
        {
            var session = new Session(new FakeProvider(), s =>
            {
                s.Display = (DisplayMode)(i % 3);
                s.TargetLanguage = i % 2 == 0 ? "pt-BR" : "es";
                s.ForceGdiCapture = i % 5 == 4;
            });
            if (i % 4 == 1) { Thread.Sleep(5); }          // desliga antes de ficar pronto
            else if (i % 4 == 2) { Thread.Sleep(150); }
            else session.Wait(s => s.Captions.Count > 0, 15000, "legendas no ciclo " + i);
            session.Dispose();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            process.Refresh();
            memory.Add(process.PrivateMemorySize64 / 1048576);
            handles.Add(process.HandleCount);
        }
        Log($"   25 ciclos; memoria privada (MB): inicio {memory[4]}, meio {memory[14]}, fim {memory[^1]}");
        Log($"   handles do processo: inicio {handles[4]}, meio {handles[14]}, fim {handles[^1]}");
        Assert(memory[^1] - memory[9] < 150, "memoria crescendo");
        Assert(handles[^1] - handles[9] < 100, "handles crescendo");
        var errors = _diagnostics.Recent().Where(l => l.Contains("Exception") && !l.Contains("GPU indisponível para OCR")).ToList(); // sem placa de video, o registro diz isso uma vez
        foreach (var e in errors.Take(3)) Log("   log: " + e);
        Equal(0, errors.Count, "excecoes no registro");
    }

    private static void NameEntryScenario()
    {
        var image = Path.Combine(_root, ".tools", "kana", "nome.png");
        if (!File.Exists(image)) throw new Exception("captura de teste ausente: " + image);
        Command("blank");
        using var session = new Session(new GoogleWebProvider(Http));
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        var watch = Stopwatch.StartNew();
        Command("image " + image);
        var s = session.Wait(x => Settled(x) && x.Captions.Count(c => c.Badge) >= 70, 40000, "selos de leitura");
        Log($"   pronto em {watch.ElapsedMilliseconds} ms");
        Thread.Sleep(1500);
        s = session.Latest;
        int badges = s.Captions.Count(c => c.Badge);
        var name = s.Regions.FirstOrDefault(r => r.Original == "キミ");
        Log($"   selos de leitura: {badges}; legendas: {s.Captions.Count(c => !c.Badge)}; sem espaco: {s.NotShown}; rejeitados: {s.Rejected}");
        Log($"   nome: {name?.Original} -> {name?.Translation}");
        Assert(badges >= 75, "poucas letras com leitura");
        Assert(name?.Translation?.Contains("kimi") == true, "nome sem leitura");
        Assert(s.Captions.Where(c => c.Badge).All(c => c.Source.Contains(c.Box)), "selo fora da casa");
        Evidence(s, "tela-de-nome");
    }

    private sealed class BrokenProvider : ITranslationProvider
    {
        public string Name => "Principal (simulado fora do ar)";
        public int MaxItems => 16;
        public int MaxChars => 2000;
        public Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct) =>
            throw new TranslationException("fora do ar (simulado)", rateLimited: true);
    }

    private static void BackupScenario()
    {
        Command("blank");
        var provider = new FallbackProvider(new BrokenProvider(), new MyMemoryProvider(Http));
        using var session = new Session(provider);
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        Command("english");
        var s = session.Wait(x => Settled(x) && x.Translated == 5, 40000, "5 traducoes pela reserva");
        Describe(s);
        Log("   tradutor em uso: " + s.TranslatorName);
        Assert(s.TranslatorName.Contains("MyMemory"), "a reserva nao foi usada");
        Equal(5, s.Displayed, "exibidas");
    }

    private static void CoveredScenario()
    {
        Command("english");
        using var session = new Session(new GoogleWebProvider(Http));
        session.Wait(s => Settled(s) && s.Translated == 5, 30000, "5 traducoes");
        System.Windows.Window? cover = null;
        try
        {
            _app.Dispatcher.Invoke(() =>
            {
                cover = new System.Windows.Window
                {
                    WindowStyle = System.Windows.WindowStyle.None, Topmost = true, ShowActivated = false, ShowInTaskbar = false,
                    Background = System.Windows.Media.Brushes.DimGray, Width = 900, Height = 600, Left = 300, Top = 300,
                };
                cover.Show();
                Win32.SetWindowPos(new WindowInteropHelper(cover).Handle, Win32.HWND_TOPMOST, 300, 300, 900, 600, Win32.SWP_NOACTIVATE);
            });
            for (int round = 0; round < 2; round++)
            {
                Thread.Sleep(5000);
                var s = session.Latest;
                Describe(s);
                var silent = s.Regions.Where(r => r.Status != "Exibido" && string.IsNullOrWhiteSpace(r.Reason) && r.Status != "Traduzindo").ToList();
                Equal(0, silent.Count, "trechos fora da tela sem motivo");
                Assert(s.Regions.Where(r => r.Status == "Exibido").All(r => !string.IsNullOrWhiteSpace(r.Translation)), "exibido sem traducao");
                // Segunda rodada: move a janela para revelar o texto de novo.
                _app.Dispatcher.Invoke(() => cover!.Top = 900);
            }
            Equal(5, session.Latest.Captions.Count, "as 5 legendas voltam ao descobrir");
        }
        finally { _app.Dispatcher.Invoke(() => cover?.Close()); }
    }

    /// <summary>
    /// Modo padrao do programa. Usa tradutor falso (nada sai do computador) e nao
    /// registra nenhum texto da tela, apenas contagens.
    /// </summary>
    private static void FullScreenScenario()
    {
        Command("english");
        Thread.Sleep(800);
        OverlayWindow? overlay = null;
        _app.Dispatcher.Invoke(() => overlay = new OverlayWindow());
        var process = Process.GetCurrentProcess();
        try
        {
            using var session = new Session(new FakeProvider(), s => s.CaptureMode = CaptureMode.Monitor);
            // Mede depois de o motor carregar (aquecimento pode levar alguns segundos).
            session.Wait(x => x.State is EngineState.Running or EngineState.Processing && x.Device.Length > 0, 60000, "motor pronto");
            int rendered = 0;
            var watch = Stopwatch.StartNew();
            var cpu0 = process.TotalProcessorTime;
            Snapshot s = session.Latest;
            while (watch.ElapsedMilliseconds < 15000)
            {
                s = session.Latest;
                if (s.Captions.Count > 0)
                {
                    var captions = s.Captions;
                    _app.Dispatcher.Invoke(() =>
                    {
                        overlay!.Cover(Primary.Bounds);
                        overlay.Render(captions, new CaptionStyle(1));
                    });
                    rendered++;
                }
                Thread.Sleep(100);
            }
            process.Refresh();
            double cpu = (process.TotalProcessorTime - cpu0).TotalMilliseconds / watch.ElapsedMilliseconds / Environment.ProcessorCount * 100;
            int loops = s.Regions.Count(r => r.Original.Contains("pt:"));
            var captionsNow = s.Captions;
            int overlaps = 0;
            for (int i = 0; i < captionsNow.Count; i++)
                for (int j = i + 1; j < captionsNow.Count; j++)
                    if (captionsNow[i].Box.Intersects(captionsNow[j].Box)) overlaps++;
            int far = captionsNow.Count(c =>
                Math.Max(0, Math.Max(c.Source.X - c.Box.Right, c.Box.X - c.Source.Right)) > 4 ||
                Math.Max(0, Math.Max(c.Source.Y - c.Box.Bottom, c.Box.Y - c.Source.Bottom)) > 4);
            var area = PageArea();
            int page = s.Regions.Count(r => area.Contains(r.Bounds) && TestPageHostEnglish(r.Original) && r.Status == "Exibido");
            Log($"   linhas={s.Lines} trechos={s.Blocks} traduzidos={s.Translated} exibidos={s.Displayed} sem-espaco={s.NotShown} rejeitados={s.Rejected} falhas={s.Failed}");
            Log($"   {s.Device}; frases da janela de teste exibidas: {page}/5");
            Log($"   legendas relidas pelo OCR (realimentacao): {loops}; sobrepostas: {overlaps}; longe do original: {far}");
            Log($"   CPU media em 15 s: {cpu:F1}%; memoria em uso {process.WorkingSet64 / 1048576} MB");
            Assert(rendered > 0 && s.Displayed > 0, "nada foi exibido");
            Assert(page == 5, "frases da janela de teste nao exibidas na tela inteira");
            Equal(0, loops, "o programa leu as proprias legendas");
            Equal(0, overlaps, "legendas sobrepostas");
            Equal(0, far, "legendas longe do original");
        }
        finally { _app.Dispatcher.Invoke(() => overlay?.Dispose()); }
    }

    /// <summary>
    /// Fotos reais de placas japonesas (grade de resultados de busca de imagens,
    /// salva em .tools/imagens, fora do codigo): mede quanto fica sem espaco numa tela densa.
    /// </summary>
    private static void DenseScenario()
    {
        var image = Path.Combine(_root, ".tools", "imagens", "grade-japonesa.png");
        if (!File.Exists(image)) throw new Exception("imagem de teste ausente: " + image);
        Command("blank");
        using var session = new Session(new GoogleWebProvider(Http));
        session.Wait(s => s.State == EngineState.Running, 30000, "motor pronto");
        Command("image " + image);
        session.Wait(x => Settled(x) && x.Translated > 10, 40000, "traducoes");
        var s = WaitSettled(session, 10);
        var hidden = s.Regions.Where(r => r.Status == "Não exibido").ToList();
        double coverage = s.Translated == 0 ? 0 : (double)s.Displayed / s.Translated;
        Log($"   linhas={s.Lines} trechos={s.Blocks} traduzidos={s.Translated} exibidos={s.Displayed} sem-espaco={s.NotShown} rejeitados={s.Rejected}");
        Log($"   cobertura das traducoes: {coverage:P0}");
        foreach (var r in hidden) Log($"     sem espaco [{r.Bounds.W}x{r.Bounds.H}]: {r.Original} | {r.Translation}");
        CheckPositions(s, PageArea());
        Evidence(s, "grade-japonesa");
        Assert(coverage >= 0.95, "muitas traducoes sem espaco");
    }
}
