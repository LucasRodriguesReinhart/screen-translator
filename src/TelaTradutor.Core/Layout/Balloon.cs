namespace TelaTradutor.Core.Layout;

/// <summary>
/// Um balao, um quadro de texto, uma placa: papel liso com um fim. A cada <see cref="Step"/> pontos desde <see cref="Top"/>, de onde a
/// onde ele vai em volta do texto.
/// </summary>
/// <param name="fill">Quanto do retangulo em volta ele ocupa (1 = e um retangulo).</param>
public sealed class Balloon(int top, int step, float fill, int[] spans)
{
    public int Top => top;
    public int Step => step;
    public float Fill => fill;
    public int Rows => spans.Length / 2;
    public int Bottom => top + Rows * step;
    /// <summary>Redondo, ou de outro jeito que nao um retangulo: e assim que os quadrinhos mostram quem fala.</summary>
    public bool Round => fill < .88f;

    /// <summary>O mesmo balao, "down" pontos mais embaixo: a pagina rolou.</summary>
    public Balloon Moved(int down) => new(top + down, step, fill, spans);

    /// <summary>De onde a onde da para escrever entre estas duas alturas; null fora dele.</summary>
    public (int Left, int Right)? Span(int from, int to)
    {
        if (from < top || to > Bottom || to <= from) return null;
        int left = int.MinValue, right = int.MaxValue;
        for (int row = (from - top) / step; row <= (to - 1 - top) / step; row++) (left, right) = (Math.Max(left, spans[row * 2]), Math.Min(right, spans[row * 2 + 1]));
        return left < right ? (left, right) : null;
    }

    // Um quadradinho liso tem no maximo esta diferenca de luz dentro dele; de um para o vizinho, a cor muda no maximo "Slope"; e do papel
    // junto do texto, no maximo "Drift" (um balao em degrade).
    private const int Flat = 44, Slope = 16, Drift = 96;

    private struct Cell { public byte R, G, B, State; } // State: 0 = nao olhado, 1 = liso, 2 = parede

    private sealed class Grid
    {
        private readonly PixelBuffer _image;
        public readonly int Step, Columns, Rows;
        public readonly Cell[] Cells;
        /// <summary>De que linha de texto e o quadradinho (-1 = nenhuma), e de que balao (-1 = nenhum).</summary>
        public readonly short[] Text, Owner;

        public Grid(PixelBuffer image, int step)
        {
            (_image, Step, Columns, Rows) = (image, step, (image.Width + step - 1) / step, (image.Height + step - 1) / step);
            Cells = new Cell[Columns * Rows];
            Text = new short[Cells.Length];
            Owner = new short[Cells.Length];
            Text.AsSpan().Fill(-1);
            Owner.AsSpan().Fill(-1);
        }

        public ref readonly Cell At(int c, int r)
        {
            ref var cell = ref Cells[r * Columns + c];
            if (cell.State != 0) return ref cell;
            int right = Math.Min((c + 1) * Step, _image.Width), bottom = Math.Min((r + 1) * Step, _image.Height), n = 0, low = 255, high = 0, red = 0, green = 0, blue = 0;
            for (int y = r * Step; y < bottom; y++)
            {
                var line = _image.Data.AsSpan((y * _image.Width + c * Step) * 4, (right - c * Step) * 4);
                for (int i = 0; i < line.Length; i += 4)
                {
                    int light = (line[i + 2] * 77 + line[i + 1] * 150 + line[i] * 29) >> 8;
                    (low, high) = (Math.Min(low, light), Math.Max(high, light));
                    red += line[i + 2];
                    green += line[i + 1];
                    blue += line[i];
                    n++;
                }
            }
            cell = new() { R = (byte)(red / n), G = (byte)(green / n), B = (byte)(blue / n), State = (byte)(high - low <= Flat ? 1 : 2) };
            return ref cell;
        }
    }

    private static int Apart(in Cell a, in Cell b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    /// <summary>
    /// O balao em que cada linha esta (null = nenhum). Enche o fundo liso a partir da volta de cada linha de texto, como tinta num
    /// desenho: num balao ela para no contorno, e o que ficou cheio e o balao, com a forma dele. Numa pagina lisa ela chega na beira da
    /// tela, e ali nao ha balao nenhum. As mesmas contas do app de celular (android/motor/balao.cpp), que ainda
    /// nao separam a barra que corta um balao.
    /// </summary>
    public static Balloon?[] Find(PixelBuffer image, IReadOnlyList<RectI> lines)
    {
        const int Later = -2;
        var result = new Balloon?[lines.Count];
        if (lines.Count == 0 || image.Width < 16 || image.Height < 16) return result;
        var grid = new Grid(image, Math.Clamp(lines.Select(l => l.H).Order().ElementAt(lines.Count / 2) / 9, 2, 6));
        int columns = grid.Columns, rows = grid.Rows, s = grid.Step;
        RectI Cut(RectI box)
        {
            var b = box.Intersect(image.Bounds);
            return b.IsEmpty ? default : new(b.X / s, b.Y / s, (b.Right - 1) / s - b.X / s + 1, (b.Bottom - 1) / s - b.Y / s + 1);
        }
        for (int i = 0; i < lines.Count; i++)
        {
            var b = Cut(lines[i]);
            for (int r = b.Y; r < b.Bottom; r++) grid.Text.AsSpan(r * columns + b.X, b.W).Fill((short)i);
        }
        // O que ja se encheu; sem fim (null), continua marcado: as outras linhas da mesma pagina nao precisam encher tudo de novo.
        var found = new List<Balloon?>();
        var papers = new List<Cell>();
        var of = new int[lines.Count];
        var queue = new List<(int C, int R)>();
        var ring = new List<(int C, int R)>();
        var smooth = new List<(int Light, Cell Cell)>();
        of.AsSpan().Fill(Later);
        // Primeiro os textos em papel todo liso. Os que estao em cima de um desenho enchem o desenho, ate a borda macia dos baloes.
        for (int turn = 0; turn < lines.Count * 2; turn++)
        {
            int i = turn % lines.Count;
            if (of[i] != Later) continue;
            var b = Cut(lines[i]);
            if (b.IsEmpty) { of[i] = -1; continue; }
            // A volta da linha: um quadradinho para fora, sem contar os de outra linha.
            ring.Clear();
            void Seat(int c, int r) { if (c >= 0 && r >= 0 && c < columns && r < rows && grid.Text[r * columns + c] < 0) ring.Add((c, r)); }
            for (int c = b.X - 1; c <= b.Right; c++) { Seat(c, b.Y - 1); Seat(c, b.Bottom); }
            for (int r = b.Y; r < b.Bottom; r++) { Seat(b.X - 1, r); Seat(b.Right, r); }
            // O papel e a cor do meio, pela luz, dos quadradinhos lisos dela.
            smooth.Clear();
            int known = 0, old = -1;
            foreach (var (c, r) in ring)
            {
                var cell = grid.At(c, r);
                if (cell.State == 1) smooth.Add((cell.R * 77 + cell.G * 150 + cell.B * 29, cell));
                if (grid.Owner[r * columns + c] is >= 0 and var o) (known, old) = (known + 1, o);
            }
            if (known * 2 > ring.Count) { of[i] = old; continue; }
            if (turn < lines.Count && smooth.Count * 20 < ring.Count * 19) continue;
            of[i] = -1;
            if (ring.Count == 0 || smooth.Count * 5 < ring.Count * 3) continue;
            smooth.Sort((x, y) => x.Light.CompareTo(y.Light));
            var paper = smooth[smooth.Count / 2].Cell;
            var line = lines[i];
            int wide = Math.Max(line.H * 18, line.W), high = line.H * 18;
            var window = Cut(new(line.X - wide, line.Y - high, line.W + 2 * wide, line.H + 2 * high));
            // Um balao em degrade pede folga na cor; se com ela a tinta escapa pela borda macia dele, tenta de novo com menos. Com quase
            // nenhuma, um pedaco liso de foto tambem para em algum lugar: ai so vale se tiver a forma de um balao.
            Balloon? balloon = null;
            queue.Clear();
            for (int attempt = 0; attempt < 3 && balloon == null; attempt++)
            {
                foreach (var (c, r) in queue) grid.Owner[r * columns + c] = -1;
                queue.Clear();
                balloon = Pour(grid, ring, paper, line, window, (short)found.Count, Slope >> attempt, Drift >> attempt, attempt == 2, found, papers, queue);
            }
            of[i] = found.Count;
            found.Add(balloon);
            papers.Add(paper);
        }
        for (int i = 0; i < lines.Count; i++)
        {
            // Um que mal cabe a linha nao e um balao, e o vao entre as letras.
            int middle = lines[i].CenterY, slack = lines[i].H / 3;
            bool Holds(Balloon balloon) => balloon.Span(middle, middle + 1) is { } span && span.Left <= lines[i].X + slack && span.Right >= lines[i].Right - slack;
            if (of[i] >= 0 && found[of[i]] is { } own)
            {
                if (Holds(own)) result[i] = own;
                continue;
            }
            // Um balao cortado pela barra do site: em volta da linha de cima ha mais barra que papel, e so as outras linhas o acharam. Vale se o
            // que se ve dos dois lados dela e o papel dele.
            for (int k = 0; k < found.Count && result[i] == null; k++)
                if (found[k] is { } other && other.Top <= lines[i].Y + slack && other.Bottom >= lines[i].Bottom - slack && Holds(other) && Beside(grid, Cut(lines[i]), papers[k])) result[i] = other;
        }
        return result;
    }

    /// <summary>Se este papel esta dos dois lados da linha, de cima a baixo.</summary>
    private static bool Beside(Grid grid, RectI line, in Cell paper)
    {
        if (line.X == 0 || line.Right >= grid.Columns) return false;
        int seen = 0;
        for (int r = line.Y; r < line.Bottom; r++)
            for (int side = 0; side < 2; side++)
                if (grid.At(side == 0 ? line.X - 1 : line.Right, r) is { State: 1 } cell && Apart(cell, paper) <= 24) seen++;
        return seen * 5 >= line.H * 2 * 4;
    }

    /// <summary>Enche a partir de <paramref name="ring"/>. null se o papel nao tem um fim; a fila fica com tudo o que encheu.</summary>
    private static Balloon? Pour(Grid grid, List<(int C, int R)> ring, in Cell paper, RectI line, RectI window, short me, int slope, int drift, bool shapely, List<Balloon?> all, List<Cell> papers, List<(int C, int R)> queue)
    {
        int columns = grid.Columns, rows = grid.Rows, s = grid.Step;
        foreach (var (c, r) in ring)
        {
            ref readonly var cell = ref grid.At(c, r);
            if (cell.State != 1 || grid.Owner[r * columns + c] >= 0 || Apart(cell, paper) > 24) continue;
            grid.Owner[r * columns + c] = me;
            queue.Add((c, r));
        }
        bool left = false, right = false, top = false, bottom = false, crossed = false;
        for (int next = 0; next < queue.Count; next++)
        {
            var (c, r) = queue[next];
            left |= c == 0;
            right |= c == columns - 1;
            top |= r == 0;
            bottom |= r == rows - 1;
            if (left && right || top && bottom || c == window.X && c > 0 || c == window.Right - 1 && c < columns - 1 || r == window.Y && r > 0 || r == window.Bottom - 1 && r < rows - 1) return null;
            bool written = grid.Text[r * columns + c] >= 0;
            var here = grid.At(c, r);
            for (int d = 0; d < 4; d++)
            {
                int x = c + (d == 0 ? 1 : d == 1 ? -1 : 0), y = r + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (x < 0 || y < 0 || x >= columns || y >= rows) continue;
                int at = y * columns + x;
                if (grid.Owner[at] is >= 0 and var o)
                {
                    // Uma barra que corta o balao no meio das letras: a tinta dela passa por dentro das letras em que encosta, que nao sao dela, e
                    // a tinta das letras pode ter a cor dela. Numa foto acontece igual, e ai so vale com a forma de um balao, e com papel em volta das letras.
                    bool bar = o != me && all[o] == null && Apart(papers[o], paper) > 40;
                    if (bar && grid.Text[at] >= 0)
                    {
                        shapely = crossed = true;
                        grid.Owner[at] = me;
                        queue.Add((x, y));
                        continue;
                    }
                    // Encostou no papel sem fim que outra linha ja encheu ate a beira: e o mesmo.
                    if (o != me && all[o] == null && grid.Cells[at].State == 1 && Apart(grid.Cells[at], here) <= slope)
                    {
                        if (!bar || !written) return null;
                        shapely = crossed = true;
                    }
                    continue;
                }
                // As letras nao param a tinta: o papel continua do outro lado delas.
                if (grid.Text[at] < 0)
                {
                    ref readonly var cell = ref grid.At(x, y);
                    if (cell.State != 1 || Apart(cell, paper) > drift || (written ? Apart(cell, paper) > 40 : Apart(cell, here) > slope)) continue;
                }
                grid.Owner[at] = me;
                queue.Add((x, y));
            }
        }
        if (queue.Count == 0 || crossed && queue.Count(q => grid.Text[q.R * columns + q.C] < 0) * 4 < queue.Count) return null;
        int from = rows, to = -1, first = columns, last = -1;
        foreach (var (c, r) in queue) (from, to, first, last) = (Math.Min(from, r), Math.Max(to, r), Math.Min(first, c), Math.Max(last, c));
        // Em cada altura, de onde a onde vai o papel em volta do meio do texto. Uma letra que o leitor nao viu nao o interrompe.
        int middle = Math.Clamp(line.CenterX / s, first, last), gap = Math.Max(2, line.H * 9 / 10 / s);
        var spans = new int[(to - from + 1) * 2];
        long inside = 0, area = 0;
        int widest = 1;
        for (int r = from; r <= to; r++)
        {
            bool Mine(int c) => grid.Owner[r * columns + c] == me;
            int l = middle + 1, e = middle;
            for (int c = middle, hole = 0; c >= first && hole <= gap; c--) { if (Mine(c)) (l, hole) = (c, 0); else hole++; }
            for (int c = middle, hole = 0; c <= last && hole <= gap; c++) { if (Mine(c)) (e, hole, l) = (c, 0, Math.Min(l, c)); else hole++; }
            for (int c = l; c <= e; c++) if (Mine(c)) inside++;
            int width = Math.Max(0, e - l + 1);
            widest = Math.Max(widest, width);
            area += width;
            (spans[(r - from) * 2], spans[(r - from) * 2 + 1]) = (l * s, (l + width) * s);
        }
        float full = area / ((float)widest * (to - from + 1));
        // A tinta que foi longe por um caminho torto e do desenho, e nao de um balao.
        return inside * 4 >= queue.Count * 3L && full > .4f && (!shapely || Swells(spans, 0) && Swells(spans, 1) && Leaves(grid, spans, from, paper)) ? new(from * s, s, full, spans) : null;
    }

    /// <summary>Se passando da borda o que ha e mesmo outra coisa, e nao o mesmo desenho um pouco mais claro ou mais escuro.</summary>
    private static bool Leaves(Grid grid, int[] spans, int from, in Cell paper)
    {
        int s = grid.Step, away = 24 / s + 1, asked = 0, other = 0;
        for (int i = 0; i < spans.Length; i++)
        {
            int c = spans[i] / s + (i % 2 == 0 ? -away : away - 1), row = i & ~1;
            if (spans[row] >= spans[row + 1] || c < 0 || c >= grid.Columns) continue;
            asked++;
            if (Apart(grid.At(c, from + i / 2), paper) > 40) other++;
        }
        return other * 5 >= asked * 4;
    }

    /// <summary>Se este lado (0 = esquerdo, 1 = direito) abre uma vez e fecha uma vez, como o de um balao; o de uma mancha vai e volta.</summary>
    private static bool Swells(int[] spans, int side)
    {
        int low = int.MaxValue, high = int.MinValue, path = 0;
        for (int i = side; i < spans.Length; i += 2)
        {
            (low, high) = (Math.Min(low, spans[i]), Math.Max(high, spans[i]));
            if (i >= 2) path += Math.Abs(spans[i] - spans[i - 2]);
        }
        return path <= (high - low) * 2.5f + 12;
    }
}
