using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation.Local;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Paginas como as que se le de verdade (tools/paginas): quadrinhos, posts, narracao, manga. As mesmas que o app de celular confere
/// (PaginasTest.kt). Cada balao tem de sair traduzido inteiro, numa legenda so, em cima do original.
/// </summary>
public static class PageTests
{
    internal static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "paginas");

    public sealed record Page(PixelBuffer Image, List<TextBlock> Blocks, LayoutResult Layout);

    public static void Run()
    {
        Test("paginas: cada balao sai inteiro, numa legenda so, dentro dele", () =>
        {
            // As linhas como o leitor de texto as deu, para a conferencia nao depender dele.
            var lines = File.ReadAllLines(Path.Combine(Folder, "linhas.txt")).Select(l => l.Split('|', 3)).ToLookup(p => p[0], p => LineOf(p[1], p[2]));
            var wrong = new List<string>();
            var languages = LocalTranslationTests.RealLanguages();
            using var http = new HttpClient();
            using var engine = languages == null ? null : new LocalEngine(new LanguagePackStore(Path.Combine(Path.GetTempPath(), "TelaTradutor-paginas"), http, () => languages));
            foreach (var group in lines)
                wrong.AddRange(Check(group.Key, Read(Load(group.Key), group.ToList(), texts => engine?.TranslateAsync(texts, null, "pt-BR").Result.Select(r => r.Text).ToList() ?? texts)));
            Assert(wrong.Count == 0, wrong.Count + ":\n" + string.Join("\n", wrong));
        });

        Test("balao: a forma dele, e nenhum onde a pagina e lisa", () =>
        {
            PixelBuffer Draw(Action<DrawingContext> draw)
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) draw(dc);
                var target = new RenderTargetBitmap(600, 400, 96, 96, PixelFormats.Pbgra32);
                target.Render(visual);
                var buffer = new PixelBuffer(600, 400);
                target.CopyPixels(buffer.Data, 600 * 4, 0);
                return buffer;
            }
            var line = new RectI(240, 185, 120, 30);
            var ink = new Pen(Brushes.Black, 3);
            var round = Balloon.Find(Draw(dc => { dc.DrawRectangle(Brushes.SteelBlue, null, new(0, 0, 600, 400)); dc.DrawEllipse(Brushes.White, ink, new(300, 200), 150, 80); }), [line])[0];
            Assert(round is { Round: true }, "um balao redondo: " + round?.Fill);
            var (left, right) = round!.Span(199, 201)!.Value;
            Assert(Math.Abs(left - 152) <= 8 && Math.Abs(right - 448) <= 8, $"no meio ele vai de ponta a ponta: {left} a {right}");
            Assert(round.Span(round.Top, round.Top + 2) is not { } top || top.Right - top.Left < 160, "e em cima e mais estreito");
            Assert(round.Span(100, 110) == null, "fora dele, nada");
            var box = Balloon.Find(Draw(dc => { dc.DrawRectangle(Brushes.SteelBlue, null, new(0, 0, 600, 400)); dc.DrawRectangle(Brushes.White, ink, new(150, 120, 300, 160)); }), [line])[0];
            Assert(box is { Round: false }, "uma caixa de narracao: " + box?.Fill);
            Assert(Balloon.Find(Draw(dc => dc.DrawRectangle(Brushes.White, null, new(0, 0, 600, 400))), [line])[0] == null, "numa pagina lisa nao ha balao");
            Assert(Balloon.Find(Draw(dc => { dc.DrawRectangle(Brushes.White, null, new(0, 0, 600, 400)); dc.DrawEllipse(null, ink, new(300, 200), 150, 80); }), [line])[0] is { Round: true }, "o contorno sozinho ja e um balao");
        });
    }

    internal static OcrLine LineOf(string box, string text)
    {
        // "esquerda,alto,largura,altura", e os graus quando a linha e inclinada.
        var b = box.Split(',').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var bounds = new RectI((int)b[0], (int)b[1], (int)b[2], (int)b[3]);
        var turned = RotatedBox.FromRect(bounds);
        if (b.Length > 4)
        {
            float angle = b[4] * MathF.PI / 180, c = MathF.Abs(MathF.Cos(angle)), s = MathF.Abs(MathF.Sin(angle)), n = c * c - s * s;
            turned = turned with { Width = (b[2] * c - b[3] * s) / n, Height = (b[3] * c - b[2] * s) / n, Angle = angle };
        }
        return new() { Bounds = bounds, Box = turned, Text = text, Confidence = .95f, DetectionScore = .95f };
    }

    internal static PixelBuffer Load(string name)
    {
        var file = File.Exists(name) ? name : Path.Combine(Folder, name + ".jpg");
        var source = new FormatConvertedBitmap(BitmapDecoder.Create(new Uri(Path.GetFullPath(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
        var buffer = new PixelBuffer(source.PixelWidth, source.PixelHeight);
        source.CopyPixels(buffer.Data, source.PixelWidth * 4, 0);
        return buffer;
    }

    /// <summary>O caminho do programa, das linhas lidas as legendas.</summary>
    internal static Page Read(PixelBuffer image, List<OcrLine> lines, Func<IReadOnlyList<string>, IReadOnlyList<string>> translate)
    {
        TextGrouper.Look(image, lines);
        var blocks = TextGrouper.Group(lines, apart: (a, b) => LanguageGuess.Differ(a.Text, b.Text, "pt-BR"));
        var asked = new List<TextBlock>();
        foreach (var block in blocks)
        {
            if (TextFilters.RejectReason(block, new AppSettings().MinConfidence) is { } reason) { (block.State, block.Reason) = (BlockState.Rejected, reason); continue; }
            LiveTranslator.ReadLook(image, block);
            asked.Add(block);
        }
        var answers = asked.Count == 0 ? [] : translate(asked.Select(b => TextFilters.ForTranslation(b.Text)).ToList());
        for (int i = 0; i < asked.Count; i++) (asked[i].State, asked[i].Translation) = (BlockState.Translated, answers[i]);
        var layout = LayoutEngine.Arrange(image.Bounds, blocks, new WpfTextMeasurer("pt-BR"), new LayoutOptions());
        LiveTranslator.Back(layout.Captions, blocks, image);
        return new(image, blocks, layout);
    }

    internal static void Save(Page page, string file)
    {
        var canvas = new WriteableBitmap(page.Image.Width, page.Image.Height, 96, 96, PixelFormats.Bgr32, null);
        var pixels = new int[page.Image.Width * page.Image.Height];
        Buffer.BlockCopy(page.Image.Data, 0, pixels, 0, pixels.Length * 4);
        foreach (var c in page.Layout.Captions)
        {
            var paint = OverlayWindow.Rasterize(c, new CaptionStyle(1));
            for (int i = 0; i < paint.Length; i++)
                if (paint[i] != LayeredWindow.KeyColor) pixels[(c.Box.Y + i / c.Box.W) * page.Image.Width + c.Box.X + i % c.Box.W] = paint[i];
        }
        canvas.WritePixels(new Int32Rect(0, 0, page.Image.Width, page.Image.Height), pixels, page.Image.Width * 4, 0);
        BitmapEncoder encoder = file.EndsWith(".jpg") ? new JpegBitmapEncoder { QualityLevel = 82 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(canvas));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    /// <summary>O que falta ou saiu errado numa das paginas conhecidas (verdade.json).</summary>
    internal static List<string> Check(string name, Page page)
    {
        if (Environment.GetEnvironmentVariable("FOTOS") is { Length: > 0 } folder) Save(page, $"{folder}\\pagina-{name}.png");
        var wrong = new List<string>();
        using var truth = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "verdade.json")));
        foreach (var item in truth.RootElement.GetProperty(name).EnumerateArray())
        {
            var b = item.GetProperty("box").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var box = new RectI(b[0], b[1], b[2], b[3]);
            string kind = item.GetProperty("kind").GetString()!, text = item.GetProperty("text").GetString()!;
            if (text == "BOOM!")
            {
                var shout = page.Blocks.FirstOrDefault(x => x.Text == text);
                if (shout is not { Face: TextLook.Shout, Foreground: > 0xDCB400 } || (shout.Foreground & 255) > 110) wrong.Add($"{name} [{kind}] {text}: cor {shout?.Foreground:X6}, letra {shout?.Face}");
            }
            if (kind is "menu" or "url" or "som") continue;
            var block = page.Blocks.Where(x => x.State == BlockState.Translated).MaxBy(x => Near(x.Text, text));
            var caption = block == null ? null : page.Layout.Captions.FirstOrDefault(c => c.BlockId == block.Id);
            string? why = block == null || Near(block.Text, text) <= .3 ? "sem traducao"
                : Near(block.Text, text) < (kind == "aparte" ? .7 : .8) ? "partido ou misturado: " + block.Text
                : caption == null ? "sem legenda: " + page.Layout.NotShown.GetValueOrDefault(block.Id)
                : caption.Box.Intersect(box).Area < box.Area * .7 ? $"fora do lugar: {caption.Box} em vez de {box}" : null;
            if (why != null) wrong.Add($"{name} [{kind}] {text}: {why}");
        }
        return wrong;

        static double Near(string a, string b)
        {
            static string Letters(string s) => string.Concat(s.ToLowerInvariant().Where(char.IsLetterOrDigit));
            static HashSet<string> Grams(string s) => Enumerable.Range(0, Math.Max(0, s.Length - 2)).Select(i => s.Substring(i, 3)).ToHashSet();
            var (x, y) = (Letters(a), Letters(b));
            if (x == y) return 1;
            var (p, q) = (Grams(x), Grams(y));
            return p.Count == 0 || q.Count == 0 ? 0 : 2.0 * p.Count(q.Contains) / (p.Count + q.Count);
        }
    }
}
