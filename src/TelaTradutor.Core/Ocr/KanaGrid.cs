using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Ocr;

/// <summary>
/// Telas de digitar nome em jogos japoneses mostram uma grade de letras soltas. O
/// detector junta as casas em "colunas" ou "linhas" que o resto do programa trataria
/// como frases ("あかさたなはまやら"). Aqui a grade e reconhecida pelo passo regular,
/// cada casa e cortada e relida sozinha, aceitando apenas kana.
/// </summary>
public static class KanaGrid
{
    private sealed record Run(OcrLine Line, bool Vertical, int Count, double Pitch, double Cross);

    public static List<OcrLine> Split(PixelBuffer image, IReadOnlyList<OcrLine> lines, TextRecognizer recognizer,
        bool[] kanaMask, CancellationToken ct = default)
    {
        var anchors = lines.Where(l => l.GridCell).ToList();
        var runs = new List<Run>();
        foreach (var line in lines)
        {
            if (line.GridCell) continue;
            var text = line.Text.Trim();
            if (text.Length < 3 || Kana.KanaShare(text) < 0.6) continue;
            var b = line.Bounds;
            bool vertical = line.Vertical || b.H > b.W * 1.6;
            double along = vertical ? b.H : b.W, cross = vertical ? b.W : b.H;
            double pitch = along / text.Length;
            // Casa de grade: passo parecido com a largura (letras com espaco entre si).
            if (pitch < cross * 0.8 || pitch > cross * 1.45) continue;
            runs.Add(new Run(line, vertical, text.Length, pitch, cross));
        }

        // Texto vertical comum (romance, manga) tambem tem colunas regulares de kana; so
        // uma tabela de letras tem vizinhas com a mesma vogal ou consoante.
        if (anchors.Count < 6 && (runs.Count < 3 || runs.Average(r => Kana.TableLikeness(r.Line.Text)) < 0.55))
            return lines.ToList();

        double cell, step;
        if (runs.Count >= 3)
        {
            cell = Median(runs.Select(r => r.Cross));
            step = Median(runs.Select(r => r.Pitch));
            runs = runs.Where(r => Near(r.Cross, cell, 0.25) && Near(r.Pitch, step, 0.25)).ToList();
        }
        else if (anchors.Count >= 6)
        {
            cell = Median(anchors.Select(a => (double)Math.Min(a.Bounds.W, a.Bounds.H)));
            step = cell;
            runs.Clear();
        }
        else return lines.ToList();
        if (runs.Count < 3 && anchors.Count < 6) return lines.ToList();

        // Regiao da grade: as sequencias regulares e as casas ja conhecidas.
        var region = runs.Select(r => r.Line.Bounds).Concat(anchors.Select(a => a.Bounds))
            .Aggregate(default(RectI), (a, b) => a.Union(b)).Inflate((int)(cell * 0.6), (int)(cell * 0.6));

        var members = new List<OcrLine>();
        var others = new List<OcrLine>();
        foreach (var line in lines)
        {
            if (line.GridCell) continue;
            var b = line.Bounds;
            bool inside = region.Contains(b.CenterX, b.CenterY);
            bool sized = Near(Math.Min(b.W, b.H), cell, 0.4);
            bool kana = line.Text.Trim().Length > 0 && Kana.KanaShare(line.Text) >= 0.3 || line.Text.Trim().Length <= 2;
            if (inside && sized && kana) members.Add(line);
            else others.Add(line);
        }
        if (members.Count == 0) return lines.ToList();

        // Malha: no eixo das sequencias, passo e fase comuns a grade inteira; no outro
        // eixo, os centros dos membros agrupados. Encaixar na malha evita casas
        // deslocadas quando a deteccao corta uma coluna em pedacos.
        bool columns = runs.Count == 0 || runs.Count(r => r.Vertical) * 2 >= runs.Count;
        var axisRuns = runs.Where(r => r.Vertical == columns).ToList();
        if (axisRuns.Count > 0) step = Median(axisRuns.Select(r => r.Pitch));
        double phase = Phase(axisRuns.Select(r => (columns ? r.Line.Bounds.Y : r.Line.Bounds.X) + r.Pitch / 2)
            .Concat(anchors.Select(a => (double)(columns ? a.Bounds.CenterY : a.Bounds.CenterX))), step);
        var crossCenters = Cluster(members.Select(m => (double)(columns ? m.Bounds.CenterX : m.Bounds.CenterY))
            .Concat(anchors.Select(a => (double)(columns ? a.Bounds.CenterX : a.Bounds.CenterY))), cell * 0.5);
        double crossSize = axisRuns.Count > 0 ? Median(axisRuns.Select(r => r.Cross)) : cell;

        var cells = new List<RectI>();
        int regionStart = columns ? region.Y : region.X, regionEnd = columns ? region.Bottom : region.Right;
        int first = (int)Math.Floor((regionStart - phase) / step), last = (int)Math.Ceiling((regionEnd - phase) / step);
        foreach (double crossCenter in crossCenters)
        {
            for (int n = first; n <= last; n++)
            {
                double along = phase + n * step;
                int px = (int)(columns ? crossCenter : along), py = (int)(columns ? along : crossCenter);
                // So onde a deteccao viu algo: nao inventa casas em area vazia.
                if (!members.Any(m => m.Bounds.Inflate(2, 2).Contains(px, py))) continue;
                var c = columns
                    ? new RectI((int)(crossCenter - crossSize / 2), (int)(along - step / 2), (int)crossSize, (int)step)
                    : new RectI((int)(along - step / 2), (int)(crossCenter - crossSize / 2), (int)step, (int)crossSize);
                if (anchors.Any(a => a.Bounds.IoU(c) > 0.4) || cells.Any(o => o.IoU(c) > 0.4)) continue;
                cells.Add(c);
            }
        }

        ct.ThrowIfCancellationRequested();
        // Cada casa e lida em tres recortes; vence a resposta com mais confianca somada.
        var crops = new[] { 0.8, 0.95, 1.1 };
        var images = cells.SelectMany(c => crops.Select(f => LineImage.FromBox(image, RotatedBox.FromRect(Square(c, f))))).ToList();
        var reads = recognizer.Recognize(images, ct, kanaMask);
        var sizes = cells.Select(c => GlyphSize(image, c)).ToArray();
        var normal = sizes.Where(v => v > 0).OrderBy(v => v).ToArray();
        double typical = normal.Length == 0 ? 0 : normal[(int)(normal.Length * 0.6)];

        var result = new List<OcrLine>(others);
        result.AddRange(anchors);
        for (int i = 0; i < cells.Count; i++)
        {
            var votes = new Dictionary<string, (float Sum, float Best)>();
            for (int k = 0; k < crops.Length; k++)
            {
                var r = reads[i * crops.Length + k];
                var t = r.Text.Trim();
                if (t.Length == 0) continue;
                var v = votes.GetValueOrDefault(t);
                votes[t] = (v.Sum + r.Confidence, Math.Max(v.Best, r.Confidence));
            }
            if (votes.Count == 0) continue;
            var (text, score) = votes.OrderByDescending(v => v.Value.Sum).Select(v => (v.Key, v.Value)).First();
            float confidence = score.Sum / crops.Length;
            if (Environment.GetEnvironmentVariable("TT_GRID_DEBUG") == "1")
                Console.WriteLine($"   casa [{cells[i].X},{cells[i].Y}] {confidence:F2} '{text}' tamanho {sizes[i]:F0}/{typical:F0}");
            // Casa vazia, icone ou leitura sem confianca: fica de fora.
            if (confidence < 0.45 && score.Best < 0.6) continue;
            // Botoes de 2-3 letras (ex.: "カナ") ficam inteiros; mais que isso e erro de recorte.
            if (text.Length > 3) continue;
            // Letra desenhada bem menor que as outras: e a versao pequena (っ, ゃ, ぁ...).
            if (text.Length == 1 && typical > 0 && sizes[i] > 0 && sizes[i] < typical * 0.8)
                text = Kana.ToSmall(text[0]).ToString();
            result.Add(new OcrLine
            {
                Bounds = cells[i],
                Box = RotatedBox.FromRect(cells[i]),
                Text = text,
                Confidence = confidence,
                DetectionScore = 1,
                GridCell = true,
            });
        }
        return result;
    }

    /// <summary>
    /// Tamanho do desenho da letra dentro da casa (maior lado da area com tinta), medido
    /// pelo contraste com a cor da borda da casa.
    /// </summary>
    private static double GlyphSize(PixelBuffer image, RectI cell)
    {
        var c = cell.Inflate(-Math.Max(2, cell.W / 12), -Math.Max(2, cell.H / 12)).Intersect(image.Bounds);
        if (c.W < 6 || c.H < 6) return 0;
        var ring = new List<int>();
        for (int x = c.X; x < c.Right; x++) { ring.Add(image.Luma(x, c.Y)); ring.Add(image.Luma(x, c.Bottom - 1)); }
        for (int y = c.Y; y < c.Bottom; y++) { ring.Add(image.Luma(c.X, y)); ring.Add(image.Luma(c.Right - 1, y)); }
        ring.Sort();
        int background = ring[ring.Count / 2];
        int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;
        for (int y = c.Y; y < c.Bottom; y++)
            for (int x = c.X; x < c.Right; x++)
            {
                if (Math.Abs(image.Luma(x, y) - background) < 70) continue;
                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                if (y > bottom) bottom = y;
            }
        return right < 0 ? 0 : Math.Max(right - left + 1, bottom - top + 1);
    }

    /// <summary>Recorte quadrado centrado, com uma folga: uma letra por recorte.</summary>
    private static RectI Square(RectI c, double factor)
    {
        int side = (int)(Math.Max(c.W, c.H) * factor);
        return new RectI(c.CenterX - side / 2, c.CenterY - side / 2, side, side);
    }

    /// <summary>Fase comum de posicoes que se repetem a cada passo (media circular).</summary>
    private static double Phase(IEnumerable<double> positions, double step)
    {
        double sin = 0, cos = 0;
        foreach (var p in positions)
        {
            double angle = 2 * Math.PI * p / step;
            sin += Math.Sin(angle);
            cos += Math.Cos(angle);
        }
        double mean = Math.Atan2(sin, cos);
        if (mean < 0) mean += 2 * Math.PI;
        return mean / (2 * Math.PI) * step;
    }

    /// <summary>Agrupa valores proximos (centros de colunas) e devolve a media de cada grupo.</summary>
    private static List<double> Cluster(IEnumerable<double> values, double tolerance)
    {
        var groups = new List<List<double>>();
        foreach (var v in values.OrderBy(v => v))
        {
            if (groups.Count > 0 && v - groups[^1].Average() <= tolerance) groups[^1].Add(v);
            else groups.Add(new List<double> { v });
        }
        return groups.Select(g => g.Average()).ToList();
    }

    private static bool Near(double value, double reference, double tolerance) =>
        reference > 0 && Math.Abs(value - reference) <= reference * tolerance;

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
    }
}
