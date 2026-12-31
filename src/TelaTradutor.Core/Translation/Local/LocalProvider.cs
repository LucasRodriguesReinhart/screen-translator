using System.Globalization;
using System.Text.RegularExpressions;
using TelaTradutor.Core.Context;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>O tradutor deste computador na fila de traducao: nada sai pela internet e nao ha limite de uso.</summary>
public sealed partial class LocalProvider(LocalEngine engine, string? source, string target) : ITranslationProvider
{
    public string Name => "Neste computador";
    public string CacheId => "local";
    public int MaxItems => 12;
    public int MaxChars => 4000;
    public bool AppliesTerms => true;

    public PackProgress? Downloading => engine.Packs.Downloading;

    public Task WarmUpAsync(CancellationToken ct) => engine.WarmUpAsync(source, target, ct);

    public Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct) =>
        engine.TranslateAsync(texts, source, target, ct);

    /// <summary>
    /// Nomes fixos. O modelo troca "Cloud" por "nuvem" e se perde com marcadores, mas copia nomes de gente comuns: cada
    /// termo vai como um deles e volta no lugar. Se algum se perder, a frase vai inteira e so a grafia e acertada.
    /// </summary>
    public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<TermedText> texts, string? source, string target, CancellationToken ct)
    {
        var sent = texts.Select(t => t.Terms is { } terms && Disguise(terms, t.Text) is { } text ? text : t.Text).ToList();
        var results = (await engine.TranslateAsync(sent, source, target, ct).ConfigureAwait(false)).ToArray();
        var again = new List<int>();
        for (int i = 0; i < results.Length; i++)
        {
            if (results[i].Later || texts[i].Terms is not { } terms || sent[i] == texts[i].Text) continue;
            if (terms.Unmark(Reveal(results[i].Text)) is { } text) results[i] = results[i] with { Text = text };
            else again.Add(i);
        }
        if (again.Count > 0)
        {
            var plain = await engine.TranslateAsync(again.Select(i => texts[i].Text).ToList(), source, target, ct).ConfigureAwait(false);
            for (int k = 0; k < again.Count; k++) results[again[k]] = plain[k] with { Text = texts[again[k]].Terms!.Repair(plain[k].Text) };
        }
        return results;
    }

    private static readonly (string Latin, string Kana, string Han)[] StandIns =
    [
        ("Kevin", "ケビン", "凯文"), ("Alice", "アリス", "爱丽丝"), ("Oscar", "オスカー", "奥斯卡"), ("Emily", "エミリー", "艾米丽"), ("Brian", "ブライアン", "布莱恩"), ("Diana", "ダイアナ", "戴安娜"),
    ];

    [GeneratedRegex(@"\[\[(\d{1,3})\]\]", RegexOptions.CultureInvariant)]
    private static partial Regex Marker();

    [GeneratedRegex(@"\b(?:Kevin|Alice|Oscar|Emily|Brian|Diana)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StandIn();

    /// <summary>O texto com um nome comum no lugar de cada termo; null se nao da.</summary>
    internal static string? Disguise(TermHits terms, string text)
    {
        if (StandIns.Any(s => text.Contains(s.Latin, StringComparison.OrdinalIgnoreCase) || text.Contains(s.Kana) || text.Contains(s.Han)) || terms.Marked() is not { } marked) return null;
        bool possible = true;
        var disguised = Marker().Replace(marked, m =>
        {
            int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (n >= StandIns.Length) { possible = false; return m.Value; }
            return terms.Asian switch { "ja" => StandIns[n].Kana, "zh-CN" => StandIns[n].Han, _ => StandIns[n].Latin };
        });
        return possible ? disguised : null;
    }

    private static string Reveal(string translated) => StandIn().Replace(translated, m =>
        $"[[{Array.FindIndex(StandIns, s => s.Latin.Equals(m.Value, StringComparison.OrdinalIgnoreCase)).ToString(CultureInfo.InvariantCulture)}]]");
}
