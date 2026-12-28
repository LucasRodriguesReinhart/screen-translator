using Microsoft.ML.OnnxRuntime;
using TelaTradutor.Core;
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
        public int Alive;
        private int _created;

        /// <summary>A primeira sessao da placa de video e a geral; as outras, proprias de um formato.</summary>
        public IModelSession Create(bool gpu)
        {
            string name = !gpu ? "cpu" : _created++ == 0 ? "geral" : "propria";
            if (FailCreate(name)) throw RuntimeFailure();
            Alive++;
            return new Session(this, name);
        }

        private sealed class Session(FakeSessions owner, string name) : IModelSession
        {
            private int[]? _only;

            public T Run<T>(float[] input, int[] shape, OnnxModel.Reader<T> read)
            {
                if (owner.FailRun(name)) throw RuntimeFailure();
                if (name == "propria") Equal(Name(_only ??= shape), Name(shape), "a sessao propria so roda um formato");
                owner.Ran.Add(name);
                return read(new float[] { 1 }, new long[] { 1 });
            }

            public void Dispose() => owner.Alive--;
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

    public static void Run()
    {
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
            Equal(ShapePlan.Job.None, plan.Next(0, ShapePlan.ReserveMb - 1).Job, "pouca folga: nem sessao propria nem outro formato guardado");
            Equal(ShapePlan.Job.None, plan.Next(0, -500).Job, "nada a devolver");
            Equal(320, plan.Next(0, ShapePlan.ReserveMb).Shape![^1], "com folga, cria");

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
