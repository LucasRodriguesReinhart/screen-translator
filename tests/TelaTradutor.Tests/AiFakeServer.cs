using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TelaTradutor.Tests;

public sealed record FakeRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers, string Body);

public sealed class FakeReply
{
    public int Status = 200;
    public byte[] Body = [];
    public readonly Dictionary<string, string> Headers = new();
    public int DelayMs;
    /// <summary>Derruba a ligacao depois destes bytes do corpo (o tamanho anunciado continua o do corpo inteiro).</summary>
    public int? CutAfter;
    /// <summary>Espera depois de cada pedaco de 16 KB, para dar tempo de cancelar no meio.</summary>
    public int PauseMs;
    /// <summary>Nao anuncia o tamanho: o corpo acaba quando a ligacao fecha.</summary>
    public bool NoLength;

    public static FakeReply Json(string json) => new() { Body = Encoding.UTF8.GetBytes(json) };
}

/// <summary>Servidor HTTP minimo em 127.0.0.1: uma resposta por ligacao. Faz as vezes do servidor de IA e do site dos arquivos.</summary>
public sealed class AiFakeServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Func<FakeRequest, FakeReply> _handler;
    public readonly ConcurrentQueue<FakeRequest> Requests = new();
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public string Url => $"http://127.0.0.1:{Port}";

    public AiFakeServer(Func<FakeRequest, FakeReply> handler, int port = 0)
    {
        _handler = handler;
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        _ = Task.Run(AcceptAsync);
    }

    public void Dispose() => _listener.Stop();

    /// <summary>Derruba as ligacoes abertas agora; as proximas sao atendidas.</summary>
    public void Drop()
    {
        foreach (var client in _open.Keys) client.Dispose();
    }

    private readonly ConcurrentDictionary<TcpClient, bool> _open = new();

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                _ = Task.Run(() => ServeAsync(client));
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException) { }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        _open[client] = true;
        try
        {
            var stream = client.GetStream();
            var head = new List<byte>();
            var one = new byte[1];
            while (head.Count < 4 || !(head[^1] == '\n' && head[^2] == '\r' && head[^3] == '\n'))
            {
                if (await stream.ReadAsync(one) == 0) return;
                head.Add(one[0]);
            }
            var lines = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var headers = lines.Skip(1).Select(l => l.Split(": ", 2)).ToDictionary(p => p[0], p => p[1], StringComparer.OrdinalIgnoreCase);
            var body = new byte[headers.TryGetValue("Content-Length", out var n) ? int.Parse(n) : 0];
            await stream.ReadExactlyAsync(body);
            var start = lines[0].Split(' ');
            var request = new FakeRequest(start[0], start[1], headers, Encoding.UTF8.GetString(body));
            Requests.Enqueue(request);

            var reply = _handler(request);
            if (reply.DelayMs > 0) await Task.Delay(reply.DelayMs);
            var text = new StringBuilder($"HTTP/1.1 {reply.Status} X\r\nConnection: close\r\n");
            if (!reply.NoLength) text.Append($"Content-Length: {reply.Body.Length}\r\n");
            foreach (var (name, value) in reply.Headers) text.Append($"{name}: {value}\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(text.Append("\r\n").ToString()));
            int end = Math.Min(reply.CutAfter ?? reply.Body.Length, reply.Body.Length);
            for (int at = 0; at < end; at += 16384)
            {
                await stream.WriteAsync(reply.Body.AsMemory(at, Math.Min(16384, end - at)));
                if (reply.PauseMs > 0) await Task.Delay(reply.PauseMs);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { }
        finally { _open.TryRemove(client, out bool _); }
    }
}
