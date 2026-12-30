namespace TelaTradutor.Core.Layout;

/// <summary>A aparencia do texto original, para a traducao sair igual: a cor das letras, o contorno, o peso e o espaco livre em volta.</summary>
/// <param name="Outline">Cor do contorno das letras; -1 = nao tem.</param>
/// <param name="Weight">400 (normal), 600 (seminegrito) ou 700 (negrito).</param>
/// <param name="Room">Ate onde o fundo continua igual em volta do texto, como dentro de um balao. Contem o proprio texto.</param>
/// <param name="Inset">Da borda esquerda do trecho ate a primeira letra: o leitor de texto deixa uma folga.</param>
/// <param name="Letter">O tamanho da nossa letra que parece igual a do original, em pixels; 0 = nao deu para medir. Ver LetterSize.</param>
/// <param name="Stem">A largura das hastes, em partes do tamanho da letra; 0 = nao deu para medir. Ver Heft.</param>
public readonly record struct TextLook(int Background, int Foreground, int Outline, int Weight, RectI Room, int Inset, float Letter = 0, float Stem = 0)
{
    /// <summary>Diferenca, na soma dos tres canais, a partir da qual um ponto e tinta.</summary>
    private const int Ink = 90;
    private const int RowsPerLine = 9, MaxLines = 4, MaxWidth = 600;

    /// <param name="lines">As linhas do trecho; vazio = o trecho e uma linha so.</param>
    /// <param name="texts">O que diz cada linha: com ele a altura da tinta diz o tamanho da letra.</param>
    public static TextLook Of(PixelBuffer frame, RectI bounds, IReadOnlyList<RectI> lines, int lineHeight, bool vertical = false, IReadOnlyList<string>? texts = null)
    {
        var area = bounds.Intersect(frame.Bounds);
        if (area.IsEmpty) return new(0x101214, 0xFFFFFF, -1, 600, bounds, 0);
        int back = Backdrop.Around(frame, area.Inflate(2, 2).Intersect(frame.Bounds));
        if (lines.Count == 0) lines = [bounds];
        // De um texto comprido bastam algumas linhas, do comeco ao fim.
        int few = Math.Min(MaxLines, lines.Count);
        var picked = Enumerable.Range(0, few).Select(i => i * lines.Count / few).Select(i => (Box: lines[i].Intersect(area), Text: texts != null && i < texts.Count ? texts[i] : ""))
            .Where(l => l.Box.W > 1 && l.Box.H > 3).Select(l => (Box: l.Box with { W = Math.Min(l.Box.W, MaxWidth) }, Back: Backdrop.Around(frame, l.Box.Inflate(2, 2).Intersect(frame.Bounds)), l.Text)).ToList();

        // Cada lado do fundo por si: a tinta mais clara e a mais escura que ele. Letra com contorno tem as duas.
        var light = new Side();
        var dark = new Side();
        foreach (var (box, paper, _) in picked)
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
        foreach (var (box, paper, _) in picked)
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
        var (letter, em) = vertical ? (0, 0) : LetterSize.Of(frame, picked, color);
        if (em <= 0) em = lineHeight * (vertical ? 0.85f : 0.68f);
        float stem = outline >= 0 ? 0 : Stems(frame, picked, color, lineHeight) / em;
        int weight = outline >= 0 ? 700 : Heft(stem, prose: bounds.W * Math.Max(1, lines.Count) > lineHeight * Prose);
        return new(back, color, outline, weight, Free(frame, area, bounds, back, lineHeight), Math.Max(0, first - bounds.X), letter, stem);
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
    /// O peso das letras, pela largura das hastes comparada com o tamanho delas. Texto corrido em negrito e raro, e um paragrafo
    /// comum desenhado em negrito cansa: ali so com certeza.
    /// </summary>
    internal static int Heft(float stem, bool prose) => stem <= 0 ? prose ? 400 : 600 : stem < (prose ? Bold : Medium) ? 400 : stem < Bold * 1.06f ? 600 : 700;

    private const float Medium = 0.112f, Bold = 0.134f; // ver --letras, nos testes

    /// <summary>A partir de quantas alturas de linha de comprimento um trecho e texto corrido: umas 45 letras.</summary>
    internal const int Prose = 16;

    /// <summary>A haste do meio, em pixels: a tinta de cada trecho seguido numa linha de pontos, com as bordas suaves contando pela parte que cobrem.</summary>
    private static float Stems(PixelBuffer frame, List<(RectI Box, int Back, string Text)> lines, int color, int lineHeight)
    {
        var strokes = new List<float>();
        foreach (var (box, paper, _) in lines)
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
        return strokes[strokes.Count * 2 / 5];
    }

    /// <summary>Quanto o fundo liso continua para cada lado. Num balao, e o lugar que a traducao mais comprida pode usar.</summary>
    private static RectI Free(PixelBuffer frame, RectI area, RectI bounds, int back, int lineHeight)
    {
        int left = area.X, right = area.Right, top = area.Y, bottom = area.Bottom;
        int side = Math.Max(lineHeight * 3, area.W / 2), rise = Math.Max(4, lineHeight * 3 / 2);
        bool l = true, r = true, t = true, b = true;
        for (int step = 1; step <= Math.Max(side, rise) && (l || r || t || b); step++)
        {
            // Encostada na caixa ainda pode haver a borda suave das letras: dois pontos nao contam.
            bool soft = step <= 2;
            if (l) { int x = area.X - step; if (step <= side && x >= 0 && Upright(x)) left = x; else l = soft; }
            if (r) { int x = area.Right + step - 1; if (step <= side && x < frame.Width && Upright(x)) right = x + 1; else r = soft; }
            if (t) { int y = area.Y - step; if (step <= rise && y >= 0 && Level(y)) top = y; else t = soft; }
            if (b) { int y = area.Bottom + step - 1; if (step <= rise && y < frame.Height && Level(y)) bottom = y + 1; else b = soft; }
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
