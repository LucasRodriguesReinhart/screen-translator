using System.Diagnostics;
using System.Drawing;
using System.Text;
using OcrBench;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using Windows.Graphics.Imaging;
using OcrEngine = TelaTradutor.Core.Ocr.OcrEngine;

// Uso: OcrBench <pasta-dos-modelos> [--save <pasta>] [--images <png...>]
Console.OutputEncoding = Encoding.UTF8;
var models = args.Length > 0 ? args[0] : "models";
var saveAt = Option("--save");
var imageDir = Option("--images");

string? Option(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

var configs = new (string Name, string Det, string Rec)[]
{
    ("v6-small", "PP-OCRv6_small_det", "PP-OCRv6_small_rec"),
    ("v6-medium", "PP-OCRv6_medium_det", "PP-OCRv6_medium_rec"),
    ("v5-mobile", "PP-OCRv5_mobile_det", "PP-OCRv5_mobile_rec"),
    ("hibrido", "PP-OCRv6_small_det", "PP-OCRv6_medium_rec"),
};

if (imageDir != null)
{
    // Capturas reais: sem gabarito, apenas lista o que foi lido.
    using var engine = new OcrEngine(models, args.Contains("--small") ? OcrProfile.Fast : OcrProfile.Accurate, ComputeDevice.Auto);
    // --repeat: le cada imagem de novo (sem cache) para medir o tempo ja aquecido.
    var files = Directory.GetFiles(imageDir, "*.png").Where(f => !f.Contains("-caixas")).ToList();
    if (args.Contains("--repeat")) files = files.SelectMany(f => new[] { f, f }).ToList();
    if (args.Contains("--warm"))
    {
        var w = Stopwatch.StartNew();
        engine.Warmup(1920, 1080, new OcrOptions { ExtraScripts = new[] { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic } });
        Console.WriteLine($"aquecimento: {w.ElapsedMilliseconds} ms");
    }
    foreach (var file in files)
    {
        engine.ClearCache();
        using var bmp = new Bitmap(file);
        var timings = new OcrTimings();
        var lines = engine.Read(TestPages.ToBuffer(bmp), new OcrOptions { ExtraScripts = new[] { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic } }, timings);
        Console.WriteLine($"== {Path.GetFileName(file)}: {lines.Count} linhas, det {timings.DetectMs:F0} ms, rec {timings.RecognizeMs:F0} ms");
        foreach (var l in lines.OrderBy(l => l.Bounds.Y))
            Console.WriteLine($"  [{l.Bounds.X},{l.Bounds.Y} {l.Bounds.W}x{l.Bounds.H}] {l.Confidence:F2}{(l.Vertical ? " V" : "")} {l.Text}");
        if (args.Contains("--draw"))
        {
            using var canvas = new Bitmap(file);
            using var g = Graphics.FromImage(canvas);
            foreach (var l in lines)
            {
                using var pen = new Pen(l.GridCell ? Color.Lime : Color.Red, 2);
                g.DrawRectangle(pen, l.Bounds.X, l.Bounds.Y, l.Bounds.W, l.Bounds.H);
            }
            canvas.Save(Path.ChangeExtension(file, null) + "-caixas.png.out");
        }
    }
    return;
}

if (args.Contains("--batch"))
{
    using var r = new TextRecognizer(Path.Combine(models, "PP-OCRv6_medium_rec"), ComputeDevice.Auto);
    foreach (var w in new[] { 320, 640, 960, 1600 })
        foreach (var n in new[] { 1, 4, 8, 16, 32 })
        {
            if ((long)w * n > 32 * 640) continue;
            var batch = Enumerable.Range(0, n).Select(_ => new LineImage(w)).ToList();
            r.Recognize(batch); r.Recognize(batch);
            var t = Stopwatch.StartNew();
            for (int k = 0; k < 3; k++) r.Recognize(batch);
            Console.WriteLine($"largura {w,5} lote {n,2}: {t.Elapsed.TotalMilliseconds / 3,6:F0} ms  ({t.Elapsed.TotalMilliseconds / 3 / n,5:F1} ms/linha)");
        }
    return;
}

if (args.Contains("--speed"))
{
    SpeedBench.Run(models, Option("--speed"));
    return;
}

if (args.Contains("--warmcost"))
{
    WarmBench.Run(models);
    return;
}

if (args.Contains("--conf"))
{
    ConfBench.Run(models);
    return;
}

if (args.Contains("--hard"))
{
    HardBench.Run(models, args.Contains("--errors"));
    return;
}

if (args.Contains("--micro"))
{
    var page0 = TestPages.All()[0];
    foreach (var model in new[] { "PP-OCRv6_small_rec", "PP-OCRv6_medium_rec" })
    foreach (var device in new[] { ComputeDevice.Auto, ComputeDevice.Cpu })
    {
        using var r = new TextRecognizer(Path.Combine(models, model), device);
        foreach (var (w, count) in new[] { (320, 8), (640, 4), (320, 1), (480, 6), (320, 8), (640, 4) })
        {
            var batch = Enumerable.Range(0, count).Select(_ => LineImage.FromBox(page0.Image, new RotatedBox(40 + w / 6f, 40, w / 3f, 16, 0))).ToList();
            var times = new List<double>();
            for (int k = 0; k < 4; k++) { var t = Stopwatch.StartNew(); r.Recognize(batch); times.Add(t.Elapsed.TotalMilliseconds); }
            Console.WriteLine($"{model} {(r.UsingGpu ? "gpu" : "cpu")} w{batch[0].Width} n{count}: {string.Join(" ", times.Select(t => t.ToString("F0")))} ms");
        }
    }
    return;
}

var pages = TestPages.All();
using (var probe = new TextDetector(Path.Combine(models, "PP-OCRv6_small_det"), ComputeDevice.Auto))
    Console.WriteLine($"GPU: {probe.UsingGpu} {probe.GpuFailure}");
if (saveAt != null)
{
    Directory.CreateDirectory(saveAt);
    foreach (var p in pages)
    {
        using var bmp = new Bitmap(p.Image.Width, p.Image.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var d = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
        System.Runtime.InteropServices.Marshal.Copy(p.Image.Data, 0, d.Scan0, p.Image.Data.Length);
        bmp.UnlockBits(d);
        bmp.Save(Path.Combine(saveAt, p.Name + ".png"));
    }
}

var summary = new List<string>();
foreach (var device in new[] { ComputeDevice.Auto, ComputeDevice.Cpu })
{
    foreach (var cfg in configs)
    {
        using var det = new TextDetector(Path.Combine(models, cfg.Det), device);
        using var rec = new TextRecognizer(Path.Combine(models, cfg.Rec), device);
        var options = cfg.Name == "v5-mobile"
            ? new OcrOptions { DetThreshold = 0.3f, DetBoxThreshold = 0.6f, DetUnclipRatio = 1.5f }
            : new OcrOptions();
        var scores = new Dictionary<string, (double Acc, int Found, int Total)>();
        double detMs = 0, recMs = 0, secondMs = 0;
        foreach (var page in pages)
        {
            // Primeira passada aquece os formatos; a segunda e medida.
            Run(page);
            var sw = Stopwatch.StartNew();
            var boxes = det.Detect(page.Image, page.Image.Bounds, options);
            detMs += sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var lines = Recognize(page, boxes);
            recMs += sw.Elapsed.TotalMilliseconds;
            foreach (var truth in page.Truth)
            {
                var (acc, found, read) = Scoring.Score(truth, lines);
                var s = scores.GetValueOrDefault(truth.Category);
                scores[truth.Category] = (s.Acc + acc, s.Found + (found ? 1 : 0), s.Total + 1);
                if (device == ComputeDevice.Auto && acc < 0.999 && args.Contains("--errors"))
                    Console.WriteLine($"   [{cfg.Name}] {truth.Category} {acc:P0}: '{truth.Text}' -> '{read}'");
            }
        }
        _ = secondMs;

        List<(RectI Box, string Text)> Run(TestPage page) => Recognize(page, det.Detect(page.Image, page.Image.Bounds, options));

        List<(RectI Box, string Text)> Recognize(TestPage page, List<DetectedBox> boxes)
        {
            var result = new List<(RectI, string)>();
            var normal = boxes.Where(b => b.Box.Height < b.Box.Width * 1.6f).ToList();
            var texts = rec.Recognize(normal.Select(b => LineImage.FromBox(page.Image, b.Box)).ToList());
            for (int i = 0; i < normal.Count; i++) result.Add((normal[i].Box.Bounds, texts[i].Text));
            foreach (var b in boxes.Except(normal))
            {
                var candidates = new List<LineImage> { LineImage.FromRotatedColumn(page.Image, b.Box) };
                var stacked = LineImage.FromStackedColumn(page.Image, b.Box);
                if (stacked != null) candidates.Add(stacked);
                var read = rec.Recognize(candidates);
                if (args.Contains("--errors") && device == ComputeDevice.Auto)
                    Console.WriteLine($"   vertical: girado '{read[0].Text}' {read[0].Confidence:F2} | empilhado '{(read.Length > 1 ? read[1].Text : "-")}' {(read.Length > 1 ? read[1].Confidence : 0):F2}");
                result.Add((b.Box.Bounds, read.OrderByDescending(r => r.Confidence * Math.Min(r.Text.Length + 2, 8)).First().Text));
            }
            return result;
        }

        var header = $"{cfg.Name} [{(det.UsingGpu ? "DirectML" : "CPU")}] det {detMs / pages.Count:F0} ms/pag, rec {recMs / pages.Count:F0} ms/pag";
        Console.WriteLine("== " + header);
        double total = 0; int count = 0, found2 = 0;
        foreach (var (cat, s) in scores.OrderBy(s => s.Key))
        {
            Console.WriteLine($"   {cat,-14} acerto de caracteres {s.Acc / s.Total,7:P1}  detectadas {s.Found}/{s.Total}");
            total += s.Acc; count += s.Total; found2 += s.Found;
        }
        summary.Add($"{header}; acerto medio {total / count:P1}; detectadas {found2}/{count}");
    }
}

// Linha de base: OCR nativo do Windows (so os idiomas instalados).
var windows = OcrEngine_Windows();
if (windows != null)
{
    foreach (var page in pages)
    {
        var sb = SoftwareBitmap.CreateCopyFromBuffer(page.Image.Data.AsBuffer(), BitmapPixelFormat.Bgra8, page.Image.Width, page.Image.Height);
        var res = await windows.RecognizeAsync(sb);
        var lines = res.Lines.Select(l =>
        {
            var r = l.Words.Select(w => new RectI((int)w.BoundingRect.X, (int)w.BoundingRect.Y, (int)w.BoundingRect.Width, (int)w.BoundingRect.Height))
                .Aggregate(default(RectI), (a, b) => a.Union(b));
            return (Box: r, Text: l.Text);
        }).ToList();
        var s = page.Truth.Select(t => Scoring.Score(t, lines)).ToList();
        summary.Add($"Windows OCR ({windows.RecognizerLanguage.LanguageTag}) {page.Name}: acerto {s.Average(x => x.Acc):P1}; detectadas {s.Count(x => x.Found)}/{s.Count}");
    }
}

Console.WriteLine("\n===== RESUMO =====");
summary.ForEach(Console.WriteLine);

static Windows.Media.Ocr.OcrEngine? OcrEngine_Windows() => Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();

static class BufferExtensions
{
    public static Windows.Storage.Streams.IBuffer AsBuffer(this byte[] data) =>
        System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(data);
}

public static class Scoring
{
    public static (double Acc, bool Found, string Read) Score(Truth truth, List<(RectI Box, string Text)> lines)
    {
        var hits = lines.Where(l => l.Box.CoveredBy(truth.Box.Inflate(12, 12)) > 0.6 && l.Box.Intersect(truth.Box).Area > 0).ToList();
        bool vertical = truth.Category == "ja_vertical";
        var read = string.Concat(hits.OrderBy(l => vertical ? l.Box.Y : l.Box.X).Select(l => l.Text));
        var expected = Normalize(truth.Text);
        var got = Normalize(read);
        // Arabe: o reconhecedor devolve em ordem visual; aceita a ordem inversa.
        int distance = Levenshtein(expected, got);
        if (truth.Category == "ar") distance = Math.Min(distance, Levenshtein(expected, new string(got.Reverse().ToArray())));
        return (Math.Max(0, 1 - (double)distance / expected.Length), hits.Count > 0, read);
    }

    public static string Normalize(string s) => new(s.Normalize(NormalizationForm.FormKC).Where(c => !char.IsWhiteSpace(c)).ToArray());

    public static int Levenshtein(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
