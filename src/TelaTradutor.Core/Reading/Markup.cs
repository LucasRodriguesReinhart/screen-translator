using System.Collections.Frozen;
using System.Net;
using System.Text;

namespace TelaTradutor.Core.Reading;

/// <summary>
/// O texto de uma pagina da web ou de um capitulo de livro. Le as marcas sem exigir que estejam certas: muito livro tem
/// marca aberta, e um leitor de XML pararia nela.
/// </summary>
internal static class Markup
{
    private static readonly FrozenSet<string> Blocks = Set("address article aside blockquote body caption center dd details dialog div dl dt fieldset figcaption figure footer form h1 h2 h3 h4 h5 h6 header html legend li main menu ol p pre section summary table tbody td tfoot th thead title tr ul");
    /// <summary>O que nao e texto de ler. rt e rp sao a leitura em cima dos ideogramas: dentro da frase ela repetiria a palavra.</summary>
    private static readonly FrozenSet<string> Hidden = Set("script style svg math rt rp rtc noscript template nav iframe object select button textarea audio video canvas");
    /// <summary>Marcas que nao tem fim.</summary>
    private static readonly FrozenSet<string> Single = Set("area base br col embed hr img input link meta source track wbr");

    private static FrozenSet<string> Set(string names) => names.Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static bool Looks(string text)
    {
        var start = text.AsSpan(0, Math.Min(text.Length, 512)).TrimStart();
        return start.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) || start.StartsWith("<html", StringComparison.OrdinalIgnoreCase);
    }

    public static (List<Piece> Pieces, string? Title) Read(string html)
    {
        var pieces = new List<Piece>();
        var text = new StringBuilder();
        string? title = null, hidden = null;
        int depth = 0;
        bool heading = false, naming = false;
        for (int at = 0; at < html.Length;)
        {
            int open = html.IndexOf('<', at);
            if (open < 0) open = html.Length;
            if (hidden == null && open > at) Append(html.AsSpan(at, open - at));
            if (open >= html.Length) break;
            if (Skip(html, open, out int after)) { at = after; continue; }
            int end = Close(html, open);
            var (name, closing, empty) = Name(html.AsSpan(open + 1, end - open - 1));
            at = Math.Min(end + 1, html.Length);
            // Um "<" solto no texto nao abre marca nenhuma.
            if (name.Length == 0)
            {
                if (hidden == null) Append("<");
                at = open + 1;
                continue;
            }
            if (hidden != null)
            {
                if (name.Equals(hidden, StringComparison.OrdinalIgnoreCase) && !empty) depth += closing ? -1 : 1;
                if (depth == 0) hidden = null;
                continue;
            }
            if (Hidden.Contains(name))
            {
                if (closing || empty) continue;
                (hidden, depth) = (name, 1);
                // Dentro deles um "<" e codigo, e nao marca.
                if (name.ToLowerInvariant() is "script" or "style")
                {
                    int over = html.IndexOf("</" + name, at, StringComparison.OrdinalIgnoreCase);
                    at = over < 0 ? html.Length : over;
                }
                continue;
            }
            switch (name.ToLowerInvariant())
            {
                case "br": text.Append('\n'); break;
                case "hr":
                    Flush();
                    pieces.Add(new Piece("", PieceKind.Break));
                    break;
                case "head":
                    Flush();
                    break;
                case "title":
                    if (closing) title ??= Tidy(text.ToString()) is { Length: > 0 } found ? found : null;
                    text.Clear();
                    naming = !closing;
                    break;
                case var block when Blocks.Contains(block):
                    if (naming) break;
                    Flush();
                    if (block.Length == 2 && block[0] == 'h' && char.IsAsciiDigit(block[1])) heading = !closing;
                    break;
                case "td" or "th": text.Append(' '); break;
            }
        }
        Flush();
        return (pieces, title);

        void Append(ReadOnlySpan<char> raw)
        {
            foreach (char c in WebUtility.HtmlDecode(raw.ToString())) text.Append(c is '\n' or '\r' or '\t' ? ' ' : c);
        }

        void Flush()
        {
            var found = Tidy(text.ToString());
            text.Clear();
            // Duas quebras seguidas sao um paragrafo para quem escreveu.
            foreach (var part in found.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                pieces.Add(new Piece(part, heading ? PieceKind.Title : PieceKind.Body));
        }
    }

    /// <summary>Espacos repetidos viram um, e nenhum fica encostado numa quebra de linha.</summary>
    private static string Tidy(string raw)
    {
        var tidy = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            if (c is '\u00AD' or '\u200B' or '\uFEFF') continue;
            bool space = c is ' ' or '\u00A0' or '\u2009' or '\u202F';
            if (space && (tidy.Length == 0 || tidy[^1] is ' ' or '\n')) continue;
            if (c == '\n' && tidy.Length > 0 && tidy[^1] == ' ') tidy.Length--;
            tidy.Append(space ? ' ' : c);
        }
        return tidy.ToString().Trim();
    }

    private static bool Skip(string html, int open, out int after)
    {
        after = 0;
        if (string.CompareOrdinal(html, open, "<!--", 0, 4) == 0) after = After("-->");
        else if (string.CompareOrdinal(html, open, "<![CDATA[", 0, 9) == 0) after = After("]]>");
        else if (open + 1 < html.Length && html[open + 1] is '!' or '?') after = After(">");
        return after > 0;

        int After(string end)
        {
            int found = html.IndexOf(end, open + 2, StringComparison.Ordinal);
            return found < 0 ? html.Length : found + end.Length;
        }
    }

    /// <summary>Onde a marca acaba: um "&gt;" entre aspas, dentro de um atributo, nao conta.</summary>
    private static int Close(string html, int open)
    {
        char quote = '\0';
        for (int i = open + 1; i < html.Length; i++)
        {
            char c = html[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '"' or '\'') quote = c;
            else if (c == '>') return i;
        }
        // Aspas sem par: vale o primeiro ">".
        int plain = html.IndexOf('>', open);
        return plain < 0 ? html.Length : plain;
    }

    private static (string Name, bool Closing, bool Empty) Name(ReadOnlySpan<char> tag)
    {
        bool closing = tag.Length > 0 && tag[0] == '/';
        if (closing) tag = tag[1..];
        int end = 0;
        while (end < tag.Length && (char.IsAsciiLetterOrDigit(tag[end]) || end > 0 && tag[end] is ':' or '-')) end++;
        if (end == 0 || !char.IsAsciiLetter(tag[0])) return ("", false, false);
        var name = tag[..end];
        // "xhtml:p" e "p".
        int prefix = name.LastIndexOf(':');
        var plain = name[(prefix + 1)..].ToString();
        return (plain, closing, tag[^1] == '/' || Single.Contains(plain));
    }
}
