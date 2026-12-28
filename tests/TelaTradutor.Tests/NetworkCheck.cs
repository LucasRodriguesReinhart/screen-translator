using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.Tests;

/// <summary>
/// Conferencia da rede do tradutor, com o transporte antigo (padrao do .NET) e o novo, medidos
/// do mesmo jeito. Uso: --rede (servidor de mentira nesta maquina, com pausa de mais de 1 minuto),
/// --rede real (endpoint do Google: poucos pedidos, frases inventadas, espacados; para no
/// primeiro 429 ou 403) ou --rede ensaio (o roteiro do real, contra o servidor de mentira).
/// </summary>
public static class NetworkCheck
{
    private const int IdleSeconds = 80;

    public static int Run(string[] args)
    {
        if (args.Contains("real")) return Real(transport => transport, IdleSeconds, 300);
        if (!args.Contains("ensaio")) return Local();
        // Antes de gastar pedidos de verdade: o mesmo roteiro, inteiro, sem sair desta maquina.
        using var server = new FakeHttpServer();
        return Real(server.Route, 2, 3);
    }

    // ------------------------------------------------------------------ servidor de mentira

    private static int Local()
    {
        Console.WriteLine($"Servidor de mentira em 127.0.0.1; 3 pedidos, pausa de {IdleSeconds} s, 1 pedido.");
        int failures = 0;
        foreach (var (name, fresh) in new[] { ("transporte antigo (padrao do .NET)", false), ("transporte novo (TranslationHttp)", true) })
        {
            using var server = new FakeHttpServer();
            using var http = fresh ? server.Client() : server.OldClient();
            var provider = new GoogleWebProvider(http);
            var times = new List<double>();
            void Ask(string text)
            {
                var watch = Stopwatch.StartNew();
                provider.TranslateAsync(new[] { text }, null, "pt-BR", default).Wait();
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            for (int i = 0; i < 3; i++) Ask("frase " + (char)('a' + i));
            Thread.Sleep(IdleSeconds * 1000);
            Ask("depois da pausa");
            Console.WriteLine($"   {name}: conexoes {server.Connections}; tempos {string.Join(" / ", times.Select(t => t.ToString("F1")))} ms");
            int expected = fresh ? 1 : 2;
            if (server.Connections != expected)
            {
                failures++;
                Console.WriteLine($"   REPROVADO: esperado {expected} conexao(oes)");
            }
        }
        Console.WriteLine(failures == 0 ? "RESULTADO: aprovado" : "RESULTADO: REPROVADO");
        return failures;
    }

    // ------------------------------------------------------------------ rede de verdade

    /// <summary>Frases inventadas, sem nada do usuario, do projeto ou da maquina.</summary>
    private static readonly string[] Sentences =
    {
        "The lantern by the window is still warm.", "A small boat waits near the quiet harbor.",
        "The baker counted nine loaves before sunrise.", "Rain tapped softly on the old tin roof.",
        "Two travelers shared bread under the bridge.", "The clock in the square stopped at noon.",
        "Her kite drifted over the yellow field.", "The gardener found a key under the stone.",
    };

    private const int Cap = 12, GapMs = 700;
    private const string Agent = "DesktopApp/7.0";
    private static int _sent, _next;
    private static long _lastAt;

    private sealed class Stop : Exception
    {
        public Stop(string message) : base(message) { }
    }

    /// <summary>Conexoes, redirecionamentos e pings, pelos eventos do proprio .NET.</summary>
    private sealed class Wire : EventListener
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<string> _timeline = new(), _raw = new();
        private int _opened, _closed, _redirects, _rawBusy, _rawIdle;
        private bool _idle;

        public int Redirects { get { lock (_timeline) return _redirects; } }

        private string Now => _clock.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture);

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Informational);
            else if (source.Name == "Private.InternalDiagnostics.System.Net.Http") EnableEvents(source, EventLevel.Verbose);
        }

        public void Pause(bool starting, int seconds)
        {
            lock (_timeline)
            {
                _idle = starting;
                _timeline.Add(starting ? $"[pausa de {seconds} s em {Now}]" : $"[fim da pausa em {Now}]");
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.EventSource.Name == "System.Net.Http")
            {
                lock (_timeline)
                {
                    if (e.EventName == "ConnectionEstablished") { _opened++; _timeline.Add($"abriu HTTP/{e.Payload![0]}.{e.Payload[1]} {Now}"); }
                    else if (e.EventName == "ConnectionClosed") { _closed++; _timeline.Add($"fechou {Now}"); }
                    else if (e.EventName == "Redirect") { _redirects++; _timeline.Add($"redirecionado {Now}"); }
                }
                return;
            }
            // Rastro interno: so interessa o que fala de ping e de encerramento pelo servidor.
            var text = string.Join(" ", e.Payload?.Select(p => p?.ToString()) ?? Array.Empty<string>());
            bool goAway = text.Contains("GoAway", StringComparison.OrdinalIgnoreCase);
            if (!goAway && !text.Contains("Ping", StringComparison.Ordinal) && !text.Contains("PING", StringComparison.Ordinal)) return;
            lock (_timeline)
            {
                // Quadro PING recebido sem marca nenhuma e ping do servidor; com marca, e a resposta ao nosso.
                string? kind = goAway ? "GOAWAY"
                    : text.Contains("Type=Ping") ? (text.Contains("Flags=None") || text.Contains("Flags=0") ? "ping-do-servidor" : "resposta")
                    : text.Contains("RTT PING") ? "medida"
                    : text.Contains("QueuePing") || text.Contains("SendPingAsync") ? "ping"
                    : null;
                if (kind != null) _timeline.Add($"{kind} {Now}");
                if (goAway || (_idle ? _rawIdle++ < 8 : _rawBusy++ < 4))
                    _raw.Add($"{Now} s  {(text.Length > 170 ? text[..170] : text).Replace('\n', ' ')}");
            }
        }

        public string Summary()
        {
            lock (_timeline)
                return $"conexoes abertas {_opened}, fechadas {_closed}, redirecionamentos {_redirects}\n" +
                       $"   linha do tempo (s): {string.Join("; ", _timeline)}" +
                       (_raw.Count == 0 ? "" : "\n   rastro: " + string.Join("\n           ", _raw));
        }
    }

    /// <summary>Anota o que cada resposta diz: metodo, codigo e versao do HTTP.</summary>
    private sealed class Probe : DelegatingHandler
    {
        private readonly List<string> _seen = new();
        public Probe(HttpMessageHandler inner) : base(inner) { }
        public HttpStatusCode Last { get; private set; }
        public string Seen { get { lock (_seen) return string.Join(" | ", _seen); } }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = await base.SendAsync(request, ct).ConfigureAwait(false);
            lock (_seen)
            {
                _seen.Add($"{request.Method} {(int)response.StatusCode} HTTP/{response.Version}");
                Last = response.StatusCode;
            }
            return response;
        }
    }

    /// <summary>Todo pedido de verdade passa por aqui: teto fixo e espaco minimo entre eles.</summary>
    private static void Gate()
    {
        if (_sent >= Cap) throw new Stop($"teto de {Cap} pedidos atingido");
        long wait = GapMs - (Environment.TickCount64 - _lastAt);
        if (_lastAt != 0 && wait > 0) Thread.Sleep((int)wait);
        _sent++;
    }

    private static void Timed(ITranslationProvider provider, string label)
    {
        Gate();
        var watch = Stopwatch.StartNew();
        try
        {
            var result = provider.TranslateAsync(new[] { Sentences[_next++ % Sentences.Length] }, null, "pt-BR", default).GetAwaiter().GetResult();
            Console.WriteLine($"   {label}: {watch.Elapsed.TotalMilliseconds:F0} ms ({result[0].Text.Length} letras de resposta)");
        }
        catch (TranslationException ex) when (ex.RateLimited || ex.BadCredentials)
        {
            throw new Stop("o servico recusou (429/403): " + ex.Message);
        }
        catch (TranslationException ex)
        {
            Console.WriteLine($"   {label}: falhou em {watch.ElapsedMilliseconds} ms - {ex.Message}");
        }
        finally
        {
            _lastAt = Environment.TickCount64;
        }
    }

    /// <summary>
    /// Um pedido com as 8 frases, pedindo compressao e sem descompactar sozinho, para ver o que o
    /// servidor manda. De quebra as frases deixam de ser novas para ele: os pedidos seguintes medem
    /// a rede, nao o tempo que ele leva para traduzir uma frase pela primeira vez.
    /// </summary>
    private static void Compression(HttpMessageHandler transport)
    {
        Console.WriteLine("\n=== o servidor comprime a resposta? (as 8 frases, novas, num pedido)");
        using var http = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(12) };
        Gate();
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://translate.googleapis.com/translate_a/t?client=gtx&sl=auto&tl=pt-BR&format=text")
        {
            Version = HttpVersion.Version20,
            Content = new FormUrlEncodedContent(Sentences.Select(s => new KeyValuePair<string, string>("q", s))),
        };
        request.Headers.UserAgent.ParseAdd(Agent);
        request.Headers.AcceptEncoding.ParseAdd("gzip, deflate, br");
        var watch = Stopwatch.StartNew();
        using var response = http.SendAsync(request).GetAwaiter().GetResult();
        var wire = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        double ms = watch.Elapsed.TotalMilliseconds;
        _lastAt = Environment.TickCount64;
        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden) throw new Stop("o servico recusou: " + (int)response.StatusCode);

        string encoding = string.Join(",", response.Content.Headers.ContentEncoding);
        using var packed = new MemoryStream(wire);
        using Stream plain = encoding switch
        {
            "gzip" => new GZipStream(packed, CompressionMode.Decompress),
            "br" => new BrotliStream(packed, CompressionMode.Decompress),
            "deflate" => new ZLibStream(packed, CompressionMode.Decompress),
            _ => packed,
        };
        using var body = new MemoryStream();
        plain.CopyTo(body);
        string items;
        try { items = GoogleWebProvider.Parse(JsonDocument.Parse(body.ToArray()).RootElement, Sentences.Length, false).Count + " traducoes"; }
        catch (Exception ex) when (ex is JsonException or TranslationException) { items = "resposta que nao e a lista de traducoes"; }
        Console.WriteLine($"   HTTP {(int)response.StatusCode} em {ms:F0} ms, HTTP/{response.Version}, servidor \"{response.Headers.Server}\", " +
                          $"Content-Encoding \"{encoding}\": {wire.Length} bytes no fio, {body.Length} descompactados, {items}");
    }

    private static void Phase(string title, HttpClient http, Probe probe, bool warmUp, params int[] pauses)
    {
        Console.WriteLine("\n=== " + title);
        using var wire = new Wire();
        try
        {
            var provider = new GoogleWebProvider(http);
            if (warmUp)
            {
                Gate();
                var watch = Stopwatch.StartNew();
                provider.WarmUpAsync(default).GetAwaiter().GetResult();
                _lastAt = Environment.TickCount64;
                Console.WriteLine($"   abrir a conexao ao ligar (HEAD, sem texto): {watch.Elapsed.TotalMilliseconds:F0} ms");
                // Redirecionado, o HEAD viraria dois pedidos, o segundo a outro endereco e sem serventia.
                _sent += wire.Redirects;
                if (probe.Last is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden) throw new Stop("o servico recusou o HEAD: " + (int)probe.Last);
            }
            Timed(provider, warmUp ? "1o pedido (conexao ja aberta)" : "1o pedido (conexao nova)");
            Timed(provider, "2o pedido");
            Timed(provider, "3o pedido");
            foreach (int seconds in pauses)
            {
                Console.WriteLine($"   ... {seconds} s sem pedidos ...");
                wire.Pause(true, seconds);
                Thread.Sleep(seconds * 1000);
                wire.Pause(false, seconds);
                Timed(provider, $"pedido apos {seconds} s parado");
            }
        }
        finally
        {
            Console.WriteLine("   respostas: " + probe.Seen);
            Console.WriteLine("   " + wire.Summary());
        }
    }

    /// <summary>route: por onde os pedidos saem (direto para a internet, ou desviados para o servidor de mentira).</summary>
    private static int Real(Func<HttpMessageHandler, HttpMessageHandler> route, int pause, int longPause)
    {
        Console.WriteLine($"No maximo {Cap} pedidos, {GapMs} ms ou mais entre eles, frases inventadas.");
        try
        {
            Compression(route(new SocketsHttpHandler()));
            var old = new Probe(route(new SocketsHttpHandler()));
            using (var http = new HttpClient(old) { Timeout = TimeSpan.FromSeconds(12) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd(Agent);
                Phase("transporte antigo (como ate a 7.0: padrao do .NET, HTTP/1.1)", http, old, warmUp: false, pause);
            }
            var fresh = new Probe(route(TranslationHttp.CreateHandler()));
            using (var http = FakeHttpServer.LikeProduct(fresh, Agent))
                Phase("transporte novo (TranslationHttp)", http, fresh, warmUp: true, pause, longPause);
        }
        catch (Stop ex)
        {
            Console.WriteLine("INTERROMPIDO: " + ex.Message);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            Console.WriteLine($"INTERROMPIDO por falha de rede: {ex.GetType().Name}: {ex.Message}");
        }
        Console.WriteLine($"\nPedidos enviados nesta execucao: {_sent}");
        return 0;
    }
}
