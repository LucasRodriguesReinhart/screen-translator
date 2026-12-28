using System.Net;

namespace TelaTradutor.Core.Translation;

/// <summary>
/// O HttpClient das traducoes. O padrao do .NET fecha a conexao parada ha 1 minuto e fala
/// HTTP/1.1: num jogo passa mais que isso entre uma fala e a seguinte, e a fala depois da pausa
/// pagava de novo TCP e TLS antes de traduzir.
/// </summary>
public static class TranslationHttp
{
    public static SocketsHttpHandler CreateHandler() => new()
    {
        // Quem encerra a conexao parada passa a ser o servidor: o do Google faz isso aos 240 s
        // (medido). Ping de manutencao do HTTP/2 nao muda esse prazo (medido tambem: ele responde
        // aos pings e encerra na mesma hora), entao nenhum e enviado com a conexao parada.
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5),
        // Abrir a conexao leva de 98 a 286 ms (49 medidas): 4 s sem conseguir e rede fora do ar, e a
        // reserva assume sem esperar os 12 s do pedido inteiro.
        ConnectTimeout = TimeSpan.FromSeconds(4),
        AutomaticDecompression = DecompressionMethods.All,
        // Rede que caiu em silencio (VPN, troca de Wi-Fi): em HTTP/2 o pedido que esgota o tempo nao fecha a
        // conexao, e os seguintes iriam para a mesma conexao morta. Pergunta por ela so com um pedido
        // esperando ha 2 s; sem resposta, fecha, e a nova tentativa abre outra.
        KeepAlivePingPolicy = HttpKeepAlivePingPolicy.WithActiveRequests,
        KeepAlivePingDelay = TimeSpan.FromSeconds(2),
        KeepAlivePingTimeout = TimeSpan.FromSeconds(3),
        PooledConnectionLifetime = TimeSpan.FromMinutes(15),
    };

    public static HttpClient Create(string userAgent)
    {
        var http = new HttpClient(CreateHandler())
        {
            Timeout = TimeSpan.FromSeconds(12),
            // HTTP/2 quando o servidor aceita; senao HTTP/1.1, como sempre foi.
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return http;
    }
}
