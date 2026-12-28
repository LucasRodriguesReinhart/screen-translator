using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using TelaTradutor.App.Overlay;

namespace TelaTradutor.Tests.Render;

/// <summary>Um jogo inventado, escuro ou claro, com textos em japones: o fundo das fotos do que fica fora da janela.</summary>
internal sealed class GameScene
{
    public const int Width = 960, Height = 540;
    private static readonly double[] Stars = { 67, 65, 173, 162, 298, 49, 422, 119, 547, 38, 634, 151, 893, 216, 240, 108, 480, 178 };
    private static readonly string[] Trees =
    {
        "35,432 58,324 80,432", "94,448 125,302 155,448", "241,432 259,346 277,432", "483,437 499,362 515,437", "644,448 672,313 700,448", "849,432 874,313 899,432", "889,454 922,297 954,454",
    };

    private sealed record Line(string Text, string? Translation, double X, double Y, double Font, double Step, bool OnPlate = false);

    private static readonly Line[] Lines =
    {
        new("目的：北の森へ向かおう", "Objetivo: ir à floresta do norte", 36, 22, 20, 20),
        new("120/120", null, 174, 55, 14, 14),
        new("装備", "Equipamento", 778, 34, 24, 24),
        new("持ち物", "Itens", 778, 64, 24, 24),
        new("地図", "Mapa", 778, 94, 24, 24),
        new("セーブ", "Salvar (seebu)", 778, 124, 24, 24),
        new("設定", "Opções", 778, 154, 24, 24),
        new("ミナ", "Mina", 166, 348, 22, 22, true),
        new("やっと会えたね。\n北の森で何があったのか、聞かせて。", "Finalmente nos encontramos. Conte o que aconteceu na floresta do norte.", 166, 386, 28, 46),
    };

    private readonly bool _dark;
    public GameScene(bool dark) => _dark = dark;

    private static SolidColorBrush Paint(string color) => new((Color)ColorConverter.ConvertFromString(color));
    private SolidColorBrush Tone(string dark, string light) => Paint(_dark ? dark : light);

    /// <summary>A area justa do texto; o desenho e centrado nela.</summary>
    private Rect Area(Line line)
    {
        double slack = (line.Step - line.Font) / 2;
        return new Rect(line.X, line.Y + slack, Math.Round(Text(line).Width), (line.Text.Count(c => c == '\n') + 1) * line.Step - 2 * slack);
    }

    private FormattedText Text(Line line)
    {
        var face = new Typeface(new FontFamily("Yu Gothic UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        return new FormattedText(line.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, line.Font,
            line.OnPlate ? Tone("#F2F5F7", "#FFF8E6") : Tone("#F2F5F7", "#2A2014"), 1) { LineHeight = line.Step };
    }

    public void Draw(DrawingContext dc)
    {
        void Box(string dark, string light, double x, double y, double w, double h) => dc.DrawRectangle(Tone(dark, light), null, new Rect(x, y, w, h));
        void Shape(string dark, string light, string points) => dc.DrawGeometry(Tone(dark, light), null, Geometry.Parse("M" + points + "Z"));
        Box("#17252D", "#C9E4F1", 0, 0, Width, Height);
        if (_dark)
            for (int i = 0; i < Stars.Length; i += 2) Box("#8FA3AB", "", Stars[i], Stars[i + 1], 2, 2);
        else
        {
            Box("", "#EEF7FB", 96, 86, 154, 19);
            Box("", "#EEF7FB", 384, 43, 115, 19);
            Box("", "#EEF7FB", 499, 146, 192, 19);
        }
        dc.DrawEllipse(Tone("#E6E2CF", "#FFF3C4"), null, new Point(634, 92), 32, 32);
        Shape("#20363D", "#A6CADB", "0,324 96,248 182,308 317,200 451,324 576,232 710,329 845,243 960,302 960,540 0,540");
        Shape("#1A2D30", "#8FBB9B", "0,389 154,335 365,400 576,340 806,405 960,362 960,540 0,540");
        Box("#213B32", "#BDD292", 0, 432, Width, 108);
        foreach (var tree in Trees) Shape("#101E1D", "#5F8F6A", tree);
        Box("#E2A23B", "#C2571F", 24, 21, 4, 22);
        Box("#2A3F44", "#D8CCAA", 24, 58, 140, 8);
        Box("#7BBF6A", "#4F9D5D", 24, 58, 112, 8);
        var edge = new Pen(Tone("#4D6A73", "#8A6F3E"), 2);
        dc.DrawRectangle(Tone("#0E1922", "#F6EFD9"), edge, new Rect(760, 18, 176, 176));
        dc.DrawRectangle(Tone("#0E1922", "#F6EFD9"), edge, new Rect(130, 360, 700, 156));
        Box("#2B4A55", "#8A6F3E", 150, 340, 92, 38);
        Shape("#E2A23B", "#C2571F", "784,486 800,486 792,498");
        foreach (var line in Lines)
        {
            var text = Text(line);
            var ink = text.BuildGeometry(new Point(line.X, 0)).Bounds;
            var area = Area(line);
            dc.DrawText(text, new Point(line.X, Math.Round(area.Y + area.Height / 2 - (ink.Y + ink.Height / 2))));
        }
    }

    /// <summary>O que o leitor acharia: a area justa de cada texto e as cores do lugar.</summary>
    public List<TextBlock> Blocks()
    {
        int Rgb(SolidColorBrush b) => b.Color.R << 16 | b.Color.G << 8 | b.Color.B;
        return Lines.Select(line =>
        {
            var area = Area(line);
            return new TextBlock
            {
                Text = line.Text.Replace("\n", ""), Translation = line.Translation, Lines = new List<OcrLine>(), Confidence = 1, LineHeight = (int)line.Font,
                Bounds = new RectI((int)area.X, (int)area.Y, (int)area.Width, (int)area.Height),
                State = line.Translation == null ? BlockState.Rejected : BlockState.Translated, Reason = line.Translation == null ? "Número ou medida" : null,
                Background = Rgb(line.OnPlate ? Tone("#2B4A55", "#8A6F3E") : line.X == 36 ? Tone("#17252D", "#C9E4F1") : Tone("#0E1922", "#F6EFD9")),
                Foreground = Rgb(line.OnPlate ? Tone("#F2F5F7", "#FFF8E6") : Tone("#F2F5F7", "#2A2014")),
            };
        }).ToList();
    }

    public static BitmapSource Bitmap(int width, int height, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// O jogo com as legendas por cima: elas passam pela camada de verdade, longe de qualquer
    /// monitor, e a mistura e a que o Windows faria (cor transparente e uma opacidade so).
    /// </summary>
    public static BitmapSource WithCaptions(BitmapSource game, IReadOnlyList<Caption> captions, CaptionStyle style, double? opening = null)
    {
        int w = game.PixelWidth, h = game.PixelHeight;
        using var overlay = new OverlayWindow();
        overlay.Cover(new RectI(-30000, -30000, w, h));
        overlay.Render(captions, style, animate: opening != null);
        if (opening is { } progress) overlay.Open(progress);
        var pixels = new int[w * h];
        game.CopyPixels(pixels, w * 4, 0);
        for (int i = 0; i < pixels.Length; i++)
        {
            int above = overlay.PixelAt(i % w, i / w), below = pixels[i];
            if (above == LayeredWindow.KeyColor) continue;
            int Channel(int shift) => (int)Math.Round((below >> shift & 0xFF) * (1 - style.Opacity) + (above >> shift & 0xFF) * style.Opacity);
            pixels[i] = unchecked((int)0xFF000000) | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        }
        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
        result.Freeze();
        return result;
    }
}
