using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Reading;

/// <summary>O texto de uma pagina fotografada, em paragrafos e na ordem de ler: colunas da esquerda para a direita, japones em pe da direita para a esquerda.</summary>
public static class PageText
{
    public static Book Read(IReadOnlyList<OcrLine> lines, string title)
    {
        var blocks = TextGrouper.Group(lines).Where(b => TextFilters.RejectReason(b, .6f) == null || b.Text.Count(char.IsLetter) > 3 && b.Confidence >= .6f).ToList();
        if (blocks.Count == 0) throw new ReadingException("Não encontrei texto nesta imagem.");
        double usual = Middle(blocks.SelectMany(b => Enumerable.Repeat((double)b.LineHeight, b.Lines.Count)));
        double pitch = Middle(blocks.Where(b => !b.Vertical).SelectMany(b => b.Lines).Select(Pitch));
        var ordered = new List<TextBlock>();
        Order(blocks, ordered, blocks.Count(b => b.Vertical) * 2 > blocks.Count);
        var pieces = new List<Piece>();
        foreach (var block in ordered)
        {
            var text = TextFilters.CleanForTranslation(block.Text);
            // Letra bem maior e titulo; um pouco maior tambem, se nao parece frase de paragrafo. A altura da linha engana quando
            // o titulo nao tem letra que desce (p, g): ali vale tambem a largura das letras.
            bool phrase = TextGrouper.EndsSentence(text) || text.Contains(',');
            bool big = !block.Vertical && block.Lines.Count <= 3 && text.Length < 90 &&
                (block.LineHeight > usual * (phrase ? 1.45 : 1.18) || !phrase && text.Length > 5 && block.LineHeight >= usual * .95 && Middle(block.Lines.Select(Pitch)) > pitch * 1.2);
            // O paragrafo partido, por uma linha curta ou de uma coluna para a outra: o de cima nao acabou e o de baixo comeca no meio da frase.
            if (!big && pieces.Count > 0 && pieces[^1] is { Kind: PieceKind.Body } above && char.IsLower(text[0]) && (above.Text.EndsWith(';') || !TextGrouper.EndsSentence(above.Text))) pieces[^1] = new Piece(TextGrouper.Join(above.Text, text));
            else pieces.Add(new Piece(text, big ? PieceKind.Title : PieceKind.Body));
        }
        return Book.Of(new Book(title, pieces));
    }

    /// <summary>Quanto cada letra da linha ocupa na largura.</summary>
    private static double Pitch(OcrLine line) => (double)line.Bounds.W / Math.Max(1, line.Text.Length);

    private static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }

    /// <summary>
    /// Corta a pagina onde ha um vao: primeiro de cima a baixo (colunas) e, sem ele, tira a primeira faixa de cima, que e
    /// como um titulo sobre duas colunas sai antes delas.
    /// </summary>
    private static void Order(List<TextBlock> blocks, List<TextBlock> into, bool fromRight)
    {
        while (blocks.Count > 1)
        {
            if (Split(blocks, b => (b.Bounds.X, b.Bounds.Right), blocks.Max(b => b.LineHeight) / 2) is var (left, right) && Beside(left, right))
            {
                Order(fromRight ? right : left, into, fromRight);
                blocks = fromRight ? left : right;
            }
            else if (Split(blocks, b => (b.Bounds.Y, b.Bounds.Bottom), 0) is var (above, below))
            {
                Order(above, into, fromRight);
                blocks = below;
            }
            else break;
        }
        into.AddRange(fromRight ? blocks.OrderByDescending(b => b.Bounds.Right) : blocks.OrderBy(b => b.Bounds.Y).ThenBy(b => b.Bounds.X));
    }

    /// <summary>Duas colunas de verdade ficam lado a lado; dois textos na diagonal sao um depois do outro.</summary>
    private static bool Beside(List<TextBlock> a, List<TextBlock> b)
    {
        int top = Math.Max(a.Min(x => x.Bounds.Y), b.Min(x => x.Bounds.Y)), bottom = Math.Min(a.Max(x => x.Bounds.Bottom), b.Max(x => x.Bounds.Bottom));
        return bottom - top > Math.Min(a.Max(x => x.Bounds.Bottom) - a.Min(x => x.Bounds.Y), b.Max(x => x.Bounds.Bottom) - b.Min(x => x.Bounds.Y)) * .4;
    }

    /// <summary>Separa no primeiro vao de pelo menos "gap" pixels.</summary>
    private static (List<TextBlock>, List<TextBlock>)? Split(List<TextBlock> blocks, Func<TextBlock, (int From, int To)> side, int gap)
    {
        var sorted = blocks.OrderBy(b => side(b).From).ToList();
        int reach = side(sorted[0]).To;
        for (int i = 1; i < sorted.Count; i++)
        {
            if (side(sorted[i]).From - reach >= Math.Max(gap, 1)) return (sorted[..i], sorted[i..]);
            reach = Math.Max(reach, side(sorted[i]).To);
        }
        return null;
    }
}
