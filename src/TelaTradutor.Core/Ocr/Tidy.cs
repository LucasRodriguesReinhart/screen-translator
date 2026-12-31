using System.Text.RegularExpressions;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Ocr;

/// <summary>Trocas que o leitor de texto faz sempre do mesmo jeito, desfeitas antes de qualquer outra coisa ver a linha.</summary>
public static partial class Tidy
{
    public static string Line(string text)
    {
        text = Kana.FixKatakanaLookalikes(text);
        // "..." lido como ".…."
        if (text.Contains('…')) text = Dots().Replace(text, "...");
        // "r/books·há 8 h": sem o espaco, o ponto parece parte do nome.
        if (text.Contains('·') || text.Contains('•')) text = Name().Replace(text, "$1 $2 ");
        // "Che's so annoying.)": o parentese que abre lido como C.
        if (text.Length > 3 && text[0] is 'C' or 'c' && text.Contains(')') && !text.Contains('(')) text = Bracket().Replace(text, "(");
        return text;
    }

    [GeneratedRegex(@"\.[.…]*…[.…]*|…[.…]+")]
    private static partial Regex Dots();

    [GeneratedRegex(@"^((?:[ru]/|@)[\p{L}\d_.-]+)\s?([·•])\s?")]
    private static partial Regex Name();

    [GeneratedRegex(@"^[Cc](?=(?:he|she|it|we|you|they|the|that|this|what|not|but|so|just|i'm)\b.*[\p{L}\d.!?""']\))", RegexOptions.CultureInvariant)]
    private static partial Regex Bracket();
}
