using System.Diagnostics;
using System.Drawing;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using OcrEngine = TelaTradutor.Core.Ocr.OcrEngine;

namespace OcrBench;

/// <summary>Tempo de cada etapa e nivel de ruido medido nas paginas (uso: --speed).</summary>
public static class SpeedBench
{
    public static void Run(string models, string? extraImage)
    {
        // Tela cheia sintetica: quatro paginas de teste lado a lado.
        var pages = TestPages.All();
        var screen = new PixelBuffer(1920, 1080);
        Array.Fill(screen.Data, (byte)255);
        Blit(pages[0].Image, screen, 0, 0);
        Blit(pages[3].Image, screen, 960, 0);
        Blit(pages[1].Image, screen, 0, 540);
        Blit(pages[2].Image, screen, 960, 540);

        Console.WriteLine("== Nivel de ruido por pagina (PixelBuffer.NoiseLevel)");
        foreach (var p in HardPages.All().Concat(pages))
            Console.WriteLine($"   {p.Name,-28} {p.Image.NoiseLevel(p.Image.Bounds),6:F2}");
        if (extraImage != null && File.Exists(extraImage))
        {
            using var bmp = new Bitmap(extraImage);
            var img = TestPages.ToBuffer(bmp);
            Console.WriteLine($"   {Path.GetFileName(extraImage),-28} {img.NoiseLevel(img.Bounds),6:F2}");
        }

        using var engine = new OcrEngine(models, OcrProfile.Accurate, ComputeDevice.Auto);
        var plain = new OcrOptions();
        var denoise = new OcrOptions { DenoiseDetect = true };
        engine.Warmup(1920, 1080, plain);
        var band = new RectI(0, 300, 1920, 256);
        Console.WriteLine("== Tempos (media de 5, ms)");
        Console.WriteLine($"   ruido medido na tela cheia: {Time(() => screen.NoiseLevel(screen.Bounds)):F1}");
        Console.WriteLine($"   deteccao tela cheia:        {Time(() => engine.Detect(screen, screen.Bounds, plain)):F1}");
        Console.WriteLine($"   deteccao tela + suavizada:  {Time(() => engine.Detect(screen, screen.Bounds, denoise)):F1}");
        Console.WriteLine($"   deteccao faixa 256 px:      {Time(() => engine.Detect(screen, band, plain)):F1}");
        Console.WriteLine($"   faixa + suavizada:          {Time(() => engine.Detect(screen, band, denoise)):F1}");
        var boxes = engine.Detect(screen, screen.Bounds, plain);
        Console.WriteLine($"   leitura de {boxes.Count} linhas (sem cache): {Time(() => { engine.ClearCache(); engine.Recognize(screen, boxes, plain); }):F1}");
        Console.WriteLine($"   leitura com cache:          {Time(() => engine.Recognize(screen, boxes, plain)):F1}");
        Console.WriteLine($"   hash de 48x48 em 1920x1080: {Time(() => new ChangeDetector().Compare(screen, screen.Bounds)):F1}");
    }

    private static double Time(Action action)
    {
        action();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 5; i++) action();
        return watch.Elapsed.TotalMilliseconds / 5;
    }

    private static void Blit(PixelBuffer source, PixelBuffer target, int x, int y)
    {
        int w = Math.Min(source.Width, target.Width - x), h = Math.Min(source.Height, target.Height - y);
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(source.Data, row * source.Width * 4, target.Data, ((y + row) * target.Width + x) * 4, w * 4);
    }
}
