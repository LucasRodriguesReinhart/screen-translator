using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Onde e como pedir: endereco base, forma de pedido, nome do modelo (so para servidor que exige) e chave.
/// </summary>
public sealed record AiEndpoint(string BaseUrl, ChatProtocol Protocol, string? Model = null, string? ApiKey = null)
{
    /// <summary>Servidor da propria pessoa: a forma de pedido sai do nome do modelo.</summary>
    public static AiEndpoint Custom(string baseUrl, string model, string? apiKey = null) => new(baseUrl, ChatProtocols.For(model), model, apiKey);

    /// <summary>Aceita o endereco com ou sem "/v1" e com ou sem o caminho completo; null quando nao e um endereco http.</summary>
    internal Uri? Completions
    {
        get
        {
            string url = BaseUrl.Trim().TrimEnd('/');
            if (url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) url = url[..^"/chat/completions".Length];
            if (!url.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) url += "/v1";
            return Uri.TryCreate(url + "/chat/completions", UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri : null;
        }
    }

    // A chave nao pode escapar para um registro por descuido.
    public override string ToString() => $"{Protocol.Name} em {BaseUrl}";
}

/// <summary>
/// Cliente da segunda etapa: um POST por fala em {base}/v1/chat/completions. O endereco e perguntado a cada pedido,
/// porque o servidor local muda de porta e de chave quando volta de uma queda; null = nao ha servidor agora.
/// Pode ser chamado de qualquer thread. Nao guarda nem registra texto nenhum.
/// </summary>
public sealed class ChatCompletionsTranslator : IContextTranslator
{
    /// <summary>Limite medido para o servidor local: em 1,0 s cabem 49 dos 50 ganhos da prova com a maquina carregada.</summary>
    public static readonly TimeSpan LocalTimeout = TimeSpan.FromSeconds(1);

    private const int LargestReply = 1 << 20;

    private readonly HttpClient _http;
    private readonly Func<AiEndpoint?> _endpoint;
    private readonly TimeSpan _timeout;

    public ChatCompletionsTranslator(HttpClient http, Func<AiEndpoint?> endpoint, TimeSpan? timeout = null)
    {
        _http = http;
        _endpoint = endpoint;
        _timeout = timeout ?? LocalTimeout;
    }

    public async Task<AiResult> TranslateAsync(AiRequest request, CancellationToken ct = default)
    {
        var clock = Stopwatch.StartNew();
        AiResult Refused(AiRejection why) => new(null, why, clock.Elapsed);

        if (ct.IsCancellationRequested) return Refused(AiRejection.Canceled);
        if (_endpoint() is not { } endpoint || endpoint.Completions is not { } uri) return Refused(AiRejection.Unreachable);
        if (endpoint.Protocol.Build(request, endpoint.Model) is not { } body) return Refused(AiRejection.Unsupported);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_timeout);
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (!string.IsNullOrWhiteSpace(endpoint.ApiKey)) message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + endpoint.ApiKey.Trim());
            using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                return Refused(AiRejection.Http) with { HttpStatus = (int)response.StatusCode, RetryAfter = RetryAfter(response) };
            await response.Content.LoadIntoBufferAsync(LargestReply, limit.Token).ConfigureAwait(false);
            byte[] reply = await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false);
            return Read(reply, endpoint.Protocol, request, clock);
        }
        catch (OperationCanceledException)
        {
            // Inclui o limite do proprio HttpClient, que tambem chega aqui como cancelamento.
            return Refused(ct.IsCancellationRequested ? AiRejection.Canceled : AiRejection.Timeout);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            return Refused(AiRejection.Malformed);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or NotSupportedException or FormatException)
        {
            // InvalidOperationException inclui o HttpClient ja descartado, quando o programa esta fechando.
            return Refused(AiRejection.Unreachable);
        }
    }

    private static AiResult Read(byte[] reply, ChatProtocol protocol, AiRequest request, Stopwatch clock)
    {
        try
        {
            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            string? content = null, finish = null;
            if (Child(root, "choices") is { ValueKind: JsonValueKind.Array } choices && choices.GetArrayLength() > 0)
            {
                content = Text(Child(Child(choices[0], "message"), "content"));
                finish = Text(Child(choices[0], "finish_reason"));
            }
            var read = protocol.Parse(content, finish, request);
            var usage = Child(root, "usage");
            return new AiResult(read.Text, read.Rejection, clock.Elapsed, Count(usage, "prompt_tokens"), Count(usage, "completion_tokens"));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: JSON certo com um texto que nao e Unicode valido (meio par substituto, UTF-8 quebrado).
            return new AiResult(null, AiRejection.Malformed, clock.Elapsed);
        }
    }

    private static JsonElement? Child(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement? e) => e is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;

    private static int Count(JsonElement? usage, string name) =>
        Child(usage, name) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out int value) ? value : 0;

    private static TimeSpan? RetryAfter(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: { } wait } => wait,
        { Date: { } when } when when > DateTimeOffset.UtcNow => when - DateTimeOffset.UtcNow,
        _ => null,
    };
}
