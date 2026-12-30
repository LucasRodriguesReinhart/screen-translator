using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Layout;

/// <summary>
/// O tamanho da letra do original, pela tinta dela. A caixa que o leitor de texto devolve nao serve: tem uma folga que muda com o
/// tamanho, e "come" sai mais baixo que "boy" na mesma letra. Aqui a altura da tinta e comparada com o que o texto diz que ha nela.
/// </summary>
internal static class LetterSize
{
    /// <summary>
    /// <c>Letter</c>: o tamanho da Inter que parece igual, com as minusculas da mesma altura. <c>Em</c>: o tamanho da letra do original.
    /// Zero nos dois se nao deu para medir.
    /// </summary>
    public static (float Letter, float Em) Of(PixelBuffer frame, List<(RectI Box, int Back, string Text)> lines, int color)
    {
        float letters = 0, sizes = 0, sum = 0;
        foreach (var (box, paper, text) in lines)
        {
            if (Measure(frame, box, paper, color, text) is not { } one) continue;
            // Quanto mais comprida a linha, mais certa a medida.
            float trust = Math.Min(text.Length, 30);
            (letters, sizes, sum) = (letters + one.Letter * trust, sizes + one.Em * trust, sum + trust);
        }
        return sum > 0 ? (letters / sum, sizes / sum) : (0, 0);
    }

    private static (float Letter, float Em)? Measure(PixelBuffer frame, RectI box, int paper, int color, string text)
    {
        float up = 0, down = 0;
        int small = 0;
        foreach (char c in text)
        {
            (up, down) = (Math.Max(up, Above(c)), Math.Max(down, Below(c)));
            if (char.IsLower(c)) small++;
        }
        if (up == 0) return null;
        // Quanta tinta ha em cada altura, um pouco para fora da caixa tambem.
        int over = Math.Max(2, box.H / 6), top = Math.Max(0, box.Y - over), bottom = Math.Min(frame.Height, box.Bottom + over);
        int r = (color >> 16 & 255) - (paper >> 16 & 255), g = (color >> 8 & 255) - (paper >> 8 & 255), b = (color & 255) - (paper & 255);
        float length = r * r + g * g + b * b;
        if (length < 900) return null;
        var ink = new float[bottom - top];
        for (int y = top; y < bottom; y++)
        {
            int i = (y * frame.Width + box.X) * 4;
            float total = 0;
            for (int x = box.X; x < box.Right; x++, i += 4)
            {
                float cover = ((frame.Data[i + 2] - (paper >> 16 & 255)) * r + (frame.Data[i + 1] - (paper >> 8 & 255)) * g + (frame.Data[i] - (paper & 255)) * b) / length;
                if (cover > 0.12f) total += Math.Min(1, cover);
            }
            ink[y - top] = total;
        }
        float most = ink.Max();
        if (most < 2) return null;
        // Uma haste sozinha ja e a linha; um ponto solto, nao.
        float least = Math.Max(0.5f, most * 0.012f);
        int middle = box.CenterY - top, first = middle, last = middle;
        while (first > 0 && (ink[first - 1] > least || first > 1 && ink[first - 2] > least)) first--;
        while (last < ink.Length - 1 && (ink[last + 1] > least || last < ink.Length - 2 && ink[last + 2] > least)) last++;
        // A tinta segue para fora: um desenho, um sublinhado grosso, outra linha encostada.
        if (first == 0 || last == ink.Length - 1) return null;
        float high = last - first + 1, size = high / (up + down);
        if (size > box.H * 1.1f || size < box.H * 0.45f) return null;
        if (small < 4 || small * 2 < text.Count(char.IsLetter)) return (size, size);
        // "We" e "we" sao desenhos iguais: se a tinta so tem a altura das minusculas, a letra nao era maiuscula.
        bool doubtful = up > 0.6f && text.All(c => Above(c) < 0.6f || "CKOSUVWXZ".Contains(c));

        // A altura das minusculas: dali para baixo a tinta e muita, dali para cima so as hastes altas.
        float baseline = last + 1 - down * size;
        int from = (int)(baseline - size * 0.36f), to = (int)(baseline - size * 0.1f);
        if (from < 0 || to <= from) return (size, size);
        float full = 0;
        for (int y = from; y < to; y++) full += ink[y];
        full /= to - from;
        int edge = from, foot = to;
        while (edge > first && ink[edge - 1] > full * 0.62f) edge--;
        while (foot <= last && ink[foot] > full * 0.62f) foot++;
        float body = foot - edge + Part(edge - 1) + Part(foot);
        // Numa maiuscula de verdade, as minusculas tem uns tres quartos da altura dela.
        if (doubtful && body > (high - down * size) * 0.83f) size = high / (Above('e') + down);
        return (Math.Clamp(body / Small, size * 0.78f, size * 1.08f), size);

        // A parte da linha de pontos da borda que a letra cobre.
        float Part(int y) => y >= 0 && y < ink.Length ? Math.Clamp((ink[y] / full - 0.3f) / 0.5f, 0, 1) : 0;
    }

    /// <summary>A altura das minusculas da Inter, em partes do tamanho dela (0,546), mais o que a borda suave soma nesta medida.</summary>
    private const float Small = 0.556f;

    /// <summary>Quanto a letra sobe da linha de base, em partes do tamanho dela.</summary>
    private static float Above(char c) =>
        char.IsWhiteSpace(c) || ".,_…".Contains(c) ? 0
        : TextGrouper.IsCjk(c) || c is >= '\uAC00' and <= '\uD7AF' ? 0.84f
        : "acegmnopqrsuvwxyzı-–—~:;<>+=·«»".Contains(c) ? 0.54f
        : c == 't' ? 0.68f
        : char.IsUpper(c) && !char.IsAsciiLetterUpper(c) ? 0.92f
        : 0.74f;

    private static float Below(char c) =>
        TextGrouper.IsCjk(c) || c is >= '\uAC00' and <= '\uD7AF' ? 0.11f
        : "gjpqyçşţųęąÇŞĘĄQ()[]{}|/@$".Contains(c) ? 0.21f
        : ",;„".Contains(c) ? 0.14f
        : 0.01f;
}
