using System.Numerics;

namespace TelaTradutor.Core.Layout;

/// <summary>
/// O fundo de um pedaco da tela sem as letras que estao nele: uma malha pequena de cores, que o desenho liga por igual.
/// E o que deixa a traducao no lugar do original parecer escrita na pagina: papel, balao, degrade ou foto continuam por
/// baixo dela. Duas malhas com as mesmas cores sao iguais: uma legenda que nao mudou nao e desenhada de novo.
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
    public int this[int column, int row] => _colors[row * Columns + column];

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
    public static Backdrop Behind(PixelBuffer frame, RectI box, int lineHeight, int ink = -1, int edge = -1)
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
                    int up = Math.Max(0, y - reach) * frame.Width, down = Math.Min(frame.Height - 1, y + reach) * frame.Width, row = y * frame.Width;
                    for (int x = left; x < right; x += skip)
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
        if (range.X > Even || range.Y > Even || range.Z > Even) return new Backdrop(columns, rows, colors);
        Array.Sort(colors);
        return Flat(colors[colors.Length / 2]);

        bool Near(int at, int rgb) => Math.Abs(data[at + 2] - (rgb >> 16 & 255)) + Math.Abs(data[at + 1] - (rgb >> 8 & 255)) + Math.Abs(data[at] - (rgb & 255)) < Apart;
        bool Differ(int a, int b) => Math.Abs(data[a] - data[b]) + Math.Abs(data[a + 1] - data[b + 1]) + Math.Abs(data[a + 2] - data[b + 2]) > Step;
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
        Span<float> line = stackalloc float[Columns * 3];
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
