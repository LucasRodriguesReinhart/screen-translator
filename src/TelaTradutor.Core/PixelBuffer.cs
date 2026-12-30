namespace TelaTradutor.Core;

/// <summary>Imagem BGRA de 32 bits, sem padding (stride = Width * 4).</summary>
public sealed class PixelBuffer
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Data { get; }

    public PixelBuffer(int width, int height, byte[]? data = null)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("Dimensoes invalidas.");
        Width = width;
        Height = height;
        Data = data ?? new byte[checked(width * height * 4)];
        if (Data.Length < width * height * 4) throw new ArgumentException("Buffer menor que a imagem.");
    }

    public RectI Bounds => new(0, 0, Width, Height);

    public PixelBuffer Crop(RectI r)
    {
        r = r.Intersect(Bounds);
        if (r.IsEmpty) throw new ArgumentException("Recorte vazio.");
        var dst = new PixelBuffer(r.W, r.H);
        for (int y = 0; y < r.H; y++)
            Buffer.BlockCopy(Data, ((r.Y + y) * Width + r.X) * 4, dst.Data, y * r.W * 4, r.W * 4);
        return dst;
    }

    /// <summary>
    /// Um pedaco inclinado da imagem, posto reto. "boxes" sao linhas com a mesma inclinacao; devolve tambem onde cada uma ficou.
    /// </summary>
    public PixelBuffer Straighten(IReadOnlyList<RotatedBox> boxes, out List<RectI> rows)
    {
        const int Border = 6;
        float angle = boxes.Average(b => b.Angle), cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        var places = boxes.Select(b => (U: b.Cx * cos + b.Cy * sin, V: b.Cy * cos - b.Cx * sin, b.Width, b.Height)).ToList();
        float left = places.Min(p => p.U - p.Width / 2) - Border, top = places.Min(p => p.V - p.Height / 2) - Border;
        rows = places.Select(p => new RectI((int)(p.U - p.Width / 2 - left), (int)(p.V - p.Height / 2 - top), Math.Max(1, (int)p.Width), Math.Max(1, (int)p.Height))).ToList();
        var straight = new PixelBuffer((int)(places.Max(p => p.U + p.Width / 2) - left) + Border, (int)(places.Max(p => p.V + p.Height / 2) - top) + Border);
        for (int y = 0, at = 0; y < straight.Height; y++)
            for (int x = 0; x < straight.Width; x++, at += 4)
            {
                float u = left + x, v = top + y, sx = u * cos - v * sin, sy = u * sin + v * cos;
                for (int c = 0; c < 3; c++) straight.Data[at + c] = (byte)(Sample(sx, sy, c) + 0.5f);
                straight.Data[at + 3] = 255;
            }
        return straight;
    }

    /// <summary>
    /// Nivel de ruido (granulado de camera, blocos de JPEG): media do desvio de cada
    /// pixel em relacao aos 4 vizinhos, so nos pontos "planos" (sem borda forte).
    /// Telas de programas dao perto de 0; fotos e videos comprimidos, bem mais.
    /// </summary>
    public double NoiseLevel(RectI area)
    {
        area = area.Intersect(Bounds).Inflate(-1, -1);
        if (area.W < 8 || area.H < 8) return 0;
        long sum = 0;
        int count = 0;
        for (int y = area.Y; y < area.Bottom; y += 3)
            for (int x = area.X; x < area.Right; x += 3)
            {
                int c = Luma(x, y);
                int l = Luma(x - 1, y), r = Luma(x + 1, y), u = Luma(x, y - 1), d = Luma(x, y + 1);
                int lap = Math.Abs(4 * c - l - r - u - d);
                // Borda de letra ou desenho: ignora (nao e ruido).
                if (Math.Abs(l - r) > 40 || Math.Abs(u - d) > 40) continue;
                sum += lap;
                count++;
            }
        return count == 0 ? 0 : (double)sum / count / 4;
    }

    /// <summary>Copia suavizada (media 3x3) de uma regiao; fora dela, os pixels originais.</summary>
    public PixelBuffer Smoothed(RectI area)
    {
        area = area.Intersect(Bounds);
        var copy = new PixelBuffer(Width, Height, (byte[])Data.Clone());
        Parallel.For(Math.Max(1, area.Y), Math.Min(Height - 1, area.Bottom), y =>
        {
            for (int x = Math.Max(1, area.X); x < Math.Min(Width - 1, area.Right); x++)
                for (int c = 0; c < 3; c++)
                {
                    int sum = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int row = ((y + dy) * Width + x) * 4 + c;
                        sum += Data[row - 4] + Data[row] + Data[row + 4];
                    }
                    copy.Data[(y * Width + x) * 4 + c] = (byte)(sum / 9);
                }
        });
        return copy;
    }

    /// <summary>Amostra bilinear de um canal (0=B, 1=G, 2=R), com repeticao de borda.</summary>
    public float Sample(float x, float y, int channel)
    {
        if (x < 0) x = 0; else if (x > Width - 1) x = Width - 1;
        if (y < 0) y = 0; else if (y > Height - 1) y = Height - 1;
        int x0 = (int)x, y0 = (int)y;
        int x1 = x0 + 1 < Width ? x0 + 1 : x0, y1 = y0 + 1 < Height ? y0 + 1 : y0;
        float fx = x - x0, fy = y - y0;
        int r0 = y0 * Width, r1 = y1 * Width;
        float a = Data[(r0 + x0) * 4 + channel], b = Data[(r0 + x1) * 4 + channel];
        float c = Data[(r1 + x0) * 4 + channel], d = Data[(r1 + x1) * 4 + channel];
        float top = a + (b - a) * fx, bot = c + (d - c) * fx;
        return top + (bot - top) * fy;
    }

    /// <summary>Luminancia inteira (0..255) de um pixel.</summary>
    public int Luma(int x, int y)
    {
        int i = (y * Width + x) * 4;
        return (Data[i] * 29 + Data[i + 1] * 150 + Data[i + 2] * 77) >> 8;
    }

    /// <summary>Hash FNV-1a rapido de uma regiao, usado para reaproveitar reconhecimento.</summary>
    public ulong HashRegion(RectI r)
    {
        r = r.Intersect(Bounds);
        ulong h = 1469598103934665603UL ^ ((ulong)r.W << 32 | (uint)r.H);
        for (int y = r.Y; y < r.Bottom; y++)
        {
            var row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(
                Data.AsSpan((y * Width + r.X) * 4, r.W * 4));
            foreach (var px in row)
                h = (h ^ (px & 0x00FFFFFF)) * 1099511628211UL;
        }
        return h;
    }

    /// <summary>Hash de uma regiao ignorando os pixels de <paramref name="hole"/>.</summary>
    public ulong HashRegion(RectI r, RectI hole)
    {
        r = r.Intersect(Bounds);
        hole = hole.Intersect(r);
        if (hole.IsEmpty) return HashRegion(r);
        ulong h = 1469598103934665603UL;
        foreach (var part in new[]
        {
            RectI.FromEdges(r.X, r.Y, r.Right, hole.Y), RectI.FromEdges(r.X, hole.Bottom, r.Right, r.Bottom),
            RectI.FromEdges(r.X, hole.Y, hole.X, hole.Bottom), RectI.FromEdges(hole.Right, hole.Y, r.Right, hole.Bottom),
        })
            if (part.W > 0 && part.H > 0) h = (h ^ HashRegion(part)) * 1099511628211UL;
        return h;
    }

    /// <summary>Miniatura em tons de cinza de uma regiao, para comparar conteudo com tolerancia.</summary>
    public byte[] Thumbprint(RectI r, int cols = 24, int rows = 6)
    {
        r = r.Intersect(Bounds);
        var t = new byte[cols * rows];
        if (r.IsEmpty) return t;
        for (int cy = 0; cy < rows; cy++)
        {
            int y0 = r.Y + cy * r.H / rows, y1 = Math.Max(y0 + 1, r.Y + (cy + 1) * r.H / rows);
            for (int cx = 0; cx < cols; cx++)
            {
                int x0 = r.X + cx * r.W / cols, x1 = Math.Max(x0 + 1, r.X + (cx + 1) * r.W / cols);
                int sum = 0, n = 0;
                for (int y = y0; y < y1 && y < r.Bottom; y++)
                    for (int x = x0; x < x1 && x < r.Right; x++) { sum += Luma(x, y); n++; }
                t[cy * cols + cx] = (byte)(n == 0 ? 0 : sum / n);
            }
        }
        return t;
    }

    /// <summary>Fracao de celulas da miniatura que mudaram de forma perceptivel.</summary>
    public static double ThumbDifference(byte[] a, byte[] b, int tolerance = 18)
    {
        if (a.Length != b.Length) return 1;
        int changed = 0;
        for (int i = 0; i < a.Length; i++)
            if (Math.Abs(a[i] - b[i]) > tolerance) changed++;
        return (double)changed / a.Length;
    }
}
