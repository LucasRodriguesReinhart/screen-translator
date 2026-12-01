using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.Tests;

/// <summary>
/// Passa uma imagem (captura de tela salva) por OCR, agrupamento, traducao e layout,
/// e desenha as legendas sobre ela, sem abrir nada na tela.
/// Uso: --preview entrada.png saida.png
/// </summary>
public static class ImagePreview
{
    public static int Run(string input, string output)
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "models"))) root = Path.GetDirectoryName(root.TrimEnd('\\'))!;
        var decoder = BitmapDecoder.Create(new Uri(Path.GetFullPath(input)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var source = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        var buffer = new PixelBuffer(source.PixelWidth, source.PixelHeight);
        source.CopyPixels(buffer.Data, source.PixelWidth * 4, 0);

        using var engine = new OcrEngine(Path.Combine(root, "models"), OcrProfile.Accurate, ComputeDevice.Auto);
        var options = new OcrOptions { DenoiseDetect = true, ExtraScripts = new[] { OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic } };
        var blocks = TextGrouper.Group(engine.Read(buffer, options));

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TelaTradutor/6.1");
        var provider = new FallbackProvider(new GoogleWebProvider(http), new MyMemoryProvider(http));
        var toTranslate = new List<TextBlock>();
        foreach (var b in blocks)
        {
            if (TextFilters.RejectReason(b, new AppSettings().MinConfidence) is { } reason) { b.State = BlockState.Rejected; b.Reason = reason; continue; }
            if (b.ReadingOnly) { b.State = BlockState.Translated; b.Translation = TextFilters.Reading(b.Text); continue; }
            toTranslate.Add(b);
        }
        if (toTranslate.Count > 0)
        {
            var results = provider.TranslateAsync(toTranslate.Select(b => TextFilters.ForTranslation(b.Text)).ToList(), null, "pt-BR", default).GetAwaiter().GetResult();
            for (int i = 0; i < toTranslate.Count; i++)
            {
                var b = toTranslate[i];
                b.State = BlockState.Translated;
                b.Translation = Kana.IsShortKanaWord(b.Text) ? $"{results[i].Text} ({Kana.Romaji(b.Text.Trim())})" : results[i].Text;
            }
        }
        foreach (var b in blocks) b.Uncertain = TextFilters.IsUncertain(b);

        var layout = LayoutEngine.Arrange(buffer.Bounds, blocks, new WpfTextMeasurer("pt-BR"), new LayoutOptions());
        var rasterize = typeof(OverlayWindow).GetMethod("Rasterize", BindingFlags.Static | BindingFlags.NonPublic)!;
        var canvas = new WriteableBitmap(source);
        foreach (var c in layout.Captions)
        {
            var box = c.Box.Intersect(buffer.Bounds);
            if (box != c.Box) continue;
            var pixels = (int[])rasterize.Invoke(null, new object[] { c, false, false })!;
            for (int i = 0; i < pixels.Length; i++) pixels[i] |= unchecked((int)0xFF000000);
            canvas.WritePixels(new Int32Rect(c.Box.X, c.Box.Y, c.Box.W, c.Box.H), pixels, c.Box.W * 4, 0);
        }
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(canvas));
        using (var stream = File.Create(output)) encoder.Save(stream);

        foreach (var b in blocks.OrderBy(b => b.Bounds.Y).ThenBy(b => b.Bounds.X))
        {
            var shown = layout.Captions.Any(c => c.BlockId == b.Id) ? "exibido" : layout.NotShown.GetValueOrDefault(b.Id) ?? b.Reason ?? b.State.ToString();
            if (!b.ReadingOnly) Console.WriteLine($"  [{b.Bounds.X},{b.Bounds.Y}] {b.Confidence:F2} {b.Text} -> {b.Translation} ({shown})");
        }
        Console.WriteLine($"letras com leitura: {blocks.Count(b => b.ReadingOnly)}, selos exibidos: {layout.Captions.Count(c => c.Badge)}, legendas: {layout.Captions.Count(c => !c.Badge)}, sem espaco: {layout.NotShown.Count}");
        return 0;
    }
}
