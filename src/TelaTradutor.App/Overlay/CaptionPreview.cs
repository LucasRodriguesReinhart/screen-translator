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
    private static readonly Color Sky = Color.FromRgb(0x2B, 0x3A, 0x55), Ground = Color.FromRgb(0x46, 0x5B, 0x6E), Panel = Color.FromRgb(0x17, 0x1F, 0x33);

    public static BitmapSource Draw(int width, int height, AppSettings settings)
    {
        var screen = new RectI(0, 0, width, height);
        // (texto, traducao, lugar, altura da linha, cores do lugar)
        var blocks = new[]
        {
            Block("明日は早いから、もう寝よう。", "Amanhã acordo cedo, vou dormir.", new RectI(26, 72, 300, 26), Panel),
            Block("セーブする", "Salvar jogo", new RectI(380, 22, 98, 22), Sky),
        };
        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Sky, Ground, 90), null, new Rect(0, 0, width, height));
            // Serras ao fundo e a caixa de dialogo.
            var hills = Geometry.Parse($"M0,{height} L0,58 L70,26 L128,54 L196,16 L282,60 L352,34 L430,62 L{width},40 L{width},{height} Z");
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x34, 0x46, 0x5E)), null, hills);
            dc.DrawRoundedRectangle(new SolidColorBrush(Panel), new Pen(new SolidColorBrush(Color.FromRgb(0x8F, 0xA3, 0xC4)), 1.5), new Rect(12, 60, width - 24, height - 70), 7, 7);
            foreach (var b in blocks)
            {
                var text = OverlayText.Create(b.Text, b.LineHeight * 0.8, 400, Brushes.White, false);
                dc.DrawText(text, new Point(b.Bounds.X, b.Bounds.Y + (b.Bounds.H - text.Height) / 2));
            }
        }
        var scene = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        scene.Render(visual);
        var canvas = new WriteableBitmap(scene);

        var layout = LayoutEngine.Arrange(screen, blocks, new WpfTextMeasurer(settings.TargetLanguage), new LayoutOptions
        {
            Mode = settings.Display, FontScale = settings.FontScale, FixedFontPx = settings.FixedFontSize,
            MinFontPx = settings.MinFontSize, ShowOriginal = settings.ShowOriginal,
        });
        var style = CaptionStyle.From(settings);
        var under = new int[width * height];
        canvas.CopyPixels(under, width * 4, 0);
        foreach (var caption in layout.Captions)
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

    private static TextBlock Block(string text, string translation, RectI bounds, Color back) => new()
    {
        Text = text, Translation = translation, Bounds = bounds, Lines = new List<OcrLine>(), Confidence = 1, LineHeight = bounds.H,
        State = BlockState.Translated, Background = back.R << 16 | back.G << 8 | back.B, Foreground = 0xFFFFFF,
    };

    private static int Blend(int below, int above, double opacity)
    {
        int Channel(int shift) => (int)Math.Round((below >> shift & 0xFF) * (1 - opacity) + (above >> shift & 0xFF) * opacity);
        return unchecked((int)0xFF000000) | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }
}
