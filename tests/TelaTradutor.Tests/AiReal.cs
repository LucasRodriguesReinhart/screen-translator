using System.Diagnostics;
using System.Text.Json;
using TelaTradutor.Core;
using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.Tests;

/// <summary>
/// --ia-real pasta [pasta da medicao falas [--so-padrao]]: o caminho inteiro com os arquivos de verdade. Importa o modelo padrao e o
/// servidor da pasta para uma instalacao temporaria, sobe (duas vezes: a primeira numa pasta nova e a mais lenta), traduz os pedidos congelados (e falas da prova, comparando
/// com o que a bancada gravou), e remove tudo. O outro modelo roda direto da pasta. Usa a placa e cerca de 1,5 GB dela;
/// recusa rodar se ja houver um llama-server aberto. Nao baixa nada. Reprova com mais de 10% de estouros do limite de tempo,
/// ou com qualquer resposta diferente da que a bancada gravou.
/// </summary>
public static class AiReal
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static int _bad, _late, _different, _asked;

    public static int Run(string[] args)
    {
        string source = args[1];
        string? bench = args.Length > 2 ? args[2] : null;
        int lines = args.Length > 3 ? int.Parse(args[3]) : 10;
        if (Process.GetProcessesByName("llama-server").Length > 0)
        {
            Console.WriteLine("ha um llama-server aberto: nao rodo por cima dele");
            return 2;
        }

        var catalog = LocalAiCatalog.Official;
        // Com acento e espaco, como a pasta de muita gente ("C:\Users\João Conceição").
        string root = Path.Combine(Path.GetTempPath(), "tt ia João Conceição " + Guid.NewGuid().ToString("N"));
        var installer = new LocalAiInstaller(catalog, LocalAiServer.Http);
        try
        {
            var clock = Stopwatch.StartNew();
            var import = installer.ImportAsync(source, root, catalog.Default).GetAwaiter().GetResult();
            Check(import.Ok && installer.Probe(root).Ready(catalog.Default), $"importar da pasta: {import} em {clock.Elapsed.TotalSeconds:F1} s");
            foreach (var model in args.Contains("--so-padrao") ? [catalog.Default, catalog.Default] : catalog.Models.Prepend(catalog.Default))
            {
                bool imported = model == catalog.Default;
                string exe = imported ? LocalAiInstaller.ServerExe(root) : Directory.GetFiles(source, LocalAiInstaller.ServerExeName, SearchOption.AllDirectories)[0];
                string file = imported ? LocalAiInstaller.ModelPath(root, model) : Directory.GetFiles(source, model.File.Name, SearchOption.AllDirectories)[0];
                RunModel(model, new LocalAiServerOptions(exe, file) { LogPath = Path.Combine(root, "registro", model.Id + ".log") }, bench, lines);
            }
        }
        finally
        {
            if (Directory.Exists(Path.Combine(root, "registro"))) Directory.Delete(Path.Combine(root, "registro"), true);
            var gone = installer.UninstallAsync(root).GetAwaiter().GetResult();
            Check(gone.Ok && !Directory.Exists(root), "remover: " + gone);
        }
        Check(Process.GetProcessesByName("llama-server").Length == 0, "nenhum llama-server ficou aberto");
        Check(_late * 10 <= _asked, $"estouros do limite de tempo: {_late} de {_asked}");
        Check(_different == 0, $"respostas diferentes da bancada: {_different}");
        Console.WriteLine(_bad == 0 ? "\nRESULTADO: aprovado" : $"\nRESULTADO: {_bad} problema(s)");
        return _bad == 0 ? 0 : 1;
    }

    private static void RunModel(LocalAiModel model, LocalAiServerOptions options, string? bench, int lines)
    {
        Console.WriteLine($"\n== {model.Title}");
        using var server = new LocalAiServer(options);
        long start = Clock.ElapsedMilliseconds;
        server.StatusChanged += s => Console.WriteLine($"  {Clock.ElapsedMilliseconds - start,6} ms  {s.State} {(s.Failure == AiServerFailure.None ? "" : s.ToString())}");
        server.Start();
        while (server.Status.State is not (AiServerState.Ready or AiServerState.Failed)) Thread.Sleep(20);
        if (server.Status.State != AiServerState.Ready)
        {
            Check(false, "nao ficou pronto\n" + File.ReadAllText(options.LogPath!));
            return;
        }
        foreach (var line in File.ReadLines(options.LogPath!).Reverse().TakeWhile(l => !l.Contains("estado: Warming")).Where(l => l.Contains("aquecimento")).Reverse()) Console.WriteLine("  " + line[20..]);
        int pid = server.ProcessId!.Value;
        Check(AiTests.VisibleWindows(pid) == 0, "nenhuma janela");
        Console.WriteLine("  memoria pronto: " + Memory(pid));

        var translator = new ChatCompletionsTranslator(LocalAiServer.Http, () => server.Endpoint);
        var times = new List<double>();
        foreach (var (id, item, _, _, _, _) in AiFrozen.Cases) Ask(translator, id, item, null, times);

        if (bench != null)
        {
            bool index = model.Id.StartsWith("index");
            using var exam = JsonDocument.Parse(File.ReadAllText(Path.Combine(bench, "prova_usada.json")));
            using var recorded = JsonDocument.Parse(File.ReadAllText(Path.Combine(bench, index ? "saidas_index.json" : "saidas_hymt3.json")));
            var outputs = recorded.RootElement.GetProperty("systems").GetProperty(index ? "I1" : "H1");
            var withContext = exam.RootElement.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("previous").GetArrayLength() > 0).ToList();
            int step = Math.Max(1, withContext.Count / lines), same = 0, asked = 0;
            foreach (var item in withContext.Where((_, i) => i % step == 0).Take(lines))
            {
                string id = item.GetProperty("id").GetString()!;
                var request = AiBench.Read(item);
                string before = outputs.GetProperty(id).GetProperty("a").GetProperty("text").GetString()!;
                var expected = OutputChecks.Validate(before, request);
                asked++;
                if (Ask(translator, id, request, expected, times)) same++;
            }
            Console.WriteLine($"  iguais ao gravado pela bancada: {same} de {asked}");
        }

        // O servidor fecha ligacao parada: o pedido depois de um silencio nao pode falhar por isso.
        Thread.Sleep(7000);
        Ask(translator, "depois de 7 s parado", AiFrozen.Cases[0].Item, null, times);
        var sorted = times.Order().ToArray();
        Console.WriteLine($"  {times.Count} pedidos: mediana {DiagnosticsService.Percentile(sorted, 0.5):F0} ms, p95 {DiagnosticsService.Percentile(sorted, 0.95):F0} ms, maior {sorted[^1]:F0} ms");
        Console.WriteLine("  memoria no fim: " + Memory(pid));

        server.StopAsync().GetAwaiter().GetResult();
        Check(!AiTests.Alive(pid), "encerrou");
        string log = File.ReadAllText(options.LogPath!);
        bool eastAsian = log.Any(c => c is >= '\u3040' and <= '\u9fff' or >= '\uac00' and <= '\ud7a3');
        Check(!eastAsian && !log.Contains("Mina"), $"registro sem texto de tela ({log.Length} letras)");
    }

    /// <summary>Um pedido com o limite de tempo do programa. Devolve se saiu igual ao gravado pela bancada.</summary>
    private static bool Ask(ChatCompletionsTranslator translator, string id, AiRequest request, AiReply? expected, List<double> times)
    {
        var result = translator.TranslateAsync(request).GetAwaiter().GetResult();
        times.Add(result.Elapsed.TotalMilliseconds);
        _asked++;
        if (result.Rejection == AiRejection.Timeout) _late++;
        bool same = expected is { } e && e.Text == result.Text && e.Rejection == result.Rejection;
        string note = expected == null || same ? "" : $"   [bancada: {expected.Value.Text ?? expected.Value.Rejection.ToString()}]";
        Console.WriteLine($"  {result.Elapsed.TotalMilliseconds,5:F0} ms {result.PromptTokens,4}+{result.CompletionTokens,-3} {id,-12} {result.Text ?? "RECUSADA: " + result.Rejection}{note}");
        if (expected != null && !same && result.Rejection != AiRejection.Timeout) _different++;
        if (result.Rejection is AiRejection.Unreachable or AiRejection.Http or AiRejection.Malformed or AiRejection.Unsupported) Check(false, id + ": " + result.Rejection);
        return same;
    }

    private static string Memory(int pid)
    {
        using var process = Process.GetProcessById(pid);
        string video = "?";
        try
        {
            var category = new PerformanceCounterCategory("GPU Process Memory");
            double total = 0;
            foreach (var name in category.GetInstanceNames().Where(n => n.StartsWith($"pid_{pid}_")))
            {
                using var counter = new PerformanceCounter("GPU Process Memory", "Dedicated Usage", name, true);
                total += counter.NextValue();
            }
            video = $"{total / 1e6:F0} MB";
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        return $"placa {video}, RAM privada {process.PrivateMemorySize64 / 1e6:F0} MB, em uso {process.WorkingSet64 / 1e6:F0} MB";
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) _bad++;
        Console.WriteLine((ok ? "  ok     " : "  FALHOU ") + what);
    }
}
