using System.Text;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Reading;

/// <summary>
/// Paragrafos de um texto sem formatacao. O dificil e a quebra de linha: num arquivo antigo ou copiado de um PDF ela esta
/// no fim de cada linha e nao quer dizer nada; num texto da web cada linha ja e um paragrafo; num poema ela e o verso.
/// </summary>
internal static class PlainText
{
    public static List<Piece> Read(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\f', '\n').Replace('\u00A0', ' ').Replace("\u200B", "").Split('\n');
        int width = Width(lines);
        var pieces = new List<Piece>();
        var current = new StringBuilder();
        string last = "";
        bool spaced = lines.Select((line, i) => i > 0 && line.Trim().Length == 0 && lines[i - 1].Trim().Length > 0 && lines.Skip(i).Any(l => l.Trim().Length > 0)).Any(blank => blank);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) { Close(); continue; }
            if (current.Length == 0) current.Append(line);
            // Recuo no comeco: paragrafo novo, mesmo sem linha em branco.
            else if (width > 0 && !(raw.Length - raw.TrimStart().Length is >= 2 and < 12 || raw[0] is '\t' or '\u3000') && Continues(last, width))
            {
                var joined = TextGrouper.Join(current.ToString(), line);
                current.Clear().Append(joined);
            }
            // Linhas curtas dentro de um bloco separado por linhas em branco: versos, um endereco, uma lista.
            else if (spaced && line.Length < 60 && last.Length < 60 && width != 0) current.Append('\n').Append(line);
            else
            {
                Close();
                current.Append(line);
            }
            last = line;
        }
        Close();
        return pieces;

        void Close()
        {
            if (current.Length > 0) pieces.Add(new Piece(current.ToString()));
            current.Clear();
        }
    }

    /// <summary>A linha foi ate a margem, e portanto quem quebrou foi o arquivo. Uma que acaba em ponto bem antes dela fecha o paragrafo.</summary>
    private static bool Continues(string line, int width)
    {
        double size = Size(line);
        return size >= width * (TextGrouper.EndsSentence(line) ? .82 : .62);
    }

    /// <summary>Letras japonesas e chinesas ocupam o dobro: a margem delas chega com metade dos caracteres.</summary>
    private static double Size(string line) => line.Length + line.Count(TextGrouper.IsCjk);

    /// <summary>A margem em que as linhas foram quebradas; 0 = cada linha ja e um paragrafo.</summary>
    private static int Width(string[] lines)
    {
        var inside = new List<string>();
        for (int i = 0; i + 1 < lines.Length; i++)
            if (lines[i].Trim().Length > 0 && lines[i + 1].Trim().Length > 0) inside.Add(lines[i].Trim());
        if (inside.Count == 0) return 0;
        var sizes = inside.Select(Size).Order().ToList();
        double width = sizes[(int)((sizes.Count - 1) * .95)];
        if (width is < 32 or > 140) return width < 32 ? -1 : 0;
        // Linhas quebradas pela margem quase nunca acabam em ponto, e quase todas chegam perto dela.
        double ended = inside.Count(TextGrouper.EndsSentence) / (double)inside.Count, near = sizes.Count(s => s >= width * .8) / (double)sizes.Count;
        return ended < .6 && near >= .3 ? (int)width : ended >= .6 ? 0 : -1;
    }
}
