using System.Diagnostics;
using System.Drawing;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Cenarios do ritmo do ciclo: quando ele acorda, o que mostra antes de ler e o que nao o acorda.</summary>
public static partial class Offline
{
    /// <summary>Tradutor que segura a resposta dos textos marcados ate o teste soltar.</summary>
    private sealed class HeldProvider(Func<string, bool> held) : ITranslationProvider
    {
        private TaskCompletionSource? _gate;
        public string Name => "Segura";
        public int MaxItems => 10;
        public int MaxChars => 1000;
        public bool Waiting => Volatile.Read(ref _gate) != null;

        public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
        {
            if (texts.Any(held))
            {
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref _gate, gate);
                await gate.Task.WaitAsync(ct);
            }
            return texts.Select(t => new TranslationResult("pt:" + t, "xx")).ToList();
        }

        public void Release() => Interlocked.Exchange(ref _gate, null)!.SetResult();
    }

    private static PixelBuffer SpeechFrame(string speech, int motion = -1)
    {
        return Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(18, 24, 38));
            Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
            using var disc = new SolidBrush(Color.FromArgb(60, 90, 140));
            if (motion >= 0) for (int i = 0; i < 4; i++) g.FillEllipse(disc, (motion * 23 + i * 310) % 1230, 500 + i * 10, 50, 50);
            Text(g, speech, 30, Color.White, 330, 600, "Consolas");
        });
    }

    /// <summary>
    /// Tres quadros: a fala nova, um clarao que so existe no fim da leitura dela, e a mesma fala. O clarao tira a fala
    /// (nada atrasado e exibido) e nunca chega a ser comparado: ela tem de ser lida outra vez assim mesmo.
    /// </summary>
    private static void Flash()
    {
        var quiet = SpeechFrame("Door 11 is open now");
        foreach (var (what, flash) in new[] { ("clarao", SpeechFrame("")), ("outra fala por um instante", SpeechFrame("Where did you hide the map?")), ("sem piscar", null) })
        {
            var speech = SpeechFrame("Door 12 is open now");
            // 0 = tela de antes; 1 = a fala apareceu; 2 = o quadro capturado no fim da leitura dela.
            int phase = 0;
            using var run = new Session(quiet, screen: () =>
            {
                if (Volatile.Read(ref phase) == 0) return quiet;
                return Interlocked.Increment(ref phase) == 3 && flash != null ? flash : speech;
            });
            run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 11")) && s.Pending == 0, 60000, "primeira fala");
            Interlocked.Exchange(ref phase, 1);
            run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 12")), 5000, $"a fala, com {what}");
            Thread.Sleep(500);
            var last = run.Latest;
            Assert(last.Captions.Any(c => c.Text.Contains("Door 12")), what + ": a fala continua na tela");
            Assert(!last.Captions.Any(c => c.Text.Contains("Door 11") || c.Text.Contains("hide")), what + ": nada do que ja saiu");
            Console.WriteLine($"   {what}: a fala voltou");
        }
    }

    private static void LateTitle()
    {
        var game = SpeechFrame("Door 11 is open now");
        var secret = SpeechFrame("My secret account number");
        var provider = new HeldProvider(t => t.Contains("secret"));
        int phase = 0;
        // O titulo muda junto com o quadro capturado no fim da leitura da tela nova.
        using var run = new Session(game, provider, screen: () =>
        {
            if (Volatile.Read(ref phase) == 0) return game;
            Interlocked.Increment(ref phase);
            return secret;
        }, sensitive: () => Volatile.Read(ref phase) >= 3 ? "título contém \"senha\"" : null);
        run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 11")), 60000, "primeira fala");
        Interlocked.Exchange(ref phase, 1);
        run.Wait(s => s.State == EngineState.Paused, 10000, "a pausa");
        Thread.Sleep(300);
        Assert(!provider.Waiting, "o texto da janela sensivel foi ao tradutor");
        lock (run.History) Assert(!run.History.Any(s => s.Regions.Any(r => r.Original.Contains("secret"))), "e nem aparece no historico da tela");
    }

    private static void NewResolution()
    {
        var small = new MonitorInfo("TESTE", new RectI(0, 0, 1280, 720), true, 1.0);
        var large = small with { Bounds = new RectI(0, 0, 1920, 1080) };
        var now = small;
        using var run = new Session(SpeechFrame("Door 11 is open now"), monitorNow: () => Volatile.Read(ref now));
        run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 11")), 60000, "primeira fala");
        run.Frame = Draw(1920, 1080, g =>
        {
            g.Clear(Color.FromArgb(18, 24, 38));
            Text(g, "Door 12 is open now", 36, Color.White, 1200, 950, "Consolas");
        });
        Volatile.Write(ref now, large);
        var after = run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 12")), 10000, "a fala abaixo da altura antiga");
        Equal(large, after.Monitor, "o monitor que a camada na tela segue");
        Assert(!after.Captions.Any(c => c.Text.Contains("Door 11")), "nada da resolucao antiga");
        run.Frame = SpeechFrame("Door 13 is open now");
        Volatile.Write(ref now, small);
        after = run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 13")), 10000, "de volta a resolucao menor");
        Equal(small, after.Monitor, "monitor da volta");
    }

    /// <summary>Sessoes de verdade que falham quando mandado, como uma placa de video que reinicia ou fica sem memoria.</summary>
    private sealed class FaultySessions
    {
        /// <summary>Execucoes na placa que ainda vao falhar, e se ela recusa sessoes novas.</summary>
        public int FailRuns;
        public volatile bool FailOpen;

        public SessionFactory Wrap(SessionFactory real) => gpu =>
        {
            if (gpu && FailOpen) throw SpeedTests.RuntimeFailure();
            return new Faulty(this, real(gpu), gpu);
        };

        private sealed class Faulty(FaultySessions owner, IModelSession inner, bool gpu) : IModelSession
        {
            public T Run<T>(float[] input, int[] shape, OnnxModel.Reader<T> read)
            {
                if (gpu && Volatile.Read(ref owner.FailRuns) > 0)
                {
                    Interlocked.Decrement(ref owner.FailRuns);
                    throw SpeedTests.RuntimeFailure();
                }
                return inner.Run(input, shape, read);
            }

            public void Dispose() => inner.Dispose();
        }
    }

    private static void GpuFalls()
    {
        using (var probe = new OcrEngine(Path.Combine(_root, "models"), OcrProfile.Fast, ComputeDevice.Auto))
            if (!probe.UsingGpu) { Console.WriteLine("   sem placa de video: nao da para medir"); return; }
        var faulty = new FaultySessions();
        long skipped = 0;
        using var host = new OcrHost(() => Path.Combine(_root, "models"), _diagnostics, faulty.Wrap, () => Environment.TickCount64 + Volatile.Read(ref skipped));
        using var run = new Session(SpeechFrame("Door 11 is open now"), host: host);
        int door = 11;
        void Next(string what, bool onCpu)
        {
            string key = $"Door {++door}";
            var watch = Stopwatch.StartNew();
            run.Frame = SpeechFrame(key + " is open now");
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(key)), 30000, what);
            Console.WriteLine($"   {what}: legenda em {watch.ElapsedMilliseconds} ms");
            run.Wait(s => s.ReadingOnCpu == onCpu, 30000, what + (onCpu ? ": aviso de leitura no processador" : ": de volta a placa"));
        }

        run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 11")) && !s.ReadingOnCpu, 60000, "primeira fala");
        Interlocked.Exchange(ref faulty.FailRuns, 1);
        Next("falha de uma vez so (driver que reiniciou)", onCpu: false);
        faulty.FailOpen = true;
        Interlocked.Exchange(ref faulty.FailRuns, 1);
        Next("falha que continua", onCpu: true);
        Next("a fala seguinte, no processador", onCpu: true);
        faulty.FailOpen = false;
        Interlocked.Add(ref skipped, 20 * 60_000);
        run.Wait(s => !s.ReadingOnCpu, 60000, "a placa tentada de novo sozinha");
        Next("depois de voltar", onCpu: false);
        Equal(0, Volatile.Read(ref faulty.FailRuns), "falhas que sobraram");
    }

    private static long Ms(long since) => (long)Stopwatch.GetElapsedTime(since).TotalMilliseconds;

    /// <summary>
    /// A espera que mais se sente: tela parada, a fala aparece. Doze falas, cada uma 25 ms mais tarde
    /// em relacao ao relogio do ciclo, para cobrir o intervalo de 300 ms inteiro; com e sem o aviso
    /// de quadro novo, na mesma hora.
    /// </summary>
    private static void QuietThenSpeech()
    {
        var frames = Enumerable.Range(10, 13).Select(n => SpeechFrame($"Door {n} is open now")).ToList();
        (List<double> Delay, List<double> Extra) Measure(bool waits)
        {
            using var run = new Session(frames[0], interval: 300, likeDxgi: true, waits: waits);
            run.Wait(s => s.Displayed >= 2 && s.Pending == 0, 60000, "primeira tela");
            var (delays, extras) = (new List<double>(), new List<double>());
            for (int i = 1; i < frames.Count; i++)
            {
                string key = $"Door {10 + i} ";
                using var seen = new ManualResetEventSlim();
                double read = 0;
                long shown = 0;
                run.Published = s =>
                {
                    if (seen.IsSet || !s.Captions.Any(c => c.Text.Contains(key))) return;
                    shown = Stopwatch.GetTimestamp();
                    read = _diagnostics.Stats(Stage.Detect)!.Last + _diagnostics.Stats(Stage.Recognize)!.Last;
                    seen.Set();
                };
                Thread.Sleep(600 + i * 25);
                long start = Stopwatch.GetTimestamp();
                run.Frame = frames[i];
                Assert(seen.Wait(5000), "a fala nova nao apareceu: " + key);
                run.Published = null;
                delays.Add(Stopwatch.GetElapsedTime(start, shown).TotalMilliseconds);
                extras.Add(delays[^1] - read);
            }
            delays.Sort();
            extras.Sort();
            Console.WriteLine($"   {(waits ? "acorda com o quadro" : "so de tempos em tempos")}: do quadro a legenda, mediana {delays[delays.Count / 2]:F0} ms, maximo {delays[^1]:F0}; " +
                              $"fora a leitura, mediana {extras[extras.Count / 2]:F0} ms, maximo {extras[^1]:F0}");
            return (delays, extras);
        }
        var blind = Measure(waits: false);
        var awake = Measure(waits: true);
        double extra = awake.Extra[awake.Extra.Count / 2];
        Assert(extra <= 60 && awake.Extra[^1] <= 120, $"o ciclo demora a notar a fala: {extra:F0} ms alem da leitura, no pior {awake.Extra[^1]:F0}");
        Assert(blind.Extra[blind.Extra.Count / 2] - extra >= 80, "acordar com o quadro devia tirar a metade do intervalo");
    }

    /// <summary>O mouse andando e um video fora da area lida nao custam leitura, copia da tela nem um laco girando.</summary>
    private static void PointerOnly()
    {
        var area = new RectI(0, 560, 1280, 160);
        using var run = new Session(SpeechFrame("Door 10 is open now"), interval: 300, likeDxgi: true,
            matters: changed => LiveTranslator.Touches(changed, area, () => Array.Empty<RectI>()));
        run.Wait(s => s.Displayed >= 2 && s.Pending == 0, 60000, "primeira tela");
        Thread.Sleep(3000);
        int reads = _diagnostics.Counted(Stage.Detect), copies = run.Desktop.DxgiCopies, looks = run.Desktop.Acquires;
        run.Desktop.PointerAlwaysMoving = true;
        var video = SpeechFrame("Door 10 is open now", 1);
        double cpu = CpuPercent(0, () =>
        {
            for (int i = 0; i < 100; i++) { run.Desktop.Present(video, new RectI(0, 400, 1280, 150)); Thread.Sleep(30); }
        });
        looks = run.Desktop.Acquires - looks;
        Console.WriteLine($"   3 s de mouse e video: {looks} consultas, {run.Desktop.DxgiCopies - copies} copias, {_diagnostics.Counted(Stage.Detect) - reads} leituras, CPU {cpu:F1}% de um nucleo");
        Equal(reads, _diagnostics.Counted(Stage.Detect), "leituras");
        Equal(copies, run.Desktop.DxgiCopies, "copias da tela");
        Assert(looks <= 300, $"o ciclo girou {looks} vezes com o mouse andando");
        long start = Stopwatch.GetTimestamp();
        run.Desktop.Present(SpeechFrame("Door 11 is open now"), new RectI(330, 600, 400, 40));
        run.Wait(s => s.Captions.Any(c => c.Text.Contains("Door 11")), 5000, "a fala nova, com o mouse andando");
        Console.WriteLine($"   fala nova com o mouse andando: {Ms(start)} ms");
    }

    /// <summary>
    /// O fundo nao para e a traducao chega com o ciclo descansando: a legenda sai antes da leitura
    /// seguinte. E o que ja nao esta na tela, ou cresceu, continua sem aparecer.
    /// </summary>
    private static void ReadyWhileMoving()
    {
        Moving();
        PausedSpeech();

        // Pedaco de fala e fala que saiu: a traducao chega depois de a tela mudar.
        foreach (var (next, what) in new[] { ("The train leaves at seven tonight.", "pedaco de fala"), ("", "fala que saiu") })
        {
            const string piece = "The train leaves at";
            var provider = new HeldProvider(t => t == piece);
            using var run = new Session(SpeechFrame(""), provider, interval: 100, likeDxgi: true);
            run.Wait(s => s.Displayed >= 1 && s.Pending == 0, 60000, "primeira tela");
            var frame = SpeechFrame(next);
            using var released = new ManualResetEventSlim();
            run.Published = s =>
            {
                if (released.IsSet || !provider.Waiting) return;
                run.Frame = frame;
                provider.Release();
                released.Set();
            };
            run.Frame = SpeechFrame(piece);
            // O pedido sai junto com a leitura; sem outra publicacao por vir, um quadro igual acorda o ciclo.
            for (int i = 0; i < 100 && !released.IsSet; i++) { Thread.Sleep(100); if (!released.IsSet && provider.Waiting) run.Published(run.Latest); }
            Assert(released.IsSet, "o tradutor nao recebeu o pedaco");
            if (next != "") run.Wait(s => s.Captions.Any(c => c.Text.Contains("seven tonight")), 5000, "fala completa");
            else Thread.Sleep(800);
            lock (run.History) Equal(0, run.History.Count(s => s.Captions.Any(c => c.Text.TrimEnd() == "pt:" + piece)), $"legendas de {what}");
        }
    }

    /// <summary>
    /// A fala digitada para um instante, e lida varias vezes igual (o fundo longe dela se mexe) e entao
    /// continua, na hora em que a traducao do pedaco chega: o pedaco nao pode aparecer.
    /// </summary>
    private static void PausedSpeech()
    {
        const string piece = "The train leaves at", whole = "The train leaves at seven tonight.";
        for (int turn = 0; turn < 3; turn++)
        {
            var provider = new HeldProvider(t => t == piece);
            using var run = new Session(SpeechFrame("", 0), provider, interval: 100, likeDxgi: true);
            run.Wait(s => s.Displayed >= 1 && s.Pending == 0, 60000, "primeira tela");
            for (int m = 1; m < 200 && (m < 20 || !provider.Waiting); m++) { run.Frame = SpeechFrame(piece, m); Thread.Sleep(60); }
            Assert(provider.Waiting, "o tradutor nao recebeu o pedaco");
            var next = SpeechFrame(whole, 300);
            Thread.Sleep(turn * 30);
            run.Frame = next;
            provider.Release();
            run.Wait(s => s.Captions.Any(c => c.Text.Contains("seven tonight")), 5000, "fala completa");
            lock (run.History) Equal(0, run.History.Count(s => s.Captions.Any(c => c.Text.TrimEnd() == "pt:" + piece)), "legendas do pedaco que ja tinha crescido");
        }
    }

    private static void Moving()
    {
        const int motions = 12;
        // Sem numeros: trocar so o numero sai do molde, sem pedido ao tradutor.
        var doors = new[] { "north", "south", "garden", "kitchen", "cellar", "temple" };
        int speeches = doors.Length;
        var frames = doors.Select(d => Enumerable.Range(0, motions).Select(m => SpeechFrame($"Door to the {d} is open", m)).ToArray()).ToArray();
        var provider = new HeldProvider(t => t.StartsWith("Door"));
        using var run = new Session(frames[0][0], provider, interval: 100, likeDxgi: true);
        int speech = 0;
        bool stop = false;
        var painter = new Thread(() => { for (int i = 0; !Volatile.Read(ref stop); i++) { run.Frame = frames[Volatile.Read(ref speech)][i % motions]; Thread.Sleep(33); } });
        try
        {
            var reads = new List<int>();
            var delays = new List<long>();
            for (int n = 0; n < speeches; n++)
            {
                string key = $"the {doors[n]} is";
                using var seen = new ManualResetEventSlim();
                int publications = 0, before = -1;
                long released = 0;
                run.Published = s =>
                {
                    if (seen.IsSet) return;
                    if (before >= 0)
                    {
                        if (!s.Captions.Any(c => c.Text.Contains(key))) return;
                        reads.Add(_diagnostics.Counted(Stage.Detect) - before);
                        delays.Add(Ms(released));
                        seen.Set();
                    }
                    // Fim de um passo que ja releu a fala: a resposta chega agora, com o ciclo indo descansar.
                    else if (s.Regions.Any(r => r.Original.Contains(key)) && provider.Waiting && ++publications >= 2)
                    {
                        before = _diagnostics.Counted(Stage.Detect);
                        released = Stopwatch.GetTimestamp();
                        provider.Release();
                    }
                };
                Volatile.Write(ref speech, n);
                if (n == 0) painter.Start();
                Assert(seen.Wait(60000), $"a legenda de '{key}' nao saiu");
                run.Published = null;
                Thread.Sleep(200);
            }
            delays.Sort();
            Console.WriteLine($"   da resposta do tradutor a legenda, mediana {delays[delays.Count / 2]} ms, maximo {delays[^1]}; leituras no meio: {string.Join(' ', reads)}");
            Equal(0, reads.Sum(), "leituras entre a resposta e a legenda");
        }
        finally
        {
            Volatile.Write(ref stop, true);
            if (painter.IsAlive) painter.Join();
        }
    }

    /// <summary>
    /// Fala que clareia aos poucos (um terco de segundo) ou entra deslizando: acordando com o quadro, o
    /// ciclo a ve ja no comeco. Nem por isso a leitura do meio do caminho pode ir ao tradutor.
    /// </summary>
    private static void FadeIn()
    {
        var speeches = new[] { "The old bridge fell last winter.", "Nobody has crossed the river since.", "We will need a boat and a guide.", "Ask the fisherman by the lake." };
        const int steps = 20;
        PixelBuffer Shot(string speech, int step, bool slide) => Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(18, 24, 38));
            Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
            int light(int back) => back + (255 - back) * (slide ? steps : step) / steps;
            Text(g, speech, 30, Color.FromArgb(light(18), light(24), light(38)), 330, 600 + (slide ? (steps - step) * 4 : 0));
        });
        foreach (bool slide in new[] { false, true })
        {
            int before = 0;
            foreach (bool waits in new[] { false, true })
            {
                var provider = new FakeProvider { DelayMs = 100 };
                using var run = new Session(Shot("", 0, slide), provider, interval: 300, likeDxgi: true, waits: waits);
                run.Wait(s => s.Displayed >= 1 && s.Pending == 0, 60000, "primeira tela");
                var delays = new List<long>();
                for (int n = 0; n < speeches.Length * 3; n++)
                {
                    string speech = speeches[n % speeches.Length];
                    var shots = Enumerable.Range(1, steps).Select(i => Shot(speech, i, slide)).ToList();
                    Thread.Sleep(500 + n * 25);
                    foreach (var shot in shots) { run.Frame = shot; Thread.Sleep(16); }
                    long done = Stopwatch.GetTimestamp();
                    run.Wait(s => s.Captions.Any(c => c.Text == "pt:" + speech), 5000, speech);
                    delays.Add(Ms(done));
                }
                List<string> sent;
                lock (provider.Batches) sent = provider.Batches.SelectMany(b => b).ToList();
                List<string> shown;
                lock (run.History) shown = run.History.SelectMany(s => s.Captions).Select(c => c.Text[3..]).Distinct().ToList();
                delays.Sort();
                var wrong = sent.Except(speeches).Where(t => !t.StartsWith("Quest")).ToList();
                int wrongShown = shown.Except(speeches).Count(t => !t.StartsWith("Quest"));
                Console.WriteLine($"   {(slide ? "deslizando" : "clareando")}, {(waits ? "acorda com o quadro" : "de tempos em tempos")}: do fim da entrada a legenda, mediana {delays[delays.Count / 2]} ms; " +
                                  $"{wrong.Count} leituras erradas pedidas, {wrongShown} mostradas {string.Join(" | ", wrong)}");
                Equal(0, wrongShown, "legendas da fala pela metade");
                if (!waits) before = wrong.Count;
                // No fim da entrada a letra ja esta quase na cor dela: uma vez ou outra a fala e lida ali, sem o ponto final. E um pedido a mais, que nunca aparece.
                else Assert(wrong.Count <= before + 1, $"acordar com o quadro mandou {wrong.Count} leituras do meio da entrada ao tradutor; de tempos em tempos eram {before}");
            }
        }
    }
}
