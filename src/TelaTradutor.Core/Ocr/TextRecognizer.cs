using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Ocr;

/// <summary>Linha de texto ja endireitada, com altura fixa, pronta para o reconhecedor.</summary>
public sealed class LineImage
{
    public const int Height = 48;
    public int Width { get; }
    public float[] Data { get; } // CHW, BGR, normalizado em [-1, 1]

    public LineImage(int width)
    {
        Width = width;
        Data = new float[3 * Height * width];
    }

    /// <summary>Grava a linha como BMP (depuracao).</summary>
    public void SaveBmp(string path)
    {
        int stride = (Width * 3 + 3) / 4 * 4;
        using var f = File.Create(path);
        using var w = new BinaryWriter(f);
        w.Write((ushort)0x4D42); w.Write(54 + stride * Height); w.Write(0); w.Write(54);
        w.Write(40); w.Write(Width); w.Write(Height); w.Write((ushort)1); w.Write((ushort)24);
        w.Write(0); w.Write(stride * Height); w.Write(2835); w.Write(2835); w.Write(0); w.Write(0);
        var row = new byte[stride];
        for (int y = Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < Width; x++)
                for (int c = 0; c < 3; c++)
                    row[x * 3 + c] = (byte)Math.Clamp((Data[c * Height * Width + y * Width + x] + 1f) * 127.5f, 0, 255);
            w.Write(row);
        }
    }

    /// <summary>Amostra uma caixa (possivelmente inclinada) da imagem.</summary>
    public static LineImage FromBox(PixelBuffer image, RotatedBox box, int maxWidth = 3200)
    {
        int w = Math.Clamp((int)MathF.Ceiling(Height * box.Width / Math.Max(1, box.Height)), 8, maxWidth);
        var line = new LineImage(w);
        float cos = MathF.Cos(box.Angle), sin = MathF.Sin(box.Angle);
        float stepU = box.Width / w, stepV = box.Height / Height;
        for (int y = 0; y < Height; y++)
        {
            float v = (y + 0.5f) * stepV - box.Height / 2;
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) * stepU - box.Width / 2;
                float sx = box.Cx + u * cos - v * sin - 0.5f;
                float sy = box.Cy + u * sin + v * cos - 0.5f;
                for (int c = 0; c < 3; c++)
                    line.Data[c * Height * w + y * w + x] = image.Sample(sx, sy, c) / 127.5f - 1f;
            }
        }
        return line;
    }

    /// <summary>Coluna vertical girada 90 graus no sentido anti-horario (padrao do PaddleOCR).</summary>
    public static LineImage FromRotatedColumn(PixelBuffer image, RotatedBox box)
    {
        int w = Math.Clamp((int)MathF.Ceiling(Height * box.Height / Math.Max(1, box.Width)), 8, 3200);
        var line = new LineImage(w);
        float stepDown = box.Height / w, stepAcross = box.Width / Height;
        float left = box.Cx - box.Width / 2, top = box.Cy - box.Height / 2;
        for (int y = 0; y < Height; y++)
        {
            // topo da linha girada = lado direito da coluna
            float sx = left + box.Width - (y + 0.5f) * stepAcross - 0.5f;
            for (int x = 0; x < w; x++)
            {
                float sy = top + (x + 0.5f) * stepDown - 0.5f;
                for (int c = 0; c < 3; c++)
                    line.Data[c * Height * w + y * w + x] = image.Sample(sx, sy, c) / 127.5f - 1f;
            }
        }
        return line;
    }

    /// <summary>
    /// Escrita vertical CJK: separa os caracteres da coluna pelos vaos horizontais e
    /// os remonta lado a lado, mantendo cada caractere em pe.
    /// </summary>
    public static LineImage? FromStackedColumn(PixelBuffer image, RotatedBox box)
    {
        var r = box.Bounds.Intersect(image.Bounds);
        if (r.W < 6 || r.H < r.W * 3 / 2) return null;
        var cells = SplitColumn(image, r);
        if (cells.Count < 2) return null;

        float scale = (float)Height / r.W;
        var widths = cells.Select(c => Math.Max(8, (int)MathF.Round(c.H * scale))).ToArray();
        // Celulas quadradas (um caractere por quadrado), centralizadas.
        int total = Math.Min(3200, widths.Sum(cw => Math.Max(cw, Height * 3 / 4)) + 8);
        var line = new LineImage(total);
        int cursor = 4;
        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            int slot = Math.Max(widths[i], Height * 3 / 4);
            int offsetY = (Height - Math.Min(Height, widths[i])) / 2;
            for (int y = 0; y < Height; y++)
            {
                float sy = cell.Y + (y - offsetY + 0.5f) / scale - 0.5f;
                sy = Math.Clamp(sy, cell.Y, cell.Bottom - 1);
                for (int x = 0; x < slot && cursor + x < total; x++)
                {
                    float sx = cell.X + x / scale;
                    sx = Math.Min(sx, cell.Right - 1);
                    for (int c = 0; c < 3; c++)
                        line.Data[c * Height * total + y * total + cursor + x] = image.Sample(sx, sy, c) / 127.5f - 1f;
                }
            }
            cursor += slot;
            if (cursor >= total) break;
        }
        return line;
    }

    private static List<RectI> SplitColumn(PixelBuffer image, RectI r)
    {
        // "Tinta" de cada linha de pixels = contraste horizontal.
        var ink = new int[r.H];
        for (int y = 0; y < r.H; y++)
        {
            int min = 255, max = 0;
            for (int x = r.X; x < r.Right; x++)
            {
                int l = image.Luma(x, r.Y + y);
                if (l < min) min = l;
                if (l > max) max = l;
            }
            ink[y] = max - min;
        }
        int threshold = Math.Max(24, ink.Max() / 5);
        var runs = new List<(int Start, int End)>();
        int start = -1;
        for (int y = 0; y <= r.H; y++)
        {
            bool on = y < r.H && ink[y] >= threshold;
            if (on && start < 0) start = y;
            else if (!on && start >= 0) { runs.Add((start, y)); start = -1; }
        }
        // Caracteres como "二" tem vaos internos: junta pedacos ate ficar quase quadrado.
        float glyph = r.W * 0.8f;
        var merged = new List<(int Start, int End)>();
        foreach (var run in runs)
        {
            if (merged.Count > 0 && run.End - merged[^1].Start <= glyph * 1.15f)
                merged[^1] = (merged[^1].Start, run.End);
            else merged.Add(run);
        }
        var cells = new List<RectI>();
        foreach (var (s, e) in merged)
        {
            int pieces = Math.Max(1, (int)MathF.Round((e - s) / glyph));
            for (int p = 0; p < pieces; p++)
            {
                int a = s + (e - s) * p / pieces, b = s + (e - s) * (p + 1) / pieces;
                if (b - a >= 3) cells.Add(new RectI(r.X, r.Y + a, r.W, b - a));
            }
        }
        return cells;
    }
}

/// <summary>Reconhece caracteres (modelo PP-OCR rec, decodificacao CTC).</summary>
public sealed class TextRecognizer : IDisposable
{
    // Testado: faixas mais finas pioram (mais execucoes, cada uma com ~40 ms fixos).
    private static readonly int[] WidthBuckets = { 160, 320, 480, 640, 960, 1280, 1920, 2560, 3200 };
    private readonly OnnxModel _model;
    private readonly List<string> _chars;
    /// <summary>Entrada de uma linha so, por largura: reaproveitada a cada leitura.</summary>
    private readonly Dictionary<int, float[]> _single = new();
    private double _prepareMs;

    public bool UsingGpu => _model.UsingGpu;
    public string? GpuFailure => _model.GpuFailure;
    public ModelWork Work => _model.Work with { PrepareMs = _prepareMs };
    public string Sessions => _model.Sessions;

    /// <summary>Ver <see cref="OnnxModel.Tend"/>.</summary>
    public Task Tend() => _model.Tend();

    /// <summary>Ver <see cref="OnnxModel.Shrink"/>.</summary>
    public Task Shrink() => _model.Shrink();

    /// <summary>Ver <see cref="OnnxModel.Rest"/>.</summary>
    public Task Rest() => _model.Rest();

    /// <summary>
    /// Roda em branco o lote de linhas curtas, que fica sendo o formato compilado da sessao
    /// geral. Sem passar por <see cref="Recognize"/>: aquecimento nao conta como uso de largura nenhuma.
    /// </summary>
    public void Warmup()
    {
        var blank = Enumerable.Range(0, 8).Select(_ => new LineImage(160)).ToList();
        Run(blank, Enumerable.Range(0, 8).ToArray(), 8, 160, new float[8 * 3 * LineImage.Height * 160], new RecognizedText[8], null);
    }

    /// <param name="ownSlots">Larguras que podem ter sessao propria na placa de video (uma linha por execucao).</param>
    public TextRecognizer(string modelDir, ComputeDevice device, int ownSlots = 0, Func<SessionFactory, SessionFactory>? sessions = null,
        Func<long>? freeMb = null)
    {
        _model = new OnnxModel(Path.Combine(modelDir, "inference.onnx"), device, ownSlots, sessions, freeMb, many: true);
        _chars = CharDictionary.Load(Path.Combine(modelDir, "inference.yml"));
        _notJapanese = NotJapanese(_chars);
        _japanese = MaskFor(s => !(s.Length == 1 && _notJapanese.Contains(s[0])));
        var at = Enumerable.Range(0, _chars.Count).Where(i => _chars[i].Length == 1).GroupBy(i => _chars[i][0]).ToDictionary(g => g.Key, g => g.First() + 1);
        _widths = new int[_chars.Count + 1];
        foreach (var (c, i) in at)
            if (c is >= '!' and <= '~' && at.TryGetValue((char)(c + 0xFEE0), out int wide)) (_widths[i], _widths[wide]) = (wide, i);
        _shapes = Enumerable.Range(0, _chars.Count).Where(i => _chars[i].Length == 1 && Kana.IsKatakana(Kana.Shape(_chars[i][0])))
            .GroupBy(i => Kana.Shape(_chars[i][0])).ToDictionary(g => g.Key, g => g.Select(i => i + 1).ToArray());
    }

    // O modelo le chines e japones juntos; em imagem borrada troca ideogramas japoneses
    // por formas do chines simplificado (勉強 -> 勉强, 約 -> 约, 電話 -> 電话).
    private readonly HashSet<char> _notJapanese;
    private readonly bool[] _japanese;
    /// <summary>De cada katakana, as classes do modelo que tem o desenho dele. Ver AsKatakana.</summary>
    private readonly Dictionary<char, int[]> _shapes;
    /// <summary>De cada sinal, a classe do mesmo sinal na outra largura ("?" e "？"); 0 = nao ha.</summary>
    private readonly int[] _widths;

    private static bool IsIdeograph(char c) => c is >= '一' and <= '鿿' or >= '㐀' and <= '䶿';

    /// <summary>Ideogramas fora do Shift-JIS (cp932): nao fazem parte da escrita japonesa comum.</summary>
    private static HashSet<char> NotJapanese(List<string> chars)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var sjis = Encoding.GetEncoding(932, new EncoderReplacementFallback("?"), new DecoderReplacementFallback("?"));
        var set = new HashSet<char>();
        foreach (var s in chars)
            if (s.Length == 1 && IsIdeograph(s[0]) && sjis.GetString(sjis.GetBytes(s)) != s) set.Add(s[0]);
        return set;
    }

    /// <summary>Linha com kana e algum ideograma que o japones nao usa: leitura chinesa por engano.</summary>
    private bool LooksMixedJapanese(string text)
    {
        bool kana = false, foreign = false;
        foreach (var c in text)
        {
            if (c is >= 'ぁ' and <= 'ゟ' or >= 'ァ' and <= 'ヺ') kana = true;
            else if (_notJapanese.Contains(c)) foreign = true;
        }
        return kana && foreign;
    }

    private static int Bucket(int width)
    {
        foreach (var b in WidthBuckets) if (width <= b) return b;
        return WidthBuckets[^1];
    }

    /// <summary>
    /// Mascara de classes permitidas (o vazio do CTC sempre e permitido). Restringir a
    /// leitura ao que pode aparecer (ex.: so kana numa grade de letras) evita trocas
    /// como "く" lida como "&lt;".
    /// </summary>
    public bool[] MaskFor(Func<string, bool> allowed)
    {
        var mask = new bool[_chars.Count + 2];
        mask[0] = true;
        for (int i = 0; i < _chars.Count; i++) mask[i + 1] = allowed(_chars[i]);
        return mask;
    }

    /// <summary>Medido: lotes de ate ~5000 colunas de pixels rendem bem na GPU.</summary>
    private const int PixelBudget = 5120;

    /// <summary>
    /// Linhas por lote numa largura. Onde ha sessoes proprias o lote e a metade: a
    /// reserva de memoria de video da sessao geral cresce com o maior lote que ja passou por
    /// ela (medido no modelo medio: 395 MB com os lotes inteiros, 261 MB com as metades), e
    /// e essa diferenca que deixa as sessoes proprias caberem no limite de memoria.
    /// </summary>
    public static int BatchSize(int width, bool pooled) => Math.Clamp((pooled ? PixelBudget / 2 : PixelBudget) / width, 1, 16);

    /// <summary>
    /// Maior largura com direito a sessao propria. Medido no modelo medio: a sessao
    /// de uma linha custa de 91 MB (160 px) a 153 MB (960 px) de memoria de video; nas larguras
    /// acima passa de 170 MB, e chega a 236 MB na de 3200 px.
    /// </summary>
    private const int OwnMaxWidth = 960;

    /// <summary>No processador: o vazio depois da ultima letra, e de quanto em quanto a largura cresce.</summary>
    private const int Tail = 24, Grain = 32;

    public RecognizedText[] Recognize(IReadOnlyList<LineImage> lines, CancellationToken ct = default, bool[]? allowed = null)
    {
        var results = new RecognizedText[lines.Count];
        if (!_model.UsingGpu)
        {
            ReadApart(lines, results, allowed, ct);
            return results;
        }
        // Lotes por faixa de largura. Testado e descartado: misturar larguras para encher
        // lotes (mais lento e lia pior) e faixas mais finas (mais execucoes).
        foreach (var group in Enumerable.Range(0, lines.Count).GroupBy(i => Bucket(lines[i].Width)))
        {
            int batchSize = BatchSize(group.Key, _model.Pooled);
            foreach (var chunk in group.Chunk(batchSize))
            {
                ct.ThrowIfCancellationRequested();
                RunBatch(lines, chunk, group.Key, batchSize, results, allowed);
            }
        }
        return results;
    }

    /// <summary>
    /// No processador nao ha formato a compilar: cada linha vai sozinha, na largura dela, e varias ao mesmo tempo, uma por nucleo.
    /// Medido (40 linhas, 4 nucleos): 368 ms, contra 630 em lotes por faixa de largura, que gastam com o vazio do fim das linhas.
    /// </summary>
    private void ReadApart(IReadOnlyList<LineImage> lines, RecognizedText[] results, bool[]? allowed, CancellationToken ct)
    {
        if (lines.Count == 0) return;
        int cores = Math.Min(OrtSession.Cores, lines.Count);
        void One(int i)
        {
            int width = (lines[i].Width + Tail + Grain - 1) / Grain * Grain;
            Run(lines, new[] { i }, 1, width, new float[3 * LineImage.Height * width], results, allowed, 1.0 / cores);
        }
        // As compridas primeiro: nenhuma sobra para o fim, com os outros nucleos parados.
        var order = Enumerable.Range(0, lines.Count).OrderByDescending(i => lines[i].Width).ToList();
        if (cores == 1)
        {
            foreach (int i in order) { ct.ThrowIfCancellationRequested(); One(i); }
            return;
        }
        try
        {
            Parallel.ForEach(Partitioner.Create(order, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = cores, CancellationToken = ct }, One);
        }
        catch (AggregateException ex) { ExceptionDispatchInfo.Throw(ex.InnerExceptions[0]); }
    }

    private void RunBatch(IReadOnlyList<LineImage> lines, int[] indexes, int width, int batchSize, RecognizedText[] results, bool[]? allowed)
    {
        const int h = LineImage.Height;
        // Largura com caminho rapido: uma linha por execucao, sempre no mesmo formato. Medido:
        // 10 a 31 ms por linha, contra 55 a 90 ms de qualquer lote fora do formato guardado.
        if (_model.OneByOne(new[] { 1, 3, h, width }, indexes.Length, mayOwn: width <= OwnMaxWidth))
        {
            if (!_single.TryGetValue(width, out var one)) _single[width] = one = new float[3 * h * width];
            foreach (int index in indexes)
            {
                Array.Clear(one);
                Run(lines, new[] { index }, 1, width, one, results, allowed);
            }
            return;
        }
        // Na GPU o lote e completado ate a proxima potencia de 2 (1, 2, 4, 8, 16), e nao sempre
        // ate o maximo: sao menos formatos diferentes, e so o que a sessao geral guarda
        // compilado roda sem o pedagio de 40 a 100 ms por execucao (ver ShapePlan).
        int n = _model.UsingGpu ? Math.Min(batchSize, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)indexes.Length)) : indexes.Length;
        Run(lines, indexes, n, width, new float[n * 3 * h * width], results, allowed);
    }

    private void Run(IReadOnlyList<LineImage> lines, int[] indexes, int n, int width, float[] input, RecognizedText[] results, bool[]? allowed, double share = 1)
    {
        const int h = LineImage.Height;
        long start = Stopwatch.GetTimestamp();
        for (int b = 0; b < indexes.Length; b++)
        {
            var line = lines[indexes[b]];
            int copy = Math.Min(line.Width, width);
            for (int c = 0; c < 3; c++)
                for (int y = 0; y < h; y++)
                    Array.Copy(line.Data, (c * h + y) * line.Width, input, ((b * 3 + c) * h + y) * width, copy);
        }
        lock (_single) _prepareMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds * share;

        _model.Run(input, new[] { n, 3, h, width }, (data, shape) =>
        {
            int steps = (int)shape[1], classes = (int)shape[2];
            for (int b = 0; b < indexes.Length; b++)
            {
                var read = Decode(data, b * steps * classes, steps, classes, allowed);
                // Japones lido com ideogramas chineses: decodifica de novo (sem rodar o modelo)
                // so com caracteres japoneses; o modelo costuma ter o certo logo atras.
                if (allowed == null && LooksMixedJapanese(read.Text))
                    read = Decode(data, b * steps * classes, steps, classes, _japanese);
                else if (allowed == null && Kana.Short(read.Text))
                    read = AsKatakana(data, b * steps * classes, steps, classes, read);
                else if (allowed == null && read.Text is ("え" or "元"))
                    read = AsSurprise(data, b * steps * classes, steps, classes, read);
                results[indexes[b]] = read;
            }
            return indexes.Length;
        }, share);
    }

    private RecognizedText Decode(ReadOnlySpan<float> data, int offset, int steps, int classes, bool[]? allowed = null)
    {
        var sb = new StringBuilder();
        double sum = 0; int count = 0, previous = 0;
        for (int t = 0; t < steps; t++)
        {
            var row = data.Slice(offset + t * classes, classes);
            int best = System.Numerics.Tensors.TensorPrimitives.IndexOfMax(row);
            // Com mascara: se o mais provavel e um caractere proibido, fica o melhor permitido.
            if (allowed != null && best != 0 && !(best < allowed.Length && allowed[best]))
            {
                int alt = -1;
                for (int k = 1; k < row.Length && k < allowed.Length; k++)
                    if (allowed[k] && (alt < 0 || row[k] > row[alt])) alt = k;
                best = alt < 0 ? 0 : alt;
            }
            if (best != 0 && best != previous)
            {
                // 0 = vazio (CTC); apos o dicionario vem o espaco.
                var ch = best - 1 < _chars.Count ? _chars[best - 1] : " ";
                sb.Append(ch);
                // Espacos nao contam: uma linha so de espacos nao e leitura confiante.
                if (!string.IsNullOrWhiteSpace(ch))
                {
                    // Com mascara, a confianca e medida so entre os caracteres permitidos.
                    float p = row[best];
                    // "?" e "？" sao a mesma letra em duas larguras, e o modelo divide a certeza entre elas.
                    if (allowed == null && best < _widths.Length && _widths[best] is > 0 and var other) p += row[other];
                    if (allowed != null)
                    {
                        float total = 0;
                        for (int k = 0; k < row.Length && k < allowed.Length; k++) if (allowed[k]) total += row[k];
                        if (total > 0) p /= total;
                    }
                    sum += p; count++;
                }
            }
            previous = best;
        }
        return new RecognizedText(ArabicOrder(sb.ToString().Trim()), count == 0 ? 0 : (float)(sum / count));
    }

    /// <summary>Com quanto de certeza, no minimo, o modelo tem de ter pensado no katakana para ele valer: ao lado de outro katakana, e sem nenhum.</summary>
    private const double Hint = 0.004, AloneHint = 0.012;

    /// <summary>
    /// Uma palavra curta em katakana. ミ e 三, カ e 力, ロ e 口 tem o mesmo desenho, e o modelo divide a certeza entre os dois: "ミカ" saia com 56% e
    /// era recusada. A certeza que conta e a do desenho, a soma dos dois. A letra trocada volta a ser katakana se o modelo pensou nele.
    /// </summary>
    private RecognizedText AsKatakana(ReadOnlySpan<float> data, int offset, int steps, int classes, RecognizedText read)
    {
        var text = new StringBuilder();
        double sure = 0, hint = 0;
        int changed = 0, previous = 0;
        for (int t = 0; t < steps; t++)
        {
            var row = data.Slice(offset + t * classes, classes);
            int best = System.Numerics.Tensors.TensorPrimitives.IndexOfMax(row);
            if (best != 0 && best != previous && best - 1 < _chars.Count && _chars[best - 1] is { Length: 1 } seen)
            {
                char kana = Kana.Shape(seen[0]);
                double own = 0, all = 0;
                foreach (int k in _shapes.GetValueOrDefault(kana, [best]))
                {
                    all += row[k];
                    if (_chars[k - 1][0] == kana) own = row[k];
                }
                if (kana != seen[0]) { hint += Math.Log(Math.Max(own, 1e-9)); changed++; }
                text.Append(kana);
                sure += all;
            }
            previous = best;
        }
        if (text.Length == 0 || changed > 0 && Math.Exp(hint / changed) < (read.Text.Any(Kana.IsKatakana) ? Hint : AloneHint)) return read;
        return new RecognizedText(text.ToString(), (float)(sure / text.Length));
    }

    /// <summary>
    /// "え" sozinho, um susto que comeca tanta fala, sai como "元" ou dividido com ele: 13 de 14 eram recusados. Medido em 7 letras: onde esta escrito
    /// "元", o modelo quase nao pensa em "え" (menos de 0,0005); onde esta escrito "え", pensa sempre (0,003 ou mais).
    /// </summary>
    private RecognizedText AsSurprise(ReadOnlySpan<float> data, int offset, int steps, int classes, RecognizedText read)
    {
        int e = _chars.IndexOf("え") + 1, origin = _chars.IndexOf("元") + 1;
        if (e == 0 || origin == 0) return read;
        var (kana, both) = (0f, 0f);
        for (int t = 0; t < steps; t++)
        {
            var row = data.Slice(offset + t * classes, classes);
            if (row[e] + row[origin] > both) (kana, both) = (row[e], row[e] + row[origin]);
        }
        return new RecognizedText(kana >= 0.002f ? "え" : "元", both);
    }

    private static bool IsArabic(char c) => c is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﻿';

    /// <summary>
    /// O reconhecedor le da esquerda para a direita; em arabe a ordem logica e a
    /// inversa, mantendo numeros e trechos latinos no sentido original.
    /// </summary>
    public static string ArabicOrder(string visual)
    {
        int arabic = 0, letters = 0;
        foreach (var c in visual)
        {
            if (!char.IsLetter(c)) continue;
            letters++;
            if (IsArabic(c)) arabic++;
        }
        if (arabic == 0 || arabic * 2 < letters) return visual;

        var chars = visual.ToCharArray();
        Array.Reverse(chars);
        for (int i = 0; i < chars.Length;)
        {
            if (!char.IsAsciiLetterOrDigit(chars[i])) { i++; continue; }
            int j = i;
            while (j < chars.Length && (char.IsAsciiLetterOrDigit(chars[j]) || chars[j] is '.' or ',' or ':' or '/')) j++;
            while (j > i && !char.IsAsciiLetterOrDigit(chars[j - 1])) j--;
            Array.Reverse(chars, i, j - i);
            i = j;
        }
        // Normaliza as formas de apresentacao (letras ligadas) para letras comuns.
        return new string(chars).Normalize(NormalizationForm.FormKC);
    }

    public void Dispose() => _model.Dispose();
}
