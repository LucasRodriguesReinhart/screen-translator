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

    /// <summary>
    /// O contorno de que uma letra da cor <paramref name="ink"/> precisa aqui: -1 se ela se le no fundo todo. Em cima de um desenho,
    /// parte dele pode ter o tom da letra, e a traducao nao cai nos mesmos pontos do original.
    /// </summary>
    public int Rim(int ink)
    {
        if (IsFlat) return -1;
        int own = TextLook.Luma(ink), step = Math.Max(1, _colors.Length / 2000) | 1, all = 0, lost = 0;
        for (int i = 0; i < _colors.Length; i += step)
        {
            all++;
            if (Math.Abs(TextLook.Luma(_colors[i]) - own) < 56) lost++;
        }
        return lost * 25 < all ? -1 : TextLook.Plain(ink);
    }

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
    /// <param name="text">Onde o original esta: fora dali nao ha o que apagar (nulo = a caixa toda).</param>
    /// <param name="paper">Num balao, os pedacos da caixa que a legenda pinta: so eles contam, e o desenho em volta fica de fora.</param>
    public static Backdrop Behind(PixelBuffer frame, RectI box, int lineHeight, int ink = -1, int edge = -1, RectI? text = null, PaperShape? paper = null)
    {
        var corner = (box.X, box.Y);
        box = box.Intersect(frame.Bounds);
        var written = text ?? box;
        if (box.IsEmpty) return Flat(0);
        float cell = Math.Clamp(lineHeight * 0.25f, 6, 14);
        int columns = Math.Clamp((int)MathF.Round(box.W / cell), 1, 63) + 1, rows = Math.Clamp((int)MathF.Round(box.H / cell), 1, 47) + 1;
        float stepX = (float)box.W / (columns - 1), stepY = (float)box.H / (rows - 1);
        int reach = Math.Max(2, (int)MathF.Ceiling(lineHeight * 0.1f)), skip = Math.Max(1, (int)(Math.Min(stepX, stepY) / 6));
        var data = frame.Data;
        // De um desenho da mesma cor, o contorno so se separa por estar colado nas letras.
        byte[]? core = null;
        int thick = 0;
        bool blends = false;
        if (ink >= 0 && edge >= 0 && paper == null && Fits(box))
        {
            core = Core(frame, box, lineHeight, ink, closed: true);
            thick = Rim(frame, box, lineHeight, core, ref edge, out _, out blends);
        }
        // De onde a onde vai o papel em cada altura: o contorno do balao e o desenho em volta ficam de fora da conta.
        var spans = new (int From, int To)[box.H];
        if (paper == null) Array.Fill(spans, (box.X, box.Right));
        foreach (var part in paper?.Bands ?? [])
        {
            var band = part.Offset(corner.X, corner.Y);
            for (int y = Math.Max(box.Y, band.Y); y < Math.Min(box.Bottom, band.Bottom); y++) spans[y - box.Y] = (band.X + 1, band.Right - 1);
        }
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
                    int from = Math.Max(left, spans[y - box.Y].From), to = Math.Min(right, spans[y - box.Y].To);
                    int up = Math.Max(0, y - reach) * frame.Width, down = Math.Min(frame.Height - 1, y + reach) * frame.Width, row = y * frame.Width;
                    for (int x = from; x < to; x += skip)
                    {
                        all++;
                        int at = (row + x) * 4;
                        if (ink >= 0 && Near(at, ink) || edge >= 0 && Near(at, edge) && !(blends && core![(y - box.Y) * box.W + x - box.X] > thick)) continue;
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
        if (sum.W == 0) return paper == null ? Flat(Around(frame, box)) : Behind(frame, box, lineHeight, ink, edge, text);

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
        // Longe das letras, o que nao tem a cor da malha e desenho, e tem de ficar: as pontas de um balao de grito que entram no papel,
        // ou uma faixa da cor da letra, que parecia letra.
        int odd = 0;
        for (int row = 0; row < spans.Length; row++)
            for (int x = Math.Max(box.X, spans[row].From); x < Math.Min(box.Right, spans[row].To); x++)
            {
                int y = box.Y + row;
                if (x >= written.X && x < written.Right && y >= written.Y && y < written.Bottom) continue;
                int node = colors[(int)MathF.Round(row / stepY) * columns + (int)MathF.Round((x - box.X) / stepX)], at = (y * frame.Width + x) * 4;
                if (Math.Abs(data[at + 2] - (node >> 16 & 255)) + Math.Abs(data[at + 1] - (node >> 8 & 255)) + Math.Abs(data[at] - (node & 255)) > Step) odd++;
            }
        var range = high - low;
        bool even = range.X <= Even && range.Y <= Even && range.Z <= Even;
        if (ink >= 0 && (odd > lineHeight * 2 || paper == null && !even) && Drawing(frame, box, written, lineHeight, ink, edge, new Backdrop(columns, rows, colors), core, thick) is { } drawing) return drawing;
        if (!even) return new Backdrop(columns, rows, colors);
        Array.Sort(colors);
        return Flat(colors[colors.Length / 2]);

        bool Near(int at, int rgb) => Backdrop.Near(data, at, rgb);
        bool Differ(int a, int b) => Backdrop.Differ(data, a, b);
    }

    internal static bool Near(byte[] data, int at, int rgb) => Math.Abs(data[at + 2] - (rgb >> 16 & 255)) + Math.Abs(data[at + 1] - (rgb >> 8 & 255)) + Math.Abs(data[at] - (rgb & 255)) < Apart;
    /// <summary>Duas cores que o olho junta numa so.</summary>
    internal static bool Alike(int a, int b) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255)) < Apart;
    private static bool Differ(byte[] data, int a, int b) => Math.Abs(data[a] - data[b]) + Math.Abs(data[a + 1] - data[b + 1]) + Math.Abs(data[a + 2] - data[b + 2]) > Step;

    /// <summary>Se a caixa tem tamanho para ser olhada ponto por ponto.</summary>
    private static bool Fits(RectI box) => box.W >= 8 && box.H >= 8 && box.W * box.H <= 400_000;

    /// <summary>
    /// A que distancia de um ponto com a cor das letras esta cada um dos outros. Num desenho pode haver manchas dessa cor, como o ceu
    /// claro atras de uma letra branca: o que e largo demais para ser letra nao conta, e uma letra encostada nele continua letra.
    /// </summary>
    /// <param name="closed">As letras tem contorno: tudo o que esta ligado a uma mancha dessas e ela, tambem nos vaos entre as letras.</param>
    private static byte[] Core(PixelBuffer frame, RectI box, int lineHeight, int ink, bool closed = false)
    {
        byte[] far = new byte[box.W * box.H], fat = new byte[far.Length];
        for (int i = 0; i < far.Length; i++)
        {
            bool letter = Near(frame.Data, ((box.Y + i / box.W) * frame.Width + box.X + i % box.W) * 4, ink);
            (far[i], fat[i]) = letter ? ((byte)0, (byte)255) : ((byte)255, (byte)0);
        }
        int wide = Math.Max(4, (int)(lineHeight * 0.2f));
        Measure(fat, box.W, box.H);
        var spill = new List<int>();
        for (int i = 0; i < fat.Length; i++) if (fat[i] > wide) spill.Add(i);
        if (spill.Count > 0)
        {
            var patch = new byte[far.Length];
            Array.Fill(patch, (byte)255);
            foreach (int i in spill) patch[i] = 0;
            // Uma falha fina no contorno nao liga a letra a mancha.
            void Visit(int i)
            {
                if (fat[i] <= 1 || patch[i] == 0) return;
                patch[i] = 0;
                spill.Add(i);
            }
            for (int n = 0; closed && n < spill.Count; n++)
            {
                int i = spill[n], x = i % box.W;
                if (x > 0) Visit(i - 1);
                if (x < box.W - 1) Visit(i + 1);
                if (i >= box.W) Visit(i - box.W);
                if (i < far.Length - box.W) Visit(i + box.W);
            }
            Measure(patch, box.W, box.H);
            for (int i = 0; i < far.Length; i++) if (patch[i] <= (closed ? 2 : wide + 2)) far[i] = 255;
        }
        Measure(far, box.W, box.H);
        return far;
    }

    /// <summary>Preenche a distancia de cada ponto ate o mais perto marcado com 0.</summary>
    private static void Measure(byte[] far, int w, int h)
    {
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
    }

    /// <summary>
    /// O contorno das letras, por onde ele esta: colado nelas a cor e quase sempre a mesma, e um pouco mais longe ja e outra.
    /// Volta ate onde ele vai; 0 = nao tem.
    /// </summary>
    /// <param name="far">A que distancia de uma letra esta cada ponto.</param>
    /// <param name="edge">A cor do contorno, se ja se sabe, ou -1.</param>
    /// <param name="full">Quanto dele ha colado nas letras.</param>
    /// <param name="blends">O desenho em volta tem quase a cor dele.</param>
    private static int Rim(PixelBuffer frame, RectI box, int lineHeight, byte[] far, ref int edge, out float full, out bool blends)
    {
        full = 0;
        blends = false;
        var data = frame.Data;
        int close = lineHeight < 40 ? 2 : 3, away = Math.Min(250, Math.Max(close + 4, lineHeight * 3 / 10));
        int At(int i) => ((box.Y + i / box.W) * frame.Width + box.X + i % box.W) * 4;
        int beside = far.AsSpan().Count((byte)close);
        bool known = edge >= 0;
        if (beside < 60) return 0;
        if (edge < 0)
        {
            var bins = new int[4096];
            int Bin(int at) => data[at + 2] >> 4 << 8 | data[at + 1] >> 4 << 4 | data[at] >> 4;
            for (int i = 0; i < far.Length; i++) if (far[i] == close) bins[Bin(At(i))]++;
            int most = bins.AsSpan().IndexOf(bins.Max()), n = bins[most];
            long red = 0, green = 0, blue = 0;
            for (int i = 0; i < far.Length; i++)
                if (far[i] == close && At(i) is var at && Bin(at) == most) (red, green, blue) = (red + data[at + 2], green + data[at + 1], blue + data[at]);
            edge = (int)(red / n) << 16 | (int)(green / n) << 8 | (int)(blue / n);
        }
        var share = new float[away + 1];
        var all = new int[away + 1];
        for (int i = 0; i < far.Length; i++)
        {
            int d = far[i];
            if (d < 2 || d > away) continue;
            all[d]++;
            if (Near(data, At(i), edge)) share[d]++;
        }
        for (int d = 2; d <= away; d++) share[d] = all[d] == 0 ? 0 : share[d] / all[d];
        // Um contorno fino acaba antes de onde se olha numa letra grande.
        if (known && close > 2 && share[close - 1] > share[close]) close--;
        full = share[close];
        float least = share.AsSpan(close).ToArray().Min();
        // Num desenho quase da cor do contorno, a conta nao cai para fora dele. Quem ja o achou sabe que ele existe.
        bool same = least > full * 0.7f;
        if (full < 0.62f || same && !known) return 0;
        blends = same;
        // O contorno acaba onde a cor dele deixa de ser a de quase todo ponto; a borda suave vai um pouco alem.
        int thick = close;
        while (thick < away && share[thick + 1] > full - (full - least) * 0.2f) thick++;
        if (blends) thick = Math.Min(thick, Math.Max(close, (int)(lineHeight * 0.09f)));
        return thick + 2;
    }

    /// <summary>
    /// O contorno de uma linha em cima de um desenho, quando os tracos sozinhos nao o mostram: ele se confunde com o que ha atras.
    /// Volta tambem a cor da letra: num traco fino a tinta que mais aparece pode ser a do contorno. Nulo = nao tem.
    /// </summary>
    internal static (int Ink, int Edge)? RimOf(PixelBuffer frame, RectI line, int back, int lineHeight, int ink)
    {
        int all = 0, odd = 0;
        var ring = line.Inflate(2, 2).Intersect(frame.Bounds);
        void Add(int x, int y)
        {
            int at = (y * frame.Width + x) * 4;
            all++;
            if (Math.Abs(frame.Data[at + 2] - (back >> 16 & 255)) + Math.Abs(frame.Data[at + 1] - (back >> 8 & 255)) + Math.Abs(frame.Data[at] - (back & 255)) > Step) odd++;
        }
        for (int x = ring.X; x < ring.Right; x += 3) { Add(x, ring.Y); Add(x, ring.Bottom - 1); }
        for (int y = ring.Y; y < ring.Bottom; y += 3) { Add(ring.X, y); Add(ring.Right - 1, y); }
        var box = line.Inflate(lineHeight / 10, lineHeight / 10).Intersect(frame.Bounds);
        if (odd * 8 < all || !Fits(box)) return null;
        int edge = -1, thick = Rim(frame, box, lineHeight, Core(frame, box, lineHeight, ink), ref edge, out float share, out _);
        int apart = Math.Abs((edge >> 16 & 255) - (ink >> 16 & 255)) + Math.Abs((edge >> 8 & 255) - (ink >> 8 & 255)) + Math.Abs((edge & 255) - (ink & 255));
        // Fino como um contorno, e bem diferente da letra: senao e o papel de uma etiqueta, ou a borda suave dela.
        if (thick == 0 || thick - 2 > Math.Max(3, lineHeight * 0.09f) || apart <= 180) return null;
        // Em volta da letra ha so contorno; em volta do contorno ha a letra de um lado e o desenho do outro.
        Rim(frame, box, lineHeight, Core(frame, box, lineHeight, edge), ref ink, out float other, out _);
        return other > share ? (edge, ink) : (ink, edge);
    }

    /// <summary>
    /// O fundo quando o texto esta por cima de um desenho com contornos (o sol atras de um titulo, a cena de um jogo): os pontos
    /// da propria tela, e nas letras as cores que estao em volta delas. Nulo se a malha ja mostra o que ha ali, ou se nao da
    /// para separar as letras do desenho.
    /// </summary>
    /// <param name="text">Onde o original esta: fora dali nao ha o que apagar.</param>
    private static Backdrop? Drawing(PixelBuffer frame, RectI box, RectI text, int lineHeight, int ink, int edge, Backdrop mesh, byte[]? core, int thick)
    {
        int w = box.W, h = box.H, count = w * h;
        if (!Fits(box)) return null;
        var data = frame.Data;

        // Com contorno se sabe onde a letra acaba, por mais riscado que seja o desenho: e o que tem a cor dela, e a do contorno ali perto.
        if (core == null)
        {
            bool known = edge >= 0;
            core = Core(frame, box, lineHeight, ink, known);
            thick = Rim(frame, box, lineHeight, core, ref edge, out _, out _);
            // Mais largo que um contorno: e so o fundo em volta delas.
            if (!known && thick > 2 + Math.Max(3, (int)(lineHeight * 0.09f))) thick = 0;
        }
        bool rimmed = thick > 0;

        // Um traco da cor das letras que vem de fora e so passa pela folga em volta delas: a linha do balao, um risco do desenho.
        var heart = new RectI(text.X + lineHeight * 3 / 5, text.Y + lineHeight / 6, text.W - lineHeight * 6 / 5, text.H - lineHeight / 3);
        var piece = new List<int>();
        var met = new bool[count];
        byte[]? aside = null;
        for (int start = 0; start < count; start++)
        {
            if (core[start] != 0 || met[start] || Within(text, start)) continue;
            piece.Clear();
            Meet(start);
            bool letters = false;
            for (int n = 0; n < piece.Count; n++)
            {
                int i = piece[n], x = i % w;
                letters |= Within(heart, i);
                if (x > 0) Meet(i - 1);
                if (x < w - 1) Meet(i + 1);
                if (i >= w) Meet(i - w);
                if (i < count - w) Meet(i + w);
            }
            if (letters) continue;
            if (aside == null) Array.Fill(aside = new byte[count], (byte)255);
            foreach (int i in piece) aside[i] = 0;
        }
        if (aside != null)
        {
            for (int i = 0; i < count; i++) core[i] = core[i] == 0 && aside[i] != 0 ? (byte)0 : (byte)255;
            Measure(core, w, h);
            Measure(aside, w, h);
        }

        // A que distancia de uma letra esta cada ponto. Letra e o que tem a cor delas, ou do contorno, e o que e fino como elas com o
        // mesmo fundo dos dois lados (uma palavra de outra cor no meio da frase) ou escuro entre uma letra e o fundo: a sombra dela.
        var far = new byte[count];
        var stray = new List<int>();
        Span<int> reaches = [Math.Max(1, (int)(lineHeight * 0.07f)), Math.Max(2, (int)(lineHeight * 0.11f)), Math.Max(3, (int)MathF.Ceiling(lineHeight * 0.16f))];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int fx = box.X + x, fy = box.Y + y, at = (fy * frame.Width + fx) * 4;
                int from = core[y * w + x];
                bool own = from == 0 || rimmed && from <= thick && Near(data, at, edge), letter = own;
                for (int k = 0; k < reaches.Length && !letter && !rimmed; k++)
                {
                    int reach = reaches[k];
                    letter = fx >= reach && fx + reach < frame.Width && Alone(at, reach * 4) || fy >= reach && fy + reach < frame.Height && Alone(at, reach * frame.Width * 4);
                }
                // A borda suave de um traco que so passa por ali e dele, e nao a sombra de uma letra.
                letter &= (own || aside == null || aside[y * w + x] > reaches[1]) && Within(text, y * w + x);
                // A sombra escurece, e pode ir um pouco mais longe.
                bool dark = letter && from <= reaches[2] * 3 / 2 && frame.Luma(fx, fy) + 10 < TextLook.Luma(mesh[x * (mesh.Columns - 1) / (w - 1), y * (mesh.Rows - 1) / (h - 1)]);
                if (letter && !own && !dark && from > reaches[2]) stray.Add(y * w + x);
                far[y * w + x] = letter ? (byte)0 : (byte)255;
            }
        // Longe das letras, uma palavra de outra cor tem uma cor so, que quase nao aparece fora dos tracos dela. Os riscos do desenho tem
        // muitas cores, e a do fundo, visto por um vao entre duas letras, aparece em todo lugar.
        for (int all = stray.Count; stray.Count > 0;)
        {
            var bins = new int[4096];
            foreach (int i in stray)
            {
                int at = At(i);
                bins[data[at + 2] >> 4 << 8 | data[at + 1] >> 4 << 4 | data[at] >> 4]++;
            }
            int top = bins.AsSpan().IndexOf(bins.Max()), usual = (top >> 8) * 17 << 16 | (top >> 4 & 15) * 17 << 8 | (top & 15) * 17;
            var word = stray.FindAll(i => Near(data, At(i), usual));
            if (word.Count * 4 < all) break;
            stray.RemoveAll(i => Near(data, At(i), usual));
            var more = new List<int>();
            for (int i = 0; i < count && more.Count <= word.Count * 6; i++) if (far[i] != 0 && Within(text, i) && Near(data, At(i), usual)) more.Add(i);
            if (more.Count > word.Count * 6)
            {
                foreach (int i in word) far[i] = 255;
                continue;
            }
            // Hastes muito juntas, como as de um "h", nao mostram o fundo dos dois lados: o que tem a cor da palavra, ao lado dela, tambem e letra.
            var beside = new byte[count];
            Array.Fill(beside, (byte)255);
            foreach (int i in word) beside[i] = 0;
            Measure(beside, w, h);
            foreach (int i in more) if (beside[i] <= lineHeight * 2 / 5) far[i] = 0;
            break;
        }
        foreach (int i in stray) far[i] = 255;
        Measure(far, w, h);

        // A borda suave e a sombra das letras tambem saem: o alcance cresce enquanto o tom em volta delas muda quase sempre para o mesmo lado.
        int around = Math.Max(2, (int)(lineHeight * (rimmed ? 0.02f : 0.05f))), most = Math.Max(6, (int)(lineHeight * (rimmed ? 0.1f : 0.2f)));
        while (Shadow(around, around + 1) || Shadow(around, most))
            if (++around > most)
            {
                if (rimmed) break;
                return null;
            }

        // Pedacos fechados pelas letras, como o meio de um "o" ou o de uma letra de duas cores.
        var kept = new bool[count];
        for (int i = 0; i < count; i++) kept[i] = far[i] > around;
        var seen = new bool[count];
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
            int at = At(i);
            left++;
            if (Math.Abs(data[at + 2] - (colors[i] >> 16 & 255)) + Math.Abs(data[at + 1] - (colors[i] >> 8 & 255)) + Math.Abs(data[at] - (colors[i] & 255)) > Step) odd++;
            points[i] = new Vector4(data[at + 2], data[at + 1], data[at], 1);
        }
        if (odd < count / 250 || left < count / (rimmed ? 14 : 7)) return null;
        Spread(points, w, h);
        for (int i = 0; i < count; i++)
        {
            var color = points[i] + new Vector4(0.5f);
            colors[i] = (int)color.X << 16 | (int)color.Y << 8 | (int)color.Z | (kept[i] ? Own : 0);
        }
        return new Backdrop(w, h, colors) { IsDrawing = true };

        int At(int i) => ((box.Y + i / w) * frame.Width + box.X + i % w) * 4;
        bool Letter(int at) => Near(data, at, ink);
        bool Within(RectI r, int i) => box.X + i % w is var x && x >= r.X && x < r.Right && box.Y + i / w is var y && y >= r.Y && y < r.Bottom;
        void Meet(int i)
        {
            if (core![i] != 0 || met[i]) return;
            met[i] = true;
            piece.Add(i);
        }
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
