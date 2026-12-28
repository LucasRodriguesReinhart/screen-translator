using System.Text;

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
    private const int MaxSlots = 8;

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
    /// tem numeros ou se as regras de plural do idioma nao sao conhecidas.
    /// </summary>
    public static string? Pattern(string text, string target)
    {
        if (Numbers(text) is not { } runs) return null;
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

    /// <summary>Numeros todos diferentes: so assim da para saber, pela traducao, onde cada um foi parar.</summary>
    public static bool CanTeach(string text)
    {
        if (Numbers(text) is not { } runs) return false;
        for (int i = 0; i < runs.Count; i++)
            for (int j = i + 1; j < runs.Count; j++)
                if (text.AsSpan(runs[i]).SequenceEqual(text.AsSpan(runs[j]))) return false;
        return true;
    }

    /// <summary>
    /// A traducao com os numeros trocados por marcas, ou null quando ela nao serve de molde: cada
    /// numero do original precisa aparecer nela exatamente uma vez, e ela nao pode ter outros.
    /// </summary>
    public static string? Learn(string text, string translation)
    {
        if (!CanTeach(text) || Numbers(text) is not { } source || Numbers(translation) is not { } found || found.Count != source.Count)
            return null;
        var sb = new StringBuilder(translation.Length + found.Count);
        int used = 0, at = 0;
        foreach (var run in found)
        {
            int index = source.FindIndex(s => text.AsSpan(s).SequenceEqual(translation.AsSpan(run)));
            if (index < 0 || (used & 1 << index) != 0) return null;
            used |= 1 << index;
            sb.Append(translation, at, run.Start.Value - at).Append(Slot).Append((char)('0' + index));
            at = run.End.Value;
        }
        return sb.Append(translation, at, translation.Length - at).ToString();
    }

    /// <summary>Preenche o molde com os numeros deste texto; null se o molde nao combina com ele.</summary>
    public static string? Fill(string template, string text)
    {
        if (Numbers(text) is not { } runs) return null;
        var sb = new StringBuilder(template.Length + text.Length);
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] != Slot) { sb.Append(template[i]); continue; }
            int index = ++i < template.Length ? template[i] - '0' : -1;
            if (index < 0 || index >= runs.Count) return null;
            sb.Append(text.AsSpan(runs[index]));
        }
        return sb.ToString();
    }
}
