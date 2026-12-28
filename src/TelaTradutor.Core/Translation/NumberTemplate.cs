using System.Text;
using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Translation;

/// <summary>
/// Textos que so mudam nos numeros ("HP 120 / 300", relogio, pontuacao) pediam uma traducao
/// nova a cada valor. O molde guarda a traducao com o lugar de cada numero e preenche os
/// valores seguintes na hora, sem pedido.
/// </summary>
public static class NumberTemplate
{
    /// <summary>Marca de numero: um caractere de controle, que nunca vem em texto lido da tela.</summary>
    private const char Slot = '\u0002';
    private const int MaxSlots = 6;

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    /// <summary>Palavras que dizem a parte do dia, no original ou na traducao: a hora certa depende delas e do numero.</summary>
    private static readonly Regex DayPart = new(
        @"\d\s*[ap]\.?\s?m\b|\b[ap]\.?m\.?\s*\d|o['’]\s?clock|\b(?:morning|afternoon|evening|night|noon|midnight|tonight)\b" +
        @"|\b(?:manhã|tarde|noite|madrugada|meio-dia|mañana|noche|matin|soir|après-midi|morgens|abends|nachmittags|nachts|mattina|pomeriggio|sera)\b" +
        @"|\b(?:утра|вечера|дня|ночи|ранку|вечора)\b" +
        "|午前|午後|正午|早朝|深夜|夕方|今朝|今夜|今晩|[朝昼夜]の?\\d|上午|下午|晚上|早上|凌晨|中午|傍晚|오전|오후|아침|저녁|새벽|밤 ?\\d", Options);

    /// <summary>
    /// Numeros por extenso. "Two players, 2 lives" pode voltar "2 jogadores, duas vidas": os algarismos
    /// batem, mas o 2 mudou de dono.
    /// </summary>
    private static readonly Regex Spelled = new(
        @"\b(?:(?<n2>two|dois|duas|dos)|(?<n3>three|três|tres)|(?<n4>four|quatro|cuatro)|(?<n5>five|cinco)|(?<n6>six|seis)|(?<n7>seven|sete|siete)|(?<n8>eight|oito|ocho)|(?<n9>nine|nove|nueve)|(?<n10>ten|dez|diez))\b" +
        "|(?<n2>[二两])|(?<n3>三)|(?<n4>四)|(?<n5>五)|(?<n6>六)|(?<n7>七)|(?<n8>八)|(?<n9>九)|(?<n10>十)", Options);

    private static bool SpellsOne(string words, string digits)
    {
        foreach (Match m in Spelled.Matches(words))
            foreach (Group g in m.Groups)
                if (g.Success && g.Name[0] == 'n' && Numbers(digits)!.Any(r => digits.AsSpan(r).TrimStart('0').SequenceEqual(g.Name.AsSpan(1)))) return true;
        return false;
    }

    /// <summary>Onde estao os numeros do texto; null se nao ha nenhum (ou ha demais).</summary>
    private static List<Range>? Numbers(string text)
    {
        List<Range>? runs = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == Slot) return null;
            if (!char.IsAsciiDigit(text[i])) continue;
            int start = i;
            while (i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])) i++;
            (runs ??= new()).Add(start..(i + 1));
        }
        return runs is { Count: <= MaxSlots } ? runs : null;
    }

    /// <summary>
    /// O texto com cada numero trocado pela marca e pela classe de plural que ele pede no idioma
    /// de destino: "Faltam 2 dias" nao serve de molde para "Falta 1 dia". null se o texto nao
    /// tem numeros ou se as regras de plural do idioma nao sao conhecidas. Hora com a parte do dia
    /// tambem nao vira molde: "12:30 PM" e 12h30, mas "3:45 PM" e 15h45.
    /// </summary>
    public static string? Pattern(string text, string target)
    {
        if (Numbers(text) is not { } runs || DayPart.IsMatch(text)) return null;
        var language = target.Split('-')[0].ToLowerInvariant();
        var sb = new StringBuilder(text.Length + runs.Count);
        int at = 0;
        foreach (var run in runs)
        {
            if (PluralClass(text.AsSpan(run), language) is not { } plural) return null;
            sb.Append(text, at, run.Start.Value - at).Append(Slot).Append(plural);
            at = run.End.Value;
        }
        return sb.Append(text, at, text.Length - at).ToString();
    }

    /// <summary>
    /// Zero e um ficam sempre a parte (custa um pedido a mais e nunca erra a concordancia). Russo,
    /// ucraniano, polones e arabe tem mais formas, decididas pelos dois ultimos algarismos.
    /// </summary>
    private static char? PluralClass(ReadOnlySpan<char> digits, string language)
    {
        var value = digits.TrimStart('0');
        if (value.Length == 0) return '0';
        if (value is "1") return '1';
        int last = value[^1] - '0';
        int lastTwo = value.Length > 1 ? (value[^2] - '0') * 10 + last : last;
        switch (language)
        {
            case "pt" or "es" or "en" or "de" or "it" or "nl" or "fr" or "tr" or "hi" or "id" or "vi" or "ja" or "zh" or "ko":
                return 'n';
            case "ru" or "uk" or "pl":
                if (lastTwo is >= 11 and <= 14) return 'm';
                return last == 1 ? 'u' : last is >= 2 and <= 4 ? 'f' : 'm';
            case "ar":
                if (value is "2") return '2';
                return lastTwo is >= 3 and <= 10 ? 'f' : lastTwo >= 11 ? 'm' : 'n';
            default:
                return null;
        }
    }

    /// <summary>Numeros todos diferentes: com dois iguais nao da para ver, pela traducao, se a ordem foi mantida.</summary>
    public static bool CanTeach(string text)
    {
        if (Numbers(text) is not { } runs) return false;
        for (int i = 0; i < runs.Count; i++)
            for (int j = i + 1; j < runs.Count; j++)
                if (text.AsSpan(runs[i]).SequenceEqual(text.AsSpan(runs[j]))) return false;
        return true;
    }

    /// <summary>
    /// A traducao com os numeros trocados por marcas, ou null quando ela nao serve de molde: os
    /// numeros do original precisam estar nela uma vez cada, na mesma ordem, sem nenhum outro.
    /// Traducao que troca os numeros de lugar fica sem molde, e cada valor continua sendo pedido.
    /// </summary>
    public static string? Learn(string text, string translation)
    {
        if (!CanTeach(text) || Numbers(text) is not { } source || Numbers(translation) is not { } found || found.Count != source.Count ||
            DayPart.IsMatch(translation) || SpellsOne(text, text) || SpellsOne(translation, text))
            return null;
        var sb = new StringBuilder(translation.Length);
        int at = 0;
        for (int i = 0; i < found.Count; i++)
        {
            if (!text.AsSpan(source[i]).SequenceEqual(translation.AsSpan(found[i]))) return null;
            sb.Append(translation, at, found[i].Start.Value - at).Append(Slot);
            at = found[i].End.Value;
        }
        return sb.Append(translation, at, translation.Length - at).ToString();
    }

    /// <summary>Preenche o molde com os numeros deste texto, na ordem; null se o molde nao combina com ele.</summary>
    public static string? Fill(string template, string text)
    {
        if (Numbers(text) is not { } runs) return null;
        var sb = new StringBuilder(template.Length + text.Length);
        int next = 0;
        foreach (char c in template)
        {
            if (c != Slot) { sb.Append(c); continue; }
            if (next == runs.Count) return null;
            sb.Append(text.AsSpan(runs[next++]));
        }
        return next == runs.Count ? sb.ToString() : null;
    }
}
