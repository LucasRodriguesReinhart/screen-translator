using System.Diagnostics;
using System.Net;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Tradutor de mentira com a resposta escolhida pelo teste; anota o idioma pedido em cada lote.
/// Como o Google, so diz o idioma detectado ("xx") quando o pedido vem em automatico.
/// </summary>
public sealed class ScriptedProvider : ITranslationProvider
{
    private readonly List<(string? Source, string[] Texts)> _batches = new();
    public Func<string, string> Reply = t => "pt:" + t;
    /// <summary>Resposta que depende do idioma pedido (null = automatico); sem ela vale Reply.</summary>
    public Func<string, string?, string>? ReplyBySource;
    /// <summary>O idioma que ele diz ter detectado; sem isto, "xx".</summary>
    public Func<string, string>? Language;
    public int DelayMs;
    public volatile bool Fail;
    public string Name { get; init; } = "Roteiro";
    public int MaxItems { get; init; } = 10;
    public int MaxChars => 100_000;
    public bool AppliesTerms { get; init; }

    /// <summary>Copia dos lotes recebidos ate agora (a fila continua trabalhando em outra thread).</summary>
    public List<(string? Source, string[] Texts)> Log { get { lock (_batches) return _batches.ToList(); } }
    public int Sent => Log.Sum(b => b.Texts.Length);
    public List<string> Texts => Log.SelectMany(b => b.Texts).ToList();

    public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        lock (_batches) _batches.Add((source, texts.ToArray()));
        if (DelayMs > 0) await Task.Delay(DelayMs, ct);
        if (Fail) throw new TranslationException("falha simulada");
        return texts.Select(t => new TranslationResult(ReplyBySource?.Invoke(t, source) ?? Reply(t), source == null ? Language?.Invoke(t) ?? "xx" : null)).ToList();
    }
}

/// <summary>Etapa A da traducao: rede, chave do cache, numeros que mudam, idioma da sessao e os pequenos.</summary>
public static class TranslationTests
{
    private static bool Cached(TranslationService service, string text, string expected) =>
        service.TryGetCached(text, out var r) && r.Text == expected;

    private static void WaitCached(TranslationService service, string text, string expected) =>
        Assert(SpinWait.SpinUntil(() => Cached(service, text, expected), 5000), $"'{text}' nao chegou como '{expected}'");

    private static OcrLine Line(string text, int x, int y, int w, int h) => new()
    {
        Text = text, Bounds = new RectI(x, y, w, h), Box = RotatedBox.FromRect(new RectI(x, y, w, h)),
        Confidence = 0.95f, DetectionScore = 0.9f,
    };

    private static string TempFile() => Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".dat");

    public static void Run()
    {
        Network();
        Resilience();
        Cache();
        Numbers();
        Session();
        Small();
    }

    // ------------------------------------------------------------------ A1: rede

    private static void Network()
    {
        Test("rede: conexao parada vive minutos, HTTP/2 e compressao", () =>
        {
            using var handler = TranslationHttp.CreateHandler();
            Assert(handler.PooledConnectionIdleTimeout >= TimeSpan.FromMinutes(5), "conexao parada some cedo: " + handler.PooledConnectionIdleTimeout);
            // Medido na rede real: o servidor responde aos pings e encerra a conexao parada no mesmo prazo. Ping
            // so com um pedido esperando (o ganho esta medido em "conexao que morre em silencio").
            Equal(HttpKeepAlivePingPolicy.WithActiveRequests, handler.KeepAlivePingPolicy, "nenhum ping com a conexao parada");
            Assert(handler.PooledConnectionLifetime <= TimeSpan.FromMinutes(15), "a conexao e refeita de tempos em tempos");
            Assert(handler.AutomaticDecompression.HasFlag(DecompressionMethods.GZip), "compressao");
            using var http = TranslationHttp.Create("Teste/1.0");
            Equal(HttpVersion.Version20, http.DefaultRequestVersion, "versao pedida");
            Equal(HttpVersionPolicy.RequestVersionOrLower, http.DefaultVersionPolicy, "aceita HTTP/1.1 se o servidor nao falar HTTP/2");
            Equal(TimeSpan.FromSeconds(12), http.Timeout, "tempo maximo do pedido");
            Equal("Teste/1.0", http.DefaultRequestHeaders.UserAgent.ToString());
        });

        Test("rede: conexao que morre em silencio e trocada durante o proprio pedido", () =>
        {
            using var server = new DeadHttp2Server();
            using var http = server.Client(TranslationHttp.CreateHandler());
            var watch = Stopwatch.StartNew();
            var result = new GoogleWebProvider(http).TranslateAsync(new[] { "x" }, "en", "pt-BR", default).Result;
            Console.WriteLine($"         resposta depois de {watch.ElapsedMilliseconds} ms (o limite do pedido e 12000)");
            Equal("pt:ok", result[0].Text);
            Equal(2, server.Connections, "a nova tentativa abriu outra conexao");
            Assert(watch.ElapsedMilliseconds < 11_000, "demorou a perceber a conexao morta");
        });

        Test("rede: ligar abre a conexao sem pedir traducao, e os pedidos seguintes a reaproveitam", () =>
        {
            using var server = new FakeHttpServer();
            using var http = server.Client();
            var provider = ProviderFactory.Create(ProviderKind.GoogleWeb, http, null, null);
            provider.WarmUpAsync(default).Wait();
            var warm = server.Requests;
            Equal(1, warm.Count, "pedidos ao ligar");
            Equal("HEAD /", warm[0].Method + " " + warm[0].Path, "ligar so abre a conexao");
            for (int i = 0; i < 6; i++)
            {
                var result = provider.TranslateAsync(new[] { "linha " + i, "outra" }, i % 2 == 0 ? null : "ja", "pt-BR", default).Result;
                Equal("pt:linha " + i, result[0].Text);
                Equal(i % 2 == 0 ? "en" : null, result[0].DetectedLanguage, "idioma detectado so no automatico");
            }
            Equal(6, server.Posts.Count, "um pedido por lote");
            Assert(server.Posts.All(p => p.Path.StartsWith("/translate_a/t?client=gtx&sl=")), "endereco do pedido");
            Equal(1, server.Connections, "conexoes abertas");
        });

        Test("rede: limite de uso e tempo esgotado viram erro de traducao", () =>
        {
            // Qualquer outra excecao derrubaria o trabalhador da fila em vez de virar "servico fora do ar".
            using var server = new FakeHttpServer(seen => seen.Body.Contains("lento")
                ? FakeHttpServer.Google(seen) with { DelayMs = 5000 }
                : new FakeHttpServer.Reply("", 429));
            using var http = server.Client();
            http.Timeout = TimeSpan.FromMilliseconds(700);
            var provider = new GoogleWebProvider(http);
            try { provider.TranslateAsync(new[] { "a" }, null, "pt", default).Wait(); Assert(false, "deveria acusar limite"); }
            catch (AggregateException ex) when (ex.InnerException is TranslationException { RateLimited: true }) { }
            try { provider.TranslateAsync(new[] { "lento" }, null, "pt", default).Wait(); Assert(false, "deveria falhar"); }
            catch (AggregateException ex) when (ex.InnerException is TranslationException { RateLimited: false } error)
            {
                Assert(error.Message.Contains("demorou"), error.Message);
            }
            Equal(2, server.Posts.Count, "um pedido por texto: nada e repetido por conta propria");
        });
    }

    /// <summary>Transporte de mentira: falha as primeiras vezes como uma conexao que caiu parada.</summary>
    private sealed class Flaky : HttpMessageHandler
    {
        public int FailFirst;
        public readonly List<(string Host, string Method, Version Version, HttpVersionPolicy Policy, string Body)> Seen = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            lock (Seen) Seen.Add((request.RequestUri!.Host, request.Method.Method, request.Version, request.VersionPolicy, body));
            if (FailFirst > 0) { FailFirst--; throw new HttpRequestException("conexao encerrada"); }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[[\"ola\",\"en\"]]") };
        }
    }

    /// <summary>Servico com limite de tempo proprio: acusa como cancelamento, sem ninguem ter cancelado.</summary>
    private sealed class OwnTimeout : ITranslationProvider
    {
        public int Calls;
        public volatile bool Slow = true;
        public string Name => "Lento";
        public int MaxItems => 10;
        public int MaxChars => 1000;
        public Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (Slow) throw new OperationCanceledException("limite proprio");
            return Task.FromResult<IReadOnlyList<TranslationResult>>(texts.Select(t => new TranslationResult("pt:" + t, "en")).ToList());
        }
    }

    private sealed class WarmCounter : ITranslationProvider
    {
        public int Warm;
        public string Name => "Contador";
        public int MaxItems => 10;
        public int MaxChars => 1000;
        public Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<TranslationResult>>(texts.Select(t => new TranslationResult("pt:" + t, "en")).ToList());
        public Task WarmUpAsync(CancellationToken ct) { Interlocked.Increment(ref Warm); return Task.CompletedTask; }
    }

    private static void Resilience()
    {
        Test("rede: erro de conexao e tentado mais uma vez, sem descansar o servico", () =>
        {
            using var transport = new Flaky { FailFirst = 1 };
            using var http = FakeHttpServer.LikeProduct(transport, "Teste/1.0");
            var provider = ProviderFactory.Create(ProviderKind.GoogleWeb, http, null, null);
            Equal("ola", provider.TranslateAsync(new[] { "hello there" }, null, "pt-BR", default).Result[0].Text);
            Equal(2, transport.Seen.Count, "pedidos");
            Assert(transport.Seen.All(s => s.Host == "translate.googleapis.com" && s.Body == "q=hello+there"), "a segunda tentativa leva o mesmo texto ao mesmo servico");
            Assert(transport.Seen.All(s => s.Version == HttpVersion.Version20 && s.Policy == HttpVersionPolicy.RequestVersionOrLower), "versao e politica em cada pedido");
            Assert(!provider.UsingBackup, "o principal nao descansa");
        });

        Test("rede: sem conexao de verdade, duas tentativas e a reserva assume", () =>
        {
            using var transport = new Flaky { FailFirst = 1000 };
            using var http = FakeHttpServer.LikeProduct(transport, "Teste/1.0");
            var provider = ProviderFactory.Create(ProviderKind.GoogleWeb, http, null, null);
            try { provider.TranslateAsync(new[] { "hello" }, null, "pt-BR", default).Wait(); Assert(false, "deveria falhar"); }
            catch (AggregateException ex) when (ex.InnerException is TranslationException) { }
            Equal(2, transport.Seen.Count(s => s.Host == "translate.googleapis.com"), "tentativas no principal");
            Equal(2, transport.Seen.Count(s => s.Host == "api.mymemory.translated.net"), "tentativas na reserva");
            Assert(provider.UsingBackup, "o principal descansa");
        });

        Test("rede: conectar tem limite de 4 s", () =>
        {
            using var handler = TranslationHttp.CreateHandler();
            Equal(TimeSpan.FromSeconds(4), handler.ConnectTimeout);
        });

        Test("rede: limite de tempo do proprio servico passa para a reserva", () =>
        {
            var primary = new OwnTimeout();
            var chain = new FallbackProvider(primary, new ScriptedProvider());
            Equal("pt:oi", chain.TranslateAsync(new[] { "oi" }, null, "pt", default).Result[0].Text);
            Assert(chain.UsingBackup, "conta como falha do principal");
        });

        Test("rede: limite de tempo do proprio servico nao encerra o trabalhador da fila", () =>
        {
            var provider = new OwnTimeout();
            var service = new TranslationService(provider, null, "pt", new(100), concurrency: 1);
            try
            {
                service.SetWanted(new[] { "um" });
                Assert(SpinWait.SpinUntil(() => service.Health == ServiceHealth.Offline, 5000), "a falha aparece como servico fora do ar");
                Assert(service.LastError!.Contains("demorou"), service.LastError);
                provider.Slow = false;
                service.SetWanted(new[] { "um" });
                WaitCached(service, "um", "pt:um");
            }
            finally { service.DisposeAsync().AsTask().Wait(); }
        });

        Test("rede: conexao conferida uma vez por periodo parado", () =>
        {
            var provider = new WarmCounter();
            var service = new TranslationService(provider, null, "pt", new(100), concurrency: 1) { WarmUpAfterMs = 150 };
            try
            {
                Equal(1, provider.Warm, "ao ligar");
                for (int i = 0; i < 5; i++) service.Expect();
                Equal(1, provider.Warm, "com pedido recente, nada");
                Thread.Sleep(200);
                for (int i = 0; i < 5; i++) service.Expect();
                Equal(2, provider.Warm, "uma vez depois da pausa");
                Thread.Sleep(200);
                service.SetWanted(new[] { "um" });
                WaitCached(service, "um", "pt:um");
                service.Expect();
                Equal(2, provider.Warm, "o pedido conta como uso da conexao");
            }
            finally { service.DisposeAsync().AsTask().Wait(); }
        });
    }

    // ------------------------------------------------------------------ A2: chave do cache

    private static void Cache()
    {
        Test("cache: reserva em uso nao duplica pedidos nem vai para o arquivo", () =>
        {
            var primary = new ScriptedProvider { Name = "Principal" };
            var backup = new ScriptedProvider { Name = "Reserva", Reply = t => "bk:" + t };
            var chain = new FallbackProvider(primary, backup);
            var cache = new LruCache<string, TranslationResult>(100);
            var service = new TranslationService(chain, null, "pt", cache, concurrency: 1);
            service.SetWanted(new[] { "a" });
            WaitCached(service, "a", "pt:a");

            primary.Fail = true;
            service.SetWanted(new[] { "a", "b" });
            WaitCached(service, "b", "bk:b");
            Assert(chain.UsingBackup && service.ProviderName.Contains("reserva") && service.ProviderName.Contains("Reserva"), "nome mostra a reserva: " + service.ProviderName);
            Assert(Cached(service, "a", "pt:a"), "o que o principal traduziu continua valendo com a reserva em uso");
            service.SetWanted(new[] { "a", "b" });
            Thread.Sleep(150);
            Equal(2, primary.Sent, "pedidos ao principal (a, e b que falhou)");
            Equal(1, backup.Sent, "pedidos a reserva (so b)");
            Assert(service.TryGetCached("b", out var fromBackup) && fromBackup.FromBackup, "traducao da reserva fica marcada");
            Assert(service.TryGetCached("a", out var fromPrimary) && !fromPrimary.FromBackup, "traducao do principal nao");
            service.DisposeAsync().AsTask().Wait();

            var memory = new TranslationMemory(TempFile());
            memory.Save(cache);
            var again = new LruCache<string, TranslationResult>(100);
            Equal(1, memory.Load(again), "so a traducao do principal foi gravada");
            var next = new TranslationService(new FallbackProvider(new ScriptedProvider { Name = "Principal" }, backup), null, "pt", again);
            Assert(Cached(next, "a", "pt:a") && !next.TryGetCached("b", out _), "na sessao seguinte so volta o que veio do principal");
            next.DisposeAsync().AsTask().Wait();
            memory.Delete();
        });

        Test("cache: traducao da reserva so vale enquanto a reserva responde", () =>
        {
            var primary = new ScriptedProvider { Name = "Principal", Fail = true };
            var backup = new ScriptedProvider { Name = "Reserva", Reply = t => "bk:" + t };
            var chain = new FallbackProvider(primary, backup);
            var service = new TranslationService(chain, null, "pt", new(100), concurrency: 1);
            service.SetWanted(new[] { "b", "Vidas: 3" });
            WaitCached(service, "b", "bk:b");
            WaitCached(service, "Vidas: 3", "bk:Vidas: 3"); // guardado logo depois de "b": sem esperar, o teste corria com o trabalhador
            WaitCached(service, "Vidas: 5", "bk:Vidas: 5"); // com a reserva em uso, o molde que ela ensinou responde

            // O principal volta: a reserva falha e a cadeia o tenta de novo.
            primary.Fail = false;
            backup.Fail = true;
            service.SetWanted(new[] { "c" });
            WaitCached(service, "c", "pt:c");
            Assert(!chain.UsingBackup, "principal de volta");
            Assert(!service.TryGetCached("b", out _) && !service.TryGetCached("Vidas: 5", out _), "o que a reserva traduziu deixa de valer");
            service.SetWanted(new[] { "b", "Vidas: 5" });
            WaitCached(service, "b", "pt:b");
            WaitCached(service, "Vidas: 5", "pt:Vidas: 5");
            Assert(service.TryGetCached("b", out var renewed) && !renewed.FromBackup, "a traducao do principal fica no lugar");
            Assert(Cached(service, "Vidas: 9", "pt:Vidas: 9"), "e o molde passa a ser o do principal");
            Equal(3, backup.Sent, "a reserva nao recebeu mais nada (b, Vidas: 3 e a tentativa de c)");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("cache: arquivo antigo de traducoes continua valendo", () =>
        {
            const string google = "Google (gratuito, não oficial)", backup = "MyMemory (gratuito) (reserva de Google (gratuito, não oficial))";
            // Chaves como as versoes ate a 7.0 gravaram: nome de exibicao, idioma de origem, destino, texto.
            var old = new LruCache<string, TranslationResult>(100);
            old.Add($"{backup}\u0001\u0001pt-BR\u0001Good night", new TranslationResult("Boa noite (reserva)", "en"));
            old.Add($"{google}\u0001\u0001pt-BR\u0001Good morning", new TranslationResult("Bom dia", "en"));
            old.Add($"{google}\u0001\u0001pt-BR\u0001Good night", new TranslationResult("Boa noite", "en"));
            old.Add($"{backup}\u0001\u0001pt-BR\u0001See you", new TranslationResult("Até logo", "en"));
            old.Add($"{google}\u0001\u0001pt-BR\u0001Thanks", new TranslationResult("Obrigado", "en"));
            old.Add($"{backup}\u0001\u0001pt-BR\u0001Thanks", new TranslationResult("Obrigado (reserva)", "en"));
            old.Add($"{google}\u0001ja\u0001pt-BR\u0001先生", new TranslationResult("professor", null));
            old.Add($"{google}\u0001\u0001es\u0001Good morning", new TranslationResult("Buenos días", "en"));
            old.Add($"DeepL Free\u0001\u0001pt-BR\u0001Good morning", new TranslationResult("Bom dia (DeepL)", "en"));
            old.Add("Outro\u0001\u0001pt-BR\u0001x", new TranslationResult("y", null));
            var memory = new TranslationMemory(TempFile());
            memory.Save(old);

            var cache = new LruCache<string, TranslationResult>(100);
            Equal(10, memory.Load(cache), "entradas lidas");
            using var server = new FakeHttpServer();
            using var http = server.Client();
            var service = new TranslationService(ProviderFactory.Create(ProviderKind.GoogleWeb, http, null, null), null, "pt-BR", cache);
            Assert(Cached(service, "Good morning", "Bom dia"), "traducao antiga do Google");
            Assert(Cached(service, "Good night", "Boa noite") && Cached(service, "Thanks", "Obrigado"), "a do principal vence a da reserva, venha em que ordem vier");
            Assert(!service.TryGetCached("See you", out _), "a da reserva nao vale com o principal respondendo");
            service.SetWanted(new[] { "Good morning", "Good night", "Thanks" });
            Thread.Sleep(150);
            Equal(0, server.Posts.Count, "nada do que o principal traduziu foi pedido de novo");
            service.DisposeAsync().AsTask().Wait();

            // Principal fora do ar: a traducao antiga da reserva volta a valer, sem gastar a reserva de novo.
            var reserve = new ScriptedProvider { Name = "Reserva", Reply = t => "bk:" + t };
            var offline = new TranslationService(new FallbackProvider(new ScriptedProvider { Name = "google", Fail = true }, reserve),
                null, "pt-BR", cache, concurrency: 1);
            offline.SetWanted(new[] { "Novo" });
            WaitCached(offline, "Novo", "bk:Novo");
            Assert(offline.TryGetCached("See you", out var kept) && kept.Text == "Até logo" && kept.FromBackup, "com a reserva em uso, a traducao antiga dela vale");
            offline.SetWanted(new[] { "See you", "Good morning", "Novo" });
            Thread.Sleep(150);
            Equal("Novo", string.Join("|", reserve.Texts), "a reserva so recebeu o texto novo");
            offline.DisposeAsync().AsTask().Wait();

            var fixedSource = new TranslationService(ProviderFactory.Create(ProviderKind.GoogleWeb, http, null, null), "ja", "pt-BR", cache);
            Assert(Cached(fixedSource, "先生", "professor"), "idioma de origem continua na chave");
            fixedSource.DisposeAsync().AsTask().Wait();
            var deepl = new TranslationService(ProviderFactory.Create(ProviderKind.DeepL, http, "abc:fx", null), null, "pt-BR", cache);
            Assert(Cached(deepl, "Good morning", "Bom dia (DeepL)"), "cada servico principal tem as suas");
            deepl.DisposeAsync().AsTask().Wait();
            Assert(cache.TryGet("Outro\u0001\u0001pt-BR\u0001x", out _), "chave desconhecida fica como esta");

            // Gravar de novo: as antigas do principal ficam; as da reserva deixam de ser gravadas.
            memory.Save(cache);
            var third = new LruCache<string, TranslationResult>(100);
            Equal(7, memory.Load(third), "entradas regravadas");
            memory.Delete();
        });

        Test("cache: a chave aceita um campo a mais sem invalidar as de hoje", () =>
        {
            var plain = CacheKey.Make("google", null, "pt-BR", "Hello");
            Equal(plain, CacheKey.Upgrade("Google (gratuito, não oficial)\u0001\u0001pt-BR\u0001Hello", out bool backup), "chave antiga convertida");
            Assert(!backup, "nao veio da reserva");
            Equal(plain, CacheKey.Upgrade(plain, out _), "chave de hoje nao muda ao ler");
            Equal(plain, CacheKey.Make("google", "", "pt-BR", "Hello", ""), "sem contexto, a mesma chave");
            var first = CacheKey.Make("google", null, "pt-BR", "Hello", "fala anterior A");
            var second = CacheKey.Make("google", null, "pt-BR", "Hello", "fala anterior B");
            Assert(first != plain && second != plain && first != second, "contexto diferente, chave diferente");
            Assert(CacheKey.Make("google", "ja", "pt-BR", "Hello") != plain, "idioma pedido faz parte da chave");
        });
    }

    // ------------------------------------------------------------------ A3: numeros que mudam

    private static void Numbers()
    {
        Test("numeros: o molde guarda o lugar de cada numero", () =>
        {
            var template = NumberTemplate.Learn("HP 120 / 300", "PV 120 / 300")!;
            Equal("PV 87 / 300", NumberTemplate.Fill(template, "HP 87 / 300"));
            Equal("PV 300 / 300", NumberTemplate.Fill(template, "HP 300 / 300"), "valores iguais preenchem; so nao ensinam");
            Equal("Rodada 4 de 9", NumberTemplate.Fill(NumberTemplate.Learn("Round 2 of 5", "Rodada 2 de 5")!, "Round 4 of 9"), "as palavras em volta mudam, a ordem dos numeros nao");
            Equal("Tempo 00:07", NumberTemplate.Fill(NumberTemplate.Learn("Time 01:45", "Tempo 01:45")!, "Time 00:07"), "zeros a esquerda");
            Equal("1.250 de ouro", NumberTemplate.Fill(NumberTemplate.Learn("1,500 gold", "1.500 de ouro")!, "1,250 gold"), "separador de milhar");
        });

        Test("numeros: traducao que nao devolve cada numero uma vez nao vira molde", () =>
        {
            Equal(null, NumberTemplate.Learn("1 apple", "uma maçã"), "numero por extenso");
            Equal(null, NumberTemplate.Learn("Level 5", "Nível 5 de 5"), "numero repetido na traducao");
            Equal(null, NumberTemplate.Learn("Level 5", "Nível 5 (2 restantes)"), "numero que nao estava no original");
            Equal(null, NumberTemplate.Learn("1000 gold", "1.000 de ouro"), "numero reescrito");
            Equal(null, NumberTemplate.Learn("HP 300 / 300", "PV 300 / 300"), "valores iguais: nao da para saber a ordem");
            Equal(null, NumberTemplate.Learn("Hello", "Olá"), "sem numeros");
            Equal(null, NumberTemplate.Learn("12", "112"), "numero dentro de outro nao conta");
            Assert(!NumberTemplate.CanTeach("HP 300 / 300") && NumberTemplate.CanTeach("HP 299 / 300"), "so valores diferentes ensinam");
            Equal(null, NumberTemplate.Learn("Page 3 of 10", "De 10 páginas, esta é a 3"), "numeros em outra ordem na traducao");
            Equal(null, NumberTemplate.Learn("9 8 7 6 5 4 3", "9 8 7 6 5 4 3"), "mais de seis numeros");
            Assert(NumberTemplate.Learn("9 8 7 6 5 4", "9 8 7 6 5 4") != null, "seis numeros ainda viram molde");
            Equal(null, NumberTemplate.Fill("PV \u0002", "HP 1 / 2"), "molde com menos lugares do que o texto tem numeros");
            Equal(null, NumberTemplate.Fill("PV \u0002 / \u0002 / \u0002", "HP 1 / 2"), "molde com lugares demais");
        });

        Test("numeros: singular e plural nao dividem o mesmo molde", () =>
        {
            string? P(string text, string target = "pt-BR") => NumberTemplate.Pattern(text, target);
            Equal(null, P("Sem numero"));
            Equal(P("あと2日"), P("あと57日"), "mesma classe");
            Assert(P("あと2日") != P("あと1日"), "um molde feito com 2 nao serve para 1");
            Assert(P("あと2日") != P("あと0日") && P("あと1日") != P("あと0日"), "zero a parte");
            Equal(P("あと1日"), P("あと01日"), "zero a esquerda nao muda a classe");
            Assert(P("あと2日") != P("あと2時間"), "texto diferente, molde diferente");
            Equal(P("00:10"), P("00:59"));
            Assert(P("00:10") != P("01:10") && P("02:10") != P("02:01"), "cada numero tem a sua classe");
            // Russo: 1 dia, 2 a 4 dias, 5 ou mais (e 11 a 14) tem formas diferentes; 21 segue a regra de 1.
            Assert(P("2 days", "ru") != P("5 days", "ru") && P("2 days", "ru") != P("12 days", "ru"), "russo: poucos e muitos");
            Equal(P("2 days", "ru"), P("23 days", "ru"));
            Equal(P("5 days", "ru"), P("11 days", "ru"));
            Assert(P("21 days", "ru") != P("1 days", "ru") && P("21 days", "ru") != P("25 days", "ru"), "russo: 21");
            Equal(P("3 days", "pl"), P("24 days", "uk"), "polones e ucraniano seguem a mesma tabela");
            Assert(new[] { "0", "1", "2", "3", "11", "100" }.Select(n => P(n + " days", "ar")).Distinct().Count() == 6, "arabe: seis formas");
            Equal(P("3 days", "ar"), P("110 days", "ar"));
            Equal(null, P("2 days", "cs"), "idioma sem regra conhecida: sem molde");
        });

        Test("numeros: um pedido para varios valores, e o tradutor recebe o texto real", () =>
        {
            var provider = new ScriptedProvider();
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1);
            service.SetWanted(new[] { "HP 120 / 300" });
            WaitCached(service, "HP 120 / 300", "pt:HP 120 / 300");
            // 60 valores diferentes do mesmo contador (2, 7, 12... 297).
            for (int value = 2; value < 300; value += 5)
            {
                Assert(Cached(service, $"HP {value} / 300", $"pt:HP {value} / 300"), $"valor {value} preenchido na hora");
                service.SetWanted(new[] { $"HP {value} / 300" });
            }
            Thread.Sleep(150);
            Equal("HP 120 / 300", string.Join("|", provider.Texts), "pedidos ao tradutor para 61 valores");
            Assert(service.TryGetCached("HP 87 / 300", out var filled) && filled.DetectedLanguage == "xx", "o idioma detectado acompanha o molde");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("numeros: padrao ja pedido nao e pedido de novo com outro valor", () =>
        {
            var provider = new ScriptedProvider { DelayMs = 300 };
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 3);
            // O contador muda enquanto a primeira resposta nao chega.
            service.SetWanted(new[] { "Pontos: 120" });
            Assert(SpinWait.SpinUntil(() => provider.Sent == 1, 3000), "primeiro valor nao saiu");
            foreach (var value in new[] { 135, 150, 180 })
            {
                service.SetWanted(new[] { $"Pontos: {value}" });
                Assert(service.IsPending($"Pontos: {value}"), $"{value} espera o molde");
                Thread.Sleep(40);
            }
            WaitCached(service, "Pontos: 180", "pt:Pontos: 180");
            Equal("Pontos: 120", string.Join("|", provider.Texts), "pedidos com o contador mudando");

            // Varios valores do mesmo molde na tela ao mesmo tempo: um vai, os outros esperam.
            service.SetWanted(new[] { "Lv 12", "Lv 15", "Lv 31", "Fase 2 de 9" });
            WaitCached(service, "Lv 31", "pt:Lv 31");
            WaitCached(service, "Fase 2 de 9", "pt:Fase 2 de 9");
            Equal("Pontos: 120|Lv 12|Fase 2 de 9", string.Join("|", provider.Texts), "um pedido por molde");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("numeros: singular e plural respeitados pelo servico", () =>
        {
            var provider = new ScriptedProvider
            {
                Reply = t => t.StartsWith("あと") ? (t == "あと1日" ? "Falta 1 dia" : $"Faltam {t[2..^1]} dias") : "pt:" + t,
            };
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1);
            service.SetWanted(new[] { "あと2日" });
            WaitCached(service, "あと2日", "Faltam 2 dias");
            Assert(Cached(service, "あと5日", "Faltam 5 dias"), "plural preenchido pelo molde");
            Assert(!service.TryGetCached("あと1日", out _), "o molde do plural nao responde pelo singular");
            service.SetWanted(new[] { "あと1日", "あと5日" });
            WaitCached(service, "あと1日", "Falta 1 dia");
            Equal("あと2日|あと1日", string.Join("|", provider.Texts), "um pedido por forma");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("numeros: sem molde, cada valor continua sendo pedido", () =>
        {
            var words = new[] { "zero", "uma", "duas", "três", "quatro", "cinco", "seis", "sete", "oito", "nove" };
            var provider = new ScriptedProvider { DelayMs = 100, Reply = t => words[t[0] - '0'] + " vidas" };
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1);
            service.SetWanted(new[] { "3 lives" });
            WaitCached(service, "3 lives", "três vidas");
            Assert(!service.TryGetCached("5 lives", out _), "traducao por extenso nao vira molde");
            // Sabendo que nao ha molde, os valores seguintes vao juntos, sem esperar um pelo outro.
            service.SetWanted(new[] { "5 lives", "7 lives", "8 lives" });
            WaitCached(service, "8 lives", "oito vidas");
            WaitCached(service, "5 lives", "cinco vidas");
            Equal(2, provider.Log.Count, "lotes");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("numeros: traducao que troca os numeros de lugar fica sem molde", () =>
        {
            var provider = new ScriptedProvider
            {
                Reply = t => { var word = t.Split(' '); return $"De {word[3]} páginas, esta é a {word[1]}"; },
            };
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1);
            service.SetWanted(new[] { "Page 3 of 10" });
            WaitCached(service, "Page 3 of 10", "De 10 páginas, esta é a 3");
            Assert(!service.TryGetCached("Page 7 of 12", out _), "ordem trocada: nada e preenchido por conta propria");
            service.SetWanted(new[] { "Page 7 of 12" });
            WaitCached(service, "Page 7 of 12", "De 12 páginas, esta é a 7");
            Equal(2, provider.Sent, "cada valor e pedido, e os numeros saem onde o tradutor os pos");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("numeros: o molde volta com as traducoes guardadas", () =>
        {
            var cache = new LruCache<string, TranslationResult>(100);
            var service = new TranslationService(new ScriptedProvider { Name = "Roteiro" }, null, "pt-BR", cache);
            service.SetWanted(new[] { "Round 2 of 5" });
            WaitCached(service, "Round 2 of 5", "pt:Round 2 of 5");
            service.DisposeAsync().AsTask().Wait();
            Equal(1, cache.Count, "so o molde ocupa o cache");
            var memory = new TranslationMemory(TempFile());
            memory.Save(cache);
            var again = new LruCache<string, TranslationResult>(100);
            Equal(1, memory.Load(again));
            var provider = new ScriptedProvider { Name = "Roteiro" };
            var next = new TranslationService(provider, null, "pt-BR", again);
            Assert(Cached(next, "Round 4 of 5", "pt:Round 4 of 5"), "valor novo na sessao seguinte");
            Equal(0, provider.Sent, "sem pedido");
            next.DisposeAsync().AsTask().Wait();
            memory.Delete();
        });
    }

    // ------------------------------------------------------------------ A4: idioma da sessao

    private static void Session()
    {
        var kana = new[] { "昨日の夜、森で光を見た。", "もちろん行くよ。", "わかった。じゃあ明日。" };

        Test("idioma da sessao: so hiragana conta, e a sessao nao fica indo e voltando", () =>
        {
            var session = new SessionLanguage();
            // Jogo chines: "・" em nomes, um "の" de enfeite e um ideograma lido como katakana nao sao japones.
            foreach (var text in new[] { "约翰・史密斯", "玛丽・居里", "汤姆・索亚", "优の良品", "鲜の味道", "茶の时间", "カ量", "入ロ", "エ具" })
                session.Observe(text);
            Equal(null, session.SourceFor("先生"), "sessao chinesa fica em automatico");
            for (int i = 0; i < 10; i++) session.Observe(kana[0]);
            session.Observe(kana[1]);
            Equal(null, session.SourceFor("先生"), "o mesmo texto conta uma vez so: dois textos ainda nao bastam");
            session.Observe(kana[2]);
            Equal("ja", session.SourceFor("先生"), "tres textos com hiragana");
            Equal("ja", session.SourceFor("HP回復薬"), "mais ideogramas que letras");
            Equal(null, session.SourceFor("もちろん行くよ。"), "texto com kana o servico ja detecta");
            Equal(null, session.SourceFor("Hello there"));
            Equal(null, session.SourceFor("LV上限"), "tantas letras quanto ideogramas: fica com o servico");

            // Lista longa de itens so de kanji: enquanto restar um texto com hiragana entre os ultimos 48, nada muda.
            string Item(int i) => "鉄剣" + (char)('一' + i);
            for (int i = 0; i < 47; i++) session.Observe(Item(i));
            Equal("ja", session.SourceFor("先生"), "47 textos sem hiragana depois da ultima fala");
            session.Observe(Item(47));
            Equal(null, session.SourceFor("先生"), "os ultimos 48 sem hiragana: volta ao automatico");
            session.Observe("そうだね。");
            session.Observe("ありがとう。");
            Equal(null, session.SourceFor("先生"), "para religar, tres de novo");
            session.Observe("よろしく。");
            Equal("ja", session.SourceFor("先生"));
        });

        Test("idioma da sessao: interruptor desligado, kanji puro segue em automatico", () =>
        {
            var provider = new ScriptedProvider();
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1, sessionLanguage: false);
            service.SetWanted(kana.Append("先生").ToList());
            WaitCached(service, "先生", "pt:先生");
            Assert(provider.Log.All(b => b.Source == null), "tudo pedido em automatico");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("idioma da sessao: kanji puro vai como japones, em lote separado", () =>
        {
            Assert(SessionLanguage.Enabled, "ligado desde que o relatorio do experimento confirmou o ganho");
            var provider = new ScriptedProvider { DelayMs = 50 };
            var cache = new LruCache<string, TranslationResult>(100);
            var service = new TranslationService(provider, null, "pt-BR", cache, concurrency: 1);
            // Antes de a sessao mostrar kana, nao ha como saber: automatico.
            service.SetWanted(new[] { "最高" });
            WaitCached(service, "最高", "pt:最高");
            Equal(null, provider.Log[0].Source, "sem kana ainda");

            service.SetWanted(kana.Concat(new[] { "先生", "Hello there", "了解" }).ToList());
            WaitCached(service, "了解", "pt:了解");
            WaitCached(service, "Hello there", "pt:Hello there");
            var japanese = provider.Log.Where(b => b.Source == "ja").ToList();
            Equal(1, japanese.Count, "lotes pedidos como japones");
            Equal("先生|了解", string.Join("|", japanese[0].Texts), "so os textos de kanji puro");
            Assert(provider.Log.Where(b => b.Source == null).SelectMany(b => b.Texts).Contains("Hello there"), "o resto continua em automatico");
            Assert(kana.All(k => provider.Log.Any(b => b.Source == null && b.Texts.Contains(k))), "texto com kana nao precisa de ajuda: automatico");
            Assert(service.TryGetCached("先生", out var asked) && asked.DetectedLanguage == "ja", "o idioma do trecho e o que foi pedido");
            Assert(service.TryGetCached(kana[0], out var detected) && detected.DetectedLanguage == "xx", "no automatico, o que o servico detectou");

            // O que foi traduzido em automatico antes do kana nao serve agora: a chave leva o idioma pedido.
            Assert(!service.TryGetCached("最高", out _), "traducao em automatico nao vale para o pedido como japones");
            service.SetWanted(new[] { "最高" });
            Assert(SpinWait.SpinUntil(() => provider.Log.Count(b => b.Texts.Contains("最高")) == 2, 3000), "pedido de novo como japones");
            Equal("ja", provider.Log.Last(b => b.Texts.Contains("最高")).Source);
            WaitCached(service, "最高", "pt:最高");
            service.DisposeAsync().AsTask().Wait();

            // Outra sessao, so com ideogramas (jogo chines): nada e fixado, e o cache da sessao japonesa nao se mistura.
            var chinese = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1);
            int before = provider.Log.Count;
            chinese.SetWanted(new[] { "开始游戏", "设置", "退出", "先生" });
            WaitCached(chinese, "先生", "pt:先生");
            Assert(provider.Log.Skip(before).All(b => b.Source == null), "sessao sem kana fica em automatico");
            chinese.DisposeAsync().AsTask().Wait();
        });

        Test("idioma da sessao: os quatro casos medidos saem certos", () =>
        {
            // Respostas gravadas no experimento: em automatico o servico errou o idioma destas palavras; pedidas como japones, acertou.
            var auto = new Dictionary<string, string> { ["最高"] = "Mais alto", ["先生"] = "senhores", ["了解"] = "aprender", ["愛人"] = "cônjuge" };
            var asJapanese = new Dictionary<string, string> { ["最高"] = "o melhor", ["先生"] = "professor", ["了解"] = "entendido", ["愛人"] = "amante" };
            var provider = new ScriptedProvider { ReplyBySource = (t, source) => (source == "ja" ? asJapanese : auto).GetValueOrDefault(t, "pt:" + t) };
            var service = new TranslationService(provider, null, "pt-BR", new(100), concurrency: 1);
            service.SetWanted(kana.Concat(auto.Keys).ToList());
            foreach (var (word, right) in asJapanese) WaitCached(service, word, right);
            service.DisposeAsync().AsTask().Wait();
        });

        Test("idioma da sessao: fala que ja estava guardada tambem conta", () =>
        {
            // Sessao seguinte do mesmo jogo: as falas vem do arquivo de traducoes e nunca entram na fila.
            var cache = new LruCache<string, TranslationResult>(100);
            foreach (var line in kana) cache.Add(CacheKey.Make("Roteiro", null, "pt-BR", line), new TranslationResult("pt:" + line, "ja"));
            var provider = new ScriptedProvider();
            var service = new TranslationService(provider, null, "pt-BR", cache, concurrency: 1);
            foreach (var line in kana) Assert(Cached(service, line, "pt:" + line), "fala guardada");
            service.SetWanted(new[] { "先生" });
            WaitCached(service, "先生", "pt:先生");
            Equal(1, provider.Log.Count, "so o texto novo foi pedido");
            Equal("ja", provider.Log[0].Source, "pedido como japones");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("idioma da sessao: so vale com o idioma de origem em automatico", () =>
        {
            var provider = new ScriptedProvider();
            var service = new TranslationService(provider, "zh-CN", "pt-BR", new(100), concurrency: 1);
            service.SetWanted(kana.Append("先生").ToList());
            WaitCached(service, "先生", "pt:先生");
            Assert(provider.Log.All(b => b.Source == "zh-CN"), "o idioma escolhido pelo usuario manda");
            Assert(service.TryGetCached("先生", out var kept) && kept.DetectedLanguage == null, "e nada e acrescentado a resposta");
            service.DisposeAsync().AsTask().Wait();

            // Traduzindo PARA o japones: pedir "de japones para japones" devolveria o texto chines igual, sem traducao.
            var toJapanese = new TranslationService(provider, null, "ja", new(100), concurrency: 1);
            int before = provider.Log.Count;
            toJapanese.SetWanted(kana.Append("开始游戏").ToList());
            WaitCached(toJapanese, "开始游戏", "pt:开始游戏");
            Assert(provider.Log.Skip(before).All(b => b.Source == null), "com destino japones, tudo segue em automatico");
            toJapanese.DisposeAsync().AsTask().Wait();
        });
    }

    // ------------------------------------------------------------------ A9: pequenos

    private static void Small()
    {
        Test("fim de frase: a espera de digitacao parte da lista do agrupador", () =>
        {
            foreach (var text in new[] { "見た。", "見た。」", "Really?", "Go!", "He said \"no.\"", "(fim.)", "Nome:", "一覧：", "Wait;" })
            {
                Assert(TextGrouper.EndsSentence(text), "agrupador: " + text);
                Assert(TypingGate.EndsSentence(text), "digitacao: " + text);
            }
            // So na espera: a nota musical, e a aspa curva que o agrupador nao tira do fim.
            foreach (var text in new[] { "ラララ♪", "“I see.”" })
                Assert(TypingGate.EndsSentence(text) && !TextGrouper.EndsSentence(text), "so na digitacao: " + text);
            // Reticencias nao terminam a frase em nenhum dos dois: a fala costuma parar nelas no meio.
            foreach (var text in new[] { "そうか…", "Well… ", "そうか…」", "昨日の夜、あの森で", "I will never", "", "…」x" })
                Assert(!TypingGate.EndsSentence(text) && !TextGrouper.EndsSentence(text), "frase em andamento: " + text);

            // Na pratica: fala que para em reticencias espera o tempo normal; a que termina a frase, o curto.
            TextBlock Growing(string text) => new()
            {
                Text = text, Bounds = new RectI(70, 560, 340, 40), Lines = new(), Confidence = 0.95f, LineHeight = 40, GrewAt = 1000, GrowingSince = 1000,
            };
            Equal(TypingGate.SettleMs, TypingGate.Remaining(Growing("そうか…"), 1000), "reticencias");
            Equal(TypingGate.SettleAfterPeriodMs, TypingGate.Remaining(Growing("そうか。"), 1000), "ponto final");
            Equal(TypingGate.SettleAfterPeriodMs, TypingGate.Remaining(Growing("名前："), 1000), "dois-pontos, como no agrupador");
        });

        Test("agrupamento: item de menu terminado em reticencias nao gruda no de cima", () =>
        {
            var blocks = TextGrouper.Group(new[] { Line("Options", 100, 100, 110, 28), Line("Loading…", 100, 134, 120, 28) });
            Equal(2, blocks.Count, "itens de menu separados");
            var lyrics = TextGrouper.Group(new[] { Line("BGM", 100, 300, 60, 28), Line("Music ♪", 100, 334, 100, 28) });
            Equal(2, lyrics.Count, "nota musical tambem nao junta");
        });

        Test("traducao: contador de respostas vazias tem limite de tamanho", () =>
        {
            var provider = new ScriptedProvider { MaxItems = 400, Reply = _ => "" };
            var service = new TranslationService(provider, null, "pt", new(1000), concurrency: 1);
            void Ask(IReadOnlyList<string> texts, int batches)
            {
                service.SetWanted(texts);
                Assert(SpinWait.SpinUntil(() => provider.Log.Count == batches && service.Pending == 0, 6000), $"lote {batches} nao saiu");
            }
            Ask(new[] { "alvo" }, 1);
            Ask(new[] { "alvo" }, 2);
            // Mais textos vazios do que o contador guarda: ele se esvazia em vez de crescer sem fim.
            Ask(Enumerable.Range(0, 300).Select(i => "outro " + (char)('a' + i % 26) + (char)('a' + i / 26)).ToList(), 3);
            Ask(new[] { "alvo" }, 4);
            Assert(!service.TryGetCached("alvo", out _), "a contagem antiga deveria ter sido descartada");
            Ask(new[] { "alvo" }, 5);
            Ask(new[] { "alvo" }, 6);
            Assert(service.TryGetCached("alvo", out var empty) && empty.Text == "", "na terceira vazia seguida, aceita");
            service.DisposeAsync().AsTask().Wait();
        });
    }
}
