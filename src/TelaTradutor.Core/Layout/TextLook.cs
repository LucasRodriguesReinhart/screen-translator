using System.Buffers;
using System.Runtime.CompilerServices;

namespace TelaTradutor.Core.Layout;

/// <summary>A aparencia do texto original, para a traducao sair igual: a cor das letras, o contorno, o peso e o espaco livre em volta.</summary>
/// <param name="Outline">Cor do contorno das letras; -1 = nao tem.</param>
/// <param name="Weight">400 (normal), 600 (seminegrito) ou 700 (negrito).</param>
/// <param name="Room">Ate onde o fundo continua igual em volta do texto, como dentro de um balao. Contem o proprio texto.</param>
/// <param name="Inset">Da borda esquerda do trecho ate a primeira letra: o leitor de texto deixa uma folga.</param>
/// <param name="Letter">O tamanho da nossa letra que parece igual a do original, em pixels; 0 = nao deu para medir. Ver LetterSize.</param>
/// <param name="Stem">A largura das hastes, em partes do tamanho da letra; 0 = nao deu para medir. Ver Heft.</param>
/// <param name="Contrast">Os tracos deitados em partes das hastes, que na letra de livro sao bem mais finos; 0 = nao se sabe. Ver Book.</param>
public readonly record struct TextLook(int Background, int Foreground, int Outline, int Weight, RectI Room, int Inset, float Letter = 0, float Stem = 0, float Contrast = 0)
{
    /// <summary>Pesos que na verdade sao outra letra: a dos quadrinhos, e a dos gritos deles.</summary>
    public const int Comic = 1000, Shout = 2000;

    /// <summary>Somado ao peso: a letra de livro, com serifa.</summary>
    public const int Serif = 1;

    /// <summary>Medido em 24 letras e 9 tamanhos: as de livro ficam abaixo de 0,61, e as outras acima de 0,64.</summary>
    private const float Printed = 0.62f;

    /// <summary>
    /// Um romance ou uma noticia em letra de livro tem a traducao na mesma letra. Quem manda e o texto corrido: um trecho curto, ou no meio
    /// do caminho, segue o resto da pagina.
    /// </summary>
    internal static void Book(IReadOnlyList<Text.TextBlock> blocks)
    {
        static bool Long(Text.TextBlock b) => b.Bounds.W * Math.Max(1, b.Lines.Count) > b.LineHeight * Prose;
        bool page = blocks.Where(b => b.Contrast > 0 && Long(b)).Sum(b => Math.Clamp(Printed - b.Contrast, -0.05f, 0.05f) * Math.Max(1, b.Lines.Count)) > 0;
        foreach (var block in blocks)
        {
            bool prose = Long(block);
            if (block.Face != 0 || block.Outline >= 0 || block.Vertical || block.Room.IsEmpty) continue;
            bool doubt = Math.Abs(block.Contrast - Printed) < (prose ? 0.03f : 0.07f);
            if (!(block.Contrast <= 0 || doubt ? page : block.Contrast < Printed)) continue;
            // Ela so tem dois pesos, e o comum (de 0,09 a 0,112) e mais grosso que o das outras; o negrito passa de 0,13.
            block.Face = (block.Stem < (prose ? 0.121f : 0.1145f) ? 400 : 700) + Serif;
        }
    }

    /// <summary>
    /// Quanto engrossar a letra de quadrinho, em partes do tamanho dela. Ela so tem um peso, o da fala comum; a fala em negrito do
    /// original tem as hastes bem mais largas.
    /// </summary>
    public static float Thicker(int face, float stem) => face == Comic && stem > 0.124f ? Math.Min(stem - 0.114f, 0.036f) : 0;

    /// <summary>Quanto a letra pedida precisa crescer para parecer do tamanho da comum. A de livro e mais larga: um pouco menor, cabe no mesmo espaco.</summary>
    public static float Growth(int face) => face == Comic ? 1.08f : (face & Serif) != 0 ? 0.98f : 1;

    /// <summary>
    /// Num quadrinho a fala sai com letra de quadrinho, e o grito com a de grito. E um quadrinho a pagina que tem balao redondo; nela
    /// valem tambem as caixas de narracao e o que esta escrito em cima do desenho, em maiusculas ou num fundo de cor.
    /// </summary>
    internal static void Draw(IReadOnlyList<Text.TextBlock> blocks)
    {
        foreach (var block in blocks) block.Face = 0;
        var speech = blocks.Where(b => Looked(b) && b.Balloon is { Round: true } && b.Text.Count(char.IsLetter) >= 2).ToList();
        if (speech.All(b => b.Lines.Count < 2) && speech.Count(Capitals) < 2 || speech.Sum(b => b.Text.Count(char.IsLetter)) < 10) return;
        var drawn = blocks.Where(b => Looked(b) && !b.Vertical && (b.Balloon != null || Capitals(b) || Colored(b.Background))).ToList();
        float usual = drawn.Select(LetterOf).Order().ElementAt(drawn.Count / 2);
        foreach (var block in drawn) block.Face = Capitals(block) && LetterOf(block) > usual * 1.45f && block.Weight >= 600 ? Shout : Comic;

        static bool Colored(int rgb) => Math.Max(rgb >> 16 & 255, Math.Max(rgb >> 8 & 255, rgb & 255)) - Math.Min(rgb >> 16 & 255, Math.Min(rgb >> 8 & 255, rgb & 255)) > 40;
        static bool Looked(Text.TextBlock b) => !b.Room.IsEmpty && !b.ReadingOnly;
        static bool Capitals(Text.TextBlock b) => b.Text.Count(char.IsLetter) is >= 2 and var all && b.Text.Count(char.IsUpper) >= all * .8;
    }

    /// <summary>
    /// O tamanho da letra de um trecho. Com contorno em cima de um desenho ela nem sempre se deixa medir: vale entao a altura da linha,
    /// que numa letra de titulo ou de grito e quase a da letra.
    /// </summary>
    internal static float LetterOf(Text.TextBlock block) => block.Letter > 0 ? block.Letter : block.LineHeight * (block.Outline >= 0 ? 0.8f : 0.68f);

    /// <summary>Diferenca, na soma dos tres canais, a partir da qual um ponto e tinta.</summary>
    private const int Ink = 90;
    private const int RowsPerLine = 9, MaxLines = 4, MaxWidth = 600;

    /// <param name="lines">As linhas do trecho; vazio = o trecho e uma linha so.</param>
    /// <param name="shout">Um grito escrito em cima do desenho: a letra dele quase sempre tem contorno, e parte dele se perde no desenho.</param>
    /// <param name="texts">O que diz cada linha: com ele a altura da tinta diz o tamanho da letra.</param>
    public static TextLook Of(PixelBuffer frame, RectI bounds, IReadOnlyList<RectI> lines, int lineHeight, bool vertical = false, IReadOnlyList<string>? texts = null, bool shout = false)
    {
        var area = bounds.Intersect(frame.Bounds);
        if (area.IsEmpty) return new(0x101214, 0xFFFFFF, -1, 600, bounds, 0);
        int back = Backdrop.Around(frame, area.Inflate(2, 2).Intersect(frame.Bounds));
        if (lines.Count == 0) lines = [bounds];
        // De um texto comprido bastam algumas linhas, do comeco ao fim.
        int few = Math.Min(MaxLines, lines.Count);
        var picked = Enumerable.Range(0, few).Select(i => i * lines.Count / few).Select(i => (Box: lines[i].Intersect(area), Text: texts != null && i < texts.Count ? texts[i] : ""))
            .Where(l => l.Box.W > 1 && l.Box.H > 3).Select(l => (Box: l.Box with { W = Math.Min(l.Box.W, MaxWidth) }, Back: Backdrop.Around(frame, l.Box.Inflate(2, 2).Intersect(frame.Bounds)), l.Text)).ToList();

        var paint = PaintOf(frame, picked, lineHeight, shout);
        if (paint.Empty) return new(back, Plain(back), -1, 600, Free(frame, area, bounds, back, lineHeight), 0);
        if (paint.Outline < 0 && paint.Two && picked.Count > 1)
        {
            // Letra com contorno em cima de um desenho: juntas, as linhas tem tons demais atras delas, e cada uma sozinha diz melhor.
            var each = picked.Select(line => PaintOf(frame, [line], lineHeight, loose: true)).Where(one => one.Outline >= 0).ToList();
            if (each.Count * 2 >= picked.Count) paint = each.MaxBy(one => one.Sure) is var best ? best with { First = Math.Min(best.First, paint.First) } : paint;
        }
        if (paint.Outline < 0 && paint.Color >= 0 && Backdrop.RimOf(frame, picked[0].Box, picked[0].Back, lineHeight, paint.Color) is var (seen, rim)) paint = paint with { Color = seen, Outline = rim };
        int outline = paint.Outline, first = Math.Min(paint.First, bounds.Right), color = paint.Color >= 0 ? paint.Color : Plain(back);
        // Letra apagada demais no fundo lido: a traducao precisa ser lida sem esforco.
        if (outline < 0 && Math.Abs(Luma(color) - Luma(back)) < 48) color = Plain(back);
        var (letter, em) = vertical ? (0, 0) : LetterSize.Of(frame, picked, color);
        if (em <= 0) em = lineHeight * (vertical ? 0.85f : 0.68f);
        float stem = outline >= 0 ? 0 : Stems(frame, picked, color, lineHeight) / em;
        int weight = outline >= 0 ? 700 : Heft(stem, prose: bounds.W * Math.Max(1, lines.Count) > lineHeight * Prose);
        return new(back, color, outline, weight, Free(frame, area, bounds, back, lineHeight), Math.Max(0, first - bounds.X), letter, stem, Thin(frame, picked, color, lineHeight, em, stem));
    }

    /// <summary>As cores das letras de algumas linhas (-1 = nao tem). "Sure": quanto as letras estao mesmo dentro do contorno.</summary>
    private readonly record struct Paint(int Color, int Outline, int First, float Sure, bool Empty = false)
    {
        /// <summary>Ha tinta forte dos dois lados do papel: pode ser letra com contorno.</summary>
        public bool Two { get; init; }
    }

    private static Paint PaintOf(PixelBuffer frame, IReadOnlyList<(RectI Box, int Back, string Text)> lines, int lineHeight, bool loose)
    {
        // Cada lado do fundo por si: a tinta mais clara e a mais escura que ele. Letra com contorno tem as duas. So contam tracos
        // estreitos, como os das letras: o resto e o desenho que ha atras do texto.
        var light = new Side();
        var dark = new Side();
        var strokes = new List<Stroke>();
        int widest = Math.Max(3, (int)(lineHeight * 0.5f));
        // A distancia de cada ponto ate o papel, com sinal: negativa = mais escuro.
        var rows = new List<(short[] Far, RectI Box, int Y)>();
        foreach (var (box, paper, _) in lines)
            foreach (int y in Scan(box))
            {
                var far = ArrayPool<short>.Shared.Rent(box.W);
                for (int x = 0; x < box.W; x++)
                {
                    int away = Far(frame, box.X + x, y, paper, out bool lighter);
                    far[x] = (short)(lighter ? away : -away);
                }
                rows.Add((far, box, y));
                Strokes(far, box.W, Ink, Ink, strokes);
                foreach (var (lighter, from, to) in strokes)
                    if (to - from <= widest)
                        for (int x = from; x < to; x++) (lighter ? light : dark).Count(Math.Abs((int)far[x]));
            }
        light.Close();
        dark.Close();
        // Num efeito sonoro ("BOOM!") em cima de um desenho forte, a letra, o contorno e o desenho atras dela emendam num traco so, largo
        // demais. A tinta mais forte dali e a da letra, e na segunda volta so ela conta.
        if (lines is [{ Text.Length: >= 2 and <= 8, Box: var only }] && only.H * 6 > only.W * 2)
        {
            int weak = Math.Max(Ink * 3, Math.Max(light.Top, dark.Top) * 3 / 2), strong = 0;
            foreach (var (far, box, _) in rows)
                for (int x = 0; x < box.W; x++)
                    if (Math.Abs((int)far[x]) >= weak) strong++;
            if (strong * 12 > rows.Count * only.W)
            {
                foreach (var (far, box, _) in rows)
                    for (int x = 0; x < box.W; x++)
                        if (Math.Abs((int)far[x]) >= weak) (far[x] > 0 ? light : dark).Count(Math.Abs((int)far[x]));
                light.Close();
                dark.Close();
            }
        }
        if (light.Total + dark.Total == 0) return new(-1, -1, int.MaxValue, 0, Empty: true);
        foreach (var (far, box, y) in rows)
        {
            Strokes(far, box.W, Math.Max(Ink, light.Top * 0.7f), Math.Max(Ink, dark.Top * 0.7f), strokes);
            for (int n = 0; n < strokes.Count; n++)
            {
                var (lighter, from, to) = strokes[n];
                if (to - from > widest) continue;
                var side = lighter ? light : dark;
                side.First = Math.Min(side.First, box.X + from);
                side.Strokes++;
                side.Strong += to - from;
                // Colado na outra tinta, a nao ser pela borda suave entre as duas.
                bool before = n > 0 && strokes[n - 1].Lighter != lighter && from - strokes[n - 1].To <= 3;
                bool after = n < strokes.Count - 1 && strokes[n + 1].Lighter != lighter && strokes[n + 1].From - to <= 3;
                if (before || after) side.Beside++;
                if (before && after) side.Inside++;
                for (int x = from; x < to; x++)
                {
                    int i = (y * frame.Width + box.X + x) * 4;
                    (Math.Abs((int)far[x]) < side.Top * 0.9f ? side.Rest : side.Solid).Add(frame.Data[i + 2] << 16 | frame.Data[i + 1] << 8 | frame.Data[i]);
                }
            }
            ArrayPool<short>.Shared.Return(far);
        }

        var main = light.Strong >= dark.Strong ? light : dark;
        var other = main == light ? dark : light;
        int outline = -1;
        if (other.Solid.Count > 0 && main.Solid.Count > 0 && Math.Min(light.Top, dark.Top) > Ink * 1.6)
        {
            // A letra esta entre dois pedacos do contorno, e nenhum pedaco dele esta longe de uma letra. Uma sombra tambem esta sempre
            // ao lado de uma letra; o desenho que aparece entre as letras, so em parte delas.
            var inner = light.Share(light.Inside) >= dark.Share(dark.Inside) ? light : dark;
            var outer = inner == light ? dark : light;
            // Com desenho atras, parte do contorno se perde nele: vale entao quem esta bem mais vezes dentro do outro.
            bool mostly = loose && inner.Share(inner.Inside) > 0.65f && inner.Share(inner.Beside) > 0.85f && outer.Share(outer.Inside) < inner.Share(inner.Inside) * 0.75f && outer.Share(outer.Beside) > 0.72f;
            if (mostly || inner.Share(inner.Inside) > 0.8f && outer.Share(outer.Beside) > 0.8f) (main, other) = (inner, outer);
            if (mostly && other.Strong > main.Strong * 0.25f) outline = other.Color;
            else if (main.Share(main.Beside) > 0.62f && other.Share(other.Beside) > 0.8f && other.Strong > main.Strong * 0.25f)
            {
                // Num traco fino ha mais contorno que letra: quem esta sempre no meio do outro, sem ter o outro no meio, e a letra.
                if (other.Share(other.Inside) > 0.8f && main.Share(main.Inside) < 0.35f) (main, other) = (other, main);
                outline = other.Color;
            }
        }
        if (outline < 0 && main.Solid.Count > 0 && Inside(frame, lines, main.Color, widest) is >= 0 and var fill) return new(fill, main.Color, main.First, 1);
        return new(main.Solid.Count > 0 ? main.Color : -1, outline, Math.Min(main.Solid.Count > 0 ? main.First : int.MaxValue, outline >= 0 ? other.First : int.MaxValue), main.Share(main.Inside)) { Two = Math.Min(light.Top, dark.Top) > Ink * 1.6 };
    }

    /// <summary>
    /// Letra vermelha com contorno creme num fundo escuro: as duas tintas estao do mesmo lado do papel, e a mais forte e a do contorno.
    /// Ele tem a cor da letra sempre de um lado, e nas pontas de cada altura, do lado de fora, nao. Volta a cor da letra, ou -1.
    /// </summary>
    private static int Inside(PixelBuffer frame, IReadOnlyList<(RectI Box, int Back, string Text)> lines, int shell, int widest)
    {
        var gaps = new List<(int Color, int After)>();
        var outer = new List<int>();
        int strokes = 0, plain = 0;
        foreach (var (box, paper, _) in lines)
            foreach (int y in Scan(box))
            {
                int last = -1, here = 0;
                for (int x = 0; x < box.W; x++)
                {
                    if (!Shell(x)) continue;
                    int to = x;
                    while (to + 1 < box.W && Shell(to + 1)) to++;
                    int from = last + 1, wide = x - from, skip = wide > 8 ? 2 : wide > 4 ? 1 : 0;
                    if (here++ == 0) outer.Add(Mean(box.X + x - 3, box.X + x - 1, y));
                    else if (wide <= widest)
                    {
                        int color = Mean(box.X + from + skip, box.X + x - skip, y);
                        gaps.Add((color, strokes));
                        // Entre dois tracos de letra miuda o papel e tao estreito que a borda suave deles o tinge.
                        if (Backdrop.Alike(color, paper) || wide <= 4 && Between(color, paper, shell)) plain++;
                    }
                    strokes++;
                    last = x = to;
                }
                if (here > 0) outer.Add(Mean(box.X + last + 2, box.X + last + 4, y));

                bool Shell(int x) => Backdrop.Near(frame.Data, (y * frame.Width + box.X + x) * 4, shell);
            }
        // Entre os tracos ha papel: e letra comum.
        if (strokes < 12 || plain * 3 > gaps.Count) return -1;
        int most = 0, fill = -1;
        for (int i = 0; i < gaps.Count; i += 1 + gaps.Count / 100)
        {
            int one = gaps[i].Color, count = gaps.Count(other => Backdrop.Alike(one, other.Color));
            if (count > most) (most, fill) = (count, one);
        }
        if (fill < 0 || Backdrop.Alike(fill, shell)) return -1;
        int touched = 0, before = -1;
        foreach (var (color, after) in gaps)
        {
            if (!Backdrop.Alike(color, fill)) continue;
            touched += before == after - 1 ? 1 : 2;
            before = after;
        }
        return touched * 5 > strokes * 4 && outer.Count(rgb => !Backdrop.Alike(rgb, fill)) * 5 > outer.Count * 4 ? fill : -1;

        int Mean(int from, int to, int y)
        {
            int r = 0, g = 0, b = 0, n = Math.Max(1, to - from);
            for (int x = from; x < to; x++)
            {
                int i = (y * frame.Width + Math.Clamp(x, 0, frame.Width - 1)) * 4;
                (r, g, b) = (r + frame.Data[i + 2], g + frame.Data[i + 1], b + frame.Data[i]);
            }
            return r / n << 16 | g / n << 8 | b / n;
        }
    }

    /// <summary>Se a cor e so uma mistura das outras duas.</summary>
    private static bool Between(int rgb, int one, int two)
    {
        float along = 0, whole = 0;
        for (int shift = 0; shift <= 16; shift += 8)
        {
            int from = one >> shift & 255, way = (two >> shift & 255) - from;
            along += ((rgb >> shift & 255) - from) * way;
            whole += way * way;
        }
        float part = Math.Clamp(along / Math.Max(1, whole), 0, 1);
        int mixed = 0;
        for (int shift = 0; shift <= 16; shift += 8) mixed |= (int)((one >> shift & 255) + part * ((two >> shift & 255) - (one >> shift & 255)) + 0.5f) << shift;
        return Backdrop.Alike(rgb, mixed);
    }

    internal static int Plain(int back) => Luma(back) > 128 ? 0x101214 : 0xFFFFFF;

    internal static int Luma(int rgb) => ((rgb >> 16 & 255) * 77 + (rgb >> 8 & 255) * 150 + (rgb & 255) * 29) >> 8;

    /// <summary>As alturas que se le de uma linha: o miolo dela, onde passam as hastes das letras.</summary>
    private static IEnumerable<int> Scan(RectI line)
    {
        for (int i = 0; i < Math.Min(RowsPerLine, line.H); i++) yield return line.Y + (int)(line.H * (0.22f + 0.56f * i / RowsPerLine));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Far(PixelBuffer frame, int x, int y, int back, out bool lighter)
    {
        x = Math.Clamp(x, 0, frame.Width - 1);
        int i = (y * frame.Width + x) * 4;
        int b = frame.Data[i] - (back & 255), g = frame.Data[i + 1] - (back >> 8 & 255), r = frame.Data[i + 2] - (back >> 16 & 255);
        lighter = b * 29 + g * 150 + r * 77 > 0;
        return Math.Abs(b) + Math.Abs(g) + Math.Abs(r);
    }

    private readonly record struct Stroke(bool Lighter, int From, int To);

    /// <summary>Os pedacos seguidos de tinta numa altura: os mais claros que o papel a partir de <paramref name="light"/>, os mais escuros a partir de <paramref name="dark"/>.</summary>
    private static void Strokes(short[] far, int width, float light, float dark, List<Stroke> into)
    {
        into.Clear();
        int kind = 0, from = 0;
        for (int x = 0; x <= width; x++)
        {
            int now = x == width ? 0 : far[x] >= light ? 1 : -far[x] >= dark ? -1 : 0;
            if (now == kind) continue;
            if (kind != 0) into.Add(new(kind > 0, from, x));
            (kind, from) = (now, x);
        }
    }

    private sealed class Side
    {
        private readonly int[] _levels = new int[766];
        public int Total, Strong;
        /// <summary>Quantos tracos, quantos deles tem a outra tinta colada, e quantos a tem dos dois lados.</summary>
        public int Strokes, Beside, Inside;
        public int First = int.MaxValue;
        /// <summary>As cores dos pontos de tinta cheia.</summary>
        public readonly List<int> Solid = [];
        /// <summary>As dos outros pontos dos tracos.</summary>
        public readonly List<int> Rest = [];
        private int _color = -1;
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

        public float Share(int strokes) => strokes / (float)Math.Max(1, Strokes);

        public int Color => _color >= 0 ? _color : _color = Usual();

        /// <summary>
        /// A cor da tinta. Entre as letras de um titulo em cima de uma foto aparecem pontos claros dela, tao longe do papel quanto as letras:
        /// a media das duas coisas nao e a cor de nenhuma. Vale entao a cor mais comum. E o miolo das letras pode estar mais perto do papel que a
        /// borda delas, como o amarelo em cima do laranja: o que tem a mesma cor conta tambem.
        /// </summary>
        private int Usual()
        {
            int mean = Mean(Solid);
            if (Solid.TrueForAll(rgb => Backdrop.Alike(rgb, mean))) return mean;
            int most = 0, usual = mean, step = 1 + Solid.Count / 300;
            for (int i = 0; i < Solid.Count; i += step * 5)
            {
                int count = 0;
                for (int n = 0; n < Solid.Count; n += step) if (Backdrop.Alike(Solid[i], Solid[n])) count++;
                if (count > most) (most, usual) = (count, Solid[i]);
            }
            return Mean([.. Solid.Concat(Rest).Where(rgb => Backdrop.Alike(rgb, usual))]);
        }

        private static int Mean(List<int> colors)
        {
            long r = 0, g = 0, b = 0;
            foreach (int rgb in colors) (r, g, b) = (r + (rgb >> 16 & 255), g + (rgb >> 8 & 255), b + (rgb & 255));
            return (int)(r / colors.Count) << 16 | (int)(g / colors.Count) << 8 | (int)(b / colors.Count);
        }
    }

    /// <summary>
    /// O peso das letras, pela largura das hastes comparada com o tamanho delas. Texto corrido em negrito e raro, e um paragrafo
    /// comum desenhado em negrito cansa: ali so com certeza.
    /// </summary>
    internal static int Heft(float stem, bool prose) => stem <= 0 ? prose ? 400 : 600 : stem < (prose ? Sure : Medium) ? 400 : stem < Bold * 1.09f ? 600 : 700;

    // Ver --letras, nos testes. O negrito da Roboto e da Arial, o de quase toda pagina da internet, mede de 0,134 a 0,147.
    private const float Medium = 0.112f, Sure = 0.118f, Bold = 0.13f;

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

    /// <summary>
    /// Quanto os tracos deitados medem em partes das hastes: perto de 0,5 na letra de livro, com serifa, e de 0,7 para cima nas outras.
    /// 0 = a letra e pequena demais para dizer: o Windows arredonda os tracos deitados para pontos inteiros, e ate uns 21 px os de qualquer
    /// letra ficam com um so.
    /// </summary>
    private static float Thin(PixelBuffer frame, List<(RectI Box, int Back, string Text)> lines, int color, int lineHeight, float letter, float stem)
    {
        if (letter < 22 || stem <= 0) return 0;
        var strokes = new List<float>();
        foreach (var (box, paper, _) in lines)
        {
            int r = (color >> 16 & 255) - (paper >> 16 & 255), g = (color >> 8 & 255) - (paper >> 8 & 255), b = (color & 255) - (paper & 255);
            float length = r * r + g * g + b * b;
            if (length < 900) continue;
            for (int x = box.X; x < box.Right; x += Math.Max(1, box.W / 160))
            {
                float run = 0;
                for (int y = box.Y; y <= box.Bottom; y++)
                {
                    float cover = 0;
                    if (y < box.Bottom)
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
        if (strokes.Count < 12) return 0;
        strokes.Sort();
        return strokes[strokes.Count * 3 / 10] / (stem * letter);
    }

    /// <summary>Quanto o fundo liso continua para cada lado. Num balao, e o lugar que a traducao mais comprida pode usar.</summary>
    private static RectI Free(PixelBuffer frame, RectI area, RectI bounds, int back, int lineHeight)
    {
        int left = area.X, right = area.Right, top = area.Y, bottom = area.Bottom;
        int side = Math.Max(lineHeight * 3, area.W / 2), rise = Math.Max(4, lineHeight * 3 / 2);
        bool l = true, r = true, t = true, b = true;
        // Um titulo de uma linha cresce para o lado: a ponta de um texto la de baixo tira um pouco da altura, uma vez, e nao a largura.
        bool above = area.H < lineHeight * 3 / 2, below = above;
        var data = frame.Data;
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
            int high = top, low = bottom;
            for (int y = top; y < low; y += 3)
            {
                if (Paper((y * frame.Width + x) * 4)) continue;
                if (above && y < area.Y - 2) high = y + 3;
                else if (below && y > area.Bottom + 1) low = y - 2;
                else return false;
            }
            if (high != top) { top = Math.Min(high, area.Y); above = t = false; }
            if (low != bottom) { bottom = Math.Max(low, area.Bottom); below = b = false; }
            return true;
        }
        bool Level(int y)
        {
            for (int x = left; x < right; x += 3) if (!Paper((y * frame.Width + x) * 4)) return false;
            return true;
        }
        bool Paper(int i) => Math.Abs(data[i] - (back & 255)) + Math.Abs(data[i + 1] - (back >> 8 & 255)) + Math.Abs(data[i + 2] - (back >> 16 & 255)) <= 48;
    }
}
