namespace TelaTradutor.Core;

/// <summary>Retangulo em pixels fisicos.</summary>
public readonly record struct RectI(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public long Area => W <= 0 || H <= 0 ? 0 : (long)W * H;
    public bool IsEmpty => W <= 0 || H <= 0;
    public int CenterX => X + W / 2;
    public int CenterY => Y + H / 2;

    public static RectI FromEdges(int left, int top, int right, int bottom) =>
        new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

    public bool Intersects(RectI o) => X < o.Right && Right > o.X && Y < o.Bottom && Bottom > o.Y;
    public bool Contains(RectI o) => o.X >= X && o.Y >= Y && o.Right <= Right && o.Bottom <= Bottom;
    public bool Contains(int px, int py) => px >= X && px < Right && py >= Y && py < Bottom;

    public RectI Intersect(RectI o) =>
        FromEdges(Math.Max(X, o.X), Math.Max(Y, o.Y), Math.Min(Right, o.Right), Math.Min(Bottom, o.Bottom));

    public RectI Union(RectI o)
    {
        if (IsEmpty) return o;
        if (o.IsEmpty) return this;
        return FromEdges(Math.Min(X, o.X), Math.Min(Y, o.Y), Math.Max(Right, o.Right), Math.Max(Bottom, o.Bottom));
    }

    public RectI Inflate(int dx, int dy) => new(X - dx, Y - dy, W + 2 * dx, H + 2 * dy);
    public RectI Offset(int dx, int dy) => new(X + dx, Y + dy, W, H);

    public double IoU(RectI o)
    {
        var i = Intersect(o).Area;
        if (i == 0) return 0;
        return (double)i / (Area + o.Area - i);
    }

    /// <summary>Fracao desta area coberta pelo outro retangulo.</summary>
    public double CoveredBy(RectI o) => Area == 0 ? 0 : (double)Intersect(o).Area / Area;
}

/// <summary>
/// Caixa de texto possivelmente inclinada. Width acompanha a direcao de leitura
/// horizontal (angulo entre -45 e +45 graus).
/// </summary>
public readonly record struct RotatedBox(float Cx, float Cy, float Width, float Height, float Angle)
{
    public RectI Bounds
    {
        get
        {
            float c = Math.Abs(MathF.Cos(Angle)), s = Math.Abs(MathF.Sin(Angle));
            float w = Width * c + Height * s, h = Width * s + Height * c;
            int left = (int)MathF.Floor(Cx - w / 2), top = (int)MathF.Floor(Cy - h / 2);
            return RectI.FromEdges(left, top, (int)MathF.Ceiling(Cx + w / 2), (int)MathF.Ceiling(Cy + h / 2));
        }
    }

    public static RotatedBox FromRect(RectI r) => new(r.X + r.W / 2f, r.Y + r.H / 2f, r.W, r.H, 0);
}
