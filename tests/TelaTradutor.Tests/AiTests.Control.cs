using System.Diagnostics;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

public static partial class AiTests
{
    /// <summary>Um AiControl inteiro: preferencias e pasta temporarias, site e servidor de mentira.</summary>
    private sealed class ControlRun : IDisposable
    {
        public readonly FakeSite Site = new();
        public readonly SettingsService Settings;
        public readonly GameContext Game = new();
        public readonly DiagnosticsService Diagnostics = Quiet();
        public readonly AiControl Ai;
        public readonly List<AiView> Seen = new();
        public string ServerMode = "normal";
        public long? FreeMemory;

        public ControlRun(ContextAiMode mode = ContextAiMode.Local, Func<AiControlOptions, AiControlOptions>? change = null)
        {
            Settings = new SettingsService(Path.Combine(Site.Folder, "prefs", "settings.json"));
            Settings.Current.ContextAi = mode;
            var options = new AiControlOptions(Site.Root)
            {
                Catalog = Site.Catalog, Tick = TimeSpan.FromMilliseconds(50),
                Installer = (_, _) => Site.Installer(),
                Server = o => AiModes.FakeOptions(ServerMode, o.ModelPath) with
                {
                    FreeVideoMemory = () => FreeMemory, WaitingInterval = TimeSpan.FromMilliseconds(50), VideoMemoryInterval = TimeSpan.FromMilliseconds(50),
                },
            };
            Ai = new AiControl(Settings, Game, Diagnostics, change?.Invoke(options) ?? options);
            Ai.Changed += () => { lock (Seen) Seen.Add(Ai.View); };
        }

        public void Install()
        {
            Assert(Site.Install().Ok, "instalacao de mentira");
            Ai.Retry();
        }

        public void Change(Action<AppSettings> edit) { edit(Settings.Current); Settings.Save(); }

        public void Wait(AiPhase phase, int ms = 15000)
        {
            if (SpinWait.SpinUntil(() => Ai.View.Phase == phase, ms)) return;
            lock (Seen) throw new Exception($"nao chegou em {phase}: {string.Join(' ', Seen.Select(v => v.Phase).Prepend(Ai.View.Phase))} {Ai.View.Message}");
        }

        /// <summary>Servidores de mentira vivos que estes testes abriram: outra rodada deste mesmo exe pode estar em andamento.</summary>
        public int Servers() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath)!).Count(p =>
        {
            using (p)
            {
                try { return Parent(p) == Environment.ProcessId; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
            }
        });

        private static int Parent(Process process)
        {
            var info = new nint[6];
            return NtQueryInformationProcess(process.Handle, 0, info, info.Length * nint.Size, out _) == 0 ? (int)info[5] : 0;
        }

        [System.Runtime.InteropServices.DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(nint process, int kind, nint[] info, int size, out int read);

        public void Dispose()
        {
            Ai.DisposeAsync().AsTask().Wait();
            Site.Dispose();
        }
    }

    private static void Control()
    {
        Test("ia controle: desligada nao sobe nem cria nada no disco; ligada sem arquivos pede para instalar", () =>
        {
            using var run = new ControlRun(ContextAiMode.Off);
            long whole = run.Site.Files.Values.Sum(f => (long)f.Length);
            Equal(new AiView(AiPhase.Off, TotalBytes: whole), run.Ai.View, "nada instalado");
            run.Ai.TranslationOn();
            Equal(AiPhase.Off, run.Ai.View.Phase);
            Assert(!Directory.Exists(run.Site.Root), "criou pasta");
            Equal(null, run.Ai.TestAsync().Result);
            run.Change(s => s.ContextAi = ContextAiMode.Local);
            Equal(AiPhase.NotInstalled, run.Ai.View.Phase);
            Equal(run.Site.Files.Values.Sum(f => (long)f.Length), run.Ai.View.TotalBytes, "quanto falta baixar");
            Equal(null, run.Ai.TestAsync().Result);
            Equal(AiPhase.NotInstalled, run.Ai.View.Phase);
        });

        Test("ia controle: instala, sobe com a traducao, testa, e encerra ao desligar e ao remover", () =>
        {
            using var run = new ControlRun();
            int before = run.Servers();
            run.Ai.InstallAsync().Wait();
            Equal(AiPhase.Idle, run.Ai.View.Phase);
            lock (run.Seen) Assert(run.Seen.Any(v => v is { Phase: AiPhase.Downloading, DoneBytes: > 0, TotalBytes: > 0 }) && run.Seen.Any(v => v.Phase == AiPhase.Verifying), "andamento: " + string.Join(' ', run.Seen));
            run.Ai.TranslationOn();
            Equal(AiPhase.Loading, run.Ai.View.Phase);
            run.Wait(AiPhase.Ready);
            Equal(before + 1, run.Servers());
            var sample = run.Ai.TestAsync().Result!;
            Equal("Olá.|Está vazio. Você veio sozinho?", sample.After + "|" + sample.Before);
            Equal(AiPhase.Ready, run.Ai.View.Phase);
            // Preferencia que nao e da IA nao mexe no servidor.
            run.Change(s => s.FontScale = 1.2f);
            Equal(AiPhase.Ready, run.Ai.View.Phase);
            run.Ai.TranslationOff();
            Equal(AiPhase.Idle, run.Ai.View.Phase);
            Assert(SpinWait.SpinUntil(() => run.Servers() == before, 5000), "servidor vivo com a traducao desligada");
            run.Ai.TranslationOn();
            run.Wait(AiPhase.Ready);
            Equal(null, run.Ai.RemoveAsync().Result);
            Equal(AiPhase.NotInstalled, run.Ai.View.Phase);
            Equal(before, run.Servers());
            Assert(!Directory.Exists(run.Site.Root), "sobrou: " + string.Join(' ', run.Site.Left()));
        });

        Test("ia controle: testar com a traducao desligada sobe e desce o servidor sozinho", () =>
        {
            using var run = new ControlRun();
            run.Install();
            int before = run.Servers();
            Assert(run.Ai.TestAsync().Result != null, run.Ai.View.ToString());
            Equal(new AiView(AiPhase.Idle), run.Ai.View);
            Assert(SpinWait.SpinUntil(() => run.Servers() == before, 5000), "ficou no ar");
        });

        Test("ia controle: a chave da pagina liga e desliga na hora, com a traducao ligada; fechar encerra tudo", () =>
        {
            var run = new ControlRun(ContextAiMode.Off);
            run.Install();
            int before = run.Servers();
            run.Ai.TranslationOn();
            run.Change(s => s.ContextAi = ContextAiMode.Local);
            run.Wait(AiPhase.Ready);
            run.Change(s => s.ContextAi = ContextAiMode.Off);
            Assert(run.Ai.View is { Phase: AiPhase.Off, Message: null, TotalBytes: > 0 and var whole } && run.Ai.View.DoneBytes == whole, "desligada, sabe que esta instalada: " + run.Ai.View);
            Assert(SpinWait.SpinUntil(() => run.Servers() == before, 5000), "desligar a chave");
            run.Change(s => s.TargetLanguage = "de");
            run.Change(s => s.ContextAi = ContextAiMode.Local);
            // O modelo do catalogo de mentira e de uso geral e saberia alemao, mas esse par ninguem mediu.
            Equal(AiPhase.PairUnsupported, run.Ai.View.Phase);
            Equal(before, run.Servers(), "subiu para um par que nao usa");
            run.Change(s => s.TargetLanguage = "pt-BR");
            run.Wait(AiPhase.Ready);
            run.Dispose();
            Equal(before, run.Servers(), "fechar");
        });

        Test("ia controle: dorme sem falas e acorda com a proxima", () =>
        {
            using var run = new ControlRun(change: o => o with { SleepAfter = TimeSpan.FromMilliseconds(400) });
            run.Install();
            int before = run.Servers();
            run.Ai.Refiner.Enter("pt-BR", _ => null, _ => true);
            run.Ai.TranslationOn();
            Assert(SpinWait.SpinUntil(() => run.Ai.View is { Phase: AiPhase.Idle, Message: not null }, 10000), "nao dormiu: " + run.Ai.View);
            Assert(SpinWait.SpinUntil(() => run.Servers() == before, 5000), "dormiu sem descarregar");
            run.Ai.Refiner.Look([Scene.Speech("先に行ったよ。", "ミカ", "Ela foi.")]);
            run.Wait(AiPhase.Loading);
        });

        Test("ia controle: testar, tentar de novo e religar a chave acordam de verdade o servidor que dormiu", () =>
        {
            using var run = new ControlRun(change: o => o with { SleepAfter = TimeSpan.FromMilliseconds(2500) });
            run.Install();
            run.Ai.TranslationOn();
            void Asleep() => Assert(SpinWait.SpinUntil(() => run.Ai.View is { Phase: AiPhase.Idle, Message: not null }, 15000), "nao dormiu: " + run.Ai.View);
            Asleep();
            Assert(run.Ai.TestAsync().Result != null, "testar: " + run.Ai.View);
            Asleep();
            run.Ai.Retry();
            run.Wait(AiPhase.Ready);
            Asleep();
            run.Change(s => s.ContextAi = ContextAiMode.Off);
            run.Change(s => s.ContextAi = ContextAiMode.Local);
            run.Wait(AiPhase.Ready);
        });

        Test("ia controle: o motivo do teste que falhou some quando a IA fica pronta", () =>
        {
            using var run = new ControlRun { FreeMemory = 1_000_000_000 };
            run.Install();
            Equal(null, run.Ai.TestAsync().Result);
            Assert(run.Ai.View is { Phase: AiPhase.Idle, Message: { } why } && why.Contains("memória"), run.Ai.View.ToString());
            run.FreeMemory = 4_000_000_000;
            run.Ai.TranslationOn();
            run.Wait(AiPhase.Ready);
            Equal(null, run.Ai.View.Message);
        });

        Test("ia controle: sem memoria de video espera, falha explica, e tentar de novo funciona", () =>
        {
            using var run = new ControlRun { FreeMemory = 1_000_000_000 };
            run.Install();
            run.Ai.TranslationOn();
            run.Wait(AiPhase.WaitingMemory);
            run.FreeMemory = 4_000_000_000;
            run.Wait(AiPhase.Ready);
            run.Ai.TranslationOff();

            using var broken = new ControlRun { ServerMode = "sem-dll" };
            broken.Install();
            broken.Ai.TranslationOn();
            broken.Wait(AiPhase.Failed);
            Assert(broken.Ai.View.Message!.Contains("Visual C++"), broken.Ai.View.Message!);
            broken.Ai.Retry();
            broken.Wait(AiPhase.Loading);
            broken.Wait(AiPhase.Failed);
            broken.Ai.TranslationOff();
            Equal(null, broken.Ai.TestAsync().Result);
            Assert(broken.Ai.View is { Phase: AiPhase.Idle, Message: { } why } && why.Contains("Visual C++"), "motivo do teste: " + broken.Ai.View);
        });

        Test("ia controle: arquivo diferente, pasta sem os arquivos, cancelar, e importar", () =>
        {
            using var run = new ControlRun();
            var good = run.Site.Files["modelo.gguf"];
            run.Site.Files["modelo.gguf"] = new byte[good.Length];
            run.Ai.InstallAsync().Wait();
            Equal(AiPhase.Damaged, run.Ai.View.Phase);
            run.Site.Files["modelo.gguf"] = good;
            var empty = Path.Combine(run.Site.Folder, "vazia");
            Directory.CreateDirectory(empty);
            Assert(run.Ai.ImportAsync(empty).Result!.Contains("modelo.gguf"), "pasta vazia: " + run.Ai.View.Message);
            Assert(run.Ai.View is { Phase: AiPhase.NotInstalled, Message: { } missing } && missing.Contains("modelo.gguf"), "continua faltando instalar, com o motivo: " + run.Ai.View);
            // O servidor ja veio; so falta o modelo.
            File.WriteAllBytes(Path.Combine(empty, "modelo.gguf"), good);
            Equal(null, run.Ai.ImportAsync(empty).Result);
            Equal(AiPhase.Idle, run.Ai.View.Phase);
            Equal(null, run.Ai.RemoveAsync().Result);

            run.Site.Change = (_, reply) => { reply.PauseMs = 50; return reply; };
            var going = run.Ai.InstallAsync();
            Assert(SpinWait.SpinUntil(() => run.Ai.View is { Phase: AiPhase.Downloading, DoneBytes: > 0 }, 5000), "nao comecou");
            Assert(run.Ai.ImportAsync(empty).Result != null && run.Ai.RemoveAsync().Result != null, "duas ao mesmo tempo");
            run.Ai.CancelInstall();
            going.Wait();
            Equal(AiPhase.NotInstalled, run.Ai.View.Phase);
            Equal(0L, run.Ai.View.DoneBytes, "cancelar apaga o que veio");
        });

        Test("ia controle: fechar no meio do download guarda o que veio, e a proxima vez continua dali", () =>
        {
            using var run = new ControlRun();
            run.Site.Change = (_, reply) => { reply.PauseMs = 30; return reply; };
            var going = run.Ai.InstallAsync();
            Assert(SpinWait.SpinUntil(() => run.Ai.View is { Phase: AiPhase.Downloading, DoneBytes: > 100_000 }, 8000), "nao comecou");
            run.Ai.DisposeAsync().AsTask().Wait();
            // O processo acabaria aqui; no teste, quem acaba e a ligacao.
            run.Site.Change = (_, _) => new FakeReply { Status = 503 };
            run.Site.Server.Drop();
            going.Wait();
            Assert(run.Site.Installer().Probe(run.Site.Root).PartialBytes > 0, "o que veio foi apagado");
            string? range = null;
            run.Site.Change = (request, reply) => { if (request.Path == "/modelo.gguf") range = request.Headers.GetValueOrDefault("Range"); return reply; };
            var next = new AiControl(run.Settings, run.Game, run.Diagnostics, new AiControlOptions(run.Site.Root) { Catalog = run.Site.Catalog, Installer = (_, _) => run.Site.Installer() });
            Assert(next.View is { Phase: AiPhase.NotInstalled, DoneBytes: > 0 }, next.View.ToString());
            next.InstallAsync().Wait();
            Equal(AiPhase.Idle, next.View.Phase);
            Assert(range != null, "comecou do zero");
            next.DisposeAsync().AsTask().Wait();
        });

        Test("ia controle: servidor proprio so com endereco seguro, com permissao, e a chave protegida", () =>
        {
            foreach (var good in new[] { "https://ia.exemplo.com/v1", "http://127.0.0.1:8080", "http://localhost:1234", "http://192.168.0.7:8080", "http://10.1.2.3", "http://172.20.0.1", "http://[::1]:80", "http://servidor:8080", "http://pc.local" })
                Equal(null, AiAddress.Problem(good), good);
            foreach (var bad in new[] { "", "ia.exemplo.com", "http://ia.exemplo.com", "http://8.8.8.8", "http://172.32.0.1", "ftp://127.0.0.1", "https://eu:senha@ia.exemplo.com", "http://192.168.0.7.exemplo.com", "http://example。com", "http://ia．exemplo．com", "https://ia.exemplo.com/?k=1" })
                Assert(AiAddress.Problem(bad) != null, "aceitou " + bad);

            using var server = new AiFakeServer(r => r.Headers.GetValueOrDefault("Authorization") == "Bearer segredo"
                ? FakeReply.Json("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"Tem, sim. Veio sozinha?"}}]}""") : new FakeReply { Status = 401 });
            using var run = new ControlRun(ContextAiMode.Custom);
            Assert(run.Ai.View is { Phase: AiPhase.Failed, Custom: true }, run.Ai.View.ToString());
            run.Change(s => (s.ContextAiBaseUrl, s.ContextAiModelName, s.ContextAiKey) = (server.Url, "modelo-x", "segredo"));
            Assert(run.Ai.View.Message!.Contains("Permita"), run.Ai.View.Message!);
            run.Change(s => s.OnlineConsent = true);
            Equal(new AiView(AiPhase.Idle, Custom: true), run.Ai.View);
            Equal("Tem, sim. Veio sozinha?", run.Ai.TestAsync().Result!.After);
            Assert(server.Requests.Single().Body.Contains("modelo-x"), "nome do modelo");
            Equal("segredo", new SettingsService(Path.Combine(run.Site.Folder, "prefs", "settings.json")).Current.ContextAiKey, "chave guardada");
            Assert(!File.ReadAllText(Path.Combine(run.Site.Folder, "prefs", "settings.json")).Contains("segredo"), "chave aberta no arquivo");
            Equal("segredo", run.Settings.Current.Clone().ContextAiKey, "copia");
            run.Ai.TranslationOn();
            Equal(AiPhase.Ready, run.Ai.View.Phase);
            run.Change(s => s.ContextAiKey = "outra");
            Equal(null, run.Ai.TestAsync().Result);
            Assert(run.Ai.View.Message!.Contains("chave"), run.Ai.View.ToString());
        });

        Test("ia controle: servidor proprio: desligar cancela o pedido a caminho, e par fora do medido nao e usado", () =>
        {
            using var server = new AiFakeServer(_ => { var reply = FakeReply.Json("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"Ela foi na frente."}}]}"""); reply.DelayMs = 400; return reply; });
            using var run = new ControlRun(ContextAiMode.Custom);
            run.Change(s => (s.ContextAiBaseUrl, s.ContextAiModelName, s.OnlineConsent) = (server.Url, "modelo-x", true));
            run.Game.Open("jogo");
            run.Game.Dialogue.Add(Scene.Speech("ネイナはどこだ。", null, "Cadê?"), "Cadê?", "jogo", Environment.TickCount64);
            run.Ai.Refiner.Enter("pt-BR", _ => "ja", _ => true);
            run.Ai.TranslationOn();
            var screen = new[] { Scene.Speech("先に行ったよ。", null, "Ele foi.") };
            Equal(0, run.Ai.Refiner.Look(screen).Count);
            Assert(SpinWait.SpinUntil(() => server.Requests.Count == 1, 3000), "nem pediu");
            run.Change(s => (s.ContextAi, s.OnlineConsent) = (ContextAiMode.Off, false));
            Assert(SpinWait.SpinUntil(() => run.Diagnostics.Ai[AiCount.Gone] == 1, 300), "o pedido seguiu depois de desligar");
            for (int i = 0; i < 12; i++) { Equal(0, run.Ai.Refiner.Look(screen).Count, "trocou depois de desligada"); Thread.Sleep(40); }

            run.Change(s => (s.ContextAi, s.OnlineConsent, s.TargetLanguage) = (ContextAiMode.Custom, true, "es"));
            Equal(AiPhase.PairUnsupported, run.Ai.View.Phase);
            Equal(null, run.Ai.TestAsync().Result);
            Equal(1, server.Requests.Count, "pedido num par que ninguem mediu");
        });

        Test("ia controle: com http, as falas e a chave nunca passam pelo proxy do Windows", () =>
        {
            using var proxy = new AiFakeServer(_ => new FakeReply { Status = 502 });
            using var server = new AiFakeServer(_ => FakeReply.Json("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"Tem, sim. Veio sozinha?"}}]}"""));
            var before = System.Net.Http.HttpClient.DefaultProxy;
            System.Net.Http.HttpClient.DefaultProxy = new System.Net.WebProxy(proxy.Url);
            try
            {
                using var run = new ControlRun(ContextAiMode.Custom);
                run.Change(s => (s.ContextAiBaseUrl, s.ContextAiModelName, s.ContextAiKey, s.OnlineConsent) = (server.Url, "modelo-x", "segredo", true));
                Equal("Tem, sim. Veio sozinha?", run.Ai.TestAsync().Result?.After);
                Equal("0/1", $"{proxy.Requests.Count}/{server.Requests.Count}", "proxy/servidor");
                Assert(AiAddress.Proxy.IsBypassed(new Uri("http://192.168.0.7:8080")), "rede de casa pelo proxy");
                Equal(new Uri(proxy.Url), AiAddress.Proxy.GetProxy(new Uri("https://ia.exemplo.com")), "https segue o proxy");
            }
            finally { System.Net.Http.HttpClient.DefaultProxy = before; }
        });

        Test("ia controle: par de idiomas fora do medido, preferencias antigas e nota do jogo", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "tt-ia-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var path = Path.Combine(folder, "settings.json");
                File.WriteAllText(path, """{ "ContextAi": 7, "ContextAiModel": "sumiu" }""");
                var settings = new SettingsService(path);
                Equal("Off hy-mt3-1.8b", $"{settings.Current.ContextAi} {settings.Current.ContextAiModel}");
                settings.Current.ContextAi = ContextAiMode.Local;
                var game = new GameContext(new ProfileStore(folder));
                var ai = new AiControl(settings, game, Quiet(), new AiControlOptions(Path.Combine(folder, "ia")));
                Equal(AiPhase.NotInstalled, ai.View.Phase);
                settings.Current.TargetLanguage = "es";
                settings.Save();
                Assert(ai.View is { Phase: AiPhase.PairUnsupported, DoneBytes: 0, TotalBytes: > 0 }, "nada instalado: " + ai.View);
                (settings.Current.TargetLanguage, settings.Current.SourceLanguage) = ("pt-BR", "fr");
                settings.Save();
                Equal(AiPhase.PairUnsupported, ai.View.Phase);
                Assert(ai.SetGameNote("RPG") != null, "sem jogo nao ha onde guardar");
                game.Open("jogo");
                Equal(null, ai.SetGameNote("RPG medieval"));
                Equal("RPG medieval", new ProfileStore(folder).Load("jogo", "jogo", out _, out _).Note);
                Equal(null, ai.SetGameNote(" "));
                Equal(null, ai.GameNote);
                Assert(!File.Exists(Path.Combine(folder, "jogo.json")), "perfil vazio ficou no disco");
                ai.DisposeAsync().AsTask().Wait();
            }
            finally { Directory.Delete(folder, true); }
        });

        Test("ia controle: a memoria de video livre sai do Windows", () =>
        {
            var read = VideoMemory.Read();
            if (read == null) { Console.WriteLine("   (sem placa com contador neste computador)"); return; }
            Assert(read.Total > 0 && read.Used >= 0 && read.Free <= read.Total, read.ToString());
        });
    }
}
