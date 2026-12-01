namespace TelaTradutor.Core;

public sealed record FrameChange(double ChangedFraction, List<RectI> Bands)
{
    public bool Any => ChangedFraction > 0;
}

/// <summary>Compara quadros por blocos para reprocessar apenas o que mudou.</summary>
public sealed class ChangeDetector
{
    private const int Tile = 48;
    private ulong[]? _previous;
    private int _width, _height;

    public void Reset() => _previous = null;

    /// <summary>
    /// Devolve faixas horizontais (largura total) onde houve mudanca. Faixas de
    /// largura total evitam cortar linhas de texto ao meio.
    /// </summary>
    public FrameChange Compare(PixelBuffer frame, RectI area, Func<RectI, bool>? ignore = null)
    {
        area = area.Intersect(frame.Bounds);
        int cols = (area.W + Tile - 1) / Tile, rows = (area.H + Tile - 1) / Tile;
        var hashes = new ulong[cols * rows];
        Parallel.For(0, rows, r =>
        {
            for (int c = 0; c < cols; c++)
                hashes[r * cols + c] = frame.HashRegion(new RectI(area.X + c * Tile, area.Y + r * Tile, Tile, Tile).Intersect(area));
        });

        bool full = _previous == null || _previous.Length != hashes.Length || _width != area.W || _height != area.H;
        var dirtyRows = new bool[rows];
        int changed = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                if (!full && _previous![r * cols + c] == hashes[r * cols + c]) continue;
                if (!full && ignore != null && ignore(new RectI(area.X + c * Tile, area.Y + r * Tile, Tile, Tile).Intersect(area))) continue;
                dirtyRows[r] = true;
                changed++;
            }

        _previous = hashes;
        _width = area.W;
        _height = area.H;

        var bands = new List<RectI>();
        for (int r = 0; r < rows; r++)
        {
            if (!dirtyRows[r]) continue;
            int end = r;
            while (end + 1 < rows && (dirtyRows[end + 1] || (end + 2 < rows && dirtyRows[end + 2]))) end++;
            var band = RectI.FromEdges(area.X, area.Y + r * Tile - Tile / 2, area.Right, area.Y + (end + 1) * Tile + Tile / 2);
            bands.Add(band.Intersect(area));
            r = end;
        }
        return new FrameChange(cols * rows == 0 ? 0 : (double)changed / (cols * rows), bands);
    }
}
