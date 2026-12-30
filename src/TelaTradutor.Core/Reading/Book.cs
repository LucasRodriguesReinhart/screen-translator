using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Reading;

public enum PieceKind { Body, Title, Break }

/// <summary>Um paragrafo, um titulo ou a pausa entre duas cenas.</summary>
public sealed record Piece(string Text, PieceKind Kind = PieceKind.Body);

/// <summary>O arquivo nao abriu, e a mensagem ja esta pronta para a pessoa.</summary>
public sealed class ReadingException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>O que a pagina Leitor mostra: um livro, um texto colado ou uma pagina fotografada, em paragrafos.</summary>
public sealed partial record Book(string Title, IReadOnlyList<Piece> Pieces)
{
    /// <summary>Um paragrafo maior que isto e partido entre frases: a lista e a voz andam em pedacos que cabem na tela.</summary>
    private const int Longest = 1500, Comfortable = 700;
    /// <summary>Um livro grande tem uns 3 MB de texto; acima disto o arquivo nao e um livro.</summary>
    internal const long LargestText = 40_000_000;

    /// <summary>Abre um arquivo pelo nome. Imagens nao passam por aqui: precisam do leitor de tela.</summary>
    public static Book Open(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".epub": return Of(Epub.Read(file, name));
                case ".pdf": throw new ReadingException("O Leitor ainda não abre PDF. Abra o arquivo no seu leitor de PDF e ligue a tradução da tela: ela fica no lugar do original.");
                case ".mobi" or ".azw" or ".azw3" or ".kfx": throw new ReadingException("Este é um livro do Kindle, que o Leitor não abre. Abra-o no Kindle e ligue a tradução da tela.");
            }
            if (file.Length > LargestText) throw new ReadingException("Este arquivo é grande demais para ser um texto.");
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            var text = TextEncoding.Decode(bytes) ?? throw new ReadingException("Este tipo de arquivo não é um texto que o Leitor conheça. Ele abre livros EPUB, textos, páginas da web salvas e imagens.");
            if (Path.GetExtension(path).ToLowerInvariant() is ".html" or ".htm" or ".xhtml" || Markup.Looks(text))
            {
                var (pieces, title) = Markup.Read(text);
                return Of(new Book(title ?? name, pieces));
            }
            return FromText(text, name);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { throw new ReadingException("O arquivo não está mais no lugar de antes.", ex); }
        catch (UnauthorizedAccessException ex) { throw new ReadingException("O Windows não deixou abrir este arquivo.", ex); }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException) { throw new ReadingException("O arquivo está danificado ou incompleto.", ex); }
        catch (IOException ex) { throw new ReadingException("O arquivo não abriu: outro programa está usando ou o disco falhou.", ex); }
    }

    public static Book FromText(string text, string? title = null)
    {
        var pieces = PlainText.Read(text);
        return Of(new Book(title ?? NameOf(pieces), pieces));
    }

    /// <summary>O nome de um texto colado: o titulo dele ou as primeiras palavras.</summary>
    private static string NameOf(IReadOnlyList<Piece> pieces)
    {
        var first = pieces.FirstOrDefault(p => p.Kind != PieceKind.Break)?.Text.Replace('\n', ' ') ?? "";
        if (first.Length <= 60) return first;
        int cut = first.LastIndexOf(' ', 56);
        return first[..(cut < 20 ? 56 : cut)].TrimEnd(',', ';', ':', '.', ' ') + "…";
    }

    /// <summary>O acabamento comum a todas as origens: sem a capa do Gutenberg, sem sobras, com os paragrafos em tamanho de leitura.</summary>
    internal static Book Of(Book raw)
    {
        var pieces = new List<Piece>(raw.Pieces.Count);
        int from = 0, to = raw.Pieces.Count;
        for (int i = 0; i < to; i++)
        {
            if (Start().IsMatch(raw.Pieces[i].Text) && i < raw.Pieces.Count / 3) from = i + 1;
            else if (End().IsMatch(raw.Pieces[i].Text) && i > from) to = i;
        }
        for (int i = from; i < to; i++)
        {
            var piece = Named(raw.Pieces[i] with { Text = raw.Pieces[i].Text.Trim() });
            if (piece.Text.Length == 0 && piece.Kind != PieceKind.Break) continue;
            // Duas pausas seguidas, ou uma no comeco, nao separam nada.
            if (piece.Kind == PieceKind.Break && (pieces.Count == 0 || pieces[^1].Kind != PieceKind.Body)) continue;
            // "CHAPTER I." e, na linha seguinte, o nome dele: os dois sao titulo.
            if (piece.Kind == PieceKind.Body && pieces.Count > 0 && pieces[^1] is { Kind: PieceKind.Title, Text.Length: < 16 } && piece.Text.Length < 64 && !piece.Text.Contains('\n') && !Ended(piece.Text))
                piece = piece with { Kind = PieceKind.Title };
            if (piece.Kind == PieceKind.Title && pieces.Count > 0 && pieces[^1].Kind == PieceKind.Break) pieces.RemoveAt(pieces.Count - 1);
            if (piece.Kind == PieceKind.Body && piece.Text.Length > Longest) pieces.AddRange(Cut(piece.Text).Select(t => new Piece(t)));
            else pieces.Add(piece);
        }
        while (pieces.Count > 0 && pieces[^1].Kind == PieceKind.Break) pieces.RemoveAt(pieces.Count - 1);
        if (!pieces.Any(p => p.Text.Any(char.IsLetter))) throw new ReadingException("Não há texto para ler aqui.");
        return new Book(string.IsNullOrWhiteSpace(raw.Title) ? NameOf(pieces) : raw.Title.Trim(), pieces);
    }

    /// <summary>"* * *" vira pausa; "CHAPTER IV", "第三章" e um numero sozinho viram titulo, venham de onde vierem.</summary>
    private static Piece Named(Piece piece)
    {
        var text = piece.Text;
        if (piece.Kind == PieceKind.Break) return piece;
        if (text.Length is > 0 and < 40 && !text.Any(char.IsLetterOrDigit)) return new Piece("", PieceKind.Break);
        if (piece.Kind == PieceKind.Title) return text.Length > 200 ? piece with { Kind = PieceKind.Body } : piece;
        return LooksLikeTitle(text) ? piece with { Kind = PieceKind.Title } : piece;
    }

    internal static bool LooksLikeTitle(string text)
    {
        if (text.Length is 0 or > 70 || text.Contains('\n')) return false;
        if (Numeral().IsMatch(text) || Chapter().IsMatch(text)) return true;
        if (Ended(text)) return false;
        int upper = 0;
        foreach (char c in text)
        {
            if (char.IsLower(c)) return false;
            if (char.IsUpper(c)) upper++;
        }
        return upper >= 4;
    }

    private static bool Ended(string text) => ".,;:!?…”\"'’。！？」』".Contains(text[^1]);

    private static IEnumerable<string> Cut(string text)
    {
        var piece = new StringBuilder();
        foreach (var (sentence, gap) in Sentences.Split(text))
        {
            if (piece.Length > 0 && piece.Length + sentence.Length > Comfortable * 1.5)
            {
                yield return piece.ToString().Trim();
                piece.Clear();
            }
            piece.Append(sentence).Append(gap);
            if (piece.Length < Comfortable) continue;
            yield return piece.ToString().Trim();
            piece.Clear();
        }
        if (piece.ToString().Trim() is { Length: > 0 } rest) yield return rest;
    }

    [GeneratedRegex(@"^\*{3}\s*START OF (THE|THIS) PROJECT GUTENBERG", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Start();

    [GeneratedRegex(@"^\*{3}\s*END OF (THE|THIS) PROJECT GUTENBERG", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex End();

    [GeneratedRegex(@"^(\d{1,3}|[IVXLC]{1,7})[.)]?$", RegexOptions.CultureInvariant)]
    private static partial Regex Numeral();

    [GeneratedRegex(@"^(?:(?:chapter|cap[ií]tulo|chapitre|kapitel|capitolo|hoofdstuk|rozdział|bölüm|глава|chương)\s+\S.*|(?:part|parte|partie|teil|book|livro|libro|livre|volume|act|ato|acto|acte)\s+(?:\d+|[IVXLC]+|one|two|three|four|five|six|seven|eight|nine|ten)\b[^.!?]*|(?:prologue|prólogo|epilogue|epílogo|prolog|epilog|foreword|preface|prefácio|introduction|introdução|contents)\.?|第[0-9０-９一二三四五六七八九十百]+[章話话回部節节巻卷].*|[序終终]章.*|제?\s?\d+\s?[장화부].*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Chapter();
}
