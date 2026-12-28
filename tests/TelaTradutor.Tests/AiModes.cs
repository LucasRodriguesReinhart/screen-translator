using System.Text;
using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.Tests;

/// <summary>
/// Modos da IA no exe de testes: --ia-bancada pasta (contas com as gravacoes), --ia-real pasta (servidor de verdade) e
/// dois processos internos dos testes: --ia-falso modo (faz as vezes do llama-server) e --ia-pai modo (programa que
/// liga o servidor e depois e encerrado a forca).
/// </summary>
public static class AiModes
{
    public static int Run(string mode, string[] args) => mode switch
    {
        "--ia-bancada" => AiBench.Run(args[^1]),
        "--ia-real" => AiReal.Run(args[^1]),
        "--ia-falso" => FakeServer(args[1], int.Parse(args[Array.IndexOf(args, "--port") + 1])),
        "--ia-pai" => Parent(args[1]),
        _ => 2,
    };

    /// <summary>Opcoes que usam este exe como servidor; o modelo precisa existir, entao vai o proprio exe com nome de modelo.</summary>
    public static LocalAiServerOptions FakeOptions(string mode, string model) => new(Environment.ProcessPath!, model)
    {
        LeadingArguments = ["--ia-falso", mode],
        StartLimit = TimeSpan.FromSeconds(20), WarmupLimit = TimeSpan.FromSeconds(10),
        RetryWaits = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200)],
    };

    private static int FakeServer(string mode, int port)
    {
        // Nunca sobrevive a um teste que deu errado.
        using var limit = new Timer(_ => Environment.Exit(9), null, 60_000, Timeout.Infinite);
        Console.WriteLine($"I srv listening on {port}; extra={Environment.GetEnvironmentVariable("LLAMA_ARG_TT")}");
        if (mode == "sai") return 3;
        if (mode == "sem-dll") return unchecked((int)0xC0000135);
        string? key = Environment.GetEnvironmentVariable("LLAMA_API_KEY");
        int healthChecks = 0, posts = 0;
        using var server = new AiFakeServer(request =>
        {
            if (request.Path == "/health") return new FakeReply { Status = mode == "mudo" || Interlocked.Increment(ref healthChecks) < 3 ? 503 : 200 };
            if (key == null || request.Headers.GetValueOrDefault("Authorization") != "Bearer " + key) return new FakeReply { Status = 401 };
            Console.WriteLine("I srv corpo: " + request.Body);
            Console.WriteLine("I ggml_vulkan: tudo bem");
            if (mode == "aquece-mal") return new FakeReply { Status = 500 };
            if (mode == "cai" && Interlocked.Increment(ref posts) == 2) Environment.Exit(5);
            return FakeReply.Json("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"Olá."}}]}""");
        }, port);
        Thread.Sleep(Timeout.Infinite);
        return 0;
    }

    private static int Parent(string model)
    {
        var server = new LocalAiServer(FakeOptions("normal", model));
        server.StatusChanged += s => { if (s.State == AiServerState.Ready) Console.WriteLine("pronto " + server.ProcessId); };
        server.Start();
        Thread.Sleep(60_000);
        return 0;
    }
}
