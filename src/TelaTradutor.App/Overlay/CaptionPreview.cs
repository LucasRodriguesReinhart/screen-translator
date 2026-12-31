using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;

namespace TelaTradutor.App.Overlay;

/// <summary>
/// Um quadrinho inventado com a traducao por cima, para as configuracoes. O posicionamento, a leitura do fundo e o
/// desenho sao os mesmos usados sobre a tela de verdade.
/// </summary>
public static class CaptionPreview
{
    private static readonly Color Paper = Colors.White, Ink = Color.FromRgb(0x16, 0x18, 0x1D);

    public static BitmapSource Draw(int width, int height, AppSettings settings)
    {
        var screen = new RectI(0, 0, width, height);
        int shift = Shift(width);
        var line = Line(shift);
        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var dc = visual.RenderOpen())
        {
            // O ceu, o sol e as colinas de um quadrinho, e o balao de quem fala.
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2F, 0x7B, 0xF2), Color.FromRgb(0xA9, 0xD2, 0xFF), 90), null, new Rect(0, 0, width, height));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0x3C)), null, new Point(width - 86, height * 0.52), 25, 25);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x1D, 0x5F, 0xD0)), null, new Point(width - 40, height + 40), 150, 62);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x14, 0x4A, 0xAC)), null, new Point(width - 210, height + 46), 170, 60);
            var pen = new Pen(new SolidColorBrush(Ink), 1.6) { LineJoin = PenLineJoin.Round };
            var tail = Geometry.Parse("M 58,44 L 50,62 L 78,46 Z");
            var balloon = new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(10, 6, 226, 44), 20, 20), tail);
            dc.PushTransform(new TranslateTransform(shift, 0));
            dc.DrawGeometry(new SolidColorBrush(Paper), pen, balloon);
            dc.Pop();
            var text = OverlayText.Create(line.Text, 20, 400, new SolidColorBrush(Ink), false);
            dc.DrawText(text, new Point(line.Bounds.X, line.Bounds.Y + (line.Bounds.H - text.Height) / 2));
        }
        var scene = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        scene.Render(visual);
        var canvas = new WriteableBitmap(scene);
        var frame = new PixelBuffer(width, height);
        canvas.CopyPixels(frame.Data, width * 4, 0);

        var style = CaptionStyle.From(settings);
        var under = new int[width * height];
        canvas.CopyPixels(under, width * 4, 0);
        var captions = Arrange(screen, line, settings);
        LiveTranslator.Back(captions, new[] { line }, frame);
        foreach (var caption in captions)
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

    /// <summary>Quanto o balao anda para a direita: fica um pouco antes do meio, longe do sol.</summary>
    internal static int Shift(int width) => (width - 246) * 2 / 5;

    /// <summary>A unica fala da cena, ja traduzida, no meio do balao. Curta e no alto: a legenda cabe embaixo, numa linha, ate no maior tamanho e na previa baixa (12 px a menos em cada ponta).</summary>
    internal static TextBlock Line(int shift) => new()
    {
        Text = "もう寝よう。", Translation = "Vou dormir.", Bounds = new RectI(63 + shift, 15, 120, 26), LineHeight = 24,
        Lines = new List<OcrLine>(), Confidence = 1, State = BlockState.Translated,
        Background = 0xFFFFFF, Foreground = Ink.R << 16 | Ink.G << 8 | Ink.B, Room = new RectI(18 + shift, 9, 208, 38),
    };

    /// <summary>Letra grande demais para a cena encolhe ate a legenda caber inteira, como numa area pequena da tela.</summary>
    internal static List<Caption> Arrange(RectI screen, TextBlock line, AppSettings settings) =>
        LayoutEngine.Arrange(screen, new[] { line }, new WpfTextMeasurer(settings.TargetLanguage), new LayoutOptions
        {
            Mode = settings.Display, FontScale = settings.FontScale, FixedFontPx = settings.FixedFontSize,
            MinFontPx = settings.MinFontSize, ShowOriginal = settings.ShowOriginal, MatchLook = settings.MatchColors,
        }).Captions;

    private static int Blend(int below, int above, double opacity)
    {
        int Channel(int shift) => (int)Math.Round((below >> shift & 0xFF) * (1 - opacity) + (above >> shift & 0xFF) * opacity);
        return unchecked((int)0xFF000000) | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }
}
