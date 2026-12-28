namespace TelaTradutor.Core.Context.Ai;

/// <summary>Escrita da lingua: decide o que conta como "sobrou escrita errada" na resposta.</summary>
public enum AiScript { Latin, Japanese, Chinese, Korean, Cyrillic, Arabic, Devanagari }

/// <summary>Nome da lingua nos dois idiomas em que os modelos recebem o pedido.</summary>
public sealed record AiLanguage(string Code, string English, string Chinese, AiScript Script);

/// <summary>
/// As linguas que a IA atende. Os modelos locais so trabalham no que foi medido (japones, ingles, chines e coreano
/// para portugues do Brasil); as outras linhas servem ao modelo de uso geral do servidor da propria pessoa.
/// Destino fora da tabela = a IA nao e usada.
/// </summary>
public static class AiLanguages
{
    private static readonly AiLanguage[] Table =
    {
        new("pt-BR", "Brazilian Portuguese", "巴西葡萄牙语", AiScript.Latin),
        new("pt", "Portuguese", "葡萄牙语", AiScript.Latin),
        new("en", "English", "英语", AiScript.Latin),
        new("es", "Spanish", "西班牙语", AiScript.Latin),
        new("ja", "Japanese", "日语", AiScript.Japanese),
        new("zh-CN", "Simplified Chinese", "简体中文", AiScript.Chinese),
        new("zh-TW", "Traditional Chinese", "繁体中文", AiScript.Chinese),
        new("zh", "Chinese", "中文", AiScript.Chinese),
        new("ko", "Korean", "韩语", AiScript.Korean),
        new("fr", "French", "法语", AiScript.Latin),
        new("de", "German", "德语", AiScript.Latin),
        new("ru", "Russian", "俄语", AiScript.Cyrillic),
        new("ar", "Arabic", "阿拉伯语", AiScript.Arabic),
        new("it", "Italian", "意大利语", AiScript.Latin),
        new("nl", "Dutch", "荷兰语", AiScript.Latin),
        new("pl", "Polish", "波兰语", AiScript.Latin),
        new("tr", "Turkish", "土耳其语", AiScript.Latin),
        new("uk", "Ukrainian", "乌克兰语", AiScript.Cyrillic),
        new("vi", "Vietnamese", "越南语", AiScript.Latin),
        new("id", "Indonesian", "印尼语", AiScript.Latin),
        new("hi", "Hindi", "印地语", AiScript.Devanagari),
    };

    /// <summary>Lingua de destino: o codigo exato primeiro ("pt-BR", "zh-TW"), depois a lingua base.</summary>
    public static AiLanguage? Target(string? code) => Find(code) ?? Find(BaseCode(code));

    /// <summary>Lingua de origem: sempre a lingua base (no pedido medido, chines e "中文" sem variante).</summary>
    public static AiLanguage? Source(string? code) => Find(BaseCode(code));

    /// <summary>Par medido na bancada: fora dele os modelos locais ficam quietos, porque ninguem sabe se ajudam.</summary>
    public static bool IsMeasured(AiLanguage? source, AiLanguage? target) =>
        target?.Code == "pt-BR" && source?.Code is "ja" or "en" or "zh" or "ko";

    public static string BaseCode(string? code) => (code ?? "").Trim().Split('-', '_')[0].ToLowerInvariant();

    private static AiLanguage? Find(string? code)
    {
        string wanted = (code ?? "").Trim();
        return Table.FirstOrDefault(l => l.Code.Equals(wanted, StringComparison.OrdinalIgnoreCase));
    }
}
