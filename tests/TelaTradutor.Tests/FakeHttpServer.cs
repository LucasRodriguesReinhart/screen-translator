using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Web;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.Tests;

/// <summary>
/// Servidor HTTP/1.1 de mentira, so nesta maquina (127.0.0.1): conta conexoes e pedidos e
/// responde o que o teste mandar. Nada sai para a internet.
/// </summary>
public sealed class FakeHttpServer : IDisposable
{
    public sealed record Seen(int Index, int Connection, string Method, string Path, string Body);
    public sealed record Reply(string Body, int Status = 200, int DelayMs = 0);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<Seen, Reply> _answer;
    private readonly List<Seen> _requests = new();
    private int _connections;

    public FakeHttpServer(Func<Seen, Reply>? answer = null)
    {
        _answer = answer ?? Google;
        _listener.Start();
        _ = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public int Connections => Volatile.Read(ref _connections);
    public List<Seen> Requests { get { lock (_requests) return _requests.ToList(); } }
    public List<Seen> Posts => Requests.Where(r => r.Method == "POST").ToList();

    /// <summary>Responde como o endpoint do Google: "pt:" na frente de cada texto.</summary>
    public static Reply Google(Seen seen)
    {
        if (seen.Method != "POST") return new Reply("", 404);
        var texts = HttpUtility.ParseQueryString(seen.Body).GetValues("q") ?? Array.Empty<string>();
        return new Reply(seen.Path.Contains("sl=auto")
            ? JsonSerializer.Serialize(texts.Select(t => new[] { "pt:" + t, "en" }))
            : JsonSerializer.Serialize(texts.Select(t => "pt:" + t)));
    }

    /// <summary>
    /// Cliente que entrega a este servidor o que o provedor enderecou ao servico de verdade. Sem
    /// transporte informado, usa o do programa (TranslationHttp), com os mesmos padroes do cliente.
    /// </summary>
    public HttpClient Client(HttpMessageHandler? transport = null) =>
        LikeProduct(Route(transport ?? TranslationHttp.CreateHandler()), "Teste/1.0");

    /// <summary>Desvia para este servidor tudo o que passar pelo transporte informado.</summary>
    public HttpMessageHandler Route(HttpMessageHandler transport) => new Redirect(Port, transport);

    /// <summary>Cliente com os padroes do programa (tempo maximo, versao do HTTP) sobre o transporte informado.</summary>
    public static HttpClient LikeProduct(HttpMessageHandler transport, string userAgent)
    {
        using var product = TranslationHttp.Create(userAgent);
        var http = new HttpClient(transport)
        {
            Timeout = product.Timeout,
            DefaultRequestVersion = product.DefaultRequestVersion,
            DefaultVersionPolicy = product.DefaultVersionPolicy,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return http;
    }

    /// <summary>Cliente como o das versoes ate a 7.0: transporte padrao do .NET, HTTP/1.1.</summary>
    public HttpClient OldClient() => new(Route(new SocketsHttpHandler())) { Timeout = TimeSpan.FromSeconds(12) };

    private sealed class Redirect : DelegatingHandler
    {
        private readonly int _port;
        public Redirect(int port, HttpMessageHandler inner) : base(inner) => _port = port;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = _port }.Uri;
            return base.SendAsync(request, ct);
        }
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = ServeAsync(client, Interlocked.Increment(ref _connections));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    private async Task ServeAsync(TcpClient client, int connection)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var buffer = new byte[1 << 18];
                int filled = 0;
                while (true)
                {
                    int headerEnd;
                    while ((headerEnd = buffer.AsSpan(0, filled).IndexOf("\r\n\r\n"u8)) < 0)
                    {
                        int read = await stream.ReadAsync(buffer.AsMemory(filled), _stop.Token);
                        if (read == 0) return;
                        filled += read;
                    }
                    var head = Encoding.ASCII.GetString(buffer, 0, headerEnd).Split("\r\n");
                    var start = head[0].Split(' ');
                    int length = head.Skip(1).Select(h => h.Split(':', 2))
                        .Where(h => h[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Select(h => int.Parse(h[1])).FirstOrDefault();
                    int total = headerEnd + 4 + length;
                    while (filled < total)
                    {
                        int read = await stream.ReadAsync(buffer.AsMemory(filled), _stop.Token);
                        if (read == 0) return;
                        filled += read;
                    }
                    Seen seen;
                    lock (_requests)
                    {
                        seen = new Seen(_requests.Count, connection, start[0], start[1], Encoding.UTF8.GetString(buffer, headerEnd + 4, length));
                        _requests.Add(seen);
                    }
                    Buffer.BlockCopy(buffer, total, buffer, 0, filled - total);
                    filled -= total;

                    var reply = _answer(seen);
                    if (reply.DelayMs > 0) await Task.Delay(reply.DelayMs, _stop.Token);
                    var body = Encoding.UTF8.GetBytes(reply.Body);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 {reply.Status} Teste\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {body.Length}\r\n\r\n"), _stop.Token);
                    if (seen.Method != "HEAD") await stream.WriteAsync(body, _stop.Token);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException) { }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
