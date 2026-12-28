using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>Endereco do servidor da propria pessoa: as falas viajam ate ele, entao so vale com https ou sem sair da rede de casa.</summary>
public static class AiAddress
{
    public const string NoModel = "Escreva o nome do modelo, como o servidor o chama.";

    /// <summary>O que falta nas preferencias para usar o servidor proprio, em uma frase para mostrar; null = nada.</summary>
    public static string? Missing(AppSettings s) =>
        Problem(s.ContextAiBaseUrl)
        ?? (string.IsNullOrWhiteSpace(s.ContextAiModelName) ? NoModel : null)
        // A permissao de enviar textos pela internet vale tambem para o servidor da pessoa.
        ?? (s.OnlineConsent ? null : "Permita o envio dos textos em Ajustes para usar um servidor próprio.");

    /// <summary>null = serve; senao, a frase a mostrar.</summary>
    public static string? Problem(string? address)
    {
        address = (address ?? "").Trim();
        if (address.Length == 0) return "Escreva o endereço do servidor.";
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            return "O endereço precisa começar com https:// (ou http:// na sua rede).";
        if (uri.UserInfo.Length > 0) return "Não ponha usuário nem senha no endereço: use o campo da chave.";
        if (uri.Query.Length > 0 || uri.Fragment.Length > 0) return "O endereço não pode ter “?” nem “#”.";
        return uri.Scheme == "https" || IsNear(uri) ? null : "Fora da sua rede, o endereço precisa ser https://: com http:// as falas viajariam abertas.";
    }

    /// <summary>Este computador ou a rede local, pelo numero ou por um nome que so existe nela ("servidor", "pc.local").</summary>
    private static bool IsNear(Uri uri)
    {
        if (uri.IsLoopback) return true;
        // IdnHost e o nome que vai ser procurado: nele o ponto largo do teclado japones ja virou ponto.
        string host = uri.IdnHost.Trim('[', ']');
        if (!IPAddress.TryParse(host, out var ip)) return !host.Contains('.') || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 169 && b[1] == 254;
    }

    /// <summary>O proxy do Windows, so para https: com http o endereco e da rede de casa, e o proxy levaria as falas e a chave abertas para fora dela.</summary>
    public static IWebProxy Proxy { get; } = new SecureOnly();

    private sealed class SecureOnly : IWebProxy
    {
        public ICredentials? Credentials { get => HttpClient.DefaultProxy.Credentials; set { } }
        public Uri? GetProxy(Uri destination) => IsBypassed(destination) ? null : HttpClient.DefaultProxy.GetProxy(destination);
        public bool IsBypassed(Uri host) => host.Scheme != "https" || HttpClient.DefaultProxy.IsBypassed(host);
    }
}
