using System.Globalization;
using System.Text;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Compara nomes pelo som: "Yuuta" e "Yuta", "Ren" e "Len", "Elza" e "Elsa" sao o mesmo nome
/// escrito de dois jeitos. Serve para saber se a traducao de uma palavra em katakana e so a
/// transliteracao dela (nome) ou outra palavra (ゲーム, "jogo").
/// </summary>
public static class NameSound
{
    private static readonly (string From, string To)[] Sounds =
    {
        ("sch", "s"), ("tch", "C"), ("ch", "C"), ("sh", "s"), ("ph", "f"), ("th", "s"), ("tsu", "tu"), ("ts", "s"), ("tz", "s"),
        ("ck", "k"), ("qu", "ku"), ("x", "kus"), ("ce", "se"), ("ci", "si"), ("cy", "si"), ("ge", "je"), ("gi", "ji"),
        ("c", "k"), ("q", "k"), ("v", "b"), ("l", "r"), ("z", "s"), ("w", "u"), ("y", "i"), ("ou", "o"), ("ei", "e"),
    };

    /// <summary>Sem acentos e em minusculas.</summary>
    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    /// <summary>O som de um nome em letras latinas; vazio se nao sobra letra nenhuma.</summary>
    public static string Key(string latin)
    {
        var s = string.Concat(Fold(latin).Where(c => c is >= 'a' and <= 'z'));
        foreach (var (from, to) in Sounds) s = s.Replace(from, to);
        s = Collapse(s);
        // O japones poe uma vogal depois de cada consoante: kuraudo, arisu.
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            bool after = i > 0 && !IsVowel(s[i - 1]), last = i == s.Length - 1;
            if (s[i] == 'u' && after && (last || !IsVowel(s[i + 1]))) continue;
            if (s[i] == 'o' && last && i > 0 && s[i - 1] is 'd' or 't') continue;
            sb.Append(s[i]);
        }
        return Collapse(sb.ToString());
    }

    /// <summary>A palavra em kana e a escrita latina soam como o mesmo nome?</summary>
    public static bool SameName(string kana, string latin)
    {
        string a = Key(Kana.Romaji(kana)), b = Key(latin);
        if (a.Length < 2 || b.Length < 2) return false;
        if (a == b) return true;
        string x = Consonants(a), y = Consonants(b);
        return x.Length >= 2 && x == y && Distance(a, b) <= Math.Max(1, Math.Max(a.Length, b.Length) / 3);
    }

    /// <summary>Grafia latina de um nome em kana, com as vogais longas encurtadas: ユウタ vira "Yuta".</summary>
    public static string Spell(string kana)
    {
        var s = Kana.Romaji(kana).Replace("ou", "o");
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
            if (sb.Length == 0 || sb[^1] != c || !IsVowel(c)) sb.Append(c);
        return Capitalize(sb.ToString());
    }

    public static string Capitalize(string name) =>
        string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpper(w[0], CultureInfo.InvariantCulture) + w[1..]));

    private static bool IsVowel(char c) => "aeiou".Contains(c);
    private static string Consonants(string s) => string.Concat(s.Where(c => !IsVowel(c)));

    private static string Collapse(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) if (sb.Length == 0 || sb[^1] != c) sb.Append(c);
        return sb.ToString();
    }

    internal static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
                (diagonal, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }
}
