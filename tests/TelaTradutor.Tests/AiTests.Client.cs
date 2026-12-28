using System.Diagnostics;
using System.Text.Json;
using TelaTradutor.Core.Context.Ai;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

public static partial class AiTests
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false });

    private static string Completion(string content, string finish = "stop") =>
        JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = finish, message = new { role = "assistant", content } } }, usage = new { prompt_tokens = 70, completion_tokens = 9 } });

    private static AiResult Translate(AiEndpoint? endpoint, AiRequest request, int timeoutMs = 5000, CancellationToken ct = default) =>
        new ChatCompletionsTranslator(Http, () => endpoint, TimeSpan.FromMilliseconds(timeoutMs)).TranslateAsync(request, ct).GetAwaiter().GetResult();

    private static void Client()
    {
        var item = AiFrozen.Cases[1].Item;

        Test("ia cliente: manda o pedido congelado com a chave e le a resposta", () =>
        {
            using var server = new AiFakeServer(_ => FakeReply.Json(Completion("店主: Você está com uma cara ruim.\nYuki: só estou um pouco cansada.")));
            var result = Translate(new AiEndpoint(server.Url, ChatProtocols.HyMt, ApiKey: "abc"), item);
            Equal(AiRejection.None, result.Rejection);
            Equal("Só estou um pouco cansada.", result.Text);
            Equal((70, 9), (result.PromptTokens, result.CompletionTokens));
            Assert(server.Requests.TryDequeue(out var sent), "pedido nao chegou");
            Equal("/v1/chat/completions", sent!.Path);
            Equal("Bearer abc", sent.Headers["Authorization"]);
            Equal(AiFrozen.Cases[1].H1, sent.Body);
        });

        Test("ia cliente: sem chave nao ha cabecalho, e o endereco vale com /v1 ou com o caminho inteiro", () =>
        {
            using var server = new AiFakeServer(_ => FakeReply.Json(Completion("Só estou um pouco cansada.")));
            foreach (var tail in new[] { "", "/", "/v1", "/v1/", "/v1/chat/completions" })
                Equal(AiRejection.None, Translate(AiEndpoint.Custom(server.Url + tail, "qwen3-8b"), item).Rejection, tail);
            Assert(server.Requests.All(r => r.Path == "/v1/chat/completions" && !r.Headers.ContainsKey("Authorization") && r.Body.Contains("\"model\": \"qwen3-8b\"")), "pedido");
            Assert(!AiEndpoint.Custom(server.Url, "x", "segredo").ToString().Contains("segredo"), "chave no texto do endereco");
        });

        Test("ia cliente: limite de tempo e cancelamento voltam como motivo, na hora", () =>
        {
            using var server = new AiFakeServer(_ => new FakeReply { DelayMs = 3000 });
            var endpoint = new AiEndpoint(server.Url, ChatProtocols.HyMt);
            var clock = Stopwatch.StartNew();
            Equal(AiRejection.Timeout, Translate(endpoint, item, 150).Rejection);
            using var cancel = new CancellationTokenSource(150);
            Equal(AiRejection.Canceled, Translate(endpoint, item, 5000, cancel.Token).Rejection);
            Equal(AiRejection.Canceled, Translate(endpoint, item, 5000, new CancellationToken(true)).Rejection);
            Assert(clock.ElapsedMilliseconds < 2500, $"demorou {clock.ElapsedMilliseconds} ms");
        });

        Test("ia cliente: corpo que chega aos poucos tambem respeita o limite", () =>
        {
            using var server = new AiFakeServer(_ => new FakeReply { Body = new byte[200_000], PauseMs = 400 });
            Equal(AiRejection.Timeout, Translate(new AiEndpoint(server.Url, ChatProtocols.HyMt), item, 300).Rejection);
        });

        Test("ia cliente: servidor fora do ar, ligacao cortada e endereco invalido", () =>
        {
            int port;
            using (var gone = new AiFakeServer(_ => new FakeReply())) port = gone.Port;
            Equal(AiRejection.Unreachable, Translate(new AiEndpoint($"http://127.0.0.1:{port}", ChatProtocols.HyMt), item).Rejection);
            using var cut = new AiFakeServer(_ => new FakeReply { Body = new byte[500], CutAfter = 100 });
            Equal(AiRejection.Unreachable, Translate(new AiEndpoint(cut.Url, ChatProtocols.HyMt), item).Rejection);
            Equal(AiRejection.Unreachable, Translate(null, item).Rejection);
            Equal(AiRejection.Unreachable, Translate(AiEndpoint.Custom("nao e um endereco", "x"), item).Rejection);
            Equal(AiRejection.Unreachable, Translate(AiEndpoint.Custom("file:///c:/x", "x"), item).Rejection);
        });

        Test("ia cliente: erro http traz o codigo e a espera pedida", () =>
        {
            using var server = new AiFakeServer(_ => new FakeReply { Status = 429, Headers = { ["Retry-After"] = "20" } });
            var result = Translate(new AiEndpoint(server.Url, ChatProtocols.HyMt), item);
            Equal((AiRejection.Http, 429, TimeSpan.FromSeconds(20)), (result.Rejection, result.HttpStatus, result.RetryAfter ?? default));
        });

        Test("ia cliente: resposta fora do formato e recusada, e lingua nao atendida nem sai do programa", () =>
        {
            string reply = "";
            using var server = new AiFakeServer(_ => FakeReply.Json(reply));
            var endpoint = new AiEndpoint(server.Url, ChatProtocols.HyMt);
            foreach (var bad in new[] { "", "<html>", "[]", "{}", "{\"choices\":[]}", "{\"choices\":[{\"message\":{\"content\":[1]},\"finish_reason\":\"stop\"}]}",
                """{"choices":[{"message":{"content":"\ud83d"},"finish_reason":"stop"}]}""" })
            {
                reply = bad;
                Equal(AiRejection.Malformed, Translate(endpoint, item).Rejection, bad);
            }
            reply = "\"" + new string('x', 2_000_000) + "\"";
            Equal(AiRejection.Malformed, Translate(endpoint, item).Rejection, "grande demais");
            reply = Completion("Só estou", "length");
            Equal(AiRejection.Truncated, Translate(endpoint, item).Rejection);
            int before = server.Requests.Count;
            Equal(AiRejection.Unsupported, Translate(endpoint, item with { TargetLanguage = "es" }).Rejection);
            Equal(before, server.Requests.Count);
        });
    }
}
