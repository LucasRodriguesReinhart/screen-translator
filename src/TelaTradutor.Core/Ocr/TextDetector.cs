using System.Diagnostics;
using System.Numerics.Tensors;

namespace TelaTradutor.Core.Ocr;

/// <summary>Localiza regioes com texto (modelo PP-OCR det).</summary>
public sealed class TextDetector : IDisposable
{
    private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
    private static readonly float[] Std = { 0.229f, 0.224f, 0.225f };
    private readonly OnnxModel _model;
    /// <summary>O mesmo modelo no processador, para quando a placa de video demora. Ver <see cref="SparePace"/>.</summary>
    private readonly OnnxModel? _spare;
    private readonly SparePace _pace = new();
    /// <summary>A execucao que a placa de video nao entregou a tempo, ainda em andamento.</summary>
    private Task _late = Task.CompletedTask;
    private readonly Inputs _inputs = new();
    private readonly bool _grain;
    private double _prepareMs;

    public bool UsingGpu => _model.UsingGpu;
    public string? GpuFailure => _model.GpuFailure;
    public ModelWork Work => _model.Work + (_spare?.Work ?? default) with { PrepareMs = _prepareMs };
    public string Sessions => _model.Sessions + (_spare == null || !UsingGpu ? "" : $"; reserva na CPU: {_pace}");

    /// <summary>A placa de video esta presa numa execucao: mexer no modelo agora faria esperar por ela.</summary>
    private bool Stuck => !_late.IsCompleted;

    /// <summary>A proxima leitura deve sair no processador, que nao compila formatos: quanto menor a area, menos ela demora.</summary>
    public bool AnyShape => !UsingGpu || _spare != null && (Stuck || _pace.Behind);

    /// <summary>Ver <see cref="OnnxModel.Tend"/>.</summary>
    public Task Tend() => Stuck ? Task.CompletedTask : _model.Tend();

    /// <summary>Ver <see cref="OnnxModel.Rest"/>.</summary>
    public Task Rest()
    {
        _inputs.Clear();
        return Stuck ? Task.CompletedTask : _model.Rest();
    }

    /// <param name="spare">Mantem tambem uma copia no processador, que assume quando a placa de video demora.</param>
    /// <param name="grain">Poe um granulado leve na copia que o modelo le. Ver <see cref="Speckle"/>.</param>
    public TextDetector(string modelDir, ComputeDevice device, Func<SessionFactory, SessionFactory>? sessions = null, Func<long>? freeMb = null, bool spare = false, bool grain = false)
    {
        _grain = grain;
        var path = Path.Combine(modelDir, "inference.onnx");
        _model = new OnnxModel(path, device, sessions: sessions, freeMb: freeMb);
        if (spare && _model.UsingGpu) _spare = new OnnxModel(path, ComputeDevice.Cpu, sessions: sessions);
    }

    /// <summary>Mede o processador, para saber quanto vale a pena esperar pela placa de video.</summary>
    public void Warmup(PixelBuffer image, RectI roi, OcrOptions options)
    {
        if (_spare == null) return;
        // A primeira execucao e sempre mais lenta: nao serve de medida.
        for (int i = 0; i < 2; i++)
        {
            var (input, shape, _) = Prepare(image, roi, options);
            double took = Time(() => Extract(_spare, input, shape, options));
            if (i > 0) _pace.Spare(took, shape);
            _inputs.Return(input);
        }
    }

    /// <summary>Detecta texto dentro de <paramref name="roi"/>; devolve caixas em coordenadas da imagem.</summary>
    public List<DetectedBox> Detect(PixelBuffer image, RectI roi, OcrOptions options)
    {
        roi = roi.Intersect(image.Bounds);
        if (roi.W < 4 || roi.H < 4) return new();

        long start = Stopwatch.GetTimestamp();
        var (input, shape, inv) = Prepare(image, roi, options);
        _prepareMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        var (boxes, pw, ph) = RunFastest(input, shape, options);
        float kx = (float)shape[3] / pw * inv, ky = (float)shape[2] / ph * inv;
        var result = new List<DetectedBox>(boxes.Count);
        foreach (var b in boxes)
        {
            var r = b.Box;
            var mapped = new RotatedBox(roi.X + r.Cx * kx, roi.Y + r.Cy * ky, r.Width * kx, r.Height * ky, r.Angle);
            if (mapped.Bounds.Intersect(roi).IsEmpty) continue;
            result.Add(b with { Box = mapped });
        }
        return result;
    }

    private readonly record struct Found(List<DetectedBox> Boxes, int Width, int Height);

    private static Found Extract(OnnxModel model, float[] input, int[] shape, OcrOptions options) => model.Run(input, shape, (prob, dims) =>
    {
        int h = (int)dims[^2], w = (int)dims[^1];
        return new Found(DbPostProcessor.Extract(prob, w, h, options.DetThreshold, options.DetBoxThreshold, options.DetUnclipRatio), w, h);
    });

    private static double Time(Action run)
    {
        long start = Stopwatch.GetTimestamp();
        run();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>
    /// A placa de video le a tela inteira em 44 ms quando esta livre (medido numa RX 6600), mas com um jogo ou um navegador
    /// pesado a mesma leitura ja levou 3 segundos no computador de quem usa. Ela tem um prazo: passou dele, o processador faz a mesma conta.
    /// </summary>
    private Found RunFastest(float[] input, int[] shape, OcrOptions options)
    {
        if (_spare == null || !_model.UsingGpu)
        {
            try { return Extract(_model, input, shape, options); }
            finally { _inputs.Return(input); }
        }
        Found? found = null;
        bool shared = false;
        if (!Stuck && _pace.Ask(shape, Environment.TickCount64, out int wait))
        {
            var run = Task.Run(() =>
            {
                Found own = default;
                double took = Time(() => own = Extract(_model, input, shape, options));
                _pace.Card(took, shape);
                return own;
            });
            if (wait != 0 && Task.WaitAny(new Task[] { run }, wait) == 0) found = run.GetAwaiter().GetResult();
            else
            {
                shared = true;
                _late = run.ContinueWith(late => _ = late.Exception, TaskScheduler.Default);
            }
        }
        if (found is { } ready)
        {
            _inputs.Return(input);
            return ready;
        }
        double spent = Time(() => found = Extract(_spare, input, shape, options));
        _pace.Spare(spent, shape);
        // A placa ainda pode estar lendo esta entrada: so volta a ser usada se ela nem comecou.
        if (!shared) _inputs.Return(input);
        return found!.Value;
    }

    /// <summary>A entrada do modelo, o formato dela e quantos pontos da tela cabem em cada ponto dela.</summary>
    private (float[] Input, int[] Shape, float Inverse) Prepare(PixelBuffer image, RectI roi, OcrOptions options)
    {
        float scale = options.DetectScale;
        float longSide = Math.Max(roi.W, roi.H) * scale;
        if (longSide > options.MaxDetectSide) scale *= options.MaxDetectSide / longSide;

        // O modelo exige multiplos de 32. Arredondar para cima e completar com
        // borda evita distorcer os caracteres.
        int sw = Math.Max(1, (int)MathF.Round(roi.W * scale));
        int sh = Math.Max(1, (int)MathF.Round(roi.H * scale));
        int w = (sw + 31) / 32 * 32, h = (sh + 31) / 32 * 32;
        w = Math.Max(w, 64); h = Math.Max(h, 64);

        var input = _inputs.Rent(3 * w * h);
        // O preenchimento e neutro: zero apos normalizar.
        if (sw < w || sh < h) Array.Clear(input);
        float inv = 1f / scale;
        // Sem reducao (monitores ate 2560 px) cada pixel da entrada e um pixel da tela: a
        // conversao vira uma consulta a tabela, com o mesmo resultado da interpolacao.
        if (scale == 1f) CopyExact(image, roi, input, w, h);
        else Parallel.For(0, Math.Min(h, sh), y =>
        {
            float srcY = roi.Y + Math.Min((y + 0.5f) * inv - 0.5f, roi.H - 1);
            for (int x = 0; x < Math.Min(w, sw); x++)
            {
                float srcX = roi.X + Math.Min((x + 0.5f) * inv - 0.5f, roi.W - 1);
                for (int c = 0; c < 3; c++)
                    input[c * w * h + y * w + x] = (image.Sample(srcX, srcY, c) / 255f - Mean[c]) / Std[c];
            }
        });
        if (_grain) Speckle(input, w, h, Math.Min(w, sw), Math.Min(h, sh));
        return (input, new[] { 1, 3, h, w }, inv);
    }

    /// <summary>Valor normalizado de cada nivel (0..255) em cada canal.</summary>
    private static readonly float[][] Levels = Enumerable.Range(0, 3)
        .Select(c => Enumerable.Range(0, 256).Select(v => (v / 255f - Mean[c]) / Std[c]).ToArray()).ToArray();

    private static void CopyExact(PixelBuffer image, RectI roi, float[] input, int w, int h)
    {
        float[] blue = Levels[0], green = Levels[1], red = Levels[2];
        int plane = w * h;
        for (int y = 0; y < roi.H; y++)
        {
            var row = image.Data.AsSpan(((roi.Y + y) * image.Width + roi.X) * 4, roi.W * 4);
            var b = input.AsSpan(y * w, roi.W);
            var g = input.AsSpan(plane + y * w, roi.W);
            var r = input.AsSpan(2 * plane + y * w, roi.W);
            for (int x = 0; x < b.Length; x++)
            {
                b[x] = blue[row[x * 4]];
                g[x] = green[row[x * 4 + 1]];
                r[x] = red[row[x * 4 + 2]];
            }
        }
    }

    private const int Tile = 64;
    /// <summary>O granulado: 64 linhas de 64 pontos para cada canal, com desvio de 3 niveis em 255. Sempre o mesmo, para a mesma tela dar sempre a mesma leitura.</summary>
    private static readonly float[][] Grain = MakeGrain();

    private static float[][] MakeGrain()
    {
        var random = new Random(7);
        var levels = Enumerable.Range(0, Tile * Tile).Select(_ => 3 * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble())).ToArray();
        return Std.Select(s => levels.Select(v => (float)(v / 255 / s)).ToArray()).ToArray();
    }

    /// <summary>Lado dos quadrados em que a tela e olhada, em pontos da entrada, e quanto um quadrado liso pode variar, em niveis.</summary>
    private const int Cell = 32, Even = 6;
    /// <summary>Fundo que o modelo leve conhece: quase preto (ate aqui em todos os canais) ou quase branco (daqui para cima em todos).</summary>
    private const int Dark = 28, Light = 232;

    /// <summary>
    /// O modelo leve aprendeu com fotos e com papel, e nelas um fundo colorido ou cinza nunca e liso de verdade. Numa tela quase vazia dessas ele nao
    /// via uma palavra sozinha: 154 perdidas em 432 (16 pares de cores, 3 letras, 3 tamanhos). Com um granulado que o olho nao percebe, 2. So leva o
    /// granulado o que e liso e colorido, e os quadrados em volta, onde esta a palavra: pagina branca ou preta, foto e desenho ficam como sao.
    /// </summary>
    private static void Speckle(float[] input, int w, int h, int width, int height)
    {
        int columns = (width + Cell - 1) / Cell, rows = (height + Cell - 1) / Cell, plane = w * h;
        var plain = new bool[columns * rows];
        Parallel.For(0, rows, row => { for (int column = 0; column < columns; column++) plain[row * columns + column] = Plain(column * Cell, row * Cell); });
        Parallel.For(0, rows, row =>
        {
            for (int column = 0; column < columns; column++)
            {
                bool near = false;
                for (int y = Math.Max(0, row - 1); y <= Math.Min(rows - 1, row + 1); y++)
                    for (int x = Math.Max(0, column - 1); x <= Math.Min(columns - 1, column + 1); x++) near |= plain[y * columns + x];
                if (!near) continue;
                int left = column * Cell, length = Math.Min(Cell, width - left);
                for (int c = 0; c < 3; c++)
                    for (int y = row * Cell; y < Math.Min(height, (row + 1) * Cell); y++)
                    {
                        var part = input.AsSpan(c * plane + y * w + left, length);
                        TensorPrimitives.Add(part, Grain[c].AsSpan(y % Tile * Tile + left % Tile, length), part);
                    }
            }
        });

        bool Plain(int left, int top)
        {
            var (low, high) = (255f, 0f);
            for (int c = 0; c < 3; c++)
            {
                float level = (input[c * plane + top * w + left] * Std[c] + Mean[c]) * 255;
                (low, high) = (Math.Min(low, level), Math.Max(high, level));
            }
            if (high <= Dark || low >= Light) return false;
            int length = Math.Min(Cell, width - left), bottom = Math.Min(height, top + Cell);
            for (int c = 0; c < 3; c++)
            {
                var (least, most) = (float.MaxValue, float.MinValue);
                for (int y = top; y < bottom; y++)
                {
                    var part = input.AsSpan(c * plane + y * w + left, length);
                    (least, most) = (Math.Min(least, TensorPrimitives.Min(part)), Math.Max(most, TensorPrimitives.Max(part)));
                    if ((most - least) * Std[c] * 255 > Even + 0.5f) return false;
                }
            }
            return true;
        }
    }

    public void Dispose()
    {
        _model.Dispose();
        _spare?.Dispose();
    }

    /// <summary>
    /// Vetores de entrada usados de novo. O da tela inteira tem 25 MB: um novo a cada leitura fazia o programa parar para
    /// limpar a memoria (medido no computador de quem usa: 262 limpezas, 2,8 s parado).
    /// </summary>
    private sealed class Inputs
    {
        private const int Most = 2;
        private readonly List<float[]> _free = new();

        public float[] Rent(int length)
        {
            lock (_free)
            {
                int at = _free.FindIndex(f => f.Length == length);
                if (at < 0) return new float[length];
                var found = _free[at];
                _free.RemoveAt(at);
                return found;
            }
        }

        public void Return(float[] input)
        {
            lock (_free)
            {
                _free.Add(input);
                if (_free.Count > Most) _free.RemoveAt(0);
            }
        }

        public void Clear() { lock (_free) _free.Clear(); }
    }
}
