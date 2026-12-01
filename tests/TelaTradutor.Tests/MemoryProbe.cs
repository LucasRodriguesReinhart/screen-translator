using System.Diagnostics;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using OcrBench;

namespace TelaTradutor.Tests;

/// <summary>Medicao de memoria e tempo do OCR em tela cheia (nao abre janelas).</summary>
public static class MemoryProbe
{
    public static int Run(string[] args)
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "models"))) root = Path.GetDirectoryName(root.TrimEnd('\\'))!;
        var profile = args.Contains("fast") ? OcrProfile.Fast : OcrProfile.Accurate;
        var device = args.Contains("cpu") ? ComputeDevice.Cpu : ComputeDevice.Auto;
        int side = int.Parse(args.SkipWhile(a => a != "side").Skip(1).FirstOrDefault() ?? "2560");

        var process = Process.GetCurrentProcess();
        string Mem()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            process.Refresh();
            return $"privada {process.PrivateMemorySize64 / 1048576,5} MB, em uso {process.WorkingSet64 / 1048576,5} MB";
        }

        // Tela cheia sintetica com texto das paginas de teste.
        var screen = new PixelBuffer(1920, 1080);
        Array.Fill(screen.Data, (byte)255);
        var page = TestPages.All()[0].Image;
        for (int y = 0; y < page.Height; y++)
            Buffer.BlockCopy(page.Data, y * page.Width * 4, screen.Data, y * screen.Width * 4, page.Width * 4);

        Console.WriteLine($"== {profile} {device} lado maximo {side}");
        Console.WriteLine($"inicio               {Mem()}");
        var clock = Stopwatch.StartNew();
        using var engine = new OcrEngine(Path.Combine(root, "models"), profile, device);
        var options = new OcrOptions { MaxDetectSide = side, ExtraScripts = new[] { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic } };
        Console.WriteLine($"modelos carregados   {Mem()}  GPU={engine.UsingGpu}  {clock.ElapsedMilliseconds} ms");
        clock.Restart();
        if (!args.Contains("nowarm")) engine.Warmup(1920, 1080, options);
        Console.WriteLine($"aquecido             {Mem()}  {clock.ElapsedMilliseconds} ms");
        var watch = new Stopwatch();
        List<DetectedBox> boxes = new();
        for (int i = 0; i < 3; i++) { watch.Restart(); boxes = engine.Detect(screen, screen.Bounds, options); }
        Console.WriteLine($"deteccao tela cheia  {Mem()}  {watch.ElapsedMilliseconds} ms, {boxes.Count} caixas");
        engine.ClearCache();
        watch.Restart();
        var lines = engine.Recognize(screen, boxes, options);
        Console.WriteLine($"reconhecimento       {Mem()}  {watch.ElapsedMilliseconds} ms");
        for (int i = 0; i < 20; i++)
        {
            engine.ClearCache();
            engine.Detect(screen, new RectI(0, 0, 1920, i % 2 == 0 ? 256 : 512), options);
            engine.Detect(screen, screen.Bounds, options);
            engine.Recognize(screen, boxes, options);
        }
        Console.WriteLine($"apos 20 ciclos       {Mem()}  texto 1: {lines.FirstOrDefault()?.Text}");
        return 0;
    }
}
