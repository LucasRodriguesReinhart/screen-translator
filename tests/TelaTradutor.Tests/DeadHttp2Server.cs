using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TelaTradutor.Tests;

/// <summary>
/// Servidor HTTP/2 sem TLS, so nesta maquina, cuja primeira conexao morre em silencio: aceita, combina
/// os parametros e nunca mais responde nada, como a rede que cai sem avisar. As conexoes seguintes
/// respondem ["pt:ok"] a tudo.
/// </summary>
public sealed class DeadHttp2Server : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _clients = new();
    private int _connections;

    public int Connections => Volatile.Read(ref _connections);

    public DeadHttp2Server()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                lock (_clients) _clients.Add(client);
                _ = TalkAsync(client.GetStream(), dead: Interlocked.Increment(ref _connections) == 1);
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
    }

    private static async Task TalkAsync(NetworkStream stream, bool dead)
    {
        try
        {
            await stream.ReadExactlyAsync(new byte[24]); // "PRI * HTTP/2.0..."
            await SendAsync(stream, type: 4, flags: 0, streamId: 0, Array.Empty<byte>());
            var head = new byte[9];
            while (true)
            {
                await stream.ReadExactlyAsync(head);
                var payload = new byte[head[0] << 16 | head[1] << 8 | head[2]];
                await stream.ReadExactlyAsync(payload);
                if (dead) continue;
                int id = (head[5] & 127) << 24 | head[6] << 16 | head[7] << 8 | head[8];
                if (head[3] == 4 && (head[4] & 1) == 0) await SendAsync(stream, 4, 1, 0, Array.Empty<byte>());
                if (head[3] == 6 && (head[4] & 1) == 0) await SendAsync(stream, 6, 1, 0, payload);
                bool ended = head[3] is 0 or 1 && (head[4] & 1) != 0;
                if (!ended) continue;
                await SendAsync(stream, 1, 4, id, new byte[] { 0x88 }); // ":status: 200"
                await SendAsync(stream, 0, 1, id, Encoding.UTF8.GetBytes("[\"pt:ok\"]"));
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
    }

    private static async Task SendAsync(NetworkStream stream, byte type, byte flags, int streamId, byte[] payload)
    {
        var frame = new byte[9 + payload.Length];
        (frame[0], frame[1], frame[2], frame[3], frame[4]) = ((byte)(payload.Length >> 16), (byte)(payload.Length >> 8), (byte)payload.Length, type, flags);
        (frame[5], frame[6], frame[7], frame[8]) = ((byte)(streamId >> 24), (byte)(streamId >> 16), (byte)(streamId >> 8), (byte)streamId);
        payload.CopyTo(frame, 9);
        await stream.WriteAsync(frame);
    }

    /// <summary>Manda para ca o que o provedor enderecou ao servico de verdade, em HTTP/2 sem negociar.</summary>
    public HttpClient Client(HttpMessageHandler transport) => new(new Redirect(((IPEndPoint)_listener.LocalEndpoint).Port, transport)) { Timeout = TimeSpan.FromSeconds(12) };

    private sealed class Redirect(int port, HttpMessageHandler transport) : DelegatingHandler(transport)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.RequestUri = new Uri($"http://127.0.0.1:{port}{request.RequestUri!.PathAndQuery}");
            request.Version = HttpVersion.Version20;
            request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
            return base.SendAsync(request, ct);
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        lock (_clients) foreach (var client in _clients) client.Dispose();
    }
}
