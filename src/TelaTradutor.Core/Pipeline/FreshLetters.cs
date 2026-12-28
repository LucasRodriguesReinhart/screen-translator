using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// Enquanto o trecho era lido, apareceram letras depois dele? Um trecho novo com letras chegando e o
/// primeiro pedaco de uma fala digitada. Qualquer pixel diferente nao serve de sinal: com o cenario
/// andando atras do texto, toda legenda que surge inteira esperaria a toa. So conta tinta da cor do
/// texto, no lugar onde a proxima letra cairia.
/// </summary>
public static class FreshLetters
{
    /// <summary>Tinta de uma letra pequena, em partes do quadrado da altura da linha.</summary>
    private const double Ink = 0.03;

    public static bool Appeared(PixelBuffer before, PixelBuffer now, TextBlock block)
    {
        if (block.Vertical || block.Lines.Count == 0 || before.Width != now.Width || before.Height != now.Height) return false;
        var last = block.Lines[^1].Bounds;
        int h = Math.Max(8, last.H);
        // A letra seguinte, na mesma linha, e as duas primeiras da linha de baixo.
        return Grew(before, now, block, RectI.FromEdges(last.Right + 1, last.Y, last.Right + h * 3 / 2, last.Bottom), h) ||
               Grew(before, now, block, RectI.FromEdges(block.Bounds.X, last.Bottom + h / 5, block.Bounds.X + h * 2, last.Bottom + h * 3 / 2), h);
    }

    private static bool Grew(PixelBuffer before, PixelBuffer now, TextBlock block, RectI area, int h)
    {
        area = area.Intersect(before.Bounds);
        if (area.W < h / 3 || area.H < h / 3) return false;
        var (back, ink) = LiveTranslator.SampleColors(before, block.Bounds, true);
        int least = (int)(h * h * Ink), had = 0, has = 0;
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++)
            {
                if (IsInk(before, x, y, back, ink)) had++;
                if (IsInk(now, x, y, back, ink)) has++;
            }
        // Onde ja havia tinta esta outro texto ou o cenario, nao o vazio que vem depois da ultima letra.
        return had < least && has - had >= least;
    }

    /// <summary>Bem mais perto da cor do texto que da cor do fundo.</summary>
    private static bool IsInk(PixelBuffer frame, int x, int y, int back, int ink)
    {
        int i = (y * frame.Width + x) * 4;
        int r = frame.Data[i + 2], g = frame.Data[i + 1], b = frame.Data[i];
        return Distance(r, g, b, ink) * 3 < Distance(r, g, b, back);
    }

    private static int Distance(int r, int g, int b, int color) =>
        Math.Abs(r - (color >> 16 & 255)) + Math.Abs(g - (color >> 8 & 255)) + Math.Abs(b - (color & 255));
}
