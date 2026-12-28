using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;

namespace TelaTradutor.App.Overlay;

/// <summary>
/// Cena de jogo inventada com as legendas por cima, para as configuracoes. O posicionamento
/// e o desenho sao os mesmos usados sobre a tela de verdade.
/// </summary>
public static class CaptionPreview
{
    private static readonly Color Sky = Color.FromRgb(0x2B, 0x3A, 0x55), Panel = Color.FromRgb(0x17, 0x1F, 0x33);

    public static BitmapSource Draw(int width, int height, AppSettings settings)
    {
        var screen = new RectI(0, 0, width, height);
        var line = Line();
        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var dc = visual.RenderOpen())
        {
            // A caixa de dialogo, com o contorno por dentro.
            dc.DrawRectangle(new SolidColorBrush(Sky), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x8F, 0xA3, 0xC4)), null, new Rect(12, 12, width - 24, height - 24));
            dc.DrawRectangle(new SolidColorBrush(Panel), null, new Rect(13.5, 13.5, width - 27, height - 27));
            var text = OverlayText.Create(line.Text, 20, 400, Brushes.White, false);
            dc.DrawText(text, new Point(line.Bounds.X, line.Bounds.Y + (line.Bounds.H - text.Height) / 2));
        }
        var scene = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        scene.Render(visual);
        var canvas = new WriteableBitmap(scene);

        var style = CaptionStyle.From(settings);
        var under = new int[width * height];
        canvas.CopyPixels(under, width * 4, 0);
        foreach (var caption in Arrange(screen, line, settings))
        {
            var box = caption.Box.Intersect(screen);
            if (box != caption.Box) continue;
            var pixels = OverlayWindow.Rasterize(caption, style);
            for (int y = 0; y < box.H; y++)
                for (int x = 0; x < box.W; x++)
                {
                    int i = y * box.W + x, below = under[(box.Y + y) * width + box.X + x];
                    pixels[i] = pixels[i] == LayeredWindow.KeyColor ? below : Blend(below, pixels[i], style.Opacity);
                }
            canvas.WritePixels(new Int32Rect(box.X, box.Y, box.W, box.H), pixels, box.W * 4, 0);
        }
        canvas.Freeze();
        return canvas;
    }

    /// <summary>A unica fala da cena, ja traduzida. Curta e no alto: a legenda cabe embaixo, numa linha, ate no maior tamanho e na previa baixa (12 px a menos em cada ponta).</summary>
    internal static TextBlock Line() => new()
    {
        Text = "もう寝よう。", Translation = "Vou dormir.", Bounds = new RectI(26, 14, 120, 26), LineHeight = 25,
        Lines = new List<OcrLine>(), Confidence = 1, State = BlockState.Translated,
        Background = Panel.R << 16 | Panel.G << 8 | Panel.B, Foreground = 0xFFFFFF,
    };

    /// <summary>Letra grande demais para a cena encolhe ate a legenda caber inteira, como numa area pequena da tela.</summary>
    internal static List<Caption> Arrange(RectI screen, TextBlock line, AppSettings settings) =>
        LayoutEngine.Arrange(screen, new[] { line }, new WpfTextMeasurer(settings.TargetLanguage), new LayoutOptions
        {
            Mode = settings.Display, FontScale = settings.FontScale, FixedFontPx = settings.FixedFontSize,
            MinFontPx = settings.MinFontSize, ShowOriginal = settings.ShowOriginal,
        }).Captions;

    private static int Blend(int below, int above, double opacity)
    {
        int Channel(int shift) => (int)Math.Round((below >> shift & 0xFF) * (1 - opacity) + (above >> shift & 0xFF) * opacity);
        return unchecked((int)0xFF000000) | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }
}
