using System.Net;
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
        if (!IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip)) return !uri.Host.Contains('.') || uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 169 && b[1] == 254;
    }
}
