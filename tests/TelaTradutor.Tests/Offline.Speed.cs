using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Microsoft.ML.OnnxRuntime;
using OcrBench;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using Vortice.DXGI;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Cenarios --offline da trilha de velocidade (modelos de verdade, nada na tela).</summary>
public static class OfflineSpeed
{
    private static string Models()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "models"))) root = Path.GetDirectoryName(root.TrimEnd('\\'))!;
        return Path.Combine(root, "models");
    }

    private static void TendAll(OcrEngine engine)
    {
        for (int i = 0; i < 12; i++)
        {
            var job = engine.Tend();
            if (job.IsCompleted) return;
            job.Wait();
        }
        throw new Exception("o motor nao para de arrumar sessoes");
    }

    /// <summary>
    /// O orcamento de video que o Windows ja deu a este programa no pior momento visto (no comeco eram 7379 MB). O corte
    /// vem sem aviso: aqui ele e fixo, para o resultado nao depender de quem mais usa a placa.
    /// </summary>
    private const int CutBudgetMb = 3200;

    /// <summary>Folga de sobra, para o que nao testa o orcamento.</summary>
    private static readonly Func<long> Plenty = () => 4096;

    /// <summary>Memoria de video que este processo ocupa.</summary>
    private static long UsedMb()
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        factory.EnumAdapters1(0, out var first).CheckError();
        using var adapter = first!;
        using var adapter3 = adapter.QueryInterface<IDXGIAdapter3>();
        return (long)(adapter3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local).CurrentUsage >> 20);
    }

    /// <summary>Com a placa de verdade cheia (um jogo pesado aberto) nao se carrega mais um motor so para testar.</summary>
    private static bool NoRoom()
    {
        long? free = VideoMemory.Free() >> 20;
        bool none = free < 2560;
        if (none) Console.WriteLine($"   so {free} MB livres na placa de video: esta parte nao roda");
        return none;
    }

    public static void Run()
    {
        Console.WriteLine($"   folga na placa de video: {VideoMemory.MeasureSlackMb()} MB");
        Sessions();
        Metrics();
    }

    /// <summary>
    /// As larguras mais lidas ganham sessao propria com a tela calma; a leitura continua a
    /// mesma, sai do caminho lento, e uma falha da placa de video ainda cai para a CPU.
    /// </summary>
    private static void Sessions()
    {
        // O programa sozinho, com o orcamento cortado: so conta o que este motor ocupa.
        long others = UsedMb(), taken = 0;
        using var engine = new OcrEngine(Models(), OcrProfile.Accurate, ComputeDevice.Auto,
            freeMb: () => CutBudgetMb - (UsedMb() - others) - Volatile.Read(ref taken));
        if (!engine.UsingGpu)
        {
            Console.WriteLine("   sem placa de video: na CPU nao ha formato lento nem sessoes proprias");
            Equal(Task.CompletedTask, engine.Tend(), "na CPU nao ha o que arrumar");
            return;
        }
        if (NoRoom()) return;
        var options = new OcrOptions();
        engine.Warmup(1920, 1080, options);
        long warm = UsedMb() - others;
        var pages = TestPages.All().Where(p => p.Name is "latim" or "ja_interface").Select(p => p.Image).ToList();

        (List<OcrLine> Lines, double Ms, int Slow) ReadAll()
        {
            engine.ClearCache();
            var work = engine.RecognitionWork;
            var watch = Stopwatch.StartNew();
            var lines = pages.SelectMany(p => engine.Read(p, options)).ToList();
            return (lines, watch.Elapsed.TotalMilliseconds, (engine.RecognitionWork - work).SlowRuns);
        }

        var before = ReadAll();
        Assert(!engine.Sessions.Contains("próprias"), "nenhuma sessao e criada durante a leitura: " + engine.Sessions);
        TendAll(engine);
        long full = UsedMb() - others;
        Console.WriteLine($"   orcamento de {CutBudgetMb} MB: aquecido em 1920x1080 o motor usa {warm} MB, com as sessoes {full} MB; {engine.Sessions}");
        int count = engine.Sessions.Split("próprias ").Last().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        Assert(engine.Sessions.Contains("próprias") && count is >= 1 and <= 3, $"esperava de 1 a 3 sessoes proprias (modelo medio): {engine.Sessions}");

        var after = ReadAll();
        Console.WriteLine($"   {before.Lines.Count} linhas: {before.Ms:F0} ms e {before.Slow} execucoes lentas antes; {after.Ms:F0} ms e {after.Slow} depois");
        Equal(before.Lines.Count, after.Lines.Count, "numero de linhas");
        for (int i = 0; i < before.Lines.Count; i++)
        {
            var (a, b) = (before.Lines[i], after.Lines[i]);
            Equal(a.Text, b.Text, "texto da linha " + i);
            Equal(a.Bounds, b.Bounds, "caixa da linha " + i);
            Assert(Math.Abs(a.Confidence - b.Confidence) < 0.001f, $"confianca da linha {i}: {a.Confidence} x {b.Confidence}");
        }
        Assert(after.Slow < before.Slow, $"as larguras com sessao propria deviam sair do caminho lento: {before.Slow} -> {after.Slow}");

        // Um jogo tomou o resto: as sessoes proprias saem, sem esperar calma, e a leitura continua a mesma.
        Volatile.Write(ref taken, CutBudgetMb);
        for (int i = 0; i < 4; i++) engine.Shrink().Wait();
        Assert(!engine.Sessions.Contains("próprias"), "sem memoria nao fica sessao propria: " + engine.Sessions);
        Console.WriteLine($"   um jogo pediu a memoria: {UsedMb() - others} MB");
        Assert(UsedMb() - others < full - 100, "a placa nao recebeu a memoria de volta");
        Equal(string.Join("|", before.Lines.Select(l => l.Text)), string.Join("|", ReadAll().Lines.Select(l => l.Text)), "a leitura sem elas");

        // Desligado ha um tempo: tambem a reserva da tela cheia. A primeira leitura depois disso a refaz.
        // Com a tela cheia no lugar guardado do detector (varias paginas seguidas e espaco na placa) e o pior caso.
        Volatile.Write(ref taken, -CutBudgetMb);
        for (int i = 0; i < 12; i++) First();
        TendAll(engine);
        Assert(engine.Sessions.StartsWith("detector: geral 1x1920x1088"), "a tela cheia devia estar guardada: " + engine.Sessions);
        for (int i = 0; i < 8; i++) engine.Rest().Wait();
        long rested = UsedMb() - others;
        double First() { var watch = Stopwatch.StartNew(); engine.Detect(new PixelBuffer(1920, 1080), new RectI(0, 0, 1920, 1080), options); return watch.Elapsed.TotalMilliseconds; }
        Console.WriteLine($"   desligado ha um tempo: {rested} MB; a primeira deteccao de tela cheia depois disso leva {First():F0} ms, as seguintes {First():F0} e {First():F0}");
        Assert(rested < warm / 2, $"desligado o motor devia devolver mais da metade: {warm} -> {rested} MB");

        // Fechar com uma arrumacao em andamento espera por ela.
        using (var busy = new OcrEngine(Models(), OcrProfile.Fast, ComputeDevice.Auto, freeMb: Plenty))
        {
            busy.Read(pages[0], options);
            var job = busy.Tend();
            Assert(!job.IsCompleted, "devia haver o que arrumar");
            busy.Dispose();
            Assert(job.IsCompleted, "fechou com uma sessao ainda sendo criada");
        }

        OneModel();
    }

    /// <summary>Um modelo so: a mesma entrada pela sessao geral e pela propria, e a queda para a CPU.</summary>
    private static void OneModel()
    {
        using var model = new OnnxModel(Path.Combine(Models(), "PP-OCRv6_medium_rec", "inference.onnx"), ComputeDevice.Auto, ownSlots: 2, freeMb: Plenty);
        model.Run(new float[8 * 3 * 48 * 160], new[] { 8, 3, 48, 160 }, (data, shape) => 0);
        var line = new[] { 1, 3, 48, 320 };
        var input = new float[3 * 48 * 320];
        for (int i = 0; i < input.Length; i++) input[i] = (i * 37 % 101 - 50) / 50f;

        (float[] Output, double P50) Measure()
        {
            var output = Array.Empty<float>();
            var times = new double[20];
            for (int i = 0; i < times.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                output = model.Run(input, line, (data, shape) => data.ToArray());
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(times);
            return (output, DiagnosticsService.Percentile(times, 0.5));
        }

        Assert(!model.OneByOne(line, 3), "ainda sem sessao propria");
        var general = Measure();
        model.Tend().Wait();
        Assert(model.OneByOne(line, 1), "sessao propria criada: " + model.Sessions);
        var own = Measure();
        double worst = 0;
        for (int i = 0; i < general.Output.Length; i++) worst = Math.Max(worst, Math.Abs(general.Output[i] - own.Output[i]));
        Console.WriteLine($"   1 linha de 320 px: {general.P50:F1} ms na sessao geral, {own.P50:F1} ms na propria; maior diferenca na saida {worst:E1}");
        Equal(general.Output.Length, own.Output.Length, "tamanho da saida");
        Assert(worst < 1e-3, $"a sessao propria devia dar a mesma saida (diferenca {worst:E1})");
        Assert(own.P50 < general.P50 * 0.6, $"a sessao propria devia ser bem mais rapida: {general.P50:F1} -> {own.P50:F1} ms");

        // Falha da placa de video (aqui, uma entrada que o modelo recusa): tudo passa para a CPU.
        try { model.Run(new float[4 * 48 * 320], new[] { 1, 4, 48, 320 }, (data, shape) => 0); }
        catch (OnnxRuntimeException) { }
        Assert(!model.UsingGpu && model.GpuFailure != null, "depois da falha o modelo roda na CPU");
        Assert(!model.OneByOne(line, 1), "na CPU nao ha sessoes proprias");
        Equal(40L, model.Run(input, line, (data, shape) => shape[1]), "a leitura continua na CPU (passos da saida)");
    }

    private static PixelBuffer Scene(int door)
    {
        using var bmp = new Bitmap(1280, 720, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.FromArgb(18, 24, 38));
            using var title = new Font("Segoe UI", 24, GraphicsUnit.Pixel);
            using var speech = new Font("Consolas", 30, GraphicsUnit.Pixel);
            g.DrawString("Quest: find the lost sword", title, Brushes.Gold, 30, 30);
            // Letras de largura fixa: todas as falas tem o mesmo tamanho na tela.
            g.DrawString($"Door {door} is open now", speech, Brushes.White, 330, 600);
        }
        return TestPages.ToBuffer(bmp);
    }

    /// <summary>
    /// O ciclo ao vivo de verdade: cada legenda conta o seu proprio tempo, o diagnostico
    /// divide deteccao e leitura, nada do que foi lido vai para o arquivo, e depois de uma
    /// pausa as falas novas nao passam mais pelo caminho lento da placa de video.
    /// </summary>
    private static void Metrics()
    {
        var diagnostics = new DiagnosticsService(Path.Combine(Path.GetTempPath(), "tt-offline-velocidade-" + Environment.ProcessId)) { ToDisk = true };
        using var host = new OcrHost(Models, diagnostics, freeMb: Plenty);
        var frame = Scene(1);
        var latest = Snapshot.Idle(EngineState.Off, "");
        var settings = new AppSettings { PauseOnSensitive = false, IntervalMs = 100 };
        var monitor = new MonitorInfo("TESTE", frame.Bounds, true, 1.0);
        bool gpu = host.Ready(settings, monitor, CancellationToken.None).Engine.UsingGpu;
        var live = new LiveTranslator(settings, host, new FakeProvider(), new(4000), new WpfTextMeasurer("pt-BR"), diagnostics,
            () => Volatile.Read(ref frame), monitor);
        live.Updated += s => Volatile.Write(ref latest, s);
        live.Start();
        try
        {
            void Wait(Func<bool> ready, string what)
            {
                var watch = Stopwatch.StartNew();
                while (!ready())
                {
                    var s = Volatile.Read(ref latest);
                    if (s.State == EngineState.Error) throw new Exception("erro do motor: " + s.Message);
                    if (watch.ElapsedMilliseconds > 30000) throw new Exception("tempo esgotado esperando " + what);
                    Thread.Sleep(10);
                }
            }
            void Show(int door)
            {
                Volatile.Write(ref frame, Scene(door));
                Wait(() => Volatile.Read(ref latest).Captions.Any(c => c.Text.Contains($"Door {door} ")), $"a legenda da fala {door}");
            }
            long Slow() => diagnostics.Counted(Counter.DetectSlowRuns) + diagnostics.Counted(Counter.RecognizeSlowRuns);

            Wait(() => Volatile.Read(ref latest) is { Displayed: 2, Pending: 0 }, "as duas primeiras legendas");
            Equal(2, diagnostics.Counted(Stage.Total), "cada legenda conta o seu tempo da mudanca ate aparecer");
            for (int door = 2; door <= 5; door++)
            {
                Show(door);
                Equal(door + 1, diagnostics.Counted(Stage.Total), $"so a fala {door} e nova: o titulo, parado, nao conta de novo");
            }
            foreach (var stage in new[] { Stage.DetectPrepare, Stage.DetectRun, Stage.DetectDecode, Stage.RecognizePrepare, Stage.RecognizeRun, Stage.RecognizeDecode })
                Assert(diagnostics.Stats(stage) != null, $"sem medicao de {stage}");
            Assert(diagnostics.Stats(Stage.FrameAge) == null, "quadro injetado pelo teste nao tem idade de captura");
            Assert(diagnostics.Counted(Counter.LinesRead) >= 6 && diagnostics.Counted(Counter.RecognizeRuns) >= 5 && diagnostics.Counted(Counter.DetectRuns) >= 5,
                "contadores de linhas e de execucoes:\n" + diagnostics.Report());

            if (gpu && !NoRoom())
            {
                // A tela fica parada: o motor cria a sessao da largura das falas e avisa no diagnostico.
                Wait(() => diagnostics.Report().Contains("próprias 1x"), "a sessao propria, criada com a tela parada");
                long slow = Slow();
                Show(6);
                Equal(slow, Slow(), "fala nova depois da pausa: deteccao e leitura sem recompilar nada");
            }

            var report = diagnostics.Report();
            Console.WriteLine("   " + report.TrimEnd().Replace("\n", "\n   "));
            string log = File.Exists(diagnostics.LogPath) ? File.ReadAllText(diagnostics.LogPath) : "";
            foreach (var read in new[] { "Door", "sword", "Quest" })
                Assert(!report.Contains(read) && !log.Contains(read), $"texto lido da tela no diagnostico: {read}");
        }
        finally
        {
            live.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
