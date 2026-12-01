using TelaTradutor.Core.Ocr;
using OcrEngine = TelaTradutor.Core.Ocr.OcrEngine;

namespace OcrBench;

/// <summary>
/// Confianca das linhas lidas nas paginas com gabarito: quantas leituras certas e
/// erradas caem em cada faixa (separando texto latino do resto). Serve para escolher
/// limites de descarte sem chute. Uso: --conf
/// </summary>
public static class ConfBench
{
    public static void Run(string models)
    {
        var pages = HardPages.All().Concat(TestPages.All()).ToList();
        var options = new OcrOptions { ExtraScripts = new[] { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic }, DenoiseDetect = true };
        using var engine = new OcrEngine(models, OcrProfile.Accurate, ComputeDevice.Auto);
        engine.Warmup(1280, 720, options);
        double[] edges = { 0, 0.5, 0.6, 0.7, 0.75, 0.8, 0.9, 1.01 };
        var good = new int[2, edges.Length - 1];
        var bad = new int[2, edges.Length - 1];
        foreach (var page in pages)
        {
            engine.ClearCache();
            foreach (var line in engine.Read(page.Image, options))
            {
                double best = page.Truth.Select(t => Scoring.Score(t, new List<(TelaTradutor.Core.RectI, string)> { (line.Bounds, line.Text) }).Acc).DefaultIfEmpty(0).Max();
                bool latin = line.Text.Any(char.IsLetter) && line.Text.Where(char.IsLetter).All(c => c < 0x250);
                int k = Array.FindLastIndex(edges, e => line.Confidence >= e);
                k = Math.Min(k, edges.Length - 2);
                if (best >= 0.8) good[latin ? 0 : 1, k]++; else bad[latin ? 0 : 1, k]++;
                if (latin && line.Confidence < 0.8) Console.WriteLine($"   {line.Confidence:F2} {(best >= 0.8 ? "certa " : "ERRADA")} {best:P0} '{line.Text}' [{page.Name}]");
            }
        }
        for (int s = 0; s < 2; s++)
        {
            Console.WriteLine(s == 0 ? "\nLatino:" : "\nOutras escritas:");
            for (int k = 0; k < edges.Length - 1; k++)
                Console.WriteLine($"   {edges[k]:F2}-{Math.Min(1, edges[k + 1]):F2}: certas {good[s, k],4}  erradas {bad[s, k],4}");
        }
    }
}
