using System.Diagnostics;
using System.Text.Json;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Text;
using Vortice.DXGI;

namespace TelaTradutor.Tests;

/// <summary>
/// --ia-prova pasta pasta-da-medicao: as 120 falas da prova pelo caminho do programa (GameContext, ContextRefiner, servidor
/// de verdade), com a primeira legenda G1 ja gravada, chegando 250 ms depois da fala. Tres rodadas: com a historia de
/// referencia, com a historia real (a legenda que ficou em cada fala anterior) e sem o nome de quem fala. Legenda final igual a
/// uma julgada herda o veredito; texto novo conta a parte, sem nota. Nao pede nada a tradutor nenhum pela internet.
/// Com --so-controle no fim, em vez das rodadas: o AiControl inteiro (importar, ligar, testar, desligar, remover) numa
/// pasta temporaria, com os arquivos de verdade.
/// </summary>
public static class AiProof
{
    private const int FirstCaptionMs = 250;

    private sealed record Item(string Id, AiRequest Request, string First);

    private sealed class Timed(IContextTranslator inner) : IContextTranslator
    {
        public readonly List<double> Times = new();
        public int Started, Finished;

        public async Task<AiResult> TranslateAsync(AiRequest request, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Started);
            try
            {
                var result = await inner.TranslateAsync(request, ct).ConfigureAwait(false);
                lock (Times) Times.Add(result.Elapsed.TotalMilliseconds);
                return result;
            }
            finally { Interlocked.Increment(ref Finished); }
        }
    }

    public static int Run(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("uso: --ia-prova pasta-com-llama-e-modelos pasta-da-medicao");
            return 2;
        }
        if (Process.GetProcessesByName("llama-server").Length > 0)
        {
            Console.WriteLine("ha um llama-server aberto: nao rodo por cima dele");
            return 2;
        }
        string files = args[1], bench = args[2];
        if (args.Contains("--so-controle")) return Control(files);
        var model = LocalAiCatalog.Official.Default;
        var (items, judged, recorded, google) = Load(bench);
        var log = Path.Combine(Path.GetTempPath(), "tt-ia-prova-" + Guid.NewGuid().ToString("N") + ".log");
        ShowMemory("antes de subir");
        using (var server = new LocalAiServer(new LocalAiServerOptions(
                   Directory.GetFiles(files, LocalAiInstaller.ServerExeName, SearchOption.AllDirectories)[0],
                   Directory.GetFiles(files, model.File.Name, SearchOption.AllDirectories)[0]) { LogPath = log, FreeVideoMemory = VideoMemory.Free }))
        {
            var clock = Stopwatch.StartNew();
            // Servidor que desce no meio (a placa encheu) deixa falas sem IA: contadas como "iguais", dariam um numero falso.
            int down = 0;
            server.Start();
            while (server.Status.State is not (AiServerState.Ready or AiServerState.Failed or AiServerState.Waiting)) Thread.Sleep(50);
            Console.WriteLine($"servidor: {server.Status.State} em {clock.Elapsed.TotalSeconds:F1} s");
            if (server.Status.State != AiServerState.Ready) return 1;
            ShowMemory("pronto");
            server.StatusChanged += s => { if (s.State != AiServerState.Ready) Interlocked.Increment(ref down); };
            bool Fell() => Volatile.Read(ref down) > 0 || server.Endpoint == null;
            var ai = new ChatCompletionsTranslator(LocalAiServer.Http, () => server.Endpoint);
            string? Model() => server.Endpoint == null ? null : model.Id;

            Console.WriteLine($"\nreferencia da bancada, o que ela gravou com a mesma porta: ver decisao.md (G1 58 servem; Hy-MT3 99; 50/65/5)");
            if (!Round("historia de referencia", items, judged, recorded, ai, Model, Fell, (item, _, _) => item.Request.Previous)) return 1;
            int fromGoogle = 0, alone = 0;
            if (!Round("historia real", items, judged, recorded, ai, Model, Fell, (item, _, tell) =>
            {
                var kept = new List<AiTurn>();
                foreach (var turn in item.Request.Previous)
                {
                    if (google.TryGetValue(item.Request.SourceLanguage + "\t" + turn.Source, out var first)) fromGoogle++;
                    else
                    {
                        // A primeira legenda destas falas nunca foi pedida ao Google; faz as vezes dela o modelo sem contexto.
                        first = ai.TranslateAsync(new AiRequest(item.Request.SourceLanguage, "pt-BR", turn.Source, null, [], [], null)).GetAwaiter().GetResult().Text;
                        alone++;
                    }
                    if (first == null) continue;
                    kept.Add(turn with { Shown = tell(turn.Speaker, turn.Source, first) });
                }
                return kept;
            })) return 1;
            Console.WriteLine($"primeiras legendas da historia: {fromGoogle} gravadas do Google, {alone} do modelo sem contexto");
            var nobody = items.Select(i => i with
            {
                Request = i.Request with { Speaker = null, Previous = i.Request.Previous.Select(p => p with { Speaker = null }).ToList() },
            }).ToList();
            if (!Round("sem o nome de quem fala", nobody, judged, recorded, ai, Model, Fell, (item, _, _) => item.Request.Previous)) return 1;
            ShowMemory("no fim");
        }
        File.Delete(log);
        Thread.Sleep(1000);
        ShowMemory("depois de encerrar");
        int left = Process.GetProcessesByName("llama-server").Length;
        Console.WriteLine($"llama-server abertos: {left}");
        return left == 0 ? 0 : 1;
    }

    private static int Control(string files)
    {
        var folder = Path.Combine(Path.GetTempPath(), "tt ia João " + Guid.NewGuid().ToString("N"));
        var settings = new SettingsService(Path.Combine(folder, "settings.json"));
        settings.Current.ContextAi = ContextAiMode.Local;
        var clock = Stopwatch.StartNew();
        bool ok = true;
        void Check(bool good, string what)
        {
            ok &= good;
            Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:F1} s  {(good ? "ok    " : "FALHOU")} {what}");
        }
        var control = new AiControl(settings, new GameContext(), new DiagnosticsService(Path.Combine(Path.GetTempPath(), "tt-testes-logs")),
            new AiControlOptions(Path.Combine(folder, "ia")) { LogPath = Path.Combine(folder, "ia-servidor.log") });
        try
        {
            var problem = control.ImportAsync(files).GetAwaiter().GetResult();
            Check(problem == null, $"importar: {problem ?? "pronto"}; {control.View.Phase}");
            control.TranslationOn();
            Check(SpinWait.SpinUntil(() => control.View.Phase is AiPhase.Ready or AiPhase.Failed or AiPhase.WaitingMemory, 240_000) && control.View.Phase == AiPhase.Ready, $"ligar: {control.View}");
            var sample = control.TestAsync().GetAwaiter().GetResult();
            Check(sample != null, sample == null ? $"testar: {control.View}" : $"testar: {sample.Speaker}: {sample.Source} | {sample.Before} -> {sample.After} em {sample.Ms:F0} ms");
            control.TranslationOff();
            Check(SpinWait.SpinUntil(() => Process.GetProcessesByName("llama-server").Length == 0, 5000), $"desligar encerra o servidor: {control.View.Phase}");
            sample = control.TestAsync().GetAwaiter().GetResult();
            Check(sample != null && SpinWait.SpinUntil(() => Process.GetProcessesByName("llama-server").Length == 0, 5000), $"testar com a traducao desligada: {sample?.After}; {control.View}");
            problem = control.RemoveAsync().GetAwaiter().GetResult();
            Check(problem == null && !Directory.Exists(Path.Combine(folder, "ia")), $"remover: {problem ?? "nada ficou"}; {control.View.Phase}");
        }
        finally
        {
            control.DisposeAsync().AsTask().Wait();
            Directory.Delete(folder, true);
        }
        return ok ? 0 : 1;
    }

    /// <summary>false = a rodada nao vale, e nenhuma conta dela e mostrada.</summary>
    private static bool Round(string name, List<Item> items, Dictionary<(string, string), string> judged, Dictionary<string, string> recorded,
        IContextTranslator real, Func<string?> model, Func<bool> fell, Func<Item, GameContext, Func<string?, string, string, string>, IReadOnlyList<AiTurn>> history)
    {
        var diagnostics = new DiagnosticsService(Path.Combine(Path.GetTempPath(), "tt-testes-logs"));
        var ai = new Timed(real);
        var finals = new List<(Item Item, string Text)>();
        int feminized = 0, asked = 0, first = 0;
        foreach (var item in items)
        {
            var game = new GameContext();
            game.Open("jogo");
            foreach (var t in item.Request.Terms) game.SaveTerm(new Term(t.Source, t.Target, (Gender)(int)t.Gender));
            game.SetNote(item.Request.Game);
            // Um por fala: a conversa de uma nao e a da outra, e no programa a guarda de respostas e so deste jogo.
            var refiner = new ContextRefiner(game, ai, model, diagnostics);
            refiner.Enter("pt-BR", _ => null, _ => true);

            string Tell(string? speaker, string source, string caption)
            {
                var block = new TextBlock
                {
                    Bounds = new RectI(70, 560, 600, 34), Text = source, Lines = new(), Confidence = 0.95f, LineHeight = 34, Speaker = speaker, State = BlockState.Translating,
                };
                var screen = new[] { block };
                int before = Volatile.Read(ref ai.Started);
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < FirstCaptionMs + 1800)
                {
                    if (block.State != BlockState.Translated && clock.ElapsedMilliseconds >= FirstCaptionMs)
                        (block.State, block.Translation, block.Plain, block.SourceLanguage) = (BlockState.Translated, caption, caption, item.Request.SourceLanguage);
                    foreach (var (_, text) in refiner.Look(screen)) (block.State, block.Translation, block.Plain) = (BlockState.Translated, text, text);
                    int started = Volatile.Read(ref ai.Started);
                    if (block.State == BlockState.Translated && clock.ElapsedMilliseconds >= FirstCaptionMs + 60 && Volatile.Read(ref ai.Finished) == started)
                    {
                        Thread.Sleep(30);
                        foreach (var (_, text) in refiner.Look(screen)) (block.Translation, block.Plain) = (text, text);
                        break;
                    }
                    Thread.Sleep(15);
                }
                game.Dialogue.Add(block, block.Translation!, "jogo", Environment.TickCount64);
                refiner.Leave();
                return block.Translation!;
            }

            var previous = history(item, game, Tell);
            if (game.Dialogue.Recent.Count == 0)
                foreach (var turn in previous.Where(p => p.Shown.Length > 0))
                {
                    var block = new TextBlock
                    {
                        Bounds = new RectI(70, 560, 600, 34), Text = turn.Source, Lines = new(), Confidence = 0.95f, LineHeight = 34, Speaker = turn.Speaker, State = BlockState.Translated,
                    };
                    game.Dialogue.Add(block, turn.Shown, "jogo", Environment.TickCount64);
                }
            if (game.GenderOf(item.Request.Speaker) == Gender.Feminine && SpeakerGender.Feminine(item.First) != item.First) feminized++;
            int sent = ai.Started, born = diagnostics.Ai[AiCount.First];
            finals.Add((item, Tell(item.Request.Speaker, item.Request.Text, item.First)));
            asked += ai.Started - sent;
            first += diagnostics.Ai[AiCount.First] - born;
            if (!fell()) continue;
            Console.WriteLine($"\n=== {name}\nRODADA INVALIDA: o servidor desceu na fala {finals.Count} de {items.Count}; nenhuma conta foi feita");
            return false;
        }

        Console.WriteLine($"\n=== {name}");
        // Uma fala que nasceu da IA so conta como troca se difere da do Google; igual a ela, nao mudou nada para a pessoa.
        var swapped = finals.Where(f => Plain(f.Text) != Plain(f.Item.First)).ToList();
        Console.WriteLine($"falas {items.Count}; pedidos {asked}; legendas diferentes da primeira {swapped.Count} (a IA respondeu antes da primeira legenda em {first})");
        string? Verdict(string id, string text) => judged.GetValueOrDefault((id, text)) ?? judged.FirstOrDefault(j => j.Key.Item1 == id && Same(j.Key.Item2, text)).Value;
        int better = 0, equal = 0, worse = 0, fresh = 0, before = 0, after = 0, asRecorded = 0, fixedCase = 0;
        foreach (var (item, text) in finals)
        {
            var was = Verdict(item.Id, item.First)!;
            if (Serves(was)) before++;
            var now = Plain(text) == Plain(item.First) ? was : Verdict(item.Id, text);
            if (now == null) { fresh++; Console.WriteLine($"  NOVO   {item.Id,-12} [{was}] {item.First}  ->  {text}"); continue; }
            if (Serves(now)) after++;
            int change = Score(now) - Score(was);
            if (change > 0) better++;
            else if (change < 0) { worse++; Console.WriteLine($"  PIOROU {item.Id,-12} [{was}] {item.First}  ->  [{now}] {text}"); }
            else equal++;
            if (Plain(text) != Plain(item.First))
            {
                if (Same(recorded[item.Id], text)) asRecorded++;
                if (!judged.ContainsKey((item.Id, text))) fixedCase++;
            }
        }
        Console.WriteLine($"servem: {before} antes, {after} depois, mais {fresh} de texto novo sem juiz; melhora/igual/piora {better}/{equal}/{worse}");
        Console.WriteLine($"trocas com o mesmo texto que a bancada gravou para o modelo: {asRecorded}; so a inicial difere da julgada: {fixedCase}; primeiras legendas que o programa poria no feminino: {feminized}");
        var times = ai.Times.Order().ToArray();
        if (times.Length > 0) Console.WriteLine($"tempo de {times.Length} pedidos (historia incluida): mediana {DiagnosticsService.Percentile(times, 0.5):F0} ms, p95 {DiagnosticsService.Percentile(times, 0.95):F0} ms, maior {times[^1]:F0} ms");
        Console.WriteLine(diagnostics.Ai.Report());
        return true;
    }

    private static string Plain(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>Igual, fora a maiuscula do comeco, que o programa conserta depois.</summary>
    private static bool Same(string a, string b) => a.Length == b.Length && a.Length > 0 && char.ToLowerInvariant(a[0]) == char.ToLowerInvariant(b[0]) && a.AsSpan(1).SequenceEqual(b.AsSpan(1));

    private static bool Serves(string verdict) => !verdict.Contains("errado");

    private static int Score(string verdict) => verdict.Split('/').Sum(v => v == "certo" ? 2 : v == "errado" ? 0 : 1);

    private static (List<Item>, Dictionary<(string, string), string>, Dictionary<string, string>, Dictionary<string, string>) Load(string bench)
    {
        using var exam = JsonDocument.Parse(File.ReadAllText(Path.Combine(bench, "prova_usada.json")));
        using var outputs = JsonDocument.Parse(File.ReadAllText(Path.Combine(bench, "saidas.json")));
        using var google = JsonDocument.Parse(File.ReadAllText(Path.Combine(bench, "google.json")));
        var systems = outputs.RootElement.GetProperty("systems").EnumerateObject()
            .ToDictionary(s => s.Name, s => s.Value.EnumerateObject().ToDictionary(i => i.Name, i => i.Value.GetString()!));
        var judged = new Dictionary<(string, string), string>();
        foreach (var ((id, system), verdict) in AiBench.Verdicts(bench))
            if (systems.TryGetValue(system, out var texts)) judged[(id, texts[id])] = verdict;
        var items = exam.RootElement.GetProperty("items").EnumerateArray()
            .Select(e => new Item(e.GetProperty("id").GetString()!, AiBench.Read(e), systems["G1"][e.GetProperty("id").GetString()!])).ToList();
        return (items, judged, systems["H1"], google.RootElement.GetProperty("cache").EnumerateObject().ToDictionary(c => c.Name, c => c.Value.GetString()!));
    }

    private static void ShowMemory(string when)
    {
        var read = VideoMemory.Read();
        string own = "?";
        using (var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>())
            if (factory.EnumAdapters1(0, out IDXGIAdapter1 adapter).Success)
                using (adapter)
                using (var third = adapter.QueryInterfaceOrNull<IDXGIAdapter3>())
                    if (third != null)
                    {
                        var info = third.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
                        own = $"orcamento {info.Budget / 1e9:F2} GB, uso deste processo {info.CurrentUsage / 1e9:F2} GB";
                    }
        Console.WriteLine($"memoria da placa, {when}: {(read == null ? "o Windows nao diz" : $"{read.Free / 1e9:F2} GB livres de {read.Total / 1e9:F2} ({read.Adapter})")}; QueryVideoMemoryInfo diria: {own}");
    }
}
