namespace TelaTradutor.Core.Translation;

/// <summary>Chave de uma traducao no cache e no arquivo de traducoes guardadas.</summary>
public static class CacheKey
{
    private const char Separator = '\u0001';
    private const string BackupMarker = " (reserva de ";

    /// <summary>Nomes de exibicao que as versoes ate a 7.0 gravaram no comeco da chave.</summary>
    private static readonly Dictionary<string, string> OldNames = new(StringComparer.Ordinal)
    {
        ["Google (gratuito, não oficial)"] = "google",
        ["DeepL Free"] = "deepl",
        ["MyMemory (gratuito)"] = "mymemory",
    };

    /// <summary>
    /// chain e o identificador fixo da cadeia de provedores; source, o idioma pedido (vazio = o
    /// servico detecta). context so entra quando a traducao depende do que veio antes do texto:
    /// sem ele a chave e a mesma de sempre, e o que ja esta guardado continua valendo.
    /// </summary>
    public static string Make(string chain, string? source, string target, string text, string? context = null)
    {
        var key = $"{chain}{Separator}{source}{Separator}{target}{Separator}{text}";
        return string.IsNullOrEmpty(context) ? key : $"{key}{Separator}{context}";
    }

    /// <summary>
    /// Chave gravada por uma versao anterior, que comecava pelo nome de exibicao do provedor (e
    /// esse nome mudava enquanto a reserva estava em uso). Devolve a chave de hoje; fromBackup
    /// avisa que a traducao veio da reserva.
    /// </summary>
    public static string Upgrade(string key, out bool fromBackup)
    {
        fromBackup = false;
        int end = key.IndexOf(Separator);
        if (end < 0) return key;
        var name = key[..end];
        int backup = name.IndexOf(BackupMarker, StringComparison.Ordinal);
        bool viaBackup = backup >= 0 && name.EndsWith(')');
        if (viaBackup) name = name[(backup + BackupMarker.Length)..^1];
        if (!OldNames.TryGetValue(name, out var chain)) return key;
        fromBackup = viaBackup;
        return chain + key[end..];
    }
}
