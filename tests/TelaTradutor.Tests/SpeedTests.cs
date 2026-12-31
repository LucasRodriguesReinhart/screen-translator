using Microsoft.ML.OnnxRuntime;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Testes de logica da trilha de velocidade (sem modelos e sem placa de video).</summary>
public static class SpeedTests
{
    /// <summary>Folga de memoria de video de sobra.</summary>
    private const long Room = 4096;

    private static int[] Line(int width, int batch = 1) => new[] { batch, 3, 48, width };

    private static int[] Band(int width, int height) => new[] { 1, 3, height, width };

    private static string Name(int[]? shape) => shape == null ? "-" : string.Join("x", shape);

    private static void Ask(ShapePlan plan, int[] line, int times)
    {
        for (int i = 0; i < times; i++) plan.OneByOne(line, 1);
    }

    /// <summary>Sessoes de mentira: anotam onde cada execucao rodou e falham quando mandado.</summary>
    private sealed class FakeSessions
    {
        public readonly List<string> Ran = new();
        public Func<string, bool> FailCreate = _ => false, FailRun = _ => false;
        /// <summary>Chamados na thread que cria ou descarta, antes de a sessao existir ou deixar de existir: param quem o teste quiser parar.</summary>
        public Action<string> Creating = _ => { }, Closing = _ => { };
        /// <summary>Chamado no comeco de cada execucao, na thread dela.</summary>
        public Action<string> Running = _ => { };
        /// <summary>O que o modelo recebeu.</summary>
        public Action<float[], int[]> Fed = (_, _) => { };
        public int Alive;
        /// <summary>Quao certa e a leitura da primeira letra; 0 = nao le nada.</summary>
        public float Sure;
        /// <summary>Onde o detector ve texto, na entrada dele.</summary>
        public RectI Text;
        private int _created;

        /// <summary>A primeira sessao da placa de video e a geral; as outras, proprias de um formato.</summary>
        public IModelSession Create(bool gpu)
        {
            string name = !gpu ? "cpu" : _created++ == 0 ? "geral" : "propria";
            Creating(name);
            if (FailCreate(name)) throw RuntimeFailure();
            Interlocked.Increment(ref Alive);
            return new Session(this, name);
        }

        private sealed class Session(FakeSessions owner, string name) : IModelSession
        {
            private int[]? _only;

            public T Run<T>(float[] input, int[] shape, OnnxModel.Reader<T> read)
            {
                owner.Running(name);
                owner.Fed(input, shape);
                if (owner.FailRun(name)) throw RuntimeFailure();
                if (name == "propria") Equal(Name(_only ??= shape), Name(shape), "a sessao propria so roda um formato");
                lock (owner.Ran) owner.Ran.Add(name);
                // Saida em branco do tamanho que o leitor (24 passos, o vazio e 3 letras) ou o detector dariam.
                var letters = new float[shape[0] * 24 * 5];
                for (int line = 0; line < shape[0]; line++) letters[line * 24 * 5 + 1] = owner.Sure;
                if (shape[2] == LineImage.Height) return read(letters, new long[] { shape[0], 24, 5 });
                var map = new float[shape[2] * shape[3]];
                for (int y = owner.Text.Y; y < owner.Text.Bottom; y++) map.AsSpan(y * shape[3] + owner.Text.X, owner.Text.W).Fill(1);
                return read(map, new long[] { 1, 1, shape[2], shape[3] });
            }

            public void Dispose()
            {
                owner.Closing(name);
                Interlocked.Decrement(ref owner.Alive);
            }
        }
    }

    /// <summary>Uma falha de verdade do ONNX Runtime (o construtor da excecao nao e publico).</summary>
    internal static OnnxRuntimeException RuntimeFailure()
    {
        try { new InferenceSession("modelo-que-nao-existe.onnx").Dispose(); }
        catch (OnnxRuntimeException ex) { return ex; }
        throw new InvalidOperationException("o ONNX Runtime devia ter recusado o arquivo");
    }

    private static int Run(OnnxModel model, int[] shape) => model.Run(new float[1], shape, (data, dims) => 7);

    /// <summary>Modelo aquecido como no programa, com uma largura pedida vezes bastantes para ganhar sessao propria.</summary>
    private static OnnxModel Wanted(FakeSessions fake, int[] line, Func<long>? freeMb = null)
    {
        var model = new OnnxModel(fake.Create, ComputeDevice.Auto, 2, freeMb ?? (() => Room));
        Run(model, Line(160, 8));
        for (int i = 0; i < ShapePlan.MinUses; i++)
        {
            Assert(!model.OneByOne(line, 1), "ainda sem caminho rapido");
            Run(model, line);
        }
        return model;
    }

    private static void Ask(OnnxModel model, int[] line, int times)
    {
        for (int i = 0; i < times; i++) model.OneByOne(line, 1);
    }

    /// <summary>O motor inteiro com sessoes de mentira (arquivos de modelo vazios) e o relogio na mao do teste.</summary>
    private static void IdleHost()
    {
        var folder = Path.Combine(Path.GetTempPath(), "tt-teste-motor-" + Environment.ProcessId);
        foreach (var name in new[] { "PP-OCRv6_medium_det", "PP-OCRv6_medium_rec" })
        {
            Directory.CreateDirectory(Path.Combine(folder, name));
            File.WriteAllText(Path.Combine(folder, name, "inference.onnx"), "");
            File.WriteAllText(Path.Combine(folder, name, "inference.yml"), "character_dict:\n- a\n- b\n- c\n");
        }
        try
        {
            long now = 0, free = Room;
            // Cada modelo tem a sua fabrica: a primeira sessao e a geral dele.
            var fakes = new List<FakeSessions>();
            SessionFactory Fake(SessionFactory _) { var fake = new FakeSessions(); fakes.Add(fake); return fake.Create; }
            using var host = new OcrHost(() => folder, new DiagnosticsService(Path.Combine(folder, "log")), Fake, () => Volatile.Read(ref now), () => Volatile.Read(ref free));
            var settings = new AppSettings { SourceLanguage = "en", IntervalMs = 100, PauseOnSensitive = true, Profile = PerformanceProfile.Precision };
            var monitor = new MonitorInfo("TESTE", new RectI(0, 0, 640, 480), true, 1.0);
            host.Gate.Wait();
            var (engine, options) = host.Ready(settings, monitor, CancellationToken.None);
            int Own() => fakes[1].Alive - 1;
            void TwoOwn()
            {
                var noise = new PixelBuffer(640, 480);
                foreach (int width in new[] { 140, 300 })
                    for (int i = 0; i < 4; i++)
                    {
                        new Random(width + i).NextBytes(noise.Data);
                        engine.ClearCache();
                        engine.Recognize(noise, new[] { new DetectedBox(new RotatedBox(200, 100, width, 48, 0), 1) }, options);
                    }
                for (int i = 0; i < 6; i++) engine.Tend().Wait();
                Equal(2, Own(), "duas sessoes proprias: " + engine.Sessions);
            }
            void Watch() { host.Watch(); engine.Tend().Wait(); }

            TwoOwn();
            Volatile.Write(ref free, 0);
            now = OcrHost.RestAfterMs * 3L;
            host.Watch();
            host.Gate.Release();
            Watch();
            Equal(2, Own(), "acabou de desligar, e ha memoria: tudo fica pronto para ligar de novo");
            Volatile.Write(ref free, -1);
            Watch();
            Watch();
            Equal(0, Own(), "desligado, e um jogo pediu a memoria");

            Volatile.Write(ref free, Room);
            for (int i = 0; i < 3; i++) engine.Tend().Wait();
            Equal(2, Own(), "de volta");
            now += OcrHost.RestAfterMs;
            for (int i = 0; i < 6; i++) { host.Watch(); engine.Rest().Wait(); }
            Equal(0, Own(), "desligado ha um tempo: devolve mesmo sem ninguem pedir");
            Equal((1, 1), (fakes[0].Alive, fakes[1].Alive), "os modelos continuam carregados");

            for (int i = 0; i < 3; i++) engine.Tend().Wait();
            host.Gate.Wait();
            host.Ready(settings, monitor, CancellationToken.None);
            host.Gate.Release();
            Watch();
            Equal(2, Own(), "ligou por um instante, entre duas olhadas: a conta do tempo desligado recomeca");
            using var paused = new ManualResetEventSlim();
            var live = new LiveTranslator(settings, host, new FakeProvider(), new(10), new TelaTradutor.App.Overlay.WpfTextMeasurer("pt-BR"), new DiagnosticsService(Path.Combine(folder, "log")),
                () => new PixelBuffer(640, 480), monitor) { SensitiveNow = () => "banco" };
            live.Updated += s => { if (s.State == EngineState.Paused) paused.Set(); };
            live.Start();
            try
            {
                Assert(paused.Wait(10_000), "pausado pela janela sensivel");
                Equal(2, Own(), "pausado, com memoria: ficam");
                Volatile.Write(ref free, -1);
                Assert(SpinWait.SpinUntil(() => Own() == 0, 10_000), "pausado, o ciclo tambem devolve a memoria");
            }
            finally { live.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            // Desligada por muito tempo: nem os modelos ficam. Ligar de novo os abre.
            host.Watch();
            Assert(host.Loaded, "ainda agora estava em uso");
            now += OcrHost.CloseAfterMs;
            host.Watch();
            Assert(!host.Loaded, "fechados");
            Equal((0, 0), (fakes[0].Alive, fakes[1].Alive), "nada ficou na placa de video");
            host.Watch();
            host.Preload(settings, monitor, CancellationToken.None);
            Assert(host.Loaded && fakes[2].Alive == 1 && fakes[3].Alive == 1, "e de volta");
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Os modelos das outras escritas so entram na memoria quando uma linha pede, sem segurar a leitura dela.</summary>
    private static void LateScripts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "tt-teste-escritas-" + Environment.ProcessId);
        foreach (var name in new[] { "PP-OCRv6_small_det", "PP-OCRv6_small_rec", "korean_PP-OCRv5_mobile_rec", "eslav_PP-OCRv5_mobile_rec", "arabic_PP-OCRv5_mobile_rec" })
        {
            Directory.CreateDirectory(Path.Combine(folder, name));
            File.WriteAllText(Path.Combine(folder, name, "inference.onnx"), "");
            File.WriteAllText(Path.Combine(folder, name, "inference.yml"), "character_dict:\n- " + (name.StartsWith("korean") ? "가" : "a") + "\n- b\n- c\n");
        }
        try
        {
            var fakes = new List<FakeSessions>();
            using var gate = new ManualResetEventSlim();
            SessionFactory Fake(SessionFactory _)
            {
                // Os dois primeiros sao os de sempre: o detector e o leitor. O leitor nao tem certeza; o coreano, o primeiro das outras escritas nas duas vezes que elas abrem, tem.
                var fake = new FakeSessions { Sure = fakes.Count == 1 ? 0.5f : fakes.Count is 2 or 5 ? 0.95f : 0, Creating = fakes.Count < 2 ? _ => { } : _ => gate.Wait(10_000) };
                lock (fakes) fakes.Add(fake);
                return fake.Create;
            }
            using var engine = new OcrEngine(folder, OcrProfile.Fast, ComputeDevice.Cpu, sessions: Fake);
            var options = LiveTranslator.BuildOptions(new AppSettings(), null);
            engine.Warmup(640, 480, options);
            Equal(2, fakes.Count, "ao abrir, so os de sempre");
            var image = new PixelBuffer(640, 480);
            var boxes = new[] { new DetectedBox(new RotatedBox(200, 100, 140, 48, 0), 1) };
            OcrLine Read() => engine.Consult(image, engine.Recognize(image, boxes, options), options).Single();
            var first = Read();
            Equal(("a", true, true), (first.Text, first.Owes, engine.ExtrasDeferred), "a leitura segue com o que tem, e diz o que ficou devendo");
            gate.Set();
            OcrLine line = first;
            Assert(SpinWait.SpinUntil(() => (line = Read()).Text == "가", 5000), "depois, o coreano responde: " + line.Text);
            Assert(!engine.Recognize(image, boxes, options).Single().Owes, "e a resposta dele fica guardada");
            Assert(!engine.ExtrasDeferred && line.Script == OcrScript.Korean && fakes.Count == 5, "e nada fica devendo");
            engine.Rest().Wait();
            Equal(0, fakes.Skip(2).Sum(f => f.Alive), "desligado ha um tempo, eles saem");

            // Arquivo de modelo faltando: a leitura segue sem ele, sem insistir.
            Directory.Delete(Path.Combine(folder, "arabic_PP-OCRv5_mobile_rec"), true);
            engine.ClearCache();
            Assert(SpinWait.SpinUntil(() => Read().Text.Length > 0 && !engine.ExtrasDeferred, 5000), "nao fica devendo para sempre");
            Equal("가", Read().Text, "e os outros continuam valendo");
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Um jogo ou o navegador ocupa a placa de video: o processador acha o texto, e a leitura nao espera por ela.</summary>
    private static void BusyCard()
    {
        using var free = new ManualResetEventSlim(true);
        var ran = new List<string>();
        SessionFactory Fake(SessionFactory _) => new FakeSessions
        {
            Running = name =>
            {
                lock (ran) ran.Add(name);
                if (name != "cpu") free.Wait(20_000); else Thread.Sleep(40);
            },
        }.Create;
        var folder = Directory.CreateTempSubdirectory("tt-teste-placa-").FullName;
        File.WriteAllText(Path.Combine(folder, "inference.onnx"), "");
        using var detector = new TextDetector(folder, ComputeDevice.Auto, Fake, () => Room, spare: true);
        var (screen, options) = (new PixelBuffer(640, 480), new OcrOptions());
        string Ran(Action act) { lock (ran) ran.Clear(); act(); lock (ran) return string.Join(" ", ran); }
        void Look() => detector.Detect(screen, screen.Bounds, options);
        detector.Warmup(screen, screen.Bounds, options);
        Equal("geral", Ran(Look), "placa livre: so ela");
        Assert(!detector.AnyShape, "faixas de formato fixo, que ficam compilados");

        free.Reset();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Equal("geral cpu", Ran(Look), "ocupada: tem um prazo, e o processador assume");
        Equal("cpu", Ran(Look), "enquanto ela nao volta, so ele");
        Assert(watch.ElapsedMilliseconds < 5000, "sem esperar por ela: " + watch.ElapsedMilliseconds);
        Assert(detector.AnyShape && detector.Tend().IsCompleted && detector.Rest().IsCompleted, "nada mais espera por ela");
        Assert(detector.Work.Runs > 0 && watch.ElapsedMilliseconds < 5000, "nem o diagnostico");

        Thread.Sleep(200);
        free.Set();
        Assert(SpinWait.SpinUntil(() => { Look(); return !detector.AnyShape; }, SparePace.ProbeMs * 3), "livre de novo, ela volta a ser a preferida");
        Equal("geral", Ran(Look), "so ela");
        Directory.Delete(folder, true);
    }

    /// <summary>A caixa de fala vazia de um jogo ja saiu do detector como uma linha de texto enorme, e a fala que vinha depois nela nunca era lida.</summary>
    private static void HugeBoxes()
    {
        var folder = Directory.CreateTempSubdirectory("tt-teste-caixas-").FullName;
        foreach (var name in new[] { "PP-OCRv6_small_det", "PP-OCRv6_small_rec" })
        {
            Directory.CreateDirectory(Path.Combine(folder, name));
            File.WriteAllText(Path.Combine(folder, name, "inference.onnx"), "");
            File.WriteAllText(Path.Combine(folder, name, "inference.yml"), "character_dict:\n- a\n- b\n- c\n");
        }
        var fakes = new List<FakeSessions>();
        SessionFactory Fake(SessionFactory _) { var fake = new FakeSessions(); fakes.Add(fake); return fake.Create; }
        using (var engine = new OcrEngine(folder, OcrProfile.Fast, ComputeDevice.Cpu, sessions: Fake))
        {
            int Found(PixelBuffer screen, RectI text)
            {
                fakes[0].Text = text;
                return engine.Detect(screen, screen.Bounds, new OcrOptions()).Count;
            }
            var game = new PixelBuffer(1280, 704);
            Equal(0, Found(game, new RectI(40, 440, 1200, 210)), "a caixa da fala");
            Equal(1, Found(game, new RectI(70, 560, 600, 34)), "uma fala");
            Equal(1, Found(game, new RectI(100, 200, 1000, 90)), "um grito");
            Equal(1, Found(game, new RectI(600, 40, 40, 600)), "uma coluna em pe");
            Equal(1, Found(new PixelBuffer(640, 128), new RectI(20, 20, 600, 80)), "a foto de uma linha so");
        }
        Directory.Delete(folder, true);
    }

    /// <summary>O leitor leve nao via uma palavra sozinha numa tela lisa: a copia que ele le leva um granulado leve, sempre o mesmo.</summary>
    private static void Grained()
    {
        var folder = Directory.CreateTempSubdirectory("tt-teste-grao-").FullName;
        File.WriteAllText(Path.Combine(folder, "inference.onnx"), "");
        var screen = new PixelBuffer(400, 300);
        screen.Data.AsSpan().Fill(120);
        float[] Fed(bool grain, RectI roi, float scale = 1)
        {
            float[] seen = [];
            using var detector = new TextDetector(folder, ComputeDevice.Cpu, _ => new FakeSessions { Fed = (input, _) => seen = (float[])input.Clone() }.Create, grain: grain);
            detector.Detect(screen, roi, new OcrOptions { DetectScale = scale });
            return seen;
        }
        var plain = Fed(false, screen.Bounds);
        // Papel branco, tela preta e desenho o modelo conhece: ficam como sao.
        foreach (byte level in new byte[] { 0, 18, 240, 255 })
        {
            screen.Data.AsSpan().Fill(level);
            Assert(Fed(true, screen.Bounds).AsSpan().SequenceEqual(Fed(false, screen.Bounds)), $"fundo {level} fica como e");
        }
        for (int i = 0; i < screen.Data.Length; i++) screen.Data[i] = (byte)(100 + i / 4 % 400 * 40 / 32);
        Assert(Fed(true, screen.Bounds).AsSpan().SequenceEqual(Fed(false, screen.Bounds)), "um desenho fica como e");
        // Metade branca: so a metade cinza, e o quadrado do lado dela, levam.
        for (int i = 0; i < screen.Data.Length; i++) screen.Data[i] = (byte)(i / 4 % 400 < 192 ? 120 : 255);
        var (halfGrained, half) = (Fed(true, screen.Bounds), Fed(false, screen.Bounds));
        Assert(halfGrained[10] != half[10] && halfGrained[200] != half[200] && halfGrained.AsSpan(224, 176).SequenceEqual(half.AsSpan(224, 176)), "so em volta do que e liso e cinza");
        screen.Data.AsSpan().Fill(120);
        foreach (float scale in new[] { 1f, 0.5f })
        {
            var grained = Fed(true, screen.Bounds, scale);
            int w = (int)(400 * scale + 31) / 32 * 32, h = (int)(300 * scale + 31) / 32 * 32;
            Equal(3 * w * h, grained.Length, "tamanho da entrada");
            // No primeiro canal, em niveis de 0 a 255: o mesmo tom de antes, com uns 3 niveis de desvio.
            var levels = Enumerable.Range(0, (int)(300 * scale)).SelectMany(y => Enumerable.Range(0, (int)(400 * scale)).Select(x => (grained[y * w + x] - plain[0]) * 0.229 * 255)).ToList();
            double mean = levels.Average(), spread = Math.Sqrt(levels.Average(v => (v - mean) * (v - mean)));
            Assert(Math.Abs(mean) < 0.3 && spread is > 2.7 and < 3.3, $"granulado de {spread:F2} niveis, media {mean:F2}");
            Assert(grained.AsSpan((h - 1) * w, w).IndexOfAnyExcept(0f) < 0, "o preenchimento continua neutro");
            Assert(grained.AsSpan().SequenceEqual(Fed(true, screen.Bounds, scale)), "a mesma tela da sempre a mesma entrada");
        }
        Directory.Delete(folder, true);
    }

    public static void Run()
    {
        Test("motor: o leitor leve recebe a tela com um granulado leve", Grained);
        Test("motor: uma caixa de meia tela nao e uma linha de texto", HugeBoxes);
        Test("motor: a placa de video ocupada nao segura a leitura", BusyCard);
        Test("motor: os modelos das outras escritas so abrem quando uma linha pede", LateScripts);

        Test("sessoes: largura pedida varias vezes ganha sessao propria; uma vez so, nao", () =>
        {
            var plan = new ShapePlan(3);
            Assert(!plan.OneByOne(Line(320), 1), "ainda nao existe sessao propria");
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "um pedido so e acaso");
            Ask(plan, Line(320), 2);
            Ask(plan, Line(480), 5);
            var next = plan.Next(0, Room);
            Equal(ShapePlan.Job.AddOwn, next.Job, "a mais pedida primeiro");
            Equal(480, next.Shape![^1], "largura mais pedida");
            Assert(next.Evict == null, "ha vaga: ninguem sai");
            plan.Added(next.Shape);
            Assert(plan.OneByOne(Line(480), ShapePlan.FewLines), "agora roda na sessao propria, uma linha por vez");
            Assert(!plan.OneByOne(Line(480), ShapePlan.FewLines + 1), "muitas linhas: o lote sai mais barato");
            Equal(320, plan.Next(0, Room).Shape![^1], "a seguinte na mesma calma, sem esperar novos pedidos");
        });

        Test("sessoes: sem vagas (detector) nunca ha sessao propria", () =>
        {
            var plan = new ShapePlan(0);
            for (int i = 0; i < 10; i++) Assert(!plan.OneByOne(Line(320), 1), "sem vaga");
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "nada a criar");
        });

        Test("sessoes: cheio, so troca quando a nova largura e bem mais usada", () =>
        {
            var plan = new ShapePlan(2);
            foreach (int w in new[] { 160, 320 }) { Ask(plan, Line(w), 3); plan.Added(Line(w)); }
            Ask(plan, Line(160), 10);
            Ask(plan, Line(320), 4);
            Ask(plan, Line(640), 9);
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "9 pedidos contra 7 usos da menos usada: nao compensa trocar");
            Ask(plan, Line(640), 9);
            var next = plan.Next(0, Room);
            Equal(ShapePlan.Job.AddOwn, next.Job, "18 pedidos contra 7 usos: troca");
            Equal(640, next.Shape![^1], "entra a mais pedida");
            Equal(320, next.Evict![^1], "sai a menos usada");
        });

        Test("sessoes: a sessao geral passa a guardar o formato lento mais usado", () =>
        {
            var plan = new ShapePlan(0);
            Assert(!plan.RanGeneral(Band(1920, 256), 0), "o primeiro formato e o que a sessao guarda");
            Assert(plan.RanGeneral(Band(1280, 256), 0), "outro formato roda devagar");
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "uma vez so nao troca nada");
            for (int i = 0; i < 7; i++) plan.RanGeneral(Band(1280, 256), 0);
            for (int i = 0; i < 5; i++) plan.RanGeneral(Band(1280, 736), 0);
            var next = plan.Next(0, Room);
            Equal(ShapePlan.Job.Reseat, next.Job, "janela menor que o monitor: a faixa dela vira o formato guardado");
            Equal(256, next.Shape![^2], "o mais usado dos dois");
            plan.Reseated(next.Shape!);
            Assert(!plan.RanGeneral(Band(1280, 256), 0), "agora e o caminho rapido");
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "o segundo colocado nao toma o lugar logo em seguida");

            for (int i = 0; i < 12; i++) plan.RanGeneral(Band(1280, 736), 0);
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "17 contra 9: nao fica trocando a toda hora");
            for (int i = 0; i < 2; i++) plan.RanGeneral(Band(1280, 736), 0);
            Equal(736, plan.Next(0, Room).Shape![^2], "19 contra 9: o habito mudou");
        });

        Test("sessoes: onde ha sessoes proprias o lote da sessao geral e a metade", () =>
        {
            foreach (var (width, whole, half) in new[] { (160, 16, 16), (320, 16, 8), (480, 10, 5), (640, 8, 4), (960, 5, 2), (1280, 4, 2), (1920, 2, 1), (3200, 1, 1) })
            {
                Equal(whole, TextRecognizer.BatchSize(width, pooled: false), $"lote de sempre na largura {width}");
                Equal(half, TextRecognizer.BatchSize(width, pooled: true), $"metade na largura {width}");
            }
            var fake = new FakeSessions();
            using var model = new OnnxModel(fake.Create, ComputeDevice.Auto, 2, () => Room);
            Assert(model.Pooled, "placa de video e vagas");
            using var detector = new OnnxModel(fake.Create, ComputeDevice.Auto, 0, () => Room);
            Assert(!detector.Pooled, "sem vagas (detector) nada muda");
            using var cpu = new OnnxModel(fake.Create, ComputeDevice.Cpu, 2, () => Room);
            Assert(!cpu.Pooled, "na CPU nada muda");
        });

        Test("sessoes: lote grande na sessao geral e devolvido depois de um tempo de calma", () =>
        {
            var plan = new ShapePlan(2);
            plan.RanGeneral(Line(160, 8), 0);
            for (int i = 0; i < 5; i++) plan.RanGeneral(Line(320, 4), 1000);
            Equal(ShapePlan.Job.None, plan.Next(900_000, Room).Job, "do tamanho de costume nao ha o que devolver; e lote nao vira o formato guardado");
            plan.RanGeneral(Line(320, 16), 2000);
            Equal(ShapePlan.Job.None, plan.Next(2000 + ShapePlan.TrimAfterMs - 1, Room).Job, "cedo demais: pode vir outra pagina");
            plan.RanGeneral(Line(640, 8), 4000);
            Equal(ShapePlan.Job.None, plan.Next(2000 + ShapePlan.TrimAfterMs, Room).Job, "veio outra: o prazo recomeca");
            var next = plan.Next(4000 + ShapePlan.TrimAfterMs, Room);
            Equal(ShapePlan.Job.Reseat, next.Job, "a reserva do lote grande nao encolhe sozinha");
            Equal("8x3x48x160", Name(next.Shape), "mesmo formato guardado");
            plan.Reseated(next.Shape!);
            Equal(ShapePlan.Job.None, plan.Next(900_000, Room).Job, "devolvida");

            var detector = new ShapePlan(0);
            detector.RanGeneral(Band(1920, 256), 0);
            detector.RanGeneral(Band(1920, 1088), 0);
            Equal(ShapePlan.Job.None, detector.Next(900_000, Room).Job, "sem sessoes proprias a reserva fica como sempre foi");
        });

        Test("sessoes: formato guardado de uma linha serve poucas linhas uma a uma; falha nao se repete", () =>
        {
            var plan = new ShapePlan(1);
            plan.RanGeneral(Line(160, 8), 0);
            for (int i = 0; i < 4; i++) { plan.OneByOne(Line(320), 2); plan.RanGeneral(Line(320, 2), 0); }
            Equal(ShapePlan.Job.AddOwn, plan.Next(0, Room).Job, "primeiro a sessao propria");
            plan.Added(Line(320));
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "os lotes dessa largura nao pedem a troca do formato guardado");
            for (int i = 0; i < 4; i++) { Assert(!plan.OneByOne(Line(640), 1), "sem vaga"); plan.RanGeneral(Line(640), 0); }
            var next = plan.Next(0, Room);
            Equal(ShapePlan.Job.Reseat, next.Job, "sem vaga, a largura seguinte fica com a sessao geral");
            Equal("1x3x48x640", Name(next.Shape), "uma linha dessa largura");
            plan.Reseated(next.Shape!);
            Assert(plan.OneByOne(Line(640), ShapePlan.FewLines), "poucas linhas: uma a uma pelo formato guardado");
            Assert(!plan.OneByOne(Line(640), ShapePlan.FewLines + 1), "muitas: o lote sai mais barato");
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "quem ja tem caminho rapido nao pede sessao propria");

            plan.Failed(Line(320), 0);
            Assert(!plan.OneByOne(Line(320), 1), "a sessao que falhou sai");
            Equal(ShapePlan.Job.None, plan.Next(0, Room).Job, "e nao se tenta de novo");
            Assert(plan.Describe().Contains("1 sem caminho rápido por falha"), plan.Describe());

            var wide = new ShapePlan(2);
            wide.RanGeneral(Line(160, 8), 0);
            for (int i = 0; i < 5; i++) { Assert(!wide.OneByOne(Line(1920), 1, mayOwn: false), "sem caminho rapido"); wide.RanGeneral(Line(1920), 0); }
            var seat = wide.Next(0, Room);
            Equal(ShapePlan.Job.Reseat, seat.Job, "linha larga demais para sessao propria: so pode ficar com a sessao geral");
            Equal("1x3x48x1920", Name(seat.Shape), "uma linha dessa largura");
        });

        Test("sessoes: formato que falhou volta a ser tentado depois de um tempo, cada vez maior", () =>
        {
            var plan = new ShapePlan(1);
            plan.RanGeneral(Line(160, 8), 0);
            Ask(plan, Line(320), 5);
            long now = 0;
            foreach (int wait in new[] { 1, 2, 4 })
            {
                Equal(ShapePlan.Job.AddOwn, plan.Next(now, Room).Job, "tenta");
                plan.Failed(Line(320), now);
                Ask(plan, Line(320), 5);
                now += wait * ShapePlan.RetryAfterMs;
                Equal(ShapePlan.Job.None, plan.Next(now - 1, Room).Job, $"ainda nao, espera {wait}");
            }
            var next = plan.Next(now, Room);
            Equal(ShapePlan.Job.AddOwn, next.Job, "depois da ultima espera");
            plan.Added(next.Shape!);
            Assert(plan.OneByOne(Line(320), 1), "deu certo: tem caminho rapido");
            Assert(!plan.Describe().Contains("falha"), plan.Describe());
        });

        Test("sessoes: a folga de memoria de video e a menor das duas medidas", () =>
        {
            const long Mb = 1 << 20;
            Equal(700L, VideoMemory.Slack(700 * Mb, 6000 * Mb), "o orcamento deste programa manda");
            Equal(300L - VideoMemory.KeepFreeMb, VideoMemory.Slack(6000 * Mb, 300 * Mb), "a placa cheia por outro programa manda");
            Assert(VideoMemory.Slack(6000 * Mb, 100 * Mb) < 0, "quase nada livre: devolve o que tem a mais");
            Equal(700L, VideoMemory.Slack(700 * Mb, null), "sem a medida de verdade fica o orcamento");
        });

        Test("sessoes: sem folga de memoria de video nada e criado; passou do orcamento, encolhe", () =>
        {
            var plan = new ShapePlan(3);
            plan.RanGeneral(Line(160, 8), 0);
            Ask(plan, Line(320), 5);
            for (int i = 0; i < 5; i++) plan.RanGeneral(Line(640), 0);
            Equal(ShapePlan.Job.None, plan.Next(0, ShapePlan.NeedMb(Line(320)) - 1).Job, "pouca folga: nem sessao propria nem outro formato guardado");
            Equal(ShapePlan.Job.None, plan.Next(0, -500).Job, "nada a devolver");
            Equal(320, plan.Next(0, ShapePlan.NeedMb(Line(320))).Shape![^1], "com folga, cria");

            plan.Added(Line(320));
            Ask(plan, Line(480), 9);
            plan.Added(Line(480));
            Equal(ShapePlan.Job.None, plan.Next(0, 0).Job, "folga curta nao derruba o que ja existe");
            var next = plan.Next(0, -1);
            Equal(ShapePlan.Job.Drop, next.Job, "um jogo pediu a memoria");
            Equal(320, next.Evict![^1], "sai a menos usada");

            long free = Room;
            var fake = new FakeSessions();
            using var model = Wanted(fake, Line(320), () => free);
            model.Tend().Wait();
            Equal(2, fake.Alive, "geral e uma propria");
            free = -1;
            model.Tend().Wait();
            Equal(1, fake.Alive, "a propria devolveu a memoria");
            Equal(7, Run(model, Line(320)), "a leitura continua");
            Equal("geral", fake.Ran[^1], "pela sessao geral");
            Equal(Task.CompletedTask, model.Tend(), "nada mais a devolver");
        });

        Test("sessoes: a folga pedida cresce com o formato; a tela inteira do detector nao cabe na de uma faixa", () =>
        {
            // Memoria de video medida de cada sessao, nos modelos medios.
            foreach (var (shape, mb) in new[] { (Line(160), 91), (Line(960), 153), (Line(3200), 236), (Line(160, 8), 155), (Line(320, 8), 224), (Band(1920, 256), 369), (Band(1920, 512), 670), (Band(1920, 1088), 1272) })
                Assert(ShapePlan.CostMb(shape) >= mb && ShapePlan.CostMb(shape) <= mb + 150, $"{Name(shape)}: conta {ShapePlan.CostMb(shape)} MB, medido {mb}");

            var plan = new ShapePlan(0);
            plan.RanGeneral(Band(1920, 256), 0);
            for (int i = 0; i < 6; i++) plan.RanGeneral(Band(1920, 1088), 0);
            Equal(ShapePlan.Job.None, plan.Next(0, 1100).Job, "1100 MB livres: a nova, de uns 1270, passaria do orcamento com a velha ainda viva");
            Equal(ShapePlan.Job.None, plan.Next(0, ShapePlan.ReserveMb + 1272).Job, "nem sem sobrar a folga do jogo");
            Equal(ShapePlan.Job.Reseat, plan.Next(0, Room).Job, "com espaco, sim");
        });

        Test("sessoes: devolver a reserva do lote grande tambem respeita o orcamento", () =>
        {
            var plan = new ShapePlan(2);
            plan.RanGeneral(Line(160, 8), 0);
            plan.RanGeneral(Line(320, 16), 0);
            int cost = ShapePlan.CostMb(Line(160, 8));
            foreach (long free in new[] { -500, -1, 0, cost - 1 }) Equal(ShapePlan.Job.None, plan.Next(ShapePlan.TrimAfterMs, free).Job, $"{free} MB: a nova nao cabe");
            Equal(ShapePlan.Job.Reseat, plan.Next(ShapePlan.TrimAfterMs, cost).Job, "cabe: termina com mais folga do que comecou");
        });

        Test("sessoes: com o orcamento cortado para 3,2 GB o programa sozinho ainda cria as tres", () =>
        {
            // Medido: os modelos aquecidos em 1920x1080 ocupam 1443 MB.
            long free = 3200 - 1443;
            var plan = new ShapePlan(3);
            plan.RanGeneral(Line(160, 8), 0);
            foreach (int w in new[] { 160, 320, 960 })
            {
                Ask(plan, Line(w), 5);
                var next = plan.Next(0, free);
                Equal(ShapePlan.Job.AddOwn, next.Job, $"largura {w} com {free} MB de folga");
                plan.Added(next.Shape!);
                free -= ShapePlan.CostMb(next.Shape!);
            }
        });

        Test("modelo: faltou memoria com a tela mudando -> encolhe uma por vez, e volta sozinho quando sobra", () =>
        {
            long free = Room;
            var fake = new FakeSessions();
            using var model = Wanted(fake, Line(320), () => free);
            model.Tend().Wait();
            Ask(model, Line(480), 5);
            model.Tend().Wait();
            Equal(3, fake.Alive, "geral e duas proprias");
            Equal(Task.CompletedTask, model.Shrink(), "com folga nada sai");
            free = -1;
            model.Shrink().Wait();
            Equal(2, fake.Alive, "sai uma");
            Assert(!model.OneByOne(Line(320), 1) && model.OneByOne(Line(480), 1), "a menos usada");
            model.Shrink().Wait();
            Equal(1, fake.Alive, "e depois a outra");
            Equal(Task.CompletedTask, model.Shrink(), "nada mais a devolver");
            free = Room;
            Equal(Task.CompletedTask, model.Shrink(), "encolher nunca cria");
            model.Tend().Wait();
            model.Tend().Wait();
            Assert(model.OneByOne(Line(320), 1) && model.OneByOne(Line(480), 1), "a folga voltou: as duas tambem, sem esperar novos pedidos");
        });

        Test("modelo: desligado ha um tempo devolve as proprias e a reserva dos lotes grandes", () =>
        {
            var fake = new FakeSessions();
            int general = 0;
            using var model = Wanted(fake, Line(320));
            model.Tend().Wait();
            Run(model, Line(320, 16));
            fake.Closing = name => { if (name == "geral") general++; };
            model.Rest().Wait();
            Equal((1, 0), (fake.Alive, general), "primeiro a propria");
            model.Rest().Wait();
            Equal((1, 1), (fake.Alive, general), "depois a geral e recriada, sem a reserva");
            Equal(Task.CompletedTask, model.Rest(), "e acabou");
            Equal("geral 8x160x48", model.Sessions, "o mesmo formato guardado");
        });

        Test("modelo: desligado ha um tempo, a tela cheia guardada pelo detector tambem e devolvida", () =>
        {
            var fake = new FakeSessions();
            using var model = new OnnxModel(fake.Create, ComputeDevice.Auto, 0, () => Room);
            int[] band = Band(1920, 256), screen = Band(1920, 1088);
            Run(model, band);
            for (int i = 0; i < 4; i++) Run(model, screen);
            model.Tend().Wait();
            Equal("geral 1x1920x1088", model.Sessions, "a tela cheia, mais lida, tomou o lugar da faixa");
            fake.FailCreate = _ => true;
            model.Rest().Wait();
            Equal(Task.CompletedTask, model.Rest(), "falhou: nao fica tentando a cada olhada");
            Equal("geral 1x1920x1088; 1 sem caminho rápido por falha", model.Sessions, "e a de antes continua servindo");

            var plan = new ShapePlan(0);
            void Read(int[] shape, int times) { for (int i = 0; i < times; i++) plan.RanGeneral(shape, 0); }
            Read(band, 1);
            Read(screen, 4);
            plan.Reseated(plan.Next(0, Room).Shape!);
            Read(screen, 20);
            Equal(ShapePlan.Job.None, plan.Rest(0, ShapePlan.CostMb(band) - 1).Job, "a nova nao cabe");
            var rest = plan.Rest(0, ShapePlan.CostMb(band));
            Equal((ShapePlan.Job.Reseat, Name(band)), (rest.Job, Name(rest.Shape!)), "volta ao formato pequeno do aquecimento");
            plan.Reseated(rest.Shape!);
            Assert(!plan.HasSpare, "e acabou");
            Read(screen, 3);
            Equal(Name(screen), Name(plan.Next(0, Room).Shape!), "ligado de novo, a tela cheia retoma o lugar como da primeira vez");
        });

        Test("modelo: ler e fechar com uma sessao sendo criada", () =>
        {
            var fake = new FakeSessions();
            using ManualResetEventSlim entered = new(), go = new();
            var model = Wanted(fake, Line(320));
            fake.Creating = name => { entered.Set(); go.Wait(); };
            var tending = model.Tend();
            Assert(entered.Wait(5000), "a criacao comecou");
            Equal(7, Run(model, Line(320)), "a leitura nao espera a sessao nova");
            Equal(tending, model.Tend(), "uma arrumacao por vez");
            int ran = fake.Ran.Count;
            var closing = Task.Run(model.Dispose);
            Assert(!closing.Wait(200), "fechar espera quem esta criando");
            go.Set();
            Assert(closing.Wait(5000) && tending.IsCompleted, "e termina junto");
            Equal(0, fake.Alive, "nenhuma sessao sobra");
            Equal(ran, fake.Ran.Count, "fechando, a nova nem roda");
        });

        Test("modelo: desmontar uma sessao que saiu nao segura a leitura", () =>
        {
            long free = Room;
            var fake = new FakeSessions();
            using ManualResetEventSlim entered = new(), go = new();
            using var model = Wanted(fake, Line(320), () => free);
            model.Tend().Wait();
            void WhileClosing(Func<Task> arrange, string what)
            {
                entered.Reset();
                go.Reset();
                fake.Closing = _ => { entered.Set(); go.Wait(); };
                var job = arrange();
                try
                {
                    Assert(entered.Wait(5000), what + ": comecou a desmontar");
                    Assert(Task.Run(() => Run(model, Line(160, 8))).Wait(5000), what + ": a leitura ficou presa");
                }
                finally
                {
                    fake.Closing = _ => { };
                    go.Set();
                }
                job.Wait();
            }
            free = -1;
            WhileClosing(model.Shrink, "sessao propria");
            free = Room;
            Run(model, Line(320, 16));
            WhileClosing(model.Rest, "sessao geral trocada");
        });

        Test("memoria de video: medida que ficou velha nao vale", () =>
        {
            VideoMemory.MeasureSlackMb();
            VideoMemory.Outdated();
            Equal(0L, VideoMemory.SlackMb(), "sem medida nova nao se cria nem se devolve nada");
            long real = VideoMemory.MeasureSlackMb();
            VideoMemory.Outdated();
            Assert(real == 0 || SpinWait.SpinUntil(() => VideoMemory.SlackMb() != 0, 10_000), "a medida seguinte vem sozinha");
        });

        Test("motor: com a traducao desligada ou pausada a memoria e devolvida", IdleHost);

        Test("modelo: criar a sessao propria falha -> segue na sessao geral, ainda na placa de video", () =>
        {
            var fake = new FakeSessions { FailCreate = name => name == "propria" };
            using var model = Wanted(fake, Line(320));
            model.Tend().Wait();
            Assert(model.UsingGpu && model.GpuFailure == null, "a placa de video continua em uso");
            Assert(!model.OneByOne(Line(320), 1), "sem sessao propria");
            Equal(7, Run(model, Line(320)), "a leitura sai");
            Equal("geral", fake.Ran[^1], "pela sessao geral");
            Equal(Task.CompletedTask, model.Tend(), "nao tenta de novo a cada passo");
            Equal(1, fake.Alive, "nenhuma sessao pela metade");
        });

        Test("modelo: a sessao propria falha ao rodar -> sai de cena e a mesma leitura sai pela geral", () =>
        {
            var fake = new FakeSessions();
            using var model = Wanted(fake, Line(320));
            Equal(1, fake.Alive, "nenhuma sessao e criada durante as leituras");
            model.Tend().Wait();
            Assert(model.OneByOne(Line(320), 1), "sessao propria criada com a tela calma");
            Run(model, Line(320));
            Equal("propria", fake.Ran[^1], "roda nela");
            Equal(ShapePlan.MinUses, model.Work.SlowRuns, "so as de antes foram lentas");

            fake.FailRun = name => name == "propria";
            Equal(7, Run(model, Line(320)), "a leitura nao se perde");
            Equal("geral", fake.Ran[^1], "saiu pela sessao geral");
            Assert(model.UsingGpu && model.GpuFailure == null, "sem cair para a CPU");
            Assert(!model.OneByOne(Line(320), 1), "o formato nao tem mais sessao propria");
            Equal(1, fake.Alive, "a que falhou foi descartada");
        });

        Test("modelo: a sessao geral falha -> tudo passa para a CPU, como antes", () =>
        {
            var fake = new FakeSessions();
            using var model = Wanted(fake, Line(320));
            model.Tend().Wait();
            Equal(2, fake.Alive, "geral e uma propria");
            fake.FailRun = name => name == "geral";
            Equal(7, Run(model, Line(480)), "a leitura sai mesmo assim");
            Equal("cpu", fake.Ran[^1], "pela CPU");
            Assert(!model.UsingGpu && model.GpuFailure != null, "a falha fica registrada");
            Equal(1, fake.Alive, "as sessoes da placa de video foram descartadas");
            Assert(!model.OneByOne(Line(320), 1), "na CPU nao ha sessoes proprias");
            Equal(Task.CompletedTask, model.Tend(), "nem o que arrumar");
            Run(model, Line(320));
            Equal("cpu", fake.Ran[^1], "tudo na CPU dali em diante");
            Equal("CPU", model.Sessions, "diagnostico");

            var none = new FakeSessions { FailCreate = name => name == "geral" };
            using var cpu = new OnnxModel(none.Create, ComputeDevice.Auto, 2, () => Room);
            Assert(!cpu.UsingGpu && cpu.GpuFailure != null, "sem placa de video ja comeca na CPU");
        });

        Test("modelo: a sessao geral e recriada no formato mais usado, fora da leitura", () =>
        {
            var fake = new FakeSessions();
            using var model = new OnnxModel(fake.Create, ComputeDevice.Auto, 0, () => Room);
            Run(model, Band(1920, 256));
            for (int i = 0; i < 4; i++) Run(model, Band(1280, 256));
            Equal(4, model.Work.SlowRuns, "janela menor que o monitor: toda deteccao fora do formato guardado");
            model.Tend().Wait();
            Run(model, Band(1280, 256));
            Equal(4, model.Work.SlowRuns, "depois da calma, caminho rapido");
            Equal("geral 1x1280x256", model.Sessions, "diagnostico");
            Equal(1, fake.Alive, "a sessao antiga foi descartada");
        });

        Test("diagnostico: espera da traducao pronta e pedido depois de uma pausa", () =>
        {
            var timing = new TranslationTiming();
            Assert(timing.Take() == null, "nada chegou");
            Assert(!timing.Arrived(300, 1_000), "o primeiro pedido nao vem depois de pausa nenhuma");
            Assert(!timing.Arrived(200, 1_500), "em seguida");
            Equal(1_000L, timing.Take(), "vale a mais antiga das que esperam");
            Assert(timing.Take() == null, "ja aplicadas");
            Assert(!timing.Arrived(500, 1_500 + TranslationTiming.IdleMs + 500), "saiu com um minuto exato");
            Assert(timing.Arrived(500, 200_000), "saiu depois de mais de um minuto parado");
        });

        Test("diagnostico: etapas divididas e contadores no relatorio", () =>
        {
            var d = new DiagnosticsService(Path.Combine(Path.GetTempPath(), "tt-teste-velocidade"));
            d.Record(Stage.Recognize, 30);
            d.Record(Stage.RecognizePrepare, 1);
            d.Record(Stage.RecognizeRun, 25);
            d.Record(Stage.RecognizeDecode, 4);
            d.Record(Stage.FrameAge, 12);
            d.Count(Counter.LinesRead, 3);
            d.Count(Counter.CacheHits, 9);
            d.Count(Counter.DetectRuns, 5);
            d.Count(Counter.RecognizeRuns, 4);
            d.Count(Counter.RecognizeSlowRuns, 1);
            d.Note("Formatos prontos", "detector: geral 1x1280x256");
            var report = d.Report();
            foreach (var expected in new[]
            {
                "Idade do quadro capturado", "  rodar o modelo", "  ler a saída", "3 lidas pelo modelo, 9 reaproveitadas (75%)",
                "Detector: 5 execuções, 0 fora dos formatos prontos (0%)", "Reconhecedor: 4 execuções, 1 fora dos formatos prontos (25%)",
                "Formatos prontos: detector: geral 1x1280x256", "Coletas de memória de geração 2: ",
            })
                Assert(report.Contains(expected), $"faltou \"{expected}\" no relatorio:\n{report}");
            Equal(9L, d.Counted(Counter.CacheHits), "contador");

            var a = new ModelWork(1, 20, 3, 4, 1);
            var b = new ModelWork(2, 50, 5, 9, 1);
            Equal(new ModelWork(1, 30, 2, 5, 0), b - a, "trabalho de uma leitura = diferenca dos acumulados");
            Equal(new ModelWork(3, 70, 8, 13, 2), a + b, "soma dos modelos");
        });
    }
}
