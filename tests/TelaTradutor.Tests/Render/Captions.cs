using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using TextBlock = TelaTradutor.Core.Text.TextBlock;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>As legendas sobre um jogo escuro e um claro. O tema do programa nao muda nada aqui.</summary>
internal static class CaptionsRender
{
    public static void Run(Sheet sheet)
    {
        if (sheet.Theme != AppTheme.Light) return;
        void Shot(string name, BitmapSource image, int zoom = 1)
        {
            var picture = new Image { Source = image, Width = image.PixelWidth * zoom, Height = image.PixelHeight * zoom };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
            sheet.Shot(name, picture);
        }

        foreach (bool dark in new[] { true, false })
        {
            var scene = new GameScene(dark);
            string game = dark ? "escuro" : "claro";
            var back = GameScene.Bitmap(GameScene.Width, GameScene.Height, scene.Draw);
            void Captions(string name, LayoutOptions options, CaptionStyle style, double? opening = null, Action<List<TextBlock>>? change = null)
            {
                var blocks = scene.Blocks();
                change?.Invoke(blocks);
                Shot($"legendas-{game}-{name}", GameScene.WithCaptions(back, ReadingScene.Captions(ReadingScene.Frame(back), blocks, options), style, opening));
            }
            var replace = new LayoutOptions { Mode = DisplayMode.Replace };
            var night = new CaptionStyle(1, MatchColors: false, Dark: true);
            var day = night with { Dark = false };
            Shot($"legendas-{game}-0-jogo", back);
            Captions("1-escuras", replace, night);
            Captions("2-claras", replace, day);
            Captions("3-escuras-original", replace with { ShowOriginal = true }, night);
            Captions("4-claras-original", replace with { ShowOriginal = true }, day);
            Captions("5-cores-do-jogo", replace, new CaptionStyle(1));
            Captions("6-abaixo", new LayoutOptions { Mode = DisplayMode.Below }, night);
            Captions("7-automatico-claras", new LayoutOptions(), day);
            Captions("8-opacidade-60", replace, night with { Opacity = 0.6 });
            Captions("9-letra-180", replace with { FontScale = 1.8f }, day);
            Captions("10-abrindo", replace, night, opening: 0.2);
            Captions("11-incerto-polones", replace, day, change: blocks =>
            {
                foreach (var block in blocks) block.Uncertain = true;
                blocks[^1].Translation = "Nareszcie się spotykamy. Opowiedz, co się stało w północnym lesie.";
            });
        }

        foreach (var (name, scene) in new[] { ("livro", ReadingScene.Book(night: false)), ("livro-noite", ReadingScene.Book(night: true)), ("quadrinho", ReadingScene.Comic()) })
        {
            var page = GameScene.Bitmap(ReadingScene.Width, ReadingScene.Height, scene.Draw);
            Shot($"leitura-{name}-0-original", page);
            Shot($"leitura-{name}-1-traduzido", GameScene.WithCaptions(page, ReadingScene.Captions(ReadingScene.Frame(page), scene.Blocks(), new LayoutOptions()), new CaptionStyle(1)));
            Shot($"leitura-{name}-2-abaixo", GameScene.WithCaptions(page, ReadingScene.Captions(ReadingScene.Frame(page), scene.Blocks(), new LayoutOptions { Mode = DisplayMode.Below }), new CaptionStyle(1, Dark: name != "livro")));
        }

        // As pecas uma a uma, no dobro do tamanho, com a luz Azul e a Coral.
        foreach (var accent in new[] { AccentColor.Blue, AccentColor.Coral })
        {
            const int w = 220, h = 62;
            var pieces = new List<(string Text, string Translation, RectI Bounds, int LineHeight, LayoutOptions Options, bool Dark, bool Uncertain, bool Reading)>
            {
                ("ありがとうございます。", "Muito obrigado.", new(12, 19, 204, 24), 24, new() { Mode = DisplayMode.Replace }, true, false, false),
                ("ずっと待っていたよ。行こう。", "Eu esperei tanto. Vamos.", new(12, 4, 186, 54), 24, new() { Mode = DisplayMode.Replace, ShowOriginal = true }, false, false, false),
                ("ありがとうございます。", "Muito obrigado.", new(12, 5, 204, 24), 24, new() { Mode = DisplayMode.Below }, true, false, false),
                ("ありがとうございます。", "Muito obrigado", new(12, 19, 204, 24), 24, new() { Mode = DisplayMode.Replace }, false, true, false),
                ("ありがとうございます。", "Muito obrigado", new(12, 5, 204, 24), 24, new() { Mode = DisplayMode.Below }, false, true, false),
                ("か", "ka", new(80, 7, 46, 46), 30, new(), true, false, true),
            };
            var all = GameScene.Bitmap(w, h * pieces.Count, dc =>
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    dc.DrawRectangle(new SolidColorBrush(p.Dark ? Color.FromRgb(0x0E, 0x19, 0x22) : Color.FromRgb(0xF6, 0xEF, 0xD9)), null, new Rect(0, i * h, w, h));
                    var text = new FormattedText(p.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), p.LineHeight,
                        p.Dark ? Brushes.White : Brushes.Black, 1) { MaxTextWidth = p.Reading ? 46 : 210, TextAlignment = p.Reading ? TextAlignment.Center : TextAlignment.Left };
                    var ink = text.BuildGeometry(default).Bounds;
                    dc.DrawText(text, new Point(p.Bounds.X, i * h + Math.Round(p.Bounds.Y + p.Bounds.H / 2.0 - (ink.Y + ink.Height / 2))));
                }
            });
            var parts = new List<BitmapSource>();
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                var block = new TextBlock
                {
                    Text = p.Text, Translation = p.Translation, Bounds = p.Bounds, LineHeight = p.LineHeight, Lines = new List<OcrLine>(), Confidence = 1,
                    State = BlockState.Translated, Uncertain = p.Uncertain, ReadingOnly = p.Reading,
                };
                var layout = LayoutEngine.Arrange(new RectI(0, 0, w, h), new[] { block }, new WpfTextMeasurer("pt-BR"), p.Options);
                parts.Add(GameScene.WithCaptions(new CroppedBitmap(all, new Int32Rect(0, i * h, w, h)), layout.Captions, new CaptionStyle(1, MatchColors: false, Dark: p.Dark, Accent: accent)));
            }
            Shot("legendas-pecas-" + (accent == AccentColor.Blue ? "azul" : "coral"), GameScene.Bitmap(w, h * parts.Count, dc =>
            {
                for (int i = 0; i < parts.Count; i++) dc.DrawImage(parts[i], new Rect(0, i * h, w, h));
            }), zoom: 2);
        }

        // Areas estreitas (modo Regiao): colunas com o modo Automatico, Abaixo e No lugar; linhas de 64 a 300 px.
        var areas = new List<(BitmapSource Image, int X, int Y)>();
        int below = 8;
        foreach (var (w, h, text) in new[] { (64, 64, "Responsabilidade"), (100, 100, "Configurações"), (220, 120, "Responsabilidade"), (300, 160, "Responsabilidade") })
        {
            for (int mode = 0; mode < 3; mode++)
            {
                var source = new RectI(w / 5, h / 4, w * 2 / 5, w > 200 ? 50 : 24);
                var area = GameScene.Bitmap(w, h, dc =>
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2B, 0x3A, 0x55)), null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(Brushes.Goldenrod, null, new Rect(source.X, source.Y, source.W, source.H)); // o lugar do original
                });
                var block = new TextBlock { Text = "装備", Translation = text, Bounds = source, LineHeight = source.H, Lines = new List<OcrLine>(), Confidence = 1, State = BlockState.Translated };
                var layout = LayoutEngine.Arrange(new RectI(0, 0, w, h), new[] { block }, new WpfTextMeasurer("pt-BR"), new LayoutOptions { Mode = (DisplayMode)mode });
                areas.Add((GameScene.WithCaptions(area, layout.Captions, new CaptionStyle(1, MatchColors: false)), 8 + mode * 308, below));
            }
            below += h + 8;
        }
        Shot("legendas-areas-estreitas", GameScene.Bitmap(932, below, dc =>
        {
            foreach (var (image, x, y) in areas) dc.DrawImage(image, new Rect(x, y, image.PixelWidth, image.PixelHeight));
        }));

        var preview = new AppSettings { TargetLanguage = "pt-BR" };
        Shot("previa-ajustes-1", CaptionPreview.Draw(468, 96, preview));
        preview.MatchColors = false;
        preview.CaptionTheme = CaptionTheme.Dark;
        Shot("previa-ajustes-2", CaptionPreview.Draw(468, 96, preview));
        preview.Display = DisplayMode.Below;
        Shot("previa-ajustes-3", CaptionPreview.Draw(468, 96, preview));
        preview.CaptionTheme = CaptionTheme.Light;
        preview.ShowOriginal = true;
        Shot("previa-ajustes-4", CaptionPreview.Draw(468, 96, preview));
        preview.Display = DisplayMode.Replace;
        Shot("previa-ajustes-5", CaptionPreview.Draw(468, 96, preview));
        preview.MatchColors = true;
        preview.ShowOriginal = false;
        Shot("previa-ajustes-6", CaptionPreview.Draw(468, 96, preview));
    }
}
