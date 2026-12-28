using System.Net;
using System.Net.Sockets;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>O servidor de IA da propria pessoa: que enderecos valem.</summary>
public static class OwnServer
{
    /// <summary>
    /// https em qualquer lugar; http so neste computador ou na rede local, porque a fala e a chave iriam
    /// abertas pela internet. Usuario e senha dentro do endereco nao valem: a chave tem o campo dela.
    /// </summary>
    public static bool Accepts(string address)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) || uri.Host.Length == 0 || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0) return false;
        return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && IsNear(uri);
    }

    private static bool IsNear(Uri uri)
    {
        if (uri.IsLoopback) return true;
        if (!IPAddress.TryParse(uri.DnsSafeHost, out var ip))
            // Nome sem ponto, ou terminado em .local, so existe na rede local.
            return !uri.Host.Contains('.') || uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
    }
}
