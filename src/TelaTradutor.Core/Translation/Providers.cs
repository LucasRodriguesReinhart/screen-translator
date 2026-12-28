using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace TelaTradutor.Core.Translation;

public sealed record TranslationResult(string Text, string? DetectedLanguage)
{
    /// <summary>
    /// Veio da reserva: so vale enquanto ela estiver em uso (com o principal de volta, o texto e
    /// pedido a ele) e nao vai para o arquivo de traducoes guardadas.
    /// </summary>
    public bool FromBackup { get; init; }
}

public sealed class TranslationException : Exception
{
    public bool RateLimited { get; }
    public bool BadCredentials { get; }
    public TranslationException(string message, bool rateLimited = false, bool badCredentials = false, Exception? inner = null)
        : base(message, inner)
    {
        RateLimited = rateLimited;
        BadCredentials = badCredentials;
    }
}

public interface ITranslationProvider
{
    string Name { get; }
    /// <summary>Identificador fixo para a chave do cache: o nome de exibicao muda enquanto a reserva esta em uso.</summary>
    string CacheId => Name;
    /// <summary>True enquanto quem responde e a reserva, e nao o servico principal.</summary>
    bool UsingBackup => false;
    int MaxItems { get; }
    int MaxChars { get; }
    /// <summary>source = null significa deteccao automatica.</summary>
    Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct);
    /// <summary>Abre a conexao antes do primeiro texto, sem gastar um pedido de traducao.</summary>
    Task WarmUpAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Somente servicos gratuitos. Azure e GoogleCloud ficaram so para ler preferencias
/// antigas: viram GoogleWeb.
/// </summary>
public enum ProviderKind { GoogleWeb, DeepL, Azure, GoogleCloud }

public static class ProviderFactory
{
    public static ITranslationProvider Create(ProviderKind kind, HttpClient http, string? key, string? region) => kind switch
    {
        ProviderKind.DeepL => new FallbackProvider(new DeepLProvider(http, RequireFree(key)), new GoogleWebProvider(http)),
        _ => new FallbackProvider(new GoogleWebProvider(http, new HedgePolicy()), new MyMemoryProvider(http)),
    };

    /// <summary>So o plano DeepL API Free (sem cobranca); suas chaves terminam em ":fx".</summary>
    private static string RequireFree(string? key)
    {
        var k = Require(key, "DeepL");
        if (!k.EndsWith(":fx", StringComparison.Ordinal))
            throw new TranslationException("Use uma chave do plano gratuito DeepL API Free (termina em \":fx\"). Chaves pagas não são aceitas.", badCredentials: true);
        return k;
    }

    private static string Require(string? key, string name) => string.IsNullOrWhiteSpace(key)
        ? throw new TranslationException($"Informe a chave de API do {name} nas configurações.", badCredentials: true)
        : key.Trim();
}

public abstract class HttpProvider : ITranslationProvider
{
    private readonly HttpClient _http;
    protected HttpProvider(HttpClient http) => _http = http;

    public abstract string Name { get; }
    public abstract string CacheId { get; }
    public virtual int MaxItems => 50;
    public virtual int MaxChars => 5000;

    public abstract Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct);

    public virtual Task WarmUpAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>So abre a conexao (DNS, TCP, TLS): nenhum texto e enviado e a resposta nao importa.</summary>
    protected async Task OpenConnectionAsync(string url, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url) { Version = _http.DefaultRequestVersion, VersionPolicy = _http.DefaultVersionPolicy };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException) { }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Pedido que pode ganhar uma segunda tentativa: se a primeira passar do corte, sai outra em
    /// paralelo e vale a que responder primeiro. A segunda vai em HTTP/1.1 para sair por outra
    /// conexao: se a primeira empacou na rede, a mesma conexao empacaria junto.
    /// </summary>
    protected async Task<JsonDocument> SendAsync(Func<HttpRequestMessage> build, HedgePolicy? hedge, CancellationToken ct)
    {
        if (hedge == null) return await AttemptAsync(build(), SendAsync, ct).ConfigureAwait(false);

        using var race = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var watch = Stopwatch.StartNew();
        var first = AttemptAsync(build(), SendAsync, race.Token);
        Task<JsonDocument>? second = null, winner = null;
        try
        {
            var slow = Task.Delay(hedge.CutoffMs, race.Token);
            if (await Task.WhenAny(first, slow).ConfigureAwait(false) == slow && !ct.IsCancellationRequested && hedge.TryTake())
                second = AttemptAsync(build(), ExchangeAsync, race.Token);

            var done = second == null ? first : await Task.WhenAny(first, second).ConfigureAwait(false);
            if (second != null && !done.IsCompletedSuccessfully)
            {
                // A que voltou primeiro falhou: a outra ainda pode responder.
                done = done == first ? second : first;
                await Task.WhenAny(done).ConfigureAwait(false);
                // Nenhuma respondeu: o limite de uso pesa mais (muda a espera); senao vale o erro da primeira.
                if (!done.IsCompletedSuccessfully) done = HitLimit(second) ? second : first;
            }
            var json = await done.ConfigureAwait(false);
            winner = done;
            hedge.Record(watch.Elapsed.TotalMilliseconds);
            return json;
        }
        finally
        {
            if (HitLimit(first) || HitLimit(second)) hedge.NoteLimit();
            race.Cancel();
            if (first != winner) Discard(first);
            if (second != null && second != winner) Discard(second);
        }
    }

    private static bool HitLimit(Task? attempt) =>
        attempt?.Exception?.InnerException is TranslationException { RateLimited: true } or TranslationException { BadCredentials: true };

    /// <summary>A tentativa que perdeu: ninguem espera por ela, mas a resposta (ou o erro) precisa ser recolhida.</summary>
    private static void Discard(Task<JsonDocument> attempt) => attempt.ContinueWith(static t =>
    {
        if (t.IsCompletedSuccessfully) t.Result.Dispose();
        else _ = t.Exception;
    }, TaskScheduler.Default);

    private static async Task<JsonDocument> AttemptAsync(HttpRequestMessage request,
        Func<HttpRequestMessage, CancellationToken, Task<JsonDocument>> send, CancellationToken ct)
    {
        using (request) return await send(request, ct).ConfigureAwait(false);
    }

    protected Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Pedido montado a mao nao herda a versao padrao do HttpClient (so GetAsync e PostAsync herdam).
        request.Version = _http.DefaultRequestVersion;
        request.VersionPolicy = _http.DefaultVersionPolicy;
        return ExchangeAsync(request, ct);
    }

    private async Task<JsonDocument> ExchangeAsync(HttpRequestMessage request, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException($"{Name}: sem conexão. Verifique a internet.", inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException($"{Name}: o serviço demorou demais para responder.", inner: ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode == 456)
                throw new TranslationException($"{Name}: limite de uso atingido.", rateLimited: true);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new TranslationException($"{Name}: chave de API recusada.", badCredentials: true);
            if (!response.IsSuccessStatusCode)
                throw new TranslationException($"{Name}: erro HTTP {(int)response.StatusCode}.");
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                return await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch (JsonException ex)
            {
                throw new TranslationException($"{Name}: resposta inválida.", inner: ex);
            }
        }
    }

    protected static void CheckCount(string name, int expected, int actual)
    {
        if (expected != actual) throw new TranslationException($"{name}: resposta incompleta ({actual}/{expected}).");
    }
}

/// <summary>
/// Endpoint web do Google, sem chave. NAO e uma API oficial: pode limitar ou
/// mudar sem aviso. Existe para o programa funcionar sem configuracao.
/// </summary>
public sealed class GoogleWebProvider : HttpProvider
{
    private readonly HedgePolicy? _hedge;

    /// <summary>hedge = null: sem segunda tentativa (o Google como reserva de outro servico).</summary>
    public GoogleWebProvider(HttpClient http, HedgePolicy? hedge = null) : base(http) => _hedge = hedge;

    public override string Name => "Google (gratuito, não oficial)";
    public override string CacheId => "google";
    public override int MaxItems => 16;
    public override int MaxChars => 2000;

    public override async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        var url = "https://translate.googleapis.com/translate_a/t?client=gtx&sl=" + Uri.EscapeDataString(source ?? "auto") +
                  "&tl=" + Uri.EscapeDataString(target) + "&format=text";
        using var json = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(texts.Select(t => new KeyValuePair<string, string>("q", t))),
        }, _hedge, ct).ConfigureAwait(false);
        return Parse(json.RootElement, texts.Count, source != null);
    }

    public override Task WarmUpAsync(CancellationToken ct) => OpenConnectionAsync("https://translate.googleapis.com/", ct);

    /// <summary>
    /// Formatos observados: ["t1","t2"] (idioma informado), [["t1","ja"],["t2","en"]]
    /// (deteccao automatica).
    /// </summary>
    public static IReadOnlyList<TranslationResult> Parse(JsonElement root, int expected, bool sourceGiven)
    {
        if (root.ValueKind != JsonValueKind.Array) throw new TranslationException("Google: formato inesperado.");
        var list = new List<TranslationResult>(expected);
        foreach (var item in root.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String) list.Add(new TranslationResult(WebUtility.HtmlDecode(item.GetString()!), null));
            else if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() > 0)
                list.Add(new TranslationResult(WebUtility.HtmlDecode(item[0].GetString() ?? ""),
                    item.GetArrayLength() > 1 && item[1].ValueKind == JsonValueKind.String ? item[1].GetString() : null));
        }
        CheckCount("Google", expected, list.Count);
        return list;
    }
}

public sealed class DeepLProvider : HttpProvider
{
    private readonly string _key;
    public DeepLProvider(HttpClient http, string key) : base(http) => _key = key;

    public override string Name => "DeepL Free";
    public override string CacheId => "deepl";

    public static string TargetCode(string code) => code switch
    {
        "pt-BR" or "pt" => "PT-BR",
        "pt-PT" => "PT-PT",
        "en" => "EN-US",
        "zh-CN" => "ZH-HANS",
        "zh-TW" => "ZH-HANT",
        _ => code.ToUpperInvariant(),
    };

    public override async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        const string host = "api-free.deepl.com";
        var body = new Dictionary<string, object> { ["text"] = texts, ["target_lang"] = TargetCode(target) };
        if (source != null) body["source_lang"] = source.Split('-')[0].ToUpperInvariant();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{host}/v2/translate")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("DeepL-Auth-Key", _key);
        using var json = await SendAsync(request, ct).ConfigureAwait(false);
        var list = json.RootElement.GetProperty("translations").EnumerateArray()
            .Select(t => new TranslationResult(t.GetProperty("text").GetString()!,
                t.TryGetProperty("detected_source_language", out var d) ? d.GetString()?.ToLowerInvariant() : null))
            .ToList();
        CheckCount(Name, texts.Count, list.Count);
        return list;
    }
}

/// <summary>
/// MyMemory: API publica gratuita, sem chave, com limite diario de uso. Serve de
/// reserva quando o servico principal falha.
/// </summary>
public sealed class MyMemoryProvider : HttpProvider
{
    public MyMemoryProvider(HttpClient http) : base(http) { }

    public override string Name => "MyMemory (gratuito)";
    public override string CacheId => "mymemory";
    public override int MaxItems => 16;
    public override int MaxChars => 2000;

    public override async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        var results = new TranslationResult[texts.Count];
        using var limit = new SemaphoreSlim(4);
        await Task.WhenAll(texts.Select(async (text, i) =>
        {
            await limit.WaitAsync(ct).ConfigureAwait(false);
            try { results[i] = await OneAsync(text, source, target, ct).ConfigureAwait(false); }
            finally { limit.Release(); }
        })).ConfigureAwait(false);
        return results;
    }

    private async Task<TranslationResult> OneAsync(string text, string? source, string target, CancellationToken ct)
    {
        // A API aceita no maximo 500 bytes por pedido.
        if (Encoding.UTF8.GetByteCount(text) > 500) throw new TranslationException(Name + ": trecho longo demais para a reserva.");
        var pair = (source ?? "autodetect") + "|" + target;
        var url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) + "&langpair=" + Uri.EscapeDataString(pair);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var json = await SendAsync(request, ct).ConfigureAwait(false);
        return Parse(json.RootElement, Name);
    }

    public static TranslationResult Parse(JsonElement root, string name)
    {
        if (root.TryGetProperty("quotaFinished", out var quota) && quota.ValueKind == JsonValueKind.True)
            throw new TranslationException(name + ": limite diário gratuito atingido.", rateLimited: true);
        int status = root.TryGetProperty("responseStatus", out var st) && st.TryGetInt32(out var code) ? code : 200;
        if (status == 429) throw new TranslationException(name + ": limite de uso atingido.", rateLimited: true);
        if (status != 200) throw new TranslationException($"{name}: erro {status}.");
        var data = root.GetProperty("responseData");
        var text = data.GetProperty("translatedText").GetString() ?? "";
        if (text.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
            throw new TranslationException(name + ": limite diário gratuito atingido.", rateLimited: true);
        string? detected = data.TryGetProperty("detectedLanguage", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
        return new TranslationResult(WebUtility.HtmlDecode(text), detected);
    }
}

/// <summary>Usa o principal; se ele falhar ou atingir o limite, passa para a reserva por um tempo.</summary>
public sealed class FallbackProvider : ITranslationProvider
{
    private readonly ITranslationProvider _primary, _backup;
    private long _primaryBlockedUntil;

    public FallbackProvider(ITranslationProvider primary, ITranslationProvider backup)
    {
        _primary = primary;
        _backup = backup;
    }

    public bool UsingBackup => Environment.TickCount64 < Volatile.Read(ref _primaryBlockedUntil);
    public string Name => UsingBackup ? $"{_backup.Name} (reserva de {_primary.Name})" : _primary.Name;
    /// <summary>A cadeia e uma so para o cache, esteja o principal ou a reserva respondendo.</summary>
    public string CacheId => _primary.CacheId;
    public int MaxItems => Math.Min(_primary.MaxItems, _backup.MaxItems);
    public int MaxChars => Math.Min(_primary.MaxChars, _backup.MaxChars);

    public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        if (!UsingBackup)
        {
            try { return await _primary.TranslateAsync(texts, source, target, ct).ConfigureAwait(false); }
            catch (TranslationException ex) when (!ex.BadCredentials)
            {
                // Limite: descansa o principal por mais tempo que numa falha comum.
                Volatile.Write(ref _primaryBlockedUntil, Environment.TickCount64 + (ex.RateLimited ? 120_000 : 30_000));
                try { return await BackupAsync(texts, source, target, ct).ConfigureAwait(false); }
                catch (TranslationException) { throw ex; }
            }
        }
        try { return await BackupAsync(texts, source, target, ct).ConfigureAwait(false); }
        catch (TranslationException)
        {
            // Reserva tambem falhou: volta a tentar o principal.
            Volatile.Write(ref _primaryBlockedUntil, 0);
            return await _primary.TranslateAsync(texts, source, target, ct).ConfigureAwait(false);
        }
    }

    private async Task<IReadOnlyList<TranslationResult>> BackupAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        var results = await _backup.TranslateAsync(texts, source, target, ct).ConfigureAwait(false);
        return results.Select(r => r with { FromBackup = true }).ToList();
    }

    public Task WarmUpAsync(CancellationToken ct) => _primary.WarmUpAsync(ct);
}
