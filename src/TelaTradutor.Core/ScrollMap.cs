using System.Runtime.InteropServices;

namespace TelaTradutor.Core;

/// <summary>
/// Percebe que a pagina rolou e guarda o que falta ler dela. O que rolou so mudou de lugar: a traducao acompanha, e so o pedaco
/// que apareceu e lido. A tela e olhada em tiras de <see cref="Strip"/> pontos de largura, linha por linha: um menu parado do lado ou
/// um cabecalho fixo nao atrapalham a conta.
/// </summary>
public sealed class ScrollMap
{
    private const int Strip = 32;
    /// <summary>Pedacos de linha (um texto tem uns 20 por tira) que precisam concordar para ser rolagem.</summary>
    private const int Least = 24;
    private RectI _area;
    private int _columns;
    private ulong[] _cells = Array.Empty<ulong>();
    private bool[] _owed = Array.Empty<bool>();
    private readonly Dictionary<ulong, int> _where = new();

    /// <summary>O quadro a que os lugares guardados se referem; null = nenhum.</summary>
    public PixelBuffer? Frame { get; private set; }

    public void Reset() => (Frame, _cells, _owed) = (null, Array.Empty<ulong>(), Array.Empty<bool>());

    /// <summary>Este quadro passa a ser a referencia, no mesmo lugar que o anterior. O que faltava ler continua faltando.</summary>
    public void See(PixelBuffer frame, RectI area)
    {
        area = area.Intersect(frame.Bounds);
        var cells = Read(frame, area);
        if (Frame == null || area != _area) _owed = new bool[cells.Length];
        (Frame, _area, _columns, _cells) = (frame, area, (area.W + Strip - 1) / Strip, cells);
    }

    /// <summary>
    /// Quanto a pagina andou da referencia ate este quadro (negativo = para cima, o texto sobe), que vira a referencia. 0 = nao foi
    /// rolagem, e nada muda. O que apareceu de novo fica anotado como falta ler.
    /// </summary>
    /// <param name="holes">Janelas do proprio programa: o que muda nelas nao conta.</param>
    public int Follow(PixelBuffer frame, RectI area, IReadOnlyList<RectI>? holes = null)
    {
        area = area.Intersect(frame.Bounds);
        if (Frame == null || area != _area || Frame.Width != frame.Width || Frame.Height != frame.Height) return 0;
        var now = Read(frame, area);
        int shift = Shift(now);
        if (shift == 0) return 0;

        var owed = new bool[now.Length];
        for (int y = 0; y < area.H; y++)
        {
            int from = y - shift;
            for (int c = 0; c < _columns; c++)
            {
                int at = y * _columns + c, was = from * _columns + c;
                // Fundo liso serve das duas contas: basta que uma delas diga que isto ja foi lido.
                bool stayed = now[at] == _cells[at] && !_owed[at];
                bool moved = from >= 0 && from < area.H && now[at] == _cells[was] && !_owed[was];
                owed[at] = !stayed && !moved;
            }
        }
        (Frame, _cells, _owed) = (frame, now, owed);
        if (holes != null) foreach (var hole in holes) Mark(hole, false);
        return shift;
    }

    /// <summary>Falta ler este pedaco.</summary>
    public void Owe(RectI place) => Mark(place, true);

    /// <summary>Este pedaco foi lido.</summary>
    public void Paid(RectI place) => Mark(place, false);

    private void Mark(RectI place, bool owed)
    {
        place = place.Intersect(_area);
        if (place.IsEmpty || _owed.Length == 0) return;
        int left = (place.X - _area.X) / Strip, right = (place.Right - 1 - _area.X) / Strip;
        for (int y = place.Y - _area.Y; y < place.Bottom - _area.Y; y++) _owed.AsSpan(y * _columns + left, right - left + 1).Fill(owed);
    }

    /// <summary>Um pedaco com menos linhas que isto e uma sombra ou uma borda, nao um texto.</summary>
    private const int Thin = 4;

    /// <summary>Os pedacos que falta ler, com uma folga em volta: cada um vai de uma altura a outra, e so ate onde ha o que ler.</summary>
    public List<RectI> Owed()
    {
        const int Join = 24;
        var bands = new List<RectI>();
        for (int y = 0; y < _area.H && _owed.Length > 0; y++)
        {
            int left = _columns, right = -1;
            bool Any(int row)
            {
                var cells = _owed.AsSpan(row * _columns, _columns);
                int first = cells.IndexOf(true);
                if (first < 0) return false;
                (left, right) = (Math.Min(left, first), Math.Max(right, cells.LastIndexOf(true)));
                return true;
            }
            if (!Any(y)) continue;
            int end = y, last = y;
            while (++end < _area.H && end - last <= Join) if (Any(end)) last = end;
            if (last - y + 1 >= Thin)
                bands.Add(RectI.FromEdges(_area.X + (left - 1) * Strip, _area.Y + y - Join / 2, _area.X + (right + 2) * Strip, _area.Y + last + 1 + Join / 2).Intersect(_area));
            y = last;
        }
        return bands;
    }

    /// <summary>
    /// O deslocamento em que mais pedacos de linha concordam. So entram os que mudaram e que so existem uma vez na tira: fundo liso e
    /// traco repetido caberiam em qualquer lugar.
    /// </summary>
    private int Shift(ulong[] now)
    {
        const int Twice = -1;
        _where.Clear();
        int changed = 0;
        for (int at = 0; at < now.Length; at++)
        {
            if (now[at] == _cells[at]) continue;
            changed++;
            var key = Key(_cells[at], at % _columns);
            _where[key] = _where.ContainsKey(key) ? Twice : at / _columns;
        }
        if (changed < Least) return 0;
        int height = now.Length / _columns, met = 0;
        var votes = new int[height * 2];
        for (int at = 0; at < now.Length; at++)
        {
            if (now[at] == _cells[at] || !_where.TryGetValue(Key(now[at], at % _columns), out int was) || was == Twice) continue;
            votes[at / _columns - was + height]++;
            met++;
        }
        int best = 0;
        for (int i = 1; i < votes.Length; i++) if (votes[i] > votes[best]) best = i;
        return votes[best] >= Least && votes[best] * 2 > met ? best - height : 0;
    }

    private static ulong Key(ulong cell, int column) => cell * 31 + (ulong)column;

    private static ulong[] Read(PixelBuffer frame, RectI area)
    {
        int columns = (area.W + Strip - 1) / Strip;
        var cells = new ulong[columns * area.H];
        Parallel.For(0, (area.H + 63) / 64, new ParallelOptions { MaxDegreeOfParallelism = 4 }, part =>
        {
            for (int y = part * 64; y < Math.Min(area.H, part * 64 + 64); y++)
            {
                var row = frame.Data.AsSpan(((area.Y + y) * frame.Width + area.X) * 4, area.W * 4);
                for (int c = 0; c < columns; c++) cells[y * columns + c] = Hash(row[(c * Strip * 4)..Math.Min(row.Length, (c + 1) * Strip * 4)]);
            }
        });
        return cells;
    }

    private static ulong Hash(ReadOnlySpan<byte> pixels)
    {
        // O quarto byte de cada ponto nao e cor.
        const ulong Colors = 0x00FFFFFF00FFFFFF, Prime = 0x9E3779B97F4A7C15;
        ulong a = Prime, b = ~Prime;
        var pairs = MemoryMarshal.Cast<byte, ulong>(pixels);
        int i = 0;
        for (; i + 1 < pairs.Length; i += 2)
        {
            a = (a ^ pairs[i] & Colors) * Prime;
            b = (b ^ pairs[i + 1] & Colors) * Prime;
            a ^= a >> 29;
            b ^= b >> 31;
        }
        for (; i < pairs.Length; i++) a = (a ^ pairs[i] & Colors) * Prime;
        if (pixels.Length % 8 != 0) b = (b ^ MemoryMarshal.Read<uint>(pixels[^4..]) & 0xFFFFFF) * Prime;
        a ^= b * Prime;
        return a ^ a >> 32;
    }

    /// <summary>Os mesmos pontos, na mesma ordem: este pedaco do quadro de antes esta agora "down" pontos mais embaixo?</summary>
    public static bool Same(PixelBuffer before, PixelBuffer now, RectI place, int down)
    {
        if (before.Width != now.Width || before.Height != now.Height) return false;
        place = place.Intersect(before.Bounds);
        if (place.IsEmpty || place.Y + down < 0 || place.Bottom + down > now.Height) return false;
        for (int y = place.Y; y < place.Bottom; y++)
        {
            var a = MemoryMarshal.Cast<byte, uint>(before.Data.AsSpan((y * before.Width + place.X) * 4, place.W * 4));
            var b = MemoryMarshal.Cast<byte, uint>(now.Data.AsSpan(((y + down) * now.Width + place.X) * 4, place.W * 4));
            if (a.SequenceEqual(b)) continue;
            for (int x = 0; x < a.Length; x++) if (((a[x] ^ b[x]) & 0xFFFFFF) != 0) return false;
        }
        return true;
    }
}
