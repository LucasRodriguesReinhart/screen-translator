using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// A palavra inglesa que o leitor de texto leu errado, e que o tradutor nao entende. Com uma letra trocada ("kinq", "tomorro",
/// "undersland"), vira a palavra comum mais parecida, se so uma servir; grudada em outra ("ofcourse", "earlytonight"), se separa. A lista fica em dados/palavras.txt, a mesma do app de celular, feita por
/// tools/tradutor/palavras.py: palavras comuns, com o quanto sao comuns, e as raras, nomes e girias que esta regra trocaria por engano.
/// </summary>
internal static partial class Spelling
{
    private const int Unknown = -1, Rare = 0;

    /// <summary>A escolhida tem de ser 8 vezes mais comum que a segunda: a nota sobe duas a cada vez que o numero dobra.</summary>
    private const int Clearly = 6;

    /// <summary>A nota de quem pode estar grudada numa palavra pequena.</summary>
    private const int Often = 10;

    // Em bytes, e nao num mapa de textos: ocupa dez vezes menos memoria.
    private static readonly byte[] List = Tongues.Resource("palavras.txt");
    private static readonly int[] Lines = Starts();

    private const string Groups = "nrmu nh bh iljt ltf rt ceo aeo as vyu vw gqy dcl kx ij sz bd ao pq mw ir";
    private static readonly Dictionary<char, char[]> AlikePlain = Pairs(Groups);

    /// <summary>Em maiusculas, estas tambem se parecem: "GOFS" e "GOES".</summary>
    private static readonly Dictionary<char, char[]> AlikeLoud = Pairs(Groups + " ef do oq cg pr");

    private static Dictionary<char, char[]> Pairs(string groups) => groups.Split(' ')
        .SelectMany(g => g.SelectMany(a => g.Where(b => b != a).Select(b => (a, b)))).Distinct().GroupBy(p => p.a, p => p.b).ToDictionary(g => g.Key, g => g.ToArray());
    private static readonly HashSet<string> Twice = new("mn nm rn nr nn mm ll il li ti it rr ii rm mr ri ir lt tl un nu hn vv ss ee oo fl fi tt jj ij".Split(' '));
    private static readonly (string Two, char One)[] Joined = { ("rn", 'm'), ("cl", 'd'), ("vv", 'w'), ("ii", 'u'), ("li", 'h'), ("lc", 'k'), ("nn", 'm'), ("ni", 'm'), ("in", 'm') };

    private static int[] Starts()
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < List.Length; i++) if (List[i] == '\n') starts.Add(i + 1);
        starts.Add(List.Length + 1);
        return starts.ToArray();
    }

    /// <summary>As palavras pequenas, que ligam as outras: so com elas se separa o que veio grudado.</summary>
    private static readonly HashSet<string> Small = new(("the and you for not are was his her him she who how why can did get got had has let may now one our out say see too two all any but way new off own ask " +
        "put yes yet of in on to is it he we me my be do go no so up at as if by or an us am this that with from have will what when then than they them your " +
        "just like know want need here there where were been being would could should about into over even ever never always still only really again tonight " +
        "today tomorrow think thought going because before after must might does more much very some please make take come back down finally actually myself " +
        "yourself himself herself itself these those their which while until since every other said tell told look right well also already maybe each such both " +
        "same another without everything something nothing anything someone everyone anyone nobody somebody everybody between through around against during " +
        "under together though although enough").Split(' '));

    /// <summary>Depois de quais o "a" sozinho gruda: "sucha".</summary>
    private static readonly HashSet<string> Leads = new("such what have had make take give got with like just that need want find wait half quite only were buy tell into than is was not for of in on as at".Split(' '));

    // Endereco, usuario, palavra com hifen ou apostrofo e palavra com numero ficam.
    [GeneratedRegex(@"(?<![\p{L}\p{N}'’@#_/\\&.-])[A-Za-z]{4,}(?![\p{L}\p{N}'’@_/\\-]|\.\p{L})", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    /// <summary>"thinkin'", "DOIN'": o apostrofo no lugar do "g".</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}'’-])([A-Za-z]{2,}in)['’](?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Dropped();

    private static readonly HashSet<string> Brief = new(("a i ago hey huh ugh uh um ah oh ow ouch hmm mhm die dad mom son bro sis gun war lie run eat boy sir mad hit try bad guy god kid man men big far few job lot set sad sit red win pay end day old new sun sky sea ice hot dog cat pig cow car bus bed bag box cup egg arm " +
        "leg eye ear lip hip toe gas oil law tax art age air bet bit cut dig dry fat fit fix fly fun hat hug ill key kit kiss map mud net nut odd pen pet pie pit pop pot raw rat rib rob rub rug sew shy sin sip six ten tea tie tip top toy van wet wig yep yeah nope wow").Split(' '));
    private static readonly HashSet<string> Tails = new(["s", "m", "re", "ll", "ve", "d", "t", "em"]);

    /// <summary>
    /// Se todas as palavras sao comuns em ingles. Uma palavra so quase nao diz a lingua: "Liar.", "Escape!" e "Grandpa" passavam por
    /// portugues, e o balao ficava sem traduzir.
    /// </summary>
    public static bool Common(List<string> words)
    {
        int seen = 0;
        foreach (var said in words)
        {
            int cut = said.IndexOf('\'');
            if (cut >= 0 && !Tails.Contains(said[(cut + 1)..])) return false;
            if (said.EndsWith("n't", StringComparison.Ordinal)) continue;
            var word = cut < 0 ? said : said[..cut];
            if (Brief.Contains(word) || word.Length > 3 && Grade(word, 0, Lines.Length - 2) > Rare) seen += word.Length;
            else if (!Small.Contains(word)) return false;
        }
        return seen > 1;
    }

    public static string Mend(string text) => Word().Replace(Dropped().Replace(text, found =>
    {
        var said = found.Groups[1].Value;
        return !Drops(said.ToLowerInvariant()) ? found.Value : said + (said[^1] == 'N' ? "G" : "g");
    }), found =>
    {
        var said = found.Value;
        bool plain = said.All(char.IsLower), loud = !plain && said.All(char.IsUpper);
        // Uma palavra em maiusculas no meio das outras e sigla.
        if (!plain && (loud ? text.Any(char.IsLower) : !said.Skip(1).All(char.IsLower))) return said;
        var low = said.ToLowerInvariant();
        // No meio da frase, com maiuscula, e nome, a nao ser o "I" grudado: "Ifinally".
        var better = plain || loud || Opens(text, found.Index) ? Better(low, plain ? Rare : said.Length == 4 ? 8 : 2, loud)
            : low[0] == 'i' && Apart(low) is { } mine && mine.StartsWith("i ", StringComparison.Ordinal) ? mine : null;
        if (better == null) return said;
        return loud ? better.ToUpperInvariant() : plain && !better.StartsWith("i ", StringComparison.Ordinal) ? better : char.ToUpperInvariant(better[0]) + better[1..];
    });

    private static bool Opens(string text, int at)
    {
        var before = text.AsSpan(0, at).TrimEnd();
        return before.IsEmpty || ".!?…:\"“”«»—–-*([\n".Contains(before[^1]);
    }

    /// <summary>"thinkin": quem fala que come o "g".</summary>
    private static bool Drops(string said) => said.Length > 3 && said.EndsWith("in", StringComparison.Ordinal) && Grade(said, 0, Lines.Length - 2) <= Rare && Grade(said + "g", 0, Lines.Length - 2) > Rare;

    /// <summary>O que <paramref name="said"/> devia ser, ou nada: ja e palavra, ou nao ha como saber. Uma palavra comum so serve com nota maior que <paramref name="grade"/>.</summary>
    public static string? Better(string said, int grade, bool loud) =>
        Grade(said, 0, Lines.Length - 2) != Unknown ? null : Drops(said) ? said + "g" : Apart(said) ?? Closest(said, grade, loud) ?? Split(said, false);

    /// <summary>"ofcourse", "whatareyou": so palavras pequenas.</summary>
    private static string? Apart(string said) => Grade(said, 0, Lines.Length - 2) != Unknown ? null : Split(said, true);

    /// <summary>As partes de uma palavra grudada: de duas a quatro, as menos que der, todas pequenas ou, sem <paramref name="all"/>, uma delas comum ("earlytonight").</summary>
    private static string? Split(string said, bool all)
    {
        string[]? best = null;
        void Go(int at, string[] parts, bool free)
        {
            if (at == said.Length)
            {
                if (parts.Length > 1 && (best == null || parts.Length < best.Length || parts.Length == best.Length && parts.Min(p => p.Length) > best.Min(p => p.Length))) best = parts;
                return;
            }
            if (parts.Length == 4) return;
            for (int end = at + 1; end <= said.Length; end++)
            {
                var part = said[at..end];
                if (Small.Contains(part) || part == "i" && at == 0 || part == "a" && end == said.Length && at > 0 && Leads.Contains(parts[^1])) Go(end, [.. parts, part], free);
                else if (free && part.Length > 3 && Grade(part, 0, Lines.Length - 2) > Often) Go(end, [.. parts, part], false);
            }
        }
        Go(0, [], !all);
        return best != null && (best.Length > 2 || best[0] != best[1]) && (best[0] != "i" || Small.Contains(best[1])) ? string.Join(' ', best) : null;
    }

    /// <summary>
    /// A palavra comum mais parecida com <paramref name="said"/>, ou nada: nenhuma serve, ou mais de uma serve. Podia estar escrito ali: letras parecidas
    /// trocadas, uma letra a mais, uma a menos, duas que viraram uma, duas fora de ordem.
    /// </summary>
    private static string? Closest(string said, int grade, bool loud)
    {
        var alike = loud ? AlikeLoud : AlikePlain;
        int last = Lines.Length - 2;
        string? best = null;
        int first = Rare, second = Rare;
        void Weigh(string other, int low, int high)
        {
            if (other == best || other == said) return;
            int found = Grade(other, low, high);
            if (found > first) { second = first; first = found; best = other; }
            else if (found > second) second = found;
        }
        // As linhas que comecam como a palavra ate a letra da vez: so nelas pode estar o que muda dali em diante.
        int from = 0, to = last, fromBefore = 0, toBefore = last;
        for (int i = 0; i < said.Length; i++)
        {
            string head = said[..i], tail = said[(i + 1)..];
            if (i > 0) Weigh(said[..(i - 1)] + said[i] + said[i - 1] + tail, fromBefore, toBefore);
            if (from > to) break;
            if (alike.TryGetValue(said[i], out var others)) foreach (char other in others) Weigh(head + other + tail, from, to);
            if (i + 1 < said.Length && Twice.Contains(said.Substring(i, 2))) { Weigh(head + tail, from, to); Weigh(said[..(i + 1)] + said[(i + 2)..], from, to); }
            foreach (var (two, one) in Joined)
            {
                if (string.CompareOrdinal(said, i, two, 0, 2) == 0) Weigh(head + one + said[(i + 2)..], from, to);
                if (said[i] == one) Weigh(head + two + tail, from, to);
            }
            (fromBefore, toBefore) = (from, to);
            from = Bound(i, said[i], fromBefore, toBefore);
            to = Bound(i, said[i] + 1, from, toBefore) - 1;
            if (from <= to) foreach (char letter in said.Length < 5 ? "iltrfj" : "abcdefghijklmnopqrstuvwxyz") Weigh(head + said[i] + letter + tail, from, to);
        }
        return first > grade && (second == Rare || first - second >= Clearly) ? best : null;
    }

    /// <summary>A letra <paramref name="i"/> da palavra na linha, ou 0 se ela acaba antes.</summary>
    private static int Letter(int line, int i)
    {
        int at = Lines[line] + i;
        return at < Lines[line + 1] - 1 && List[at] >= 'a' ? List[at] : 0;
    }

    /// <summary>A primeira linha, das que comecam igual ate a letra <paramref name="i"/>, em que ela e <paramref name="from"/> ou vem depois.</summary>
    private static int Bound(int i, int from, int first, int last)
    {
        int low = first, high = last + 1;
        while (low < high) { int middle = (low + high) >> 1; if (Letter(middle, i) < from) low = middle + 1; else high = middle; }
        return low;
    }

    /// <summary>O quanto a palavra e comum (de 1 para cima), Rare se e uma das que ficam como estao, ou Unknown.</summary>
    private static int Grade(string word, int low, int high)
    {
        while (low <= high)
        {
            int middle = (low + high) >> 1, i = 0;
            while (i < word.Length && Letter(middle, i) == word[i]) i++;
            int left = Letter(middle, i);
            if (i == word.Length && left == 0) return Lines[middle] + i < Lines[middle + 1] - 1 ? List[Lines[middle] + i] - 'A' + 1 : Rare;
            if (i == word.Length || left > word[i]) high = middle - 1; else low = middle + 1;
        }
        return Unknown;
    }
}
