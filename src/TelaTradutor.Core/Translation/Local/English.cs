using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// O que o leitor de texto erra no ingles dos quadrinhos, e o jeito de escrever deles que confunde o tradutor: apostrofo
/// perdido ("DONT"), o "O" que virou zero ("TO0"), o "I" colado na palavra ("IALWAYS"), quem gagueja ("W-WAIT") e quem grita ("NOOOO"). As mesmas regras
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
        // Duas palavras que chegam numa so.
        ["nameis"] = "name is", ["itis"] = "it is", ["thisis"] = "this is", ["thatis"] = "that is", ["whatis"] = "what is", ["whereis"] = "where is", ["hereis"] = "here is", ["thereis"] = "there is", ["heis"] = "he is", ["sheis"] = "she is",
        ["youare"] = "you are", ["weare"] = "we are", ["theyare"] = "they are", ["ofthe"] = "of the", ["inthe"] = "in the", ["onthe"] = "on the", ["tothe"] = "to the", ["forthe"] = "for the", ["andthe"] = "and the", ["fromthe"] = "from the",
        ["withthe"] = "with the", ["atthe"] = "at the", ["isthe"] = "is the", ["isthis"] = "is this", ["isthat"] = "is that", ["myname"] = "my name", ["tobe"] = "to be", ["willbe"] = "will be", ["donot"] = "do not", ["areyou"] = "are you",
        ["doyou"] = "do you", ["didyou"] = "did you", ["canyou"] = "can you", ["willyou"] = "will you", ["toyou"] = "to you", ["foryou"] = "for you", ["withyou"] = "with you", ["forme"] = "for me", ["thankyou"] = "thank you",
        // Pequenas demais para Spelling.
        ["yov"] = "you", ["yuo"] = "you", ["tbe"] = "the", ["tne"] = "the", ["wbo"] = "who", ["wby"] = "why", ["hcr"] = "her",
        // O "rn" que chega como "m".
        ["mne"] = "me", ["moming"] = "morning", ["retum"] = "return", ["retumed"] = "returned", ["tum"] = "turn", ["tumed"] = "turned", ["tums"] = "turns", ["leam"] = "learn", ["leamed"] = "learned",
        ["bumed"] = "burned", ["wam"] = "warn", ["wamed"] = "warned", ["comer"] = "corner", ["etemal"] = "eternal", ["etemity"] = "eternity", ["intemet"] = "internet", ["concemed"] = "concerned", ["govemor"] = "governor",
        ["northem"] = "northern", ["southem"] = "southern", ["eastem"] = "eastern", ["westem"] = "western", ["pattem"] = "pattern", ["lantem"] = "lantern", ["tavem"] = "tavern",
    };

    [GeneratedRegex(@"(?<![\p{L}'’-])\p{L}{2,8}(?![\p{L}'’-])", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    private const string After = "am|was|have|had|will|would|can|can't|could|couldn't|should|do|don't|did|didn't|know|knew|think|thought|want|wanted|need|never|always|just|said|swear|promise|heard|saw|love|hate|like|guess|mean|see|remember|understand|won't|really|already|also|only|still";
    private const string Before = "before|when|if|that|what|and|but|because|since|until|where|how|why|did|do|am|will|should|could|while|than|then|all|everything";

    [GeneratedRegex(@"(?<![\p{L}'’-])i(" + After + @")(?![\p{L}-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Glued();

    [GeneratedRegex(@"(?<![\p{L}'’-])(" + Before + @")i(?![\p{L}'’-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Glue();

    /// <summary>O "I" do comeco que o contorno do balao engoliu: "TS BEEN TEN YEARS".</summary>
    [GeneratedRegex(@"^([^\p{L}\p{N}]*)t['’]?s(?= (?:been|a|an|the|not|just|so|all|my|your|me|you|him|her|us|them|time|over|okay|ok|fine|too|no|only|really|about|like|gonna|going|almost|still|good|bad)(?!\p{L}))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Beheaded();

    /// <summary>Uma palavra de cada vez, para dar enfase: "Best. Day. Ever."</summary>
    [GeneratedRegex(@"(?<!\p{L})(best|worst)\. (\p{L}+)\. (ever)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Spaced();

    /// <summary>Reticencias de que o leitor so viu uma parte: "DAMN IT..", ".I SEE.". Um caminho de pasta e ".NET" ficam.</summary>
    [GeneratedRegex(@"(?<![./\\\p{N}])\.\.(?![./\\\p{N}])|^\.(?=(?!NET\b)\p{Lu})", RegexOptions.CultureInvariant)]
    private static partial Regex Dotted();

    /// <summary>O nome grudado: "MY NAMEISSEO-JUN".</summary>
    [GeneratedRegex(@"(?<=(?<![\p{L}'’-])name)is(?=\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    /// <summary>O "a" grudado: "HOW DARE YOU LAYA HAND ON HER".</summary>
    [GeneratedRegex(@"(?<=(?<![\p{L}'’-])lay)a(?= (?:hand|finger)(?!\p{L}))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lay();

    /// <summary>Quem gagueja repete o comeco: "W-WAIT", "I-I'M", "Th-that".</summary>
    [GeneratedRegex(@"(?<![\p{L}'’-])(\p{L}{1,2})-(?:\1-)*(?=\1)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Stutter();

    /// <summary>O "O" lido como zero: "TO0 LATE", "N0BODY", "S0 WHAT". "0KB" e "H20" ficam.</summary>
    [GeneratedRegex(@"(?<=\p{L})0(?=\p{L})|(?<=o)0(?!\d)|(?<![\p{L}\d])0(?=(?:ne|nly|ut|ver|kay|urs?|thers?|pen)(?!\p{L}))|(?<=(?<![\p{L}\d])[tnsgd])0(?= \p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zero();

    /// <summary>"6OOD MORNING", "5TOP", "1T'S": so nas palavras em que o numero nao pode ser numero.</summary>
    [GeneratedRegex(@"(?<![\p{L}\d.,:-])(?:6(?=(?:ood|et|o|reat|ive|irls?|uys?|one|ot|od|onna|otta|uess)(?!\p{L}))|5(?=(?:top|o|ee|he|he's|till|hould|orry|ome|omeone|omething|ure)(?!\p{L}))|8(?=(?:oss|ut|ack|ecause|rother|efore|oth)(?!\p{L}))|1(?=(?:['’](?:m|ll|ve|d)|t['’]s|sn['’]t)(?!\p{L})))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Digit();

    [GeneratedRegex(@"\p{L}*?(\p{L})\1{2,}\p{L}*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Scream();

    [GeneratedRegex(@"(\p{L})\1{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Again();

    /// <summary>"SSS-RANK", "World War III" e "AAA" nao sao gritos.</summary>
    [GeneratedRegex(@"^(?:[IVXLCDM]+|(\p{L})\1\1)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Quiet();

    /// <summary>O posto dos cacadores e uma letra maiuscula; em minuscula, "e-rank" virava "rank eletronico".</summary>
    [GeneratedRegex(@"(?<![\p{L}\d'’-])([a-f]|s{1,3})-(?=(?:rank|class|grade|tier|level)(?:s|ed|er|ers)?(?!\p{L}))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Rank();

    // O modelo aprendeu com aspas retas: com as curvas dos livros, ou com as simples dos livros ingleses, uma em cada cinco falas perdia a
    // que abre ou a que fecha. Na resposta elas voltam a ser curvas (LocalText.Quotes).
    [GeneratedRegex(@"(?<![\p{L}\p{N}])‘(?!(?:em|cause|til|tis|twas|bout|round|n)(?!\p{L}))(?=[\p{L}\p{N}…—–.-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opened();
    [GeneratedRegex(@"(?<=[,.!?…—–-])’(?![\p{L}\p{N}])", RegexOptions.CultureInvariant)]
    private static partial Regex Closed();
    [GeneratedRegex(@"(“[^“”]*[\p{L}\p{N}])’(?![\p{L}\p{N}])(?![^“]*”)", RegexOptions.CultureInvariant)]
    private static partial Regex Closing();
    /// <summary>A aspa que fecha, tao pequena, o leitor de texto as vezes nao ve: "'Great, he thought."</summary>
    [GeneratedRegex(@"^([^""'\p{L}]*)([""'])((?:[^""']|'(?=\p{L}))+[,!?]) ((?:he|she|I|they|we|the \p{L}+|\p{Lu}\p{L}+) (?:thought|said|asked|whispered|muttered|shouted|cried|replied|answered|yelled|murmured|mumbled|added|called|screamed|sighed|snapped|growled|laughed|wondered|continued|exclaimed|explained|insisted|demanded|begged|warned)(?: \p{L}+ly)?[.,!…]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Unclosed();
    [GeneratedRegex(@"(?<![\p{L}\p{N}])['’‘]em(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Them();

    private static string Straight(string text)
    {
        if (text.AsSpan().IndexOfAny("“”‘’") < 0) return text;
        if (text.AsSpan().IndexOfAny('“', '”', '"') < 0) text = Closing().Replace(Closed().Replace(Opened().Replace(text, "“"), "”"), "$1”");
        return text.Replace('“', '"').Replace('”', '"');
    }

    /// <summary>O que so parece ser mais de uma frase, e as reticencias lidas pela metade: visto antes de partir o texto em frases.</summary>
    public static string Whole(string text)
    {
        if (text.Contains("..") || text.StartsWith('.')) text = Dotted().Replace(text, "...");
        return text.Contains(". ") ? Spaced().Replace(text, m => $"{m.Groups[1].Value} {m.Groups[2].Value.ToLowerInvariant()} {m.Groups[3].Value.ToLowerInvariant()}") : text;
    }

    public static string Mend(string text)
    {
        if (text.Contains('0'))
        {
            var read = text;
            text = Zero().Replace(read, m => m.Index > 0 && (char.IsLower(read[m.Index - 1]) || m.Index + 1 < read.Length && char.IsLower(read[m.Index + 1])) ? "o" : "O");
        }
        if (text.AsSpan().IndexOfAny("1568") >= 0) text = Digit().Replace(text, m => m.Value[0] switch { '6' => "G", '5' => "S", '8' => "B", _ => "I" });
        text = Word().Replace(text, m => Lost.TryGetValue(m.Value, out var whole) ? Like(m.Value, whole) : m.Value);
        text = Glued().Replace(text, "I $1");
        text = Glue().Replace(text, "$1 I");
        text = Scream().Replace(text, m => Quiet().IsMatch(m.Value) ? m.Value : Again().Replace(m.Value, "$1"));
        text = Lay().Replace(text, m => " " + m.Value);
        text = Named().Replace(text, m => " " + m.Value + " ");
        text = Beheaded().Replace(text, m => m.Groups[1].Value + (m.Value[^1] == 'S' ? "IT'S" : "It's"));
        text = Spelling.Mend(text);
        text = Straight(Them().Replace(text, m => m.Value[^1] == 'M' ? "THEM" : "them"));
        if (text.AsSpan().IndexOfAny('"', '\'') >= 0) text = Unclosed().Replace(text, "$1$2$3$2 $4");
        return text.Contains('-') ? Rank().Replace(text, m => m.Value.ToUpperInvariant()) : text;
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
