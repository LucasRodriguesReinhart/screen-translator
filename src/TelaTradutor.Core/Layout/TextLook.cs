namespace TelaTradutor.Core.Layout;

/// <summary>A aparencia do texto original, para a traducao sair igual: a cor das letras, o contorno, o peso e o espaco livre em volta.</summary>
/// <param name="Outline">Cor do contorno das letras; -1 = nao tem.</param>
/// <param name="Weight">400 (normal), 600 (seminegrito) ou 700 (negrito).</param>
/// <param name="Room">Ate onde o fundo continua igual em volta do texto, como dentro de um balao. Contem o proprio texto.</param>
/// <param name="Inset">Da borda esquerda do trecho ate a primeira letra: o leitor de texto deixa uma folga.</param>
public readonly record struct TextLook(int Background, int Foreground, int Outline, int Weight, RectI Room, int Inset)
{
    /// <summary>Diferenca, na soma dos tres canais, a partir da qual um ponto e tinta.</summary>
    private const int Ink = 90;
    private const int RowsPerLine = 9, MaxLines = 4, MaxWidth = 600;

    /// <param name="lines">As linhas do trecho; vazio = o trecho e uma linha so.</param>
    public static TextLook Of(PixelBuffer frame, RectI bounds, IReadOnlyList<RectI> lines, int lineHeight, bool vertical = false)
    {
        var area = bounds.Intersect(frame.Bounds);
        if (area.IsEmpty) return new(0x101214, 0xFFFFFF, -1, 600, bounds, 0);
        int back = Backdrop.Around(frame, area.Inflate(2, 2).Intersect(frame.Bounds));
        if (lines.Count == 0) lines = [bounds];
        // De um texto comprido bastam algumas linhas, do comeco ao fim.
        var picked = Enumerable.Range(0, Math.Min(MaxLines, lines.Count)).Select(i => lines[i * lines.Count / Math.Min(MaxLines, lines.Count)].Intersect(area))
            .Where(l => l.W > 1 && l.H > 3).Select(l => (Box: l with { W = Math.Min(l.W, MaxWidth) }, Back: Backdrop.Around(frame, l.Inflate(2, 2).Intersect(frame.Bounds)))).ToList();

        // Cada lado do fundo por si: a tinta mais clara e a mais escura que ele. Letra com contorno tem as duas.
        var light = new Side();
        var dark = new Side();
        foreach (var (box, paper) in picked)
            foreach (int y in Scan(box))
                for (int x = box.X; x < box.Right; x++)
                {
                    int far = Far(frame, x, y, paper, out bool lighter);
                    if (far >= Ink) (lighter ? light : dark).Count(far);
                }
        light.Close();
        dark.Close();
        if (light.Total + dark.Total == 0) return new(back, Plain(back), -1, 600, Free(frame, area, bounds, back, lineHeight), 0);
        int first = bounds.Right;
        foreach (var (box, paper) in picked)
            foreach (int y in Scan(box))
                for (int x = box.X; x < box.Right; x++)
                {
                    int far = Far(frame, x, y, paper, out bool lighter);
                    var side = lighter ? light : dark;
                    if (far < Ink || far < side.Top * 0.7f) continue;
                    first = Math.Min(first, x);
                    side.Strong++;
                    if (far >= side.Top * 0.9f)
                    {
                        int i = (y * frame.Width + x) * 4;
                        side.Blue += frame.Data[i];
                        side.Green += frame.Data[i + 1];
                        side.Red += frame.Data[i + 2];
                        side.Solid++;
                    }
                    if (Near(x - 1) || Near(x + 1) || Near(x - 2) || Near(x + 2)) side.Touching++;
                    // Vizinho do papel, e nao da outra tinta.
                    bool Near(int at) => at >= box.X && at < box.Right && Far(frame, at, y, paper, out _) < Ink / 2 && Far(frame, at + Math.Sign(at - x), y, paper, out _) < Ink / 2;
                }

        var main = light.Strong >= dark.Strong ? light : dark;
        var other = main == light ? dark : light;
        int outline = -1;
        if (other.Solid > 0 && main.Solid > 0 && other.Strong > main.Strong * 0.25 && Math.Min(light.Top, dark.Top) > Ink * 1.6)
        {
            // Quem encosta no papel e o contorno; a letra esta dentro dele.
            if (main.Touching / (float)main.Strong > other.Touching / (float)other.Strong) (main, other) = (other, main);
            outline = other.Color;
        }
        int color = main.Solid > 0 ? main.Color : Plain(back);
        // Letra apagada demais no fundo lido: a traducao precisa ser lida sem esforco.
        if (outline < 0 && Math.Abs(Luma(color) - Luma(back)) < 48) color = Plain(back);
        int weight = outline >= 0 ? 700 : Heft(frame, picked, color, lineHeight, vertical);
        return new(back, color, outline, weight, Free(frame, area, bounds, back, lineHeight), Math.Max(0, first - bounds.X));
    }

    private static int Plain(int back) => Luma(back) > 128 ? 0x101214 : 0xFFFFFF;

    private static int Luma(int rgb) => ((rgb >> 16 & 255) * 77 + (rgb >> 8 & 255) * 150 + (rgb & 255) * 29) >> 8;

    /// <summary>As alturas que se le de uma linha: o miolo dela, onde passam as hastes das letras.</summary>
    private static IEnumerable<int> Scan(RectI line)
    {
        for (int i = 0; i < Math.Min(RowsPerLine, line.H); i++) yield return line.Y + (int)(line.H * (0.22f + 0.56f * i / RowsPerLine));
    }

    private static int Far(PixelBuffer frame, int x, int y, int back, out bool lighter)
    {
        x = Math.Clamp(x, 0, frame.Width - 1);
        int i = (y * frame.Width + x) * 4;
        int b = frame.Data[i] - (back & 255), g = frame.Data[i + 1] - (back >> 8 & 255), r = frame.Data[i + 2] - (back >> 16 & 255);
        lighter = b * 29 + g * 150 + r * 77 > 0;
        return Math.Abs(b) + Math.Abs(g) + Math.Abs(r);
    }

    private sealed class Side
    {
        private readonly int[] _levels = new int[766];
        public int Total, Strong, Solid, Touching;
        public long Red, Green, Blue;
        /// <summary>A distancia da tinta cheia, sem contar meia duzia de pontos fora da curva.</summary>
        public int Top;

        public void Count(int far)
        {
            _levels[far]++;
            Total++;
        }

        public void Close()
        {
            for (int level = _levels.Length - 1, above = 0; level >= 0 && Total > 0; level--)
                if ((above += _levels[level]) >= Math.Max(3, Total / 50)) { Top = level; return; }
        }

        public int Color => (int)(Red / Solid) << 16 | (int)(Green / Solid) << 8 | (int)(Blue / Solid);
    }

    /// <summary>
    /// O peso das letras, pela largura das hastes: a tinta de cada trecho seguido numa linha de pontos, com as bordas suaves
    /// contando pela metade que cobrem, comparada com o tamanho da letra.
    /// </summary>
    private static int Heft(PixelBuffer frame, List<(RectI Box, int Back)> lines, int color, int lineHeight, bool vertical)
    {
        float stem = Stem(frame, lines, color, lineHeight) / (vertical ? 0.85f : 0.68f);
        return stem <= 0 ? 600 : stem < Medium ? 400 : stem < Bold ? 600 : 700;
    }

    /// <summary>Para calibrar: a haste de um texto de uma linha.</summary>
    internal static float Stem(PixelBuffer frame, RectI line, int lineHeight)
    {
        var look = Of(frame, line, [], lineHeight);
        return Stem(frame, [(line, look.Background)], look.Foreground, lineHeight) / 0.68f;
    }

    private static float Stem(PixelBuffer frame, List<(RectI Box, int Back)> lines, int color, int lineHeight)
    {
        var strokes = new List<float>();
        foreach (var (box, paper) in lines)
        {
            int r = (color >> 16 & 255) - (paper >> 16 & 255), g = (color >> 8 & 255) - (paper >> 8 & 255), b = (color & 255) - (paper & 255);
            float length = r * r + g * g + b * b;
            if (length < 900) continue;
            foreach (int y in Scan(box))
            {
                float run = 0;
                for (int x = box.X; x <= box.Right; x++)
                {
                    float cover = 0;
                    if (x < box.Right)
                    {
                        int i = (y * frame.Width + x) * 4;
                        cover = ((frame.Data[i + 2] - (paper >> 16 & 255)) * r + (frame.Data[i + 1] - (paper >> 8 & 255)) * g + (frame.Data[i] - (paper & 255)) * b) / length;
                    }
                    if (cover > 0.12f) { run += Math.Min(1, cover); continue; }
                    if (run > 0.4f && run < lineHeight * 0.5f) strokes.Add(run);
                    run = 0;
                }
            }
        }
        if (strokes.Count < 6) return 0;
        strokes.Sort();
        return strokes[strokes.Count * 2 / 5] / lineHeight;
    }

    private const float Medium = 0.109f, Bold = 0.134f; // ver --letras, nos testes

    /// <summary>Quanto o fundo liso continua para cada lado. Num balao, e o lugar que a traducao mais comprida pode usar.</summary>
    private static RectI Free(PixelBuffer frame, RectI area, RectI bounds, int back, int lineHeight)
    {
        int left = area.X, right = area.Right, top = area.Y, bottom = area.Bottom;
        int side = Math.Max(lineHeight * 3, area.W / 2), rise = Math.Max(4, lineHeight * 3 / 2);
        bool l = true, r = true, t = true, b = true;
        for (int step = 1; step <= Math.Max(side, rise) && (l || r || t || b); step++)
        {
            if (l && (l = step <= side && left > 0 && Upright(left - 1))) left--;
            if (r && (r = step <= side && right < frame.Width && Upright(right))) right++;
            if (t && (t = step <= rise && top > 0 && Level(top - 1))) top--;
            if (b && (b = step <= rise && bottom < frame.Height && Level(bottom))) bottom++;
        }
        return RectI.FromEdges(left, top, right, bottom).Union(bounds);

        bool Upright(int x)
        {
            for (int y = top; y < bottom; y += 3) if (Far(frame, x, y, back, out _) > 48) return false;
            return true;
        }
        bool Level(int y)
        {
            for (int x = left; x < right; x += 3) if (Far(frame, x, y, back, out _) > 48) return false;
            return true;
        }
    }
}
