using System.Text;

namespace TelaTradutor.Core.Text;

/// <summary>Leitura (romaji Hepburn) de hiragana e katakana, e correcoes de OCR.</summary>
public static class Kana
{
    private static readonly Dictionary<char, string> Base = Build();

    private static Dictionary<char, string> Build()
    {
        var d = new Dictionary<char, string>();
        void Add(string hira, string kata, params string[] romaji)
        {
            for (int i = 0; i < romaji.Length; i++)
            {
                if (i < hira.Length && hira[i] != '_') d[hira[i]] = romaji[i];
                if (i < kata.Length && kata[i] != '_') d[kata[i]] = romaji[i];
            }
        }
        Add("あいうえお", "アイウエオ", "a", "i", "u", "e", "o");
        Add("かきくけこ", "カキクケコ", "ka", "ki", "ku", "ke", "ko");
        Add("がぎぐげご", "ガギグゲゴ", "ga", "gi", "gu", "ge", "go");
        Add("さしすせそ", "サシスセソ", "sa", "shi", "su", "se", "so");
        Add("ざじずぜぞ", "ザジズゼゾ", "za", "ji", "zu", "ze", "zo");
        Add("たちつてと", "タチツテト", "ta", "chi", "tsu", "te", "to");
        Add("だぢづでど", "ダヂヅデド", "da", "ji", "zu", "de", "do");
        Add("なにぬねの", "ナニヌネノ", "na", "ni", "nu", "ne", "no");
        Add("はひふへほ", "ハヒフヘホ", "ha", "hi", "fu", "he", "ho");
        Add("ばびぶべぼ", "バビブベボ", "ba", "bi", "bu", "be", "bo");
        Add("ぱぴぷぺぽ", "パピプペポ", "pa", "pi", "pu", "pe", "po");
        Add("まみむめも", "マミムメモ", "ma", "mi", "mu", "me", "mo");
        Add("やゆよ", "ヤユヨ", "ya", "yu", "yo");
        Add("らりるれろ", "ラリルレロ", "ra", "ri", "ru", "re", "ro");
        Add("わゐゑをん", "ワヰヱヲン", "wa", "wi", "we", "wo", "n");
        Add("ゔ", "ヴ", "vu");
        Add("ぁぃぅぇぉ", "ァィゥェォ", "a", "i", "u", "e", "o");
        Add("ゃゅょゎ", "ャュョヮ", "ya", "yu", "yo", "wa");
        Add("ゕゖ", "ヵヶ", "ka", "ke");
        return d;
    }

    private const string Small = "ぁぃぅぇぉゃゅょゎゕゖァィゥェォャュョヮヵヶ";
    private const string SmallTsu = "っッ";
    private const string Marks = "ー〜～・＝=☆★♪゛゜";

    private const string Bigs = "あいうえおつやゆよわかけアイウエオツヤユヨワカケ";
    private const string Smalls = "ぁぃぅぇぉっゃゅょゎゕゖァィゥェォッャュョヮヵヶ";

    /// <summary>Versao pequena de uma letra (つ -> っ), ou a propria letra.</summary>
    public static char ToSmall(char c)
    {
        int i = Bigs.IndexOf(c);
        return i < 0 ? c : Smalls[i];
    }

    // Tabela gojuon: linha = consoante, posicao = vogal (a i u e o). '_' = nao existe.
    private static readonly (char Consonant, string Hira, string Kata)[] Rows =
    {
        ('-', "あいうえお", "アイウエオ"), ('k', "かきくけこ", "カキクケコ"), ('g', "がぎぐげご", "ガギグゲゴ"),
        ('s', "さしすせそ", "サシスセソ"), ('z', "ざじずぜぞ", "ザジズゼゾ"), ('t', "たちつてと", "タチツテト"),
        ('d', "だぢづでど", "ダヂヅデド"), ('n', "なにぬねの", "ナニヌネノ"), ('h', "はひふへほ", "ハヒフヘホ"),
        ('b', "ばびぶべぼ", "バビブベボ"), ('p', "ぱぴぷぺぽ", "パピプペポ"), ('m', "まみむめも", "マミムメモ"),
        ('y', "や_ゆ_よ", "ヤ_ユ_ヨ"), ('r', "らりるれろ", "ラリルレロ"), ('w', "わ___を", "ワ___ヲ"),
    };

    /// <summary>Consoante e vogal (0-4) de uma letra kana; letras pequenas contam como a grande.</summary>
    public static bool TryParts(char c, out char consonant, out int vowel)
    {
        int small = Smalls.IndexOf(c);
        if (small >= 0) c = Bigs[small];
        foreach (var (cons, hira, kata) in Rows)
        {
            int i = hira.IndexOf(c);
            if (i < 0) i = kata.IndexOf(c);
            if (i >= 0) { consonant = cons; vowel = i; return true; }
        }
        consonant = ' ';
        vowel = -1;
        return false;
    }

    /// <summary>Letra da tabela com a consoante e a vogal dadas (mesmo silabario e tamanho do modelo).</summary>
    public static char? Compose(char consonant, int vowel, char like)
    {
        bool katakana = IsKatakana(like);
        foreach (var (cons, hira, kata) in Rows)
        {
            if (cons != consonant) continue;
            char c = (katakana ? kata : hira)[vowel];
            if (c == '_') return null;
            return Smalls.IndexOf(like) >= 0 ? ToSmall(c) : c;
        }
        return null;
    }

    public static bool IsKana(char c) => Base.ContainsKey(c) || SmallTsu.IndexOf(c) >= 0;

    public static bool IsKanaOrMark(char c) => IsKana(c) || Marks.IndexOf(c) >= 0;

    /// <summary>Caracteres aceitos ao ler uma casa de grade de letras.</summary>
    public static bool IsGridSymbol(string s) => s.Length == 1 && IsKanaOrMark(s[0]);

    public static bool IsKatakana(char c) => c is >= 'ァ' and <= 'ヺ' or 'ー';

    /// <summary>Fracao das letras que sao kana (ignora espacos e pontuacao).</summary>
    public static double KanaShare(string text)
    {
        int kana = 0, total = 0;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) continue;
            total++;
            if (IsKanaOrMark(c)) kana++;
        }
        return total == 0 ? 0 : (double)kana / total;
    }

    /// <summary>
    /// Quanto o texto parece uma linha ou coluna da tabela de kana: vizinhas que
    /// compartilham a vogal (あかさたな) ou a consoante (かきくけこ). Frases reais
    /// ficam por volta de 0,3; colunas de uma grade de letras, perto de 1.
    /// </summary>
    public static double TableLikeness(string text)
    {
        var syllables = text.Where(c => Base.ContainsKey(c)).Select(c => Base[c]).ToList();
        if (syllables.Count < 3) return 0;
        int pairs = 0, alike = 0;
        for (int i = 1; i < syllables.Count; i++)
        {
            pairs++;
            string a = syllables[i - 1], b = syllables[i];
            bool vowel = a[^1] == b[^1];
            bool consonant = a.Length > 1 && b.Length > 1 && a[0] == b[0];
            if (vowel || consonant) alike++;
        }
        return (double)alike / pairs;
    }

    /// <summary>Palavra curta toda em kana (nome, botao, interjeicao).</summary>
    public static bool IsShortKanaWord(string text)
    {
        var t = text.Trim();
        return t.Length is >= 2 and <= 8 && t.All(IsKanaOrMark) && t.Any(IsKana);
    }

    /// <summary>Leitura de uma letra solta, como aparece numa tecla.</summary>
    public static string ReadSymbol(char c) => c switch
    {
        'っ' or 'ッ' => "(tsu)",
        'ー' => "(longo)",
        '〜' or '～' => "~",
        '・' => "·",
        '＝' or '=' => "=",
        '゛' => "(dakuten)",
        '゜' => "(handakuten)",
        _ when Small.IndexOf(c) >= 0 && Base.TryGetValue(c, out var s) => "(" + s + ")",
        _ when Base.TryGetValue(c, out var r) => r,
        _ => c.ToString(),
    };

    /// <summary>Romaji de um texto em kana: kya, sha, chotto, Tōkyō vira "toukyou".</summary>
    public static string Romaji(string text)
    {
        var sb = new StringBuilder();
        bool doubleNext = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (SmallTsu.IndexOf(c) >= 0) { doubleNext = true; continue; }
            if (c == 'ー')
            {
                // Vogal longa: repete a ultima vogal.
                for (int j = sb.Length - 1; j >= 0; j--)
                    if ("aeiou".IndexOf(sb[j]) >= 0) { sb.Append(sb[j]); break; }
                continue;
            }
            if (!Base.TryGetValue(c, out var syllable))
            {
                sb.Append(c);
                doubleNext = false;
                continue;
            }
            // Combinacao com ya/yu/yo pequenos: ki + ゃ = kya, shi + ゃ = sha.
            if (i + 1 < text.Length && "ゃゅょャュョ".IndexOf(text[i + 1]) >= 0 && syllable.EndsWith('i') && syllable.Length > 1)
            {
                var y = Base[text[i + 1]];
                syllable = syllable is "shi" or "chi" or "ji" ? syllable[..^1] + y[1..] : syllable[..^1] + y;
                i++;
            }
            else if (i + 1 < text.Length && "ァィゥェォ".IndexOf(text[i + 1]) >= 0 && syllable.Length > 1)
            {
                // Katakana estendido: フ+ァ = fa, ティ = ti.
                syllable = syllable[..^1] + Base[text[i + 1]];
                i++;
            }
            if (doubleNext)
            {
                sb.Append(syllable.StartsWith("ch") ? 't' : syllable[0]);
                doubleNext = false;
            }
            sb.Append(syllable);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Kanji e simbolos que o OCR confunde com katakana parecido (三 e ミ, 力 e カ...).
    /// So troca quando o vizinho e katakana, para nao estragar texto em kanji.
    /// </summary>
    private static readonly Dictionary<char, char> Lookalikes = new()
    {
        ['三'] = 'ミ', ['二'] = 'ニ', ['一'] = 'ー', ['口'] = 'ロ', ['力'] = 'カ', ['工'] = 'エ',
        ['夕'] = 'タ', ['卜'] = 'ト', ['八'] = 'ハ', ['匕'] = 'ヒ', ['才'] = 'オ', ['千'] = 'チ',
    };

    /// <summary>As outras letras que o leitor leve ve no lugar de um katakana: "ヒO" e ヒロ, "エ川" e エミ. So valem numa palavra curta. Ver Short.</summary>
    private static readonly Dictionary<char, char> Shapes = new(Lookalikes)
    {
        ['川'] = 'ミ', ['O'] = 'ロ', ['o'] = 'ロ', ['□'] = 'ロ', ['H'] = 'エ', ['T'] = 'ト', ['U'] = 'コ',
    };

    /// <summary>O katakana de desenho igual ao desta letra, ou ela mesma.</summary>
    public static char Shape(char c) => Shapes.TryGetValue(c, out var kana) ? kana : c;

    /// <summary>
    /// Uma palavra curta que e, ou pode ser, toda em katakana: e onde o leitor mais se divide entre duas letras de desenho igual. Ele ainda precisa
    /// ter visto um katakana ou um dos kanji parecidos: "TO" e "OUT" sao so letras latinas.
    /// </summary>
    public static bool Short(string text) => text.Length is >= 2 and <= 6 && text[0] is not ('一' or 'ー') &&
        text.All(c => IsKatakana(c) || Shapes.ContainsKey(c)) && text.Any(c => c != 'ー' && (IsKatakana(c) || Lookalikes.ContainsKey(c))) &&
        (text.Length <= 4 || text.Any(IsKatakana));

    public static string FixKatakanaLookalikes(string text)
    {
        if (text.Length < 2) return text;
        if (!text.Any(IsKatakana))
            // "三力": nenhum vizinho diz que e katakana, mas palavra nenhuma se escreve so com kanji destes. E ミカ.
            return text.Length <= 4 && text[0] != '一' && text.All(Lookalikes.ContainsKey) && text.Any(c => c is '力' or '工' or '卜' or '匕')
                ? string.Concat(text.Select(c => Lookalikes[c])) : text;
        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (!Lookalikes.TryGetValue(chars[i], out var kana)) continue;
            bool left = i > 0 && IsKatakana(chars[i - 1]);
            bool right = i + 1 < chars.Length && IsKatakana(chars[i + 1]);
            if (left || right) chars[i] = kana;
        }
        return new string(chars);
    }
}
