using System.Diagnostics;

namespace TelaTradutor.Core.Ocr;

/// <summary>Localiza regioes com texto (modelo PP-OCR det).</summary>
public sealed class TextDetector : IDisposable
{
    private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
    private static readonly float[] Std = { 0.229f, 0.224f, 0.225f };
    private readonly OnnxModel _model;
    private double _prepareMs;

    public bool UsingGpu => _model.UsingGpu;
    public string? GpuFailure => _model.GpuFailure;
    public ModelWork Work => _model.Work with { PrepareMs = _prepareMs };
    public string Sessions => _model.Sessions;

    /// <summary>Ver <see cref="OnnxModel.Tend"/>.</summary>
    public Task Tend() => _model.Tend();

    /// <summary>Ver <see cref="OnnxModel.Rest"/>.</summary>
    public Task Rest() => _model.Rest();

    public TextDetector(string modelDir, ComputeDevice device, Func<SessionFactory, SessionFactory>? sessions = null, Func<long>? freeMb = null) =>
        _model = new OnnxModel(Path.Combine(modelDir, "inference.onnx"), device, sessions: sessions, freeMb: freeMb);

    /// <summary>Detecta texto dentro de <paramref name="roi"/>; devolve caixas em coordenadas da imagem.</summary>
    public List<DetectedBox> Detect(PixelBuffer image, RectI roi, OcrOptions options)
    {
        roi = roi.Intersect(image.Bounds);
        if (roi.W < 4 || roi.H < 4) return new();

        float scale = options.DetectScale;
        float longSide = Math.Max(roi.W, roi.H) * scale;
        if (longSide > options.MaxDetectSide) scale *= options.MaxDetectSide / longSide;

        // O modelo exige multiplos de 32. Arredondar para cima e completar com
        // borda evita distorcer os caracteres.
        int sw = Math.Max(1, (int)MathF.Round(roi.W * scale));
        int sh = Math.Max(1, (int)MathF.Round(roi.H * scale));
        int w = (sw + 31) / 32 * 32, h = (sh + 31) / 32 * 32;
        w = Math.Max(w, 64); h = Math.Max(h, 64);

        long start = Stopwatch.GetTimestamp();
        var input = new float[3 * w * h];
        float inv = 1f / scale;
        // Sem reducao (monitores ate 2560 px) cada pixel da entrada e um pixel da tela: a
        // conversao vira uma consulta a tabela, com o mesmo resultado da interpolacao.
        if (scale == 1f) CopyExact(image, roi, input, w, h);
        else Parallel.For(0, h, y =>
        {
            float srcY = roi.Y + Math.Min((y + 0.5f) * inv - 0.5f, roi.H - 1);
            for (int x = 0; x < w; x++)
            {
                if (x >= sw || y >= sh) continue; // preenchimento neutro (zero apos normalizar)
                float srcX = roi.X + Math.Min((x + 0.5f) * inv - 0.5f, roi.W - 1);
                for (int c = 0; c < 3; c++)
                    input[c * w * h + y * w + x] = (image.Sample(srcX, srcY, c) / 255f - Mean[c]) / Std[c];
            }
        });

        _prepareMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        int ph = 0, pw = 0;
        var boxes = _model.Run(input, new[] { 1, 3, h, w }, (prob, shape) =>
        {
            (ph, pw) = ((int)shape[^2], (int)shape[^1]);
            return DbPostProcessor.Extract(prob, pw, ph, options.DetThreshold, options.DetBoxThreshold, options.DetUnclipRatio);
        });

        float kx = (float)w / pw * inv, ky = (float)h / ph * inv;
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

    public void Dispose() => _model.Dispose();
}
