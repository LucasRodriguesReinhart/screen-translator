using System.Diagnostics;
using TelaTradutor.Core.Ocr;

namespace OcrBench;

/// <summary>Custo da primeira execucao de cada formato de lote na GPU. Uso: --warmcost</summary>
public static class WarmBench
{
    public static void Run(string models)
    {
        var watch = Stopwatch.StartNew();
        using var rec = new TextRecognizer(Path.Combine(models, "PP-OCRv6_medium_rec"), ComputeDevice.Auto);
        Console.WriteLine($"modelo de leitura carregado: {watch.ElapsedMilliseconds} ms, GPU={rec.UsingGpu}");
        foreach (int w in new[] { 160, 320, 480, 640 })
            foreach (int n in new[] { 1, 2, 4, 8, 16 })
            {
                if (n * w > 5120 * 2) continue;
                var lines = Enumerable.Range(0, n).Select(_ => new LineImage(w)).ToList();
                watch.Restart(); rec.Recognize(lines);
                long first = watch.ElapsedMilliseconds;
                watch.Restart(); rec.Recognize(lines);
                Console.WriteLine($"   {w}x{n}: primeira {first} ms, depois {watch.ElapsedMilliseconds} ms");
            }
    }
}
