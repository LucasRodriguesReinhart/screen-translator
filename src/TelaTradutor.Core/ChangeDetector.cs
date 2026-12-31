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

    /// <summary>Um quadro que vai ser a referencia e ainda nao foi olhado.</summary>
    private (PixelBuffer Frame, RectI Area, IReadOnlyList<RectI>? Holes)? _next;

    public void Reset() => (_previous, _next) = (null, null);

    /// <summary>Ja existe um quadro de referencia?</summary>
    public bool HasReference => _previous != null || _next != null;

    /// <summary>
    /// Este quadro passa a ser a referencia. A conta fica para a proxima comparacao: rolando a pagina ha um quadro destes atras do outro.
    /// </summary>
    public void See(PixelBuffer frame, RectI area, IReadOnlyList<RectI>? holes) => _next = (frame, area, holes);
    public static readonly FrameChange None = new(0, new());

    /// <summary>
    /// Devolve faixas horizontais (largura total) onde houve mudanca. Faixas de
    /// largura total evitam cortar linhas de texto ao meio.
    /// </summary>
    /// <param name="holes">Retangulos que nao contam (janelas do proprio programa).</param>
    public FrameChange Compare(PixelBuffer frame, RectI area, IReadOnlyList<RectI>? holes = null)
    {
        if (_next is { } next)
        {
            _next = null;
            Compare(next.Frame, next.Area, next.Holes);
        }
        area = area.Intersect(frame.Bounds);
        int cols = (area.W + Tile - 1) / Tile, rows = (area.H + Tile - 1) / Tile;
        var hashes = new ulong[cols * rows];
        Parallel.For(0, rows, r =>
        {
            for (int c = 0; c < cols; c++)
            {
                var tile = new RectI(area.X + c * Tile, area.Y + r * Tile, Tile, Tile).Intersect(area);
                RectI hole = default;
                if (holes != null)
                    foreach (var h in holes)
                        if (h.Intersects(tile)) { hole = h; break; }
                hashes[r * cols + c] = hole.IsEmpty ? frame.HashRegion(tile) : frame.HashRegion(tile, hole);
            }
        });

        bool full = _previous == null || _previous.Length != hashes.Length || _width != area.W || _height != area.H;
        var dirtyRows = new bool[rows];
        int changed = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                if (!full && _previous![r * cols + c] == hashes[r * cols + c]) continue;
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
