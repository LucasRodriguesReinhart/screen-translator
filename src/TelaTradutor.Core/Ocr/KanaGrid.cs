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
    /// <summary>Leitura da casa inteira acima disto dispensa os outros dois recortes.</summary>
    public const float FirmRead = 0.95f;

    private sealed record Run(OcrLine Line, bool Vertical, int Count, double Pitch, double Cross);

    /// <summary>Estas linhas podem ser parte de uma grade de letras? Ela so se separa em casas com todas as linhas lidas.</summary>
    public static bool Suspects(IReadOnlyList<OcrLine> lines) => lines.Any(l => l.GridCell) || LooksLikeTable(Runs(lines));

    private static bool LooksLikeTable(List<Run> runs) => runs.Count >= 3 && runs.Average(r => Kana.TableLikeness(r.Line.Text)) >= 0.55;

    /// <summary>As linhas de letras com passo regular, como as casas de uma grade.</summary>
    private static List<Run> Runs(IReadOnlyList<OcrLine> lines)
    {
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
        return runs;
    }

    public static List<OcrLine> Split(PixelBuffer image, IReadOnlyList<OcrLine> lines, TextRecognizer recognizer,
        bool[] kanaMask, CancellationToken ct = default, LruCache<ulong, RecognizedText[]>? cache = null)
    {
        var anchors = lines.Where(l => l.GridCell).ToList();
        var runs = Runs(lines);

        // Texto vertical comum (romance, manga) tambem tem colunas regulares de kana; so
        // uma tabela de letras tem vizinhas com a mesma vogal ou consoante.
        if (anchors.Count < 6 && !LooksLikeTable(runs)) return lines.ToList();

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
        var lattice = new List<(int Cross, int Along)>();
        int regionStart = columns ? region.Y : region.X, regionEnd = columns ? region.Bottom : region.Right;
        int first = (int)Math.Floor((regionStart - phase) / step), last = (int)Math.Ceiling((regionEnd - phase) / step);
        for (int ci = 0; ci < crossCenters.Count; ci++)
        {
            double crossCenter = crossCenters[ci];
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
                lattice.Add((ci, n));
            }
        }

        ct.ThrowIfCancellationRequested();
        // Cada casa e lida em tres recortes; vence a resposta com mais confianca somada.
        // Recortes centrados no desenho da letra (a casa da malha pode estar alguns pixels
        // fora), com folga para os sinais ゛ e ゜ no canto de cima.
        // Medido: 2 recortes erram ぐ e ご; lotes maiores que 16 nao aceleram.
        var crops = new[] { 1.0, 1.3, 1.5 };
        var glyphs = cells.Select(c => GlyphBox(image, c)).ToArray();
        int perCell = crops.Length;
        // Casa com os mesmos pixels de antes (cursor andando em outra casa): reaproveita
        // a leitura. Sem isso, cada movimento do cursor relia a grade inteira.
        // Chave pelo desenho da letra (achado nos pixels), e nao pela casa da malha: a malha
        // e refeita a cada leitura e pode andar 1 px, o que mudaria todas as chaves.
        // Margem fixa: o tamanho da casa muda conforme a leitura (tela inteira ou faixa).
        var keys = cells.Select((c, i) => image.HashRegion(glyphs[i].Inflate(3, 3))).ToArray();
        var reads = new RecognizedText[cells.Count * perCell];
        var fresh = new List<int>();
        for (int i = 0; i < cells.Count; i++)
        {
            if (cache != null && cache.TryGet(keys[i], out var known)) Array.Copy(known, 0, reads, i * perCell, perCell);
            else fresh.Add(i);
        }
        LineImage Crop(int i, int k)
        {
            // Primeiro voto: a casa inteira. Os outros: centrados no desenho, com folga
            // para ゛ e ゜, e pelo menos do tamanho da casa (letra pequena segue pequena).
            var center = k == 0 ? cells[i] : glyphs[i];
            double f = crops[k];
            int side = k == 0 ? (int)(Math.Max(cells[i].W, cells[i].H) * f)
                : (int)Math.Max(Math.Max(glyphs[i].W, glyphs[i].H) * f, Math.Min(cells[i].W, cells[i].H) * 0.95);
            var box = new RectI(center.CenterX - side / 2, center.CenterY - side / 2, side, side);
            return LineImage.FromBox(image, RotatedBox.FromRect(box));
        }

        // Duas etapas: a casa inteira primeiro; os outros recortes so onde a leitura
        // ficou abaixo de 0,95. Leitura firme na primeira vale pelos tres votos.
        var firstReads = recognizer.Recognize(fresh.Select(i => Crop(i, 0)).ToList(), ct, kanaMask);
        var doubtful = Enumerable.Range(0, fresh.Count)
            .Where(f => firstReads[f].Confidence < FirmRead || firstReads[f].Text.Trim().Length != 1).ToList();
        var moreImages = doubtful.SelectMany(f => Enumerable.Range(1, perCell - 1).Select(k => Crop(fresh[f], k))).ToList();
        var moreReads = recognizer.Recognize(moreImages, ct, kanaMask);
        if (Environment.GetEnvironmentVariable("TT_GRID_DEBUG") == "1")
            Console.WriteLine($"   grade: {cells.Count} casas, {fresh.Count} lidas agora ({doubtful.Count} com 3 recortes), {anchors.Count} ja conhecidas");
        for (int f = 0; f < fresh.Count; f++)
        {
            int at = fresh[f] * perCell;
            for (int k = 0; k < perCell; k++) reads[at + k] = firstReads[f];
            int d = doubtful.BinarySearch(f);
            if (d >= 0)
                for (int k = 1; k < perCell; k++) reads[at + k] = moreReads[d * (perCell - 1) + k - 1];
            cache?.Add(keys[fresh[f]], reads.AsSpan(at, perCell).ToArray());
        }
        var sizes = glyphs.Select((g, i) => g == cells[i] ? 0.0 : Math.Max(g.W, g.H)).ToArray();
        var normal = sizes.Where(v => v > 0).OrderBy(v => v).ToArray();
        double typical = normal.Length == 0 ? 0 : normal[(int)(normal.Length * 0.6)];

        var result = new List<OcrLine>(others);
        result.AddRange(anchors);
        var accepted = new List<(int Index, string Text, float Confidence)>();
        for (int i = 0; i < cells.Count; i++)
        {
            var votes = new Dictionary<string, (float Sum, float Best)>();
            for (int k = 0; k < perCell; k++)
            {
                var r = reads[i * perCell + k];
                var t = r.Text.Trim();
                if (t.Length == 0) continue;
                var v = votes.GetValueOrDefault(t);
                votes[t] = (v.Sum + r.Confidence, Math.Max(v.Best, r.Confidence));
            }
            if (votes.Count == 0) continue;
            var (text, score) = votes.OrderByDescending(v => v.Value.Sum).Select(v => (v.Key, v.Value)).First();
            float confidence = score.Sum / perCell;
            if (Environment.GetEnvironmentVariable("TT_GRID_DEBUG") == "1")
                Console.WriteLine($"   casa [{cells[i].X},{cells[i].Y}] {confidence:F2} '{text}' tamanho {sizes[i]:F0}/{typical:F0} votos: " +
                    string.Join(" ", Enumerable.Range(0, perCell).Select(k => $"{reads[i * perCell + k].Text}:{reads[i * perCell + k].Confidence:F2}")));
            // Casa vazia, icone ou leitura sem confianca: fica de fora.
            if (confidence < 0.45 && score.Best < 0.6) continue;
            // Botoes de 2-3 letras (ex.: "カナ") ficam inteiros; mais que isso e erro de recorte.
            if (text.Length > 3) continue;
            // Letra desenhada bem menor que as outras: e a versao pequena (っ, ゃ, ぁ...).
            if (text.Length == 1 && typical > 0 && sizes[i] > 0 && sizes[i] < typical * 0.8)
                text = Kana.ToSmall(text[0]).ToString();
            accepted.Add((i, text, confidence));
        }

        // Tabela de kana: corrige leituras que contrariam a linha e a coluna.
        var texts = accepted.Select(a => a.Text).ToArray();
        var positions = accepted.Select(a => lattice[a.Index]).ToArray();
        TableCorrection(texts, positions, crossCenters);
        for (int k = 0; k < accepted.Count; k++)
        {
            int i = accepted[k].Index;
            var text = texts[k];
            float confidence = accepted[k].Confidence;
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
    /// Numa grade de kana as casas de uma mesma linha costumam ter a mesma consoante
    /// (がぎぐげご) e as de uma coluna a mesma vogal (ごぞどぼぽ), ou o contrario. Se as
    /// vizinhas de linha e de coluna concordam com folga (4 ou mais, 80%) e a casa
    /// contraria as duas, ela recebe a letra que a tabela indica. Corrige erros do
    /// modelo como ご lido como で e ず lido como す.
    /// </summary>
    public static void TableCorrection(string[] texts, (int Cross, int Along)[] positions, IReadOnlyList<double> crossCenters)
    {
        // Blocos de colunas separados por um vao maior (duas tabelas lado a lado).
        var block = new int[crossCenters.Count];
        var gaps = crossCenters.Zip(crossCenters.Skip(1), (a, b) => b - a).ToList();
        double typicalGap = gaps.Count == 0 ? 0 : gaps.OrderBy(g => g).ElementAt(gaps.Count / 2);
        for (int i = 1; i < crossCenters.Count; i++)
            block[i] = block[i - 1] + (gaps[i - 1] > typicalGap * 1.3 ? 1 : 0);

        var parts = new (bool Ok, char C, int V)[texts.Length];
        for (int i = 0; i < texts.Length; i++)
            parts[i] = texts[i].Length == 1 && Kana.TryParts(texts[i][0], out var c, out var v) ? (true, c, v) : (false, ' ', -1);

        (char? Consonant, int? Vowel) Dominant(IEnumerable<int> members)
        {
            var list = members.Where(m => parts[m].Ok).ToList();
            if (list.Count < 4) return (null, null);
            var c = list.GroupBy(m => parts[m].C).OrderByDescending(g => g.Count()).First();
            var v = list.GroupBy(m => parts[m].V).OrderByDescending(g => g.Count()).First();
            return (c.Count() >= list.Count * 0.8 ? c.Key : null, v.Count() >= list.Count * 0.8 ? v.Key : null);
        }

        var corrected = (string[])texts.Clone();
        for (int i = 0; i < texts.Length; i++)
        {
            if (!parts[i].Ok) continue;
            var (cross, along) = positions[i];
            var a = Dominant(Enumerable.Range(0, texts.Length).Where(j => j != i && positions[j].Along == along && block[positions[j].Cross] == block[cross]));
            var b = Dominant(Enumerable.Range(0, texts.Length).Where(j => j != i && positions[j].Cross == cross));
            // Uma direcao precisa dar a consoante e a outra a vogal.
            char? consonant; int? vowel;
            if (a.Consonant != null && b.Vowel != null && b.Consonant == null) { consonant = a.Consonant; vowel = b.Vowel; }
            else if (b.Consonant != null && a.Vowel != null && a.Consonant == null) { consonant = b.Consonant; vowel = a.Vowel; }
            else continue;
            if (parts[i].C == consonant && parts[i].V == vowel) continue;
            if (Kana.Compose(consonant.Value, vowel.Value, texts[i][0]) is { } fixedChar)
                corrected[i] = fixedChar.ToString();
        }
        Array.Copy(corrected, texts, texts.Length);
    }

    /// <summary>
    /// Caixa do desenho da letra dentro da casa, achada pelo contraste com a cor da
    /// borda da casa. Sem tinta visivel, devolve a propria casa.
    /// </summary>
    private static RectI GlyphBox(PixelBuffer image, RectI cell)
    {
        var c = cell.Inflate(-Math.Max(2, cell.W / 12), -Math.Max(2, cell.H / 12)).Intersect(image.Bounds);
        if (c.W < 6 || c.H < 6) return cell;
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
        return right < 0 ? cell : RectI.FromEdges(left, top, right + 1, bottom + 1);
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
