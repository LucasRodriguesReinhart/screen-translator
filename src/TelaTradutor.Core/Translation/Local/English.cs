using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// O que o leitor de texto erra no ingles dos quadrinhos, e o jeito de escrever deles que confunde o tradutor: apostrofo
/// perdido ("DONT"), o "I" colado na palavra ("IALWAYS"), quem gagueja ("W-WAIT") e quem grita ("NOOOO"). As mesmas regras
/// do app de celular.
/// </summary>
internal static partial class English
{
    private static readonly Dictionary<string, string> Lost = new(StringComparer.OrdinalIgnoreCase)
    {
        ["im"] = "I'm", ["ive"] = "I've", ["dont"] = "don't", ["cant"] = "can't", ["youre"] = "you're", ["theyre"] = "they're", ["hes"] = "he's", ["shes"] = "she's",
        ["thats"] = "that's", ["whats"] = "what's", ["theres"] = "there's", ["wheres"] = "where's", ["whos"] = "who's", ["didnt"] = "didn't", ["doesnt"] = "doesn't", ["isnt"] = "isn't",
        ["wasnt"] = "wasn't", ["werent"] = "weren't", ["wouldnt"] = "wouldn't", ["couldnt"] = "couldn't", ["shouldnt"] = "shouldn't", ["havent"] = "haven't", ["hasnt"] = "hasn't", ["hadnt"] = "hadn't",
        ["arent"] = "aren't", ["aint"] = "ain't", ["youve"] = "you've", ["weve"] = "we've", ["theyve"] = "they've", ["youll"] = "you'll", ["theyll"] = "they'll", ["itll"] = "it'll",
        ["youd"] = "you'd", ["theyd"] = "they'd", ["lets"] = "let's",
    };

    [GeneratedRegex(@"(?<![\p{L}'’-])\p{L}{2,8}(?![\p{L}'’-])", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    private const string After = "am|was|have|had|will|would|can|can't|could|couldn't|should|do|don't|did|didn't|know|knew|think|thought|want|wanted|need|never|always|just|said|swear|promise|heard|saw|love|hate|like|guess|mean|see|remember|understand|won't|really|already|also|only|still";
    private const string Before = "before|when|if|that|what|and|but|because|since|until|where|how|why|did|do|am|will|should|could|while|than|then|all|everything";

    [GeneratedRegex(@"(?<![\p{L}'’-])i(" + After + @")(?![\p{L}-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Glued();

    [GeneratedRegex(@"(?<![\p{L}'’-])(" + Before + @")i(?![\p{L}'’-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Glue();

    /// <summary>Quem gagueja repete o comeco: "W-WAIT", "I-I'M", "Th-that".</summary>
    [GeneratedRegex(@"(?<![\p{L}'’-])(\p{L}{1,2})-(?:\1-)*(?=\1)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Stutter();

    [GeneratedRegex(@"(\p{L})\1{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Scream();

    public static string Mend(string text)
    {
        text = Word().Replace(text, m => Lost.TryGetValue(m.Value, out var whole) ? Like(m.Value, whole) : m.Value);
        text = Glued().Replace(text, "I $1");
        text = Glue().Replace(text, "$1 I");
        return Scream().Replace(text, "$1");
    }

    /// <summary>O texto sem gaguejar, e se a primeira palavra gaguejava.</summary>
    public static (string Text, bool Shaken) Steady(string text)
    {
        var first = Stutter().Match(text);
        if (!first.Success) return (text, false);
        bool opens = !text[..first.Index].Any(char.IsLetterOrDigit);
        var plain = Stutter().Replace(text, "");
        int at = first.Index;
        return (opens && char.IsUpper(first.Value[0]) ? plain[..at] + char.ToUpperInvariant(plain[at]) + plain[(at + 1)..] : plain, opens);
    }

    /// <summary>Devolve o gaguejo a primeira palavra da resposta: "Espera!" -> "E-espera!".</summary>
    public static string Shake(string answer)
    {
        int at = 0;
        while (at < answer.Length && !char.IsLetter(answer[at])) at++;
        if (at + 1 >= answer.Length || !char.IsLetter(answer[at + 1])) return answer;
        char again = at + 2 < answer.Length && char.IsLower(answer[at + 1]) ? char.ToLowerInvariant(answer[at]) : answer[at];
        return answer[..(at + 1)] + "-" + again + answer[(at + 1)..];
    }

    private static string Like(string old, string whole) =>
        !old.Any(char.IsLower) ? whole.ToUpperInvariant() : char.IsUpper(old[0]) ? char.ToUpperInvariant(whole[0]) + whole[1..] : whole;
}
