using System.Diagnostics;
using System.Text;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using OcrEngine = TelaTradutor.Core.Ocr.OcrEngine;

namespace OcrBench;

/// <summary>Compara tecnicas de leitura nas paginas degradadas (com gabarito).</summary>
public static class HardBench
{
    private static readonly OcrScript[] Extra = { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic };

    public static void Run(string models, bool errors)
    {
        var pages = HardPages.All().Concat(TestPages.All()).ToList();
        const string Med = "PP-OCRv6_medium_det";
        var methods = new (string Name, string? Det, OcrOptions Options, string? Rec)[]
        {
            ("medium+suavizada", null, new OcrOptions { ExtraScripts = Extra, DenoiseDetect = true }, null),
            ("det medium + rec small", null, new OcrOptions { ExtraScripts = Extra, DenoiseDetect = true }, "PP-OCRv6_small_rec"),
        };
        var summary = new StringBuilder();
        foreach (var (name, det, options, recModel) in methods)
        {
            using var engine = new OcrEngine(models, OcrProfile.Accurate, ComputeDevice.Auto, det, recModel);
            engine.Warmup(1280, 720, options);
            var scores = new Dictionary<string, (double Acc, int Found, int Total)>();
            double ms = 0;
            foreach (var page in pages)
            {
                engine.ClearCache();
                engine.Read(page.Image, options); // aquece formatos desta pagina
                engine.ClearCache();
                var watch = Stopwatch.StartNew();
                var lines = engine.Read(page.Image, options);
                ms += watch.Elapsed.TotalMilliseconds;
                var boxes = lines.Select(l => (l.Bounds, l.Text)).ToList();
                foreach (var truth in page.Truth)
                {
                    var (acc, found, read) = Scoring.Score(truth, boxes);
                    string cat = page.Name.Contains('+') ? truth.Category : "limpa";
                    var s = scores.GetValueOrDefault(cat);
                    scores[cat] = (s.Acc + acc, s.Found + (found ? 1 : 0), s.Total + 1);
                    if (errors && acc < 0.999 && name == methods[0].Name) Console.WriteLine($"   [{page.Name}] {acc:P0} '{truth.Text}' -> '{read}'");
                }
            }
            double total = scores.Values.Sum(s => s.Acc), count = scores.Values.Sum(s => s.Total);
            var line = $"{name,-17} media {total / count,6:P1} | " +
                       string.Join(" | ", scores.OrderBy(s => s.Key).Select(s => $"{s.Key} {s.Value.Acc / s.Value.Total:P0} ({s.Value.Found}/{s.Value.Total})")) +
                       $" | {ms / pages.Count:F0} ms/pag";
            Console.WriteLine(line);
            summary.AppendLine(line);
        }
        Console.WriteLine("\n===== RESUMO =====\n" + summary);
    }
}
