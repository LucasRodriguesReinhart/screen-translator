using System.Diagnostics;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Native;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

public static partial class AiTests
{
    /// <summary>Um LocalAiServer sobre o servidor de mentira, com os estados anotados.</summary>
    private sealed class ServerRun : IDisposable
    {
        public readonly string Folder = Path.Combine(Path.GetTempPath(), "tt-ia-" + Guid.NewGuid().ToString("N"));
        public readonly LocalAiServer Server;
        public readonly List<AiServerStatus> Seen = new();
        public string LogPath => Path.Combine(Folder, "ia.log");

        public ServerRun(string mode, Func<LocalAiServerOptions, LocalAiServerOptions>? change = null)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, "Hy-MT3-teste.gguf"), "modelo");
            var options = AiModes.FakeOptions(mode, Path.Combine(Folder, "Hy-MT3-teste.gguf")) with { LogPath = LogPath };
            Server = new LocalAiServer(change?.Invoke(options) ?? options);
            Server.StatusChanged += s => { lock (Seen) Seen.Add(s); };
        }

        public AiServerStatus? Last { get { lock (Seen) return Seen.LastOrDefault(); } }

        public int Count(AiServerState state) { lock (Seen) return Seen.Count(s => s.State == state); }

        public string States() { lock (Seen) return string.Join(" ", Seen.Select(s => s.State)); }

        public void Wait(Func<bool> condition, string what, int ms = 15000)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                if (clock.ElapsedMilliseconds > ms) throw new Exception($"nao chegou em {ms} ms: {what}; estados: {States()}\n{(File.Exists(LogPath) ? File.ReadAllText(LogPath) : "")}");
                Thread.Sleep(20);
            }
        }

        // Olha o ultimo aviso, e nao Server.Status, que muda um instante antes: a lista tem de estar completa.
        public void WaitState(AiServerState state) => Wait(() => Last?.State == state, state.ToString());

        public void Dispose()
        {
            Server.Dispose();
            Directory.Delete(Folder, true);
        }
    }

    public static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    public static int VisibleWindows(int pid)
    {
        int count = 0;
        Win32.EnumWindows((hwnd, _) =>
        {
            Win32.GetWindowThreadProcessId(hwnd, out uint owner);
            if (owner == pid && Win32.IsWindowVisible(hwnd)) count++;
            return true;
        }, IntPtr.Zero);
        return count;
    }

    private static AiRequest Line => AiFrozen.Cases[1].Item;

    private static void Server()
    {
        Test("ia servidor: sobe escondido, aquece, traduz e encerra", () =>
        {
            using var run = new ServerRun("normal");
            Equal(null, run.Server.Endpoint, "endereco antes de ligar");
            Environment.SetEnvironmentVariable("LLAMA_ARG_TT", "vazou");
            try
            {
                run.Server.Start();
                run.Server.Start();
                run.WaitState(AiServerState.Ready);
            }
            finally { Environment.SetEnvironmentVariable("LLAMA_ARG_TT", null); }
            Equal("Starting Warming Ready", run.States());
            int pid = run.Server.ProcessId!.Value;
            Equal(0, VisibleWindows(pid), "janelas");
            var endpoint = run.Server.Endpoint!;
            Assert(endpoint.BaseUrl.StartsWith("http://127.0.0.1:") && endpoint.ApiKey!.Length == 48, "endereco e chave");

            var translator = new ChatCompletionsTranslator(LocalAiServer.Http, () => run.Server.Endpoint, TimeSpan.FromSeconds(5));
            Equal("Olá.", translator.TranslateAsync(Line).GetAwaiter().GetResult().Text);
            Equal(AiRejection.Http, Translate(endpoint with { ApiKey = "outra" }, Line).Rejection, "sem a chave nao atende");

            run.Server.StopAsync().GetAwaiter().GetResult();
            Equal(AiServerState.Stopped, run.Server.Status.State);
            Assert(!Alive(pid), "processo ficou rodando");
            Equal(AiRejection.Unreachable, translator.TranslateAsync(Line).GetAwaiter().GetResult().Rejection, "depois de parar");

            string log = File.ReadAllText(run.LogPath);
            Assert(log.Contains("ggml_vulkan") && log.Contains("estado: Ready"), "registro sem o que interessa: " + log);
            Assert(!log.Contains("疲れた") && !log.Contains("店主") && !log.Contains(endpoint.ApiKey!), "texto de tela ou chave no registro");
            Assert(log.Contains("extra=") && !log.Contains("vazou"), "variavel LLAMA_ do computador chegou ao servidor");
            Equal(Core.DiagnosticsService.WithoutUserFolder($"--ia-falso normal -m {Path.Combine(run.Folder, "Hy-MT3-teste.gguf")} --host 127.0.0.1 --port {new Uri(endpoint.BaseUrl).Port} -c 2048 -np 1 --no-ui --offline --cache-ram 0 -dev Vulkan0 -ngl all -fit off"),
                log.Split('\n').First(l => l.Contains("argumentos: ")).Split("argumentos: ")[1].Trim());

            run.Server.Start();
            run.WaitState(AiServerState.Ready);
            Assert(run.Server.Endpoint!.ApiKey != endpoint.ApiKey, "chave repetida");
        });

        Test("ia servidor: sem a pessoa pedir o registro, nada vai para o disco", () =>
        {
            using var run = new ServerRun("normal", o => o with { LogOn = () => false });
            run.Server.Start();
            run.WaitState(AiServerState.Ready);
            run.Server.StopAsync().GetAwaiter().GetResult();
            Assert(!File.Exists(run.LogPath), "gravou o registro");
        });

        Test("ia servidor: queda vira nova tentativa, as seguidas ficam espacadas, e Start nao espera a hora", () =>
        {
            using var run = new ServerRun("cai");
            run.Server.Start();
            run.WaitState(AiServerState.Ready);
            int first = run.Server.ProcessId!.Value;
            var translator = new ChatCompletionsTranslator(LocalAiServer.Http, () => run.Server.Endpoint, TimeSpan.FromSeconds(5));
            Equal(AiRejection.Unreachable, translator.TranslateAsync(Line).GetAwaiter().GetResult().Rejection, "o pedido em que ele cai");
            run.Wait(() => run.Last?.State == AiServerState.Ready && run.Server.ProcessId is { } now && now != first, "segunda partida");
            var crash = run.Seen.First(s => s.State == AiServerState.Failed);
            Equal((AiServerFailure.Crashed, 5), (crash.Failure, crash.ExitCode!.Value));
            Assert(crash.NextTry != null, "sem hora da nova tentativa");
            Equal(("", " Vou tentar de novo sozinho.", " Vou tentar de novo sozinho às 22:30."),
                (AiControl.NextTry(null), AiControl.NextTry(DateTimeOffset.Now.AddSeconds(30)), AiControl.NextTry(DateTime.Today.AddDays(1).AddHours(22.5))), "a espera longa diz a hora");

            using var dead = new ServerRun("sai");
            dead.Server.Start();
            dead.Wait(() => dead.Last?.NextTry > DateTimeOffset.Now.AddMinutes(9), "espera longa");
            Equal("Starting Failed Starting Failed Starting Failed", dead.States());
            Equal((AiServerFailure.ExitedEarly, 3), (dead.Server.Status.Failure, dead.Server.Status.ExitCode!.Value));
            Thread.Sleep(500);
            Equal(6, dead.Seen.Count, "tentou antes da hora");
            dead.Server.Start();
            dead.Wait(() => dead.Seen.Count == 12, "Start nao espera, e as tentativas curtas recomecam");

            // Placa ocupada por um jogo carregando: passa sozinho, sem ninguem apertar nada.
            using var late = new ServerRun("sai", o => o with { RetryWaits = [], LongWaits = [TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(80)] });
            late.Server.Start();
            late.Wait(() => late.Count(AiServerState.Failed) >= 5, "nunca desiste");
            Assert(late.Seen.Where(s => s.State == AiServerState.Failed).All(s => s.NextTry != null), "sem hora marcada");
        });

        Test("ia servidor: falhas de partida com o motivo certo", () =>
        {
            AiServerStatus End(string mode, Func<LocalAiServerOptions, LocalAiServerOptions>? change = null)
            {
                using var run = new ServerRun(mode, o => (change?.Invoke(o) ?? o) with { RetryWaits = [] });
                run.Server.Start();
                run.WaitState(AiServerState.Failed);
                Equal(null, run.Server.ProcessId, mode + ": processo");
                var end = run.Server.Status;
                bool final = end.Failure is AiServerFailure.MissingFiles or AiServerFailure.MissingLibrary or AiServerFailure.CouldNotStart;
                Equal(final, end.NextTry == null, mode + ": so o que nao passa sozinho para de tentar");
                return end;
            }
            Equal(AiServerFailure.StartTimeout, End("mudo", o => o with { StartLimit = TimeSpan.FromSeconds(2) }).Failure);
            Equal(AiServerFailure.WarmupFailed, End("aquece-mal").Failure);
            Equal(AiServerFailure.TooSlow, End("lento", o => o with { WarmupLimit = TimeSpan.FromSeconds(3) }).Failure);
            Equal(AiServerFailure.MissingLibrary, End("sem-dll", o => o with { RetryWaits = [TimeSpan.FromMinutes(1)] }).Failure);
            Equal(AiServerFailure.MissingFiles, End("normal", o => o with { ModelPath = o.ModelPath + ".nao" }).Failure);
            Equal(AiServerFailure.CouldNotStart, End("normal", o => o with { ServerExe = o.ModelPath }).Failure, "arquivo que nao e programa");
        });

        Test("ia servidor: espera folga na placa, e devolve a memoria quando o jogo precisa", () =>
        {
            long free = 1_000_000_000;
            using var run = new ServerRun("normal", o => o with
            {
                FreeVideoMemory = () => Volatile.Read(ref free), VideoMemoryInterval = TimeSpan.FromMilliseconds(100), WaitingInterval = TimeSpan.FromMilliseconds(100),
            });
            run.Server.Start();
            run.WaitState(AiServerState.Waiting);
            Thread.Sleep(400);
            Equal("Waiting", run.States());
            Volatile.Write(ref free, 3_000_000_000);
            run.WaitState(AiServerState.Ready);
            int pid = run.Server.ProcessId!.Value;
            Volatile.Write(ref free, 400_000_000);
            run.WaitState(AiServerState.Waiting);
            Assert(!Alive(pid) && run.Server.Endpoint == null, "nao descarregou");
            Volatile.Write(ref free, 3_000_000_000);
            run.WaitState(AiServerState.Ready);
            Assert(!run.Seen.Any(s => s.State == AiServerState.Failed), "contou como falha: " + run.States());
        });

        Test("ia servidor: so fica pronto depois de duas respostas rapidas seguidas", () =>
        {
            using var run = new ServerRun("aquece-aos-poucos");
            run.Server.Start();
            run.WaitState(AiServerState.Ready);
            var rounds = File.ReadAllLines(run.LogPath).Count(l => l.Contains("aquecimento "));
            Assert(rounds >= 5, "pedidos de aquecimento: " + rounds);

            // Placa ocupada: a fala longa passa do limite e a curta nao. Ainda serve.
            using var busy = new ServerRun("lento-na-longa", o => o with { WarmupLimit = TimeSpan.FromSeconds(3) });
            busy.Server.Start();
            busy.WaitState(AiServerState.Ready);
            Equal("Starting Warming Ready", busy.States());
        });

        Test("ia servidor: queda depois de muito tempo pronto recomeca a contagem de tentativas", () =>
        {
            using var run = new ServerRun("cai", o => o with { StableAfter = TimeSpan.FromMilliseconds(1), RetryWaits = [TimeSpan.FromMilliseconds(50)] });
            run.Server.Start();
            var translator = new ChatCompletionsTranslator(LocalAiServer.Http, () => run.Server.Endpoint, TimeSpan.FromSeconds(5));
            for (int ready = 1; ready <= 4; ready++)
            {
                run.Wait(() => run.Last?.State == AiServerState.Ready && run.Count(AiServerState.Ready) == ready, "partida " + ready);
                Thread.Sleep(50);
                translator.TranslateAsync(Line).GetAwaiter().GetResult();
            }
        });

        Test("ia servidor: folga que so basta antes de carregar nao vira sobe e desce", () =>
        {
            // O modelo ocupa 1,58 GB: com 2,05 livres sobrariam 0,47, menos do que tem de sobrar.
            LocalAiServer? server = null;
            long total = 2_050_000_000;
            LocalAiServerOptions Measured(LocalAiServerOptions o) => o with
            {
                FreeVideoMemory = () => Volatile.Read(ref total) - (server?.ProcessId != null ? 1_580_000_000 : 0),
                VideoMemoryInterval = TimeSpan.FromMilliseconds(50), WaitingInterval = TimeSpan.FromMilliseconds(50),
            };
            using var run = new ServerRun("normal", Measured);
            server = run.Server;
            run.Server.Start();
            run.WaitState(AiServerState.Waiting);
            Thread.Sleep(500);
            Equal("Waiting", run.States());
            Volatile.Write(ref total, 2_450_000_000);
            run.WaitState(AiServerState.Ready);
            Thread.Sleep(500);
            Equal("Waiting Starting Warming Ready", run.States());
        });

        Test("ia servidor: descarregou por memoria varias vezes, espera cada vez mais", () =>
        {
            // A folga some sempre que o modelo carrega, e ja durante a partida.
            LocalAiServer? server = null;
            using var run = new ServerRun("mudo", o => o with
            {
                FreeVideoMemory = () => server?.ProcessId != null ? 300_000_000 : 3_000_000_000,
                VideoMemoryInterval = TimeSpan.FromMilliseconds(50), UnloadWaits = [TimeSpan.FromMilliseconds(50), TimeSpan.FromMinutes(5)],
            });
            server = run.Server;
            run.Server.Start();
            run.Wait(() => run.Count(AiServerState.Waiting) == 2, "duas descargas");
            Thread.Sleep(500);
            Equal("Starting Waiting Starting Waiting", run.States());
        });

        Test("ia servidor: parar nao trava ninguem nem roda os ouvintes em quem chamou", () =>
        {
            // Pronto e em espera: o vigia esta parado em esperas diferentes.
            foreach (var state in new[] { AiServerState.Ready, AiServerState.Waiting })
            {
                using var run = new ServerRun("normal", o => o with { FreeVideoMemory = () => state == AiServerState.Waiting ? 0 : null });
                run.Server.Start();
                run.WaitState(state);
                int listener = 0, caller = 0;
                bool free = false;
                run.Server.StatusChanged += _ =>
                {
                    listener = Environment.CurrentManagedThreadId;
                    // Outra thread (a interface) mexe no servidor enquanto o aviso esta no ar.
                    free = TouchesLock(run.Server);
                };
                Task.Run(() =>
                {
                    caller = Environment.CurrentManagedThreadId;
                    var stopped = run.Server.StopAsync();
                    Thread.Sleep(300);
                    return stopped;
                }).GetAwaiter().GetResult();
                Assert(free, state + ": a trava ficou presa");
                Assert(listener != 0 && listener != caller, state + ": o ouvinte rodou na thread de quem chamou");
            }

            static bool TouchesLock(LocalAiServer server)
            {
                var other = new Thread(() => server.StopAsync()) { IsBackground = true };
                other.Start();
                return other.Join(2000);
            }
        });

        Test("ia servidor: Start e StopAsync valem de dentro do aviso da falha final", () =>
        {
            using var run = new ServerRun("sai", o => o with { RetryWaits = [] });
            int again = 0;
            run.Server.StatusChanged += s => { if (s.State == AiServerState.Failed && again++ == 0) run.Server.Start(); };
            run.Server.Start();
            run.Wait(() => run.Count(AiServerState.Failed) == 2, "nova partida pedida no aviso");
            Equal("Starting Failed Starting Failed", run.States());

            using var stop = new ServerRun("sai", o => o with { RetryWaits = [] });
            stop.Server.StatusChanged += s => { if (s.State == AiServerState.Failed) stop.Server.StopAsync(); };
            stop.Server.Start();
            stop.WaitState(AiServerState.Stopped);
        });

        Test("ia servidor: parar no meio da partida e fechar sem parar nao deixam processo", () =>
        {
            using var run = new ServerRun("mudo");
            run.Server.Start();
            run.Wait(() => run.Server.ProcessId != null, "processo");
            int pid = run.Server.ProcessId!.Value;
            run.Server.StopAsync().GetAwaiter().GetResult();
            Assert(!Alive(pid), "parar no meio");
            run.Server.Start();
            run.Wait(() => run.Server.ProcessId != null, "processo de novo");
            pid = run.Server.ProcessId!.Value;
            run.Server.Dispose();
            Assert(!Alive(pid), "Dispose");
            run.Server.Start();
            Thread.Sleep(100);
            Equal(null, run.Server.ProcessId, "ligou depois de Dispose");
        });

        Test("ia servidor: programa encerrado a forca leva o servidor junto", () =>
        {
            string model = Path.Combine(Path.GetTempPath(), "tt-ia-hy-mt-" + Guid.NewGuid().ToString("N") + ".gguf");
            File.WriteAllText(model, "modelo");
            using var parent = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--ia-pai", model]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            try
            {
                var line = parent.StandardOutput.ReadLineAsync();
                Assert(line.Wait(20_000) && line.Result?.StartsWith("pronto ") == true, "o servidor do pai nao ficou pronto");
                int child = int.Parse(line.Result!["pronto ".Length..]);
                Assert(Alive(child), "filho");
                parent.Kill();
                var clock = Stopwatch.StartNew();
                while (Alive(child) && clock.ElapsedMilliseconds < 5000) Thread.Sleep(20);
                Assert(!Alive(child), "o servidor sobreviveu ao programa");
            }
            finally
            {
                if (!parent.HasExited) parent.Kill(true);
                File.Delete(model);
            }
        });
    }
}
