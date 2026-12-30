using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Layout;

/// <summary>Os pedacos da caixa de uma legenda que o papel do balao cobre, contados do canto dela. O resto e o desenho em volta dele.</summary>
public sealed class PaperShape(IReadOnlyList<RectI> bands) : IEquatable<PaperShape>
{
    public IReadOnlyList<RectI> Bands => bands;
    /// <summary>Duas formas iguais sao a mesma: a legenda que nao mudou nao e desenhada de novo.</summary>
    public bool Equals(PaperShape? other) => other != null && bands.SequenceEqual(other.Bands);
    public override bool Equals(object? obj) => Equals(obj as PaperShape);
    public override int GetHashCode() => bands.Count == 0 ? 0 : HashCode.Combine(bands.Count, bands[0], bands[^1]);
}

/// <summary>
/// Escreve dentro de um balao, como um letrista faria: cada linha vai ate onde o papel vai naquela altura, as do meio maiores que as das
/// pontas, e o texto fica no meio dele. As mesmas regras do app de celular (Layout.kt).
/// </summary>
internal sealed class Lettering(ITextMeasurer measurer)
{
    private const float Reference = 64;
    private readonly Dictionary<(string Text, int Weight), (string Text, float Width)[]> _words = new();
    private readonly Dictionary<int, float> _spaces = new();

    /// <summary>Se o texto esta escrito no meio de um balao: ai vale a forma dele.</summary>
    /// <param name="rows">As linhas do original como aparecem na tela.</param>
    public static bool Applies(TextBlock block, IReadOnlyList<RectI> rows, TextAlign align)
    {
        if (block.Balloon is not { } balloon || block.Vertical || block.Outline >= 0) return false;
        var src = block.Bounds;
        if (rows.Count > 1) return align == TextAlign.Center || balloon.Round && rows.All(r => Math.Abs(r.CenterX - src.CenterX) < block.LineHeight);
        return balloon.Round && balloon.Span(Math.Max(balloon.Top, src.Y), Math.Min(balloon.Bottom, src.Bottom)) is { } span &&
               Math.Abs((span.Left + span.Right) / 2 - src.CenterX) <= Math.Max(block.LineHeight, (span.Right - span.Left) / 8);
    }

    /// <param name="own">O tamanho pedido para a letra.</param>
    /// <param name="smallest">A menor que se le sem esforco. Num balao apertado ela pode passar disso: fora dele ficaria pior.</param>
    /// <param name="limit">O tamanho das outras falas iguais a esta.</param>
    public Caption? Write(TextBlock block, string text, IReadOnlyList<TextBlock> all, RectI screen, float own, float smallest, float limit, int weight)
    {
        var balloon = block.Balloon!;
        var src = block.Bounds;
        // Os outros textos do mesmo papel: o titulo em cima, os botoes embaixo.
        int top = balloon.Top, bottom = balloon.Bottom;
        foreach (var other in all)
        {
            if (other == block || other.Balloon != balloon) continue;
            if (other.Bounds.Bottom <= src.CenterY && other.Bounds.Bottom < src.Y + block.LineHeight / 2) top = Math.Max(top, other.Bounds.Bottom + block.LineHeight / 3);
            else if (other.Bounds.Y >= src.CenterY && other.Bounds.Y > src.Bottom - block.LineHeight / 2) bottom = Math.Min(bottom, other.Bounds.Y - block.LineHeight / 3);
        }
        return LayoutEngine.Largest(Math.Min(Math.Max(own, Math.Min(smallest, own * 1.15f)), limit), Math.Max(smallest * .35f, own * .6f), size => Shaped(block, text, all, screen, size, top, bottom, weight));
    }

    private Caption? Shaped(TextBlock block, string text, IReadOnlyList<TextBlock> all, RectI screen, float size, int top, int bottom, int weight)
    {
        var balloon = block.Balloon!;
        var src = block.Bounds;
        int line = LayoutEngine.LineOf(size), rows = block.Lines.Count;
        double pitch = rows > 1 ? (block.Lines.Max(l => l.Bounds.CenterY) - block.Lines.Min(l => l.Bounds.CenterY)) / (rows - 1.0) : 0;
        bool capitals = !text.Any(char.IsLower);
        int leading = Math.Min(Math.Max((int)Math.Ceiling(size * (capitals ? 1.1f : 1.2f)), Math.Min((int)Math.Round(pitch), line)), line);
        float margin = size * .3f, least = float.MaxValue;
        Caption? best = null;
        foreach (int middle in new[] { src.CenterY, (src.CenterY + (top + bottom) / 2) / 2, (top + bottom) / 2 })
        {
            for (int count = 1; count <= 12; count++)
            {
                int start = middle - count * leading / 2;
                if (start < top + margin / 2 || start + count * leading > bottom - margin / 2) break;
                int spare = (int)(leading - size * .8f) / 2;
                var widths = new float[count];
                bool narrow = false;
                for (int i = 0; i < count; i++)
                {
                    widths[i] = balloon.Span(start + i * leading + spare, start + (i + 1) * leading - spare) is { } span ? 2 * Math.Min(src.CenterX - span.Left, span.Right - src.CenterX) - 2 * margin : 0;
                    narrow |= widths[i] < size;
                }
                if (narrow || Fill(text, size, widths, weight) is not { } filled) continue;
                // Folga dos lados e em cima: o texto no meio do balao, e nao encostado nele.
                float full = Math.Max(filled.Full, count * leading / (bottom - top - margin)) + filled.Uneven;
                if (full < least) (least, best) = (full, Letter(block, filled.Text, all, screen, size, start, leading, count, weight));
            }
            if (best != null) return best;
        }
        return null;
    }

    private Caption Letter(TextBlock block, string text, IReadOnlyList<TextBlock> all, RectI screen, float size, int start, int leading, int count, int weight)
    {
        var src = block.Bounds;
        int width = measurer.Measure(text, size, 100_000, weight: weight).Width, more = block.LineHeight * 2 / 3;
        int half = Math.Max((width + 1) / 2 + LayoutEngine.PadX, Math.Max(src.CenterX - src.X, src.Right - src.CenterX)) + more;
        // O acento de uma maiuscula passa um pouco da linha.
        int high = Math.Min(start - (int)Math.Ceiling(size * .15f), src.Y - more), low = Math.Max(start + count * leading, src.Bottom + more);
        var box = new RectI(src.CenterX - half, high, half * 2, low - high).Intersect(screen);
        return new(block.Id, box, text, size, true, src, block.Background, block.Foreground, block.Uncertain)
        {
            Align = TextAlign.Center, Pad = (box.W - width) / 2, Weight = weight, Thicker = TextLook.Thicker(weight, block.Stem), Leading = leading, Top = start - box.Y, Paper = Paper(block, all, box, more),
        };
    }

    /// <summary>O papel em volta do original, sem passar do balao: o leitor as vezes deixa uma letra ou um ponto fora da linha.</summary>
    private static PaperShape Paper(TextBlock block, IReadOnlyList<TextBlock> all, RectI box, int more)
    {
        var balloon = block.Balloon!;
        var src = block.Bounds;
        int from = Math.Max(balloon.Top, src.Y - more), to = Math.Min(balloon.Bottom, src.Bottom + more);
        var near = all.Where(b => b != block && b.Balloon == balloon).Select(b => b.Bounds).ToList();
        var bands = new List<RectI>();
        for (int y = from; y < to; y += balloon.Step)
        {
            if (balloon.Span(y, Math.Min(to, y + balloon.Step)) is not { } span) continue;
            int left = Math.Max(span.Left + 1, src.X - more), right = Math.Min(span.Right - 1, src.Right + more);
            var band = new RectI(left, y, right - left, Math.Min(to, y + balloon.Step) - y).Intersect(box);
            if (!band.IsEmpty && !near.Any(n => n.Intersects(band))) bands.Add(band with { X = band.X - box.X, Y = band.Y - box.Y });
        }
        return new(bands);
    }

    private (string Text, float Width)[] Words(string text, int weight)
    {
        if (_words.TryGetValue((text, weight), out var known)) return known;
        return _words[(text, weight)] = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => (w, measurer.Measure(w, Reference, 100_000, weight: weight).Width / Reference)).ToArray();
    }

    /// <summary>
    /// Em tantas linhas quantas larguras, cada uma com a sua, e todas cheias por igual. null se nao cabe. Full: quanto a mais cheia ocupa
    /// da dela; Uneven: o quanto umas sobram mais que as outras.
    /// </summary>
    private (string Text, float Full, float Uneven)? Fill(string text, float size, float[] widths, int weight)
    {
        if (text.Contains('\n')) return null;
        var words = Words(text, weight);
        int count = words.Length;
        if (count < widths.Length) return null;
        if (!_spaces.TryGetValue(weight, out float space))
            _spaces[weight] = space = (measurer.Measure("a a", Reference, 100_000, weight: weight).Width - measurer.Measure("aa", Reference, 100_000, weight: weight).Width) / Reference;
        space *= size;
        // cost[i]: a melhor conta com as linhas ate aqui e as i primeiras palavras nelas.
        var cost = new float[count + 1];
        cost.AsSpan(1).Fill(float.MaxValue);
        var cuts = new int[widths.Length][];
        for (int l = 0; l < widths.Length; l++)
        {
            cuts[l] = new int[count + 1];
            var next = new float[count + 1];
            next.AsSpan().Fill(float.MaxValue);
            for (int from = 0; from < count; from++)
            {
                if (cost[from] == float.MaxValue) continue;
                float width = 0;
                for (int to = from + 1; to <= count; to++)
                {
                    width += words[to - 1].Width * size + (to - 1 > from ? space : 0);
                    if (width > widths[l]) break;
                    float spare = (widths[l] - width) / widths[l], total = cost[from] + spare * spare;
                    if (total < next[to]) (next[to], cuts[l][to]) = (total, from);
                }
            }
            cost = next;
        }
        if (cost[count] == float.MaxValue) return null;
        var lines = new string[widths.Length];
        float full = 0;
        for (int l = widths.Length - 1, to = count; l >= 0; l--)
        {
            int from = cuts[l][to];
            float width = (to - from - 1) * space;
            for (int i = from; i < to; i++) width += words[i].Width * size;
            lines[l] = string.Join(' ', words[from..to].Select(w => w.Text));
            full = Math.Max(full, width / widths[l]);
            to = from;
        }
        return (string.Join('\n', lines), full, cost[count] / widths.Length);
    }
}
