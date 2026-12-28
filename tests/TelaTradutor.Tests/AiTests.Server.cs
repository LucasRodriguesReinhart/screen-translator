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

        public void WaitState(AiServerState state) => Wait(() => Server.Status.State == state, state.ToString());

        public void Dispose()
        {
            Server.Dispose();
            Directory.Delete(Folder, true);
        }
    }

    private static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    private static int VisibleWindows(int pid)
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
            Environment.SetEnvironmentVariable("LLAMA_ARG_TT", "vazou");
            using var run = new ServerRun("normal");
            Environment.SetEnvironmentVariable("LLAMA_ARG_TT", null);
            Equal(null, run.Server.Endpoint, "endereco antes de ligar");
            run.Server.Start();
            run.Server.Start();
            run.WaitState(AiServerState.Ready);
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
            Assert(!log.Contains("vazou"), "variavel LLAMA_ do computador chegou ao servidor");

            run.Server.Start();
            run.WaitState(AiServerState.Ready);
            Assert(run.Server.Endpoint!.ApiKey != endpoint.ApiKey, "chave repetida");
        });

        Test("ia servidor: queda vira nova tentativa, e depois da ultima ele para de tentar", () =>
        {
            using var run = new ServerRun("cai");
            run.Server.Start();
            run.WaitState(AiServerState.Ready);
            int first = run.Server.ProcessId!.Value;
            var translator = new ChatCompletionsTranslator(LocalAiServer.Http, () => run.Server.Endpoint, TimeSpan.FromSeconds(5));
            Equal(AiRejection.Unreachable, translator.TranslateAsync(Line).GetAwaiter().GetResult().Rejection, "o pedido em que ele cai");
            run.Wait(() => run.Server.Status.State == AiServerState.Ready && run.Server.ProcessId != first, "segunda partida");
            var crash = run.Seen.First(s => s.State == AiServerState.Failed);
            Equal((AiServerFailure.Crashed, 5), (crash.Failure, crash.ExitCode!.Value));
            Assert(crash.NextTry != null, "sem hora da nova tentativa");

            using var dead = new ServerRun("sai");
            dead.Server.Start();
            dead.Wait(() => dead.Server.Status is { State: AiServerState.Failed, NextTry: null }, "desistencia");
            Equal("Starting Failed Starting Failed Starting Failed", dead.States());
            Equal((AiServerFailure.ExitedEarly, 3), (dead.Server.Status.Failure, dead.Server.Status.ExitCode!.Value));
            Thread.Sleep(500);
            Equal(6, dead.Seen.Count, "continuou tentando");
            dead.Server.Start();
            dead.Wait(() => dead.Seen.Count > 6, "Start depois da falha final");
        });

        Test("ia servidor: falhas de partida com o motivo certo", () =>
        {
            AiServerStatus End(string mode, Func<LocalAiServerOptions, LocalAiServerOptions>? change = null)
            {
                using var run = new ServerRun(mode, o => (change?.Invoke(o) ?? o) with { RetryWaits = [] });
                run.Server.Start();
                run.Wait(() => run.Server.Status.State == AiServerState.Failed, mode);
                Equal(null, run.Server.ProcessId, mode + ": processo");
                return run.Server.Status;
            }
            Equal(AiServerFailure.StartTimeout, End("mudo", o => o with { StartLimit = TimeSpan.FromSeconds(2) }).Failure);
            Equal(AiServerFailure.WarmupFailed, End("aquece-mal").Failure);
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
