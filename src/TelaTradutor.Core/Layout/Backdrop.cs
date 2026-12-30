using System.Numerics;

namespace TelaTradutor.Core.Layout;

/// <summary>
/// O fundo de um pedaco da tela sem as letras que estao nele: uma malha pequena de cores, que o desenho liga por igual.
/// E o que deixa a traducao no lugar do original parecer escrita na pagina: papel, balao, degrade ou foto continuam por
/// baixo dela. Um desenho que a malha nao segue fica inteiro, ponto por ponto, e so as letras sao pintadas por cima.
/// Duas malhas com as mesmas cores sao iguais: uma legenda que nao mudou nao e desenhada de novo.
/// </summary>
public sealed class Backdrop : IEquatable<Backdrop>
{
    public int Columns { get; }
    public int Rows { get; }
    private readonly int[] _colors;
    private readonly int _hash;

    private Backdrop(int columns, int rows, int[] colors)
    {
        (Columns, Rows, _colors) = (columns, rows, colors);
        var hash = new HashCode();
        hash.Add(columns);
        foreach (int color in colors) hash.Add(color);
        _hash = hash.ToHashCode();
    }

    public static Backdrop Flat(int rgb) => new(1, 1, [rgb]);
    public bool IsFlat => _colors.Length == 1;
    /// <summary>A cor de um no da malha.</summary>
    public int this[int column, int row] => _colors[row * Columns + column] & 0xFFFFFF;

    /// <summary>Marca, na cor, o ponto que e o da propria tela.</summary>
    private const int Own = 1 << 24;
    /// <summary>Um no para cada ponto da tela, em vez de uma malha.</summary>
    public bool IsDrawing { get; private init; }
    /// <summary>Num desenho, se o ponto ja esta assim na tela.</summary>
    public bool Shows(int i) => (_colors[i] & Own) != 0;

    /// <summary>Diferenca por canal que o olho nao ve num fundo liso: vira uma cor so.</summary>
    private const int Even = 3;
    /// <summary>Na soma dos tres canais: mais perto que isto da cor das letras, o ponto e letra; mais longe que Step de quem esta ao lado, tambem.</summary>
    private const int Apart = 66, Step = 40;

    /// <summary>
    /// O que ha atras do texto em <paramref name="box"/>. Conta como fundo o ponto que combina com os que estao a uma haste de
    /// letra dele, para os quatro lados: letra e fina, papel e desenho nao. Onde so ha letras, a cor vem dos lugares em volta.
    /// </summary>
    /// <param name="ink">A cor das letras, que nunca e fundo (-1 = nao se sabe).</param>
    /// <param name="edge">A cor do contorno delas (-1 = nao tem).</param>
    /// <param name="paper">So o papel deste balao conta: o contorno dele e o desenho em volta ficam de fora.</param>
    public static Backdrop Behind(PixelBuffer frame, RectI box, int lineHeight, int ink = -1, int edge = -1, Balloon? paper = null)
    {
        box = box.Intersect(frame.Bounds);
        if (box.IsEmpty) return Flat(0);
        float cell = Math.Clamp(lineHeight * 0.25f, 6, 14);
        int columns = Math.Clamp((int)MathF.Round(box.W / cell), 1, 63) + 1, rows = Math.Clamp((int)MathF.Round(box.H / cell), 1, 47) + 1;
        float stepX = (float)box.W / (columns - 1), stepY = (float)box.H / (rows - 1);
        int reach = Math.Max(2, (int)MathF.Ceiling(lineHeight * 0.1f)), skip = Math.Max(1, (int)(Math.Min(stepX, stepY) / 6));
        var data = frame.Data;
        // Cor de cada no, com uma borda em volta que repete a de dentro, e quanto se confia nela (0 = so ha letra ali).
        int wide = columns + 2;
        var seen = new Vector4[wide * (rows + 2)];
        Vector4 sum = default;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                // So dentro da caixa: logo fora dela pode acabar o botao, ou o balao.
                int left = Math.Max(box.X, (int)(box.X + (c - 0.5f) * stepX)), right = Math.Min(box.Right, (int)(box.X + (c + 0.5f) * stepX) + 1);
                int top = Math.Max(box.Y, (int)(box.Y + (r - 0.5f) * stepY)), bottom = Math.Min(box.Bottom, (int)(box.Y + (r + 0.5f) * stepY) + 1);
                int red = 0, green = 0, blue = 0, hits = 0, all = 0;
                for (int y = top; y < bottom; y += skip)
                {
                    int from = left, to = right;
                    if (paper != null)
                    {
                        if (paper.Span(y, y + 1) is not { } span) continue;
                        (from, to) = (Math.Max(left, span.Left + 1), Math.Min(right, span.Right - 1));
                    }
                    int up = Math.Max(0, y - reach) * frame.Width, down = Math.Min(frame.Height - 1, y + reach) * frame.Width, row = y * frame.Width;
                    for (int x = from; x < to; x += skip)
                    {
                        all++;
                        int at = (row + x) * 4;
                        if (ink >= 0 && Near(at, ink) || edge >= 0 && Near(at, edge)) continue;
                        if (Differ(at, (row + Math.Max(0, x - reach)) * 4) || Differ(at, (row + Math.Min(frame.Width - 1, x + reach)) * 4) || Differ(at, (up + x) * 4) || Differ(at, (down + x) * 4)) continue;
                        (red, green, blue, hits) = (red + data[at + 2], green + data[at + 1], blue + data[at], hits + 1);
                    }
                }
                if (hits * 12 < all || hits == 0) continue;
                var color = new Vector4(red, green, blue, 0) / hits;
                sum += color + new Vector4(0, 0, 0, 1);
                seen[(r + 1) * wide + c + 1] = color with { W = 12f * hits / all };
            }
        // Nada alem de letras e de desenho miudo: o tom do meio da volta da caixa.
        if (sum.W == 0) return Flat(Around(frame, box));

        // Cada no fica entre o que se viu nele e a media dos vizinhos; sem ter visto nada, so a media. Do comeco ao fim e de volta, ate assentar.
        var nodes = new Vector4[seen.Length];
        var middle = sum / sum.W;
        for (int i = 0; i < seen.Length; i++) nodes[i] = seen[i].W > 0 ? seen[i] : middle;
        for (int turn = 0; turn < 48; turn++)
        {
            float moved = 0;
            for (int step = 0; step < rows * columns; step++)
            {
                int i = turn % 2 == 0 ? step : rows * columns - 1 - step, r = i / columns + 1, c = i % columns + 1;
                int at = r * wide + c;
                Vector4 near = default;
                float count = 0;
                if (r > 1) { near += nodes[at - wide]; count++; }
                if (r < rows) { near += nodes[at + wide]; count++; }
                if (c > 1) { near += nodes[at - 1]; count++; }
                if (c < columns) { near += nodes[at + 1]; count++; }
                float trust = seen[at].W;
                var next = (near + seen[at] * trust) / (count + trust);
                // Um passo a mais na mesma direcao: chega ao lugar em muito menos voltas.
                if (trust == 0) next += (next - nodes[at]) * 0.6f;
                var change = Vector4.Abs(next - nodes[at]);
                moved = Math.Max(moved, Math.Max(change.X, Math.Max(change.Y, change.Z)));
                nodes[at] = next;
            }
            if (moved < 0.25f) break;
        }

        var colors = new int[columns * rows];
        var low = new Vector4(255);
        var high = Vector4.Zero;
        for (int i = 0; i < colors.Length; i++)
        {
            var color = Vector4.Clamp(nodes[(i / columns + 1) * wide + i % columns + 1], Vector4.Zero, new Vector4(255));
            (low, high) = (Vector4.Min(low, color), Vector4.Max(high, color));
            colors[i] = (int)(color.X + 0.5f) << 16 | (int)(color.Y + 0.5f) << 8 | (int)(color.Z + 0.5f);
        }
        var range = high - low;
        if (range.X > Even || range.Y > Even || range.Z > Even)
        {
            var mesh = new Backdrop(columns, rows, colors);
            return ink < 0 || paper != null ? mesh : Drawing(frame, box, lineHeight, ink, edge, mesh) ?? mesh;
        }
        Array.Sort(colors);
        return Flat(colors[colors.Length / 2]);

        bool Near(int at, int rgb) => Backdrop.Near(data, at, rgb);
        bool Differ(int a, int b) => Backdrop.Differ(data, a, b);
    }

    private static bool Near(byte[] data, int at, int rgb) => Math.Abs(data[at + 2] - (rgb >> 16 & 255)) + Math.Abs(data[at + 1] - (rgb >> 8 & 255)) + Math.Abs(data[at] - (rgb & 255)) < Apart;
    private static bool Differ(byte[] data, int a, int b) => Math.Abs(data[a] - data[b]) + Math.Abs(data[a + 1] - data[b + 1]) + Math.Abs(data[a + 2] - data[b + 2]) > Step;

    /// <summary>
    /// O fundo quando o texto esta por cima de um desenho com contornos (o sol atras de um titulo, a cena de um jogo): os pontos
    /// da propria tela, e nas letras as cores que estao em volta delas. Nulo se a malha ja mostra o que ha ali, ou se nao da
    /// para separar as letras do desenho.
    /// </summary>
    private static Backdrop? Drawing(PixelBuffer frame, RectI box, int lineHeight, int ink, int edge, Backdrop mesh)
    {
        int w = box.W, h = box.H, count = w * h;
        if (w < 8 || h < 8 || count > 400_000) return null;
        var data = frame.Data;

        // A que distancia de uma letra esta cada ponto. Letra e o que tem a cor delas, ou do contorno, e o que e fino como elas com o
        // mesmo fundo dos dois lados (uma palavra de outra cor no meio da frase) ou escuro entre uma letra e o fundo: a sombra dela.
        var far = new byte[count];
        Span<int> reaches = [Math.Max(1, (int)(lineHeight * 0.07f)), Math.Max(2, (int)(lineHeight * 0.11f)), Math.Max(3, (int)MathF.Ceiling(lineHeight * 0.16f))];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int fx = box.X + x, fy = box.Y + y, at = (fy * frame.Width + fx) * 4;
                bool letter = Letter(at);
                for (int k = 0; k < reaches.Length && !letter; k++)
                {
                    int reach = reaches[k];
                    letter = fx >= reach && fx + reach < frame.Width && Alone(at, reach * 4) || fy >= reach && fy + reach < frame.Height && Alone(at, reach * frame.Width * 4);
                }
                far[y * w + x] = letter ? (byte)0 : (byte)255;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, near = far[i];
                if (near == 0) continue;
                if (x > 0) near = Math.Min(near, far[i - 1] + 1);
                if (y > 0) near = Math.Min(near, Math.Min(far[i - w], Math.Min(x > 0 ? far[i - w - 1] : 255, x < w - 1 ? far[i - w + 1] : 255)) + 1);
                far[i] = (byte)near;
            }
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x, near = far[i];
                if (near == 0) continue;
                if (x < w - 1) near = Math.Min(near, far[i + 1] + 1);
                if (y < h - 1) near = Math.Min(near, Math.Min(far[i + w], Math.Min(x > 0 ? far[i + w - 1] : 255, x < w - 1 ? far[i + w + 1] : 255)) + 1);
                far[i] = (byte)near;
            }

        // A borda suave e a sombra das letras tambem saem: o alcance cresce enquanto o tom em volta delas muda quase sempre para o mesmo lado.
        int around = Math.Max(2, (int)(lineHeight * 0.05f)), most = Math.Max(6, (int)(lineHeight * 0.2f));
        while (Shadow(around, around + 1) || Shadow(around, most)) if (++around > most) return null;

        // Pedacos fechados pelas letras, como o meio de um "o" ou o de uma letra de duas cores.
        var kept = new bool[count];
        for (int i = 0; i < count; i++) kept[i] = far[i] > around;
        var seen = new bool[count];
        var piece = new List<int>();
        for (int start = 0; start < count; start++)
        {
            if (!kept[start] || seen[start]) continue;
            piece.Clear();
            piece.Add(start);
            seen[start] = true;
            bool open = false;
            for (int n = 0; n < piece.Count; n++)
            {
                int i = piece[n], x = i % w;
                open |= x == 0 || x == w - 1 || i < w || i >= count - w;
                if (x > 0) Visit(i - 1);
                if (x < w - 1) Visit(i + 1);
                if (i >= w) Visit(i - w);
                if (i < count - w) Visit(i + w);
            }
            if (!open && piece.Count < lineHeight * lineHeight) foreach (int i in piece) kept[i] = false;
        }

        // So vale a pena se ha desenho que a malha nao mostra, e se sobra desenho entre as letras.
        var colors = new int[count];
        mesh.Fill(colors, w, h);
        int left = 0, odd = 0;
        var points = new Vector4[count];
        for (int i = 0; i < count; i++)
        {
            if (!kept[i]) continue;
            int at = ((box.Y + i / w) * frame.Width + box.X + i % w) * 4;
            left++;
            if (Math.Abs(data[at + 2] - (colors[i] >> 16 & 255)) + Math.Abs(data[at + 1] - (colors[i] >> 8 & 255)) + Math.Abs(data[at] - (colors[i] & 255)) > Step) odd++;
            points[i] = new Vector4(data[at + 2], data[at + 1], data[at], 1);
        }
        if (odd < count / 250 || left < count / 7) return null;
        Spread(points, w, h);
        for (int i = 0; i < count; i++)
        {
            var color = points[i] + new Vector4(0.5f);
            colors[i] = (int)color.X << 16 | (int)color.Y << 8 | (int)color.Z | (kept[i] ? Own : 0);
        }
        return new Backdrop(w, h, colors) { IsDrawing = true };

        bool Letter(int at) => Near(data, at, ink) || edge >= 0 && Near(data, at, edge);
        bool Alone(int at, int away)
        {
            if (!Differ(data, at, at - away) || !Differ(data, at, at + away)) return false;
            bool before = Letter(at - away), after = Letter(at + away);
            if (before == after) return !before && !Differ(data, at - away, at + away);
            // Uma sombra escurece as tres cores; o azul do ceu ao lado de um sol amarelo, nao.
            int open = before ? at + away : at - away;
            return data[at] <= data[open] + 4 && data[at + 1] <= data[open + 1] + 4 && data[at + 2] <= data[open + 2] + 4;
        }
        void Visit(int i)
        {
            if (!kept[i] || seen[i]) return;
            seen[i] = true;
            piece.Add(i);
        }
        bool Shadow(int reach, int away)
        {
            int found = 0, darker = 0, lighter = 0, from = reach + 1, to = from + away;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (far[i] != from) continue;
                    if (x >= away && far[i - away] == to) Add(x - away, y);
                    if (x + away < w && far[i + away] == to) Add(x + away, y);
                    if (y >= away && far[i - away * w] == to) Add(x, y - away);
                    if (y + away < h && far[i + away * w] == to) Add(x, y + away);

                    void Add(int ox, int oy)
                    {
                        int change = frame.Luma(box.X + x, box.Y + y) - frame.Luma(box.X + ox, box.Y + oy);
                        found++;
                        if (change < -5) darker++;
                        if (change > 5) lighter++;
                    }
                }
            return found >= 30 && Math.Abs(darker - lighter) * 4 > found;
        }
    }

    /// <summary>Preenche os pontos sem cor (W = 0) com as cores mais perto deles: junta de dois em dois ate todos terem uma, e volta.</summary>
    private static void Spread(Vector4[] points, int w, int h)
    {
        var levels = new List<(Vector4[] Points, int W, int H)> { (points, w, h) };
        for (bool holes = true; holes && (w > 1 || h > 1);)
        {
            var (from, wide, tall) = levels[^1];
            (w, h) = ((wide + 1) / 2, (tall + 1) / 2);
            var next = new Vector4[w * h];
            for (int y = 0; y < tall; y++)
                for (int x = 0; x < wide; x++) next[y / 2 * w + x / 2] += from[y * wide + x];
            holes = false;
            foreach (ref var point in next.AsSpan())
            {
                if (point.W > 1) point /= point.W;
                holes |= point.W < 1;
            }
            levels.Add((next, w, h));
        }
        foreach (ref var point in levels[^1].Points.AsSpan()) if (point.W > 0) point /= point.W;
        for (int k = levels.Count - 2; k >= 0; k--)
        {
            var (into, wide, tall) = levels[k];
            var (from, fw, fh) = levels[k + 1];
            for (int y = 0; y < tall; y++)
            {
                float v = Math.Clamp((y + 0.5f) / 2 - 0.5f, 0, fh - 1);
                int up = (int)v, down = Math.Min(fh - 1, up + 1);
                v -= up;
                for (int x = 0; x < wide; x++)
                {
                    ref var point = ref into[y * wide + x];
                    if (point.W >= 1) continue;
                    float u = Math.Clamp((x + 0.5f) / 2 - 0.5f, 0, fw - 1);
                    int near = (int)u, next = Math.Min(fw - 1, near + 1);
                    u -= near;
                    var filled = Vector4.Lerp(Vector4.Lerp(from[up * fw + near], from[up * fw + next], u), Vector4.Lerp(from[down * fw + near], from[down * fw + next], u), v);
                    point += filled * (1 - point.W);
                }
            }
        }
    }

    /// <summary>A cor do meio (pela luz) da volta de um retangulo: quase toda ela e papel.</summary>
    internal static int Around(PixelBuffer frame, RectI r)
    {
        int step = Math.Max(1, (r.W + r.H) / 100), count = 0;
        Span<int> found = stackalloc int[512];
        Span<byte> luma = stackalloc byte[512];
        void Add(Span<int> found, Span<byte> luma, int x, int y)
        {
            if (count == found.Length) return;
            int i = (y * frame.Width + x) * 4;
            luma[count] = (byte)frame.Luma(x, y);
            found[count++] = frame.Data[i + 2] << 16 | frame.Data[i + 1] << 8 | frame.Data[i];
        }
        for (int x = r.X; x < r.Right; x += step) { Add(found, luma, x, r.Y); Add(found, luma, x, r.Bottom - 1); }
        for (int y = r.Y; y < r.Bottom; y += step) { Add(found, luma, r.X, y); Add(found, luma, r.Right - 1, y); }
        luma[..count].Sort(found[..count]);
        return found[count / 2];
    }

    /// <summary>Pinta a malha num retangulo inteiro, 0x00RRGGBB.</summary>
    public void Fill(Span<int> pixels, int width, int height)
    {
        if (IsFlat)
        {
            pixels[..(width * height)].Fill(_colors[0]);
            return;
        }
        if (IsDrawing && width == Columns && height == Rows)
        {
            for (int i = 0; i < _colors.Length; i++) pixels[i] = _colors[i] & 0xFFFFFF;
            return;
        }
        Span<float> line = Columns < 100 ? stackalloc float[Columns * 3] : new float[Columns * 3];
        for (int y = 0; y < height; y++)
        {
            float v = height == 1 ? 0 : (float)y / (height - 1) * (Rows - 1);
            int row = Math.Min((int)v, Rows - 2);
            v -= row;
            for (int c = 0; c < Columns; c++)
            {
                int above = _colors[row * Columns + c], under = _colors[(row + 1) * Columns + c];
                for (int k = 0, shift = 16; k < 3; k++, shift -= 8)
                {
                    int a = above >> shift & 255, b = under >> shift & 255;
                    line[c * 3 + k] = a + (b - a) * v + 0.5f;
                }
            }
            var target = pixels.Slice(y * width, width);
            float scale = width == 1 ? 0 : (float)(Columns - 1) / (width - 1);
            for (int x = 0; x < width; x++)
            {
                float u = x * scale;
                int c = Math.Min((int)u, Columns - 2);
                u -= c;
                c *= 3;
                int r = (int)(line[c] + (line[c + 3] - line[c]) * u), g = (int)(line[c + 1] + (line[c + 4] - line[c + 1]) * u), b = (int)(line[c + 2] + (line[c + 5] - line[c + 2]) * u);
                target[x] = r << 16 | g << 8 | b;
            }
        }
    }

    public bool Equals(Backdrop? other) => ReferenceEquals(this, other) || other != null && _hash == other._hash && Columns == other.Columns && _colors.AsSpan().SequenceEqual(other._colors);
    public override bool Equals(object? obj) => Equals(obj as Backdrop);
    public override int GetHashCode() => _hash;
}
