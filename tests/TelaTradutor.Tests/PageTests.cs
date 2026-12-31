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
            using var engine = new LocalEngine(new LanguagePackStore(Path.Combine(Path.GetTempPath(), "TelaTradutor-paginas"), http, () => languages));
            foreach (var group in lines)
                wrong.AddRange(Check(group.Key, Read(Load(group.Key), group.ToList(), texts => engine.TranslateAsync(texts, null, "pt-BR").Result.Select(r => r.Text).ToList())));
            Assert(wrong.Count == 0, wrong.Count + ":\n" + string.Join("\n", wrong));
        });

        Test("paginas: um ponto a mais ou a menos na caixa nao muda a cor de um titulo em cima de uma foto", () =>
        {
            var lines = File.ReadAllLines(Path.Combine(Folder, "linhas.txt")).Select(l => l.Split('|', 3)).Where(p => Inks.ContainsKey(p[2].Trim())).ToList();
            Assert(lines.Count >= 4, $"so {lines.Count} titulos");
            var lost = new List<string>();
            foreach (var line in lines)
            {
                var (image, ink) = (Load(line[0]), Inks[line[2].Trim()]);
                foreach (var (left, top, right, bottom) in from l in new[] { -2, 0, 2 } from t in new[] { -2, 0, 2 } from r in new[] { -2, 0, 2 } from b in new[] { -2, 0, 2 } select (l, t, r, b))
                {
                    var box = line[1].Split(',');
                    (box[0], box[1]) = ($"{int.Parse(box[0]) + left}", $"{int.Parse(box[1]) + top}");
                    (box[2], box[3]) = ($"{int.Parse(box[2]) + right - left}", $"{int.Parse(box[3]) + bottom - top}");
                    var block = TextGrouper.Group([LineOf(string.Join(',', box), line[2])]).Single();
                    LiveTranslator.ReadLook(image, block);
                    if (!Alike(block.Foreground, ink.Letter) || block.Outline < 0 || !Alike(block.Outline, ink.Edge)) lost.Add($"{line[2]} {left},{top},{right},{bottom}: cor {block.Foreground:X6}, contorno {block.Outline:X6}");
                }
            }
            Assert(lost.Count == 0, lost.Count + ":\n" + string.Join("\n", lost));
        });

        Test("paginas: o desenho atras de um grito volta, mesmo quando ele tem quase a cor do contorno", () =>
        {
            var image = Load("25-historia");
            // A cor guardada pela metade, como a de muita imagem da internet: a do contorno fica ainda mais perto da do fundo.
            for (int y = 0; y + 1 < image.Height; y += 2)
                for (int x = 0; x + 1 < image.Width; x += 2)
                {
                    int[] four = [(y * image.Width + x) * 4, (y * image.Width + x + 1) * 4, ((y + 1) * image.Width + x) * 4, ((y + 1) * image.Width + x + 1) * 4];
                    double Tone(int at) => .114 * image.Data[at] + .587 * image.Data[at + 1] + .299 * image.Data[at + 2];
                    double all = four.Average(Tone);
                    for (int c = 0; c < 3; c++)
                    {
                        double color = four.Average(at => image.Data[at + c]) - all;
                        foreach (var (at, tone) in four.Select(at => (at, Tone(at))).ToArray()) image.Data[at + c] = (byte)Math.Clamp(tone + color, 0, 255);
                    }
                }
            var lost = new List<string>();
            foreach (var angle in new[] { "-5.2", "-5.7", "-6.0", "-6.2", "-6.6" })
            {
                var page = Read(image, [LineOf("270,1493,548,151," + angle, "NO REGRETS")], texts => texts.Select(_ => "SEM ARREPENDIMENTOS").ToList());
                var caption = page.Layout.Captions.Single();
                int own = Enumerable.Range(0, caption.Box.W * caption.Box.H).Count(i => caption.Behind!.IsDrawing && caption.Behind.Shows(i));
                Console.WriteLine($"       {angle}: {100 * own / (caption.Box.W * caption.Box.H)}% do desenho fica como esta");
                if (own < caption.Box.W * caption.Box.H * .7) lost.Add(angle);
            }
            Assert(lost.Count == 0, string.Join(" ", lost));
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
            // Cortado pela barra do site, logo em cima da primeira linha: as tres linhas seguem no mesmo.
            var cut = Balloon.Find(Draw(dc =>
            {
                dc.DrawRectangle(Brushes.SteelBlue, null, new(0, 0, 600, 400));
                dc.DrawEllipse(Brushes.White, ink, new(300, 160), 250, 130);
                dc.DrawRectangle(Brushes.Black, null, new(0, 0, 600, 90));
            }), [new(180, 92, 240, 41), new(126, 137, 348, 38), new(175, 180, 250, 34)]);
            // Cortado no meio das letras, com um texto na barra: a tinta preta delas encosta na barra, e o papel do balao nao.
            var letters = Balloon.Find(Draw(dc =>
            {
                dc.DrawRectangle(Brushes.SteelBlue, null, new(0, 0, 600, 400));
                dc.DrawEllipse(Brushes.White, ink, new(300, 160), 250, 130);
                for (int x = 200; x < 400; x += 24) dc.DrawRectangle(Brushes.Black, null, new(x, 70, 12, 52));
                dc.DrawRectangle(Brushes.Black, null, new(0, 0, 600, 90));
                for (int x = 30; x < 200; x += 24) dc.DrawRectangle(Brushes.White, null, new(x, 30, 8, 30));
            }), [new(26, 26, 180, 38), new(196, 88, 208, 38), new(175, 140, 250, 38)]);
            Assert(letters[0] == null && letters[1] != null && letters[1] == letters[2], "balao cortado no meio das letras: " + string.Join(", ", letters.Select(b => b == null ? "nenhum" : $"{b.Top} a {b.Bottom}")));
            Assert(cut[0] != null && cut[0] == cut[1] && cut[1] == cut[2], "balao cortado em cima: " + string.Join(", ", cut.Select(b => b == null ? "nenhum" : $"{b.Top} a {b.Bottom}")));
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

    /// <summary>Letra por cima de desenho: a cor dela e a do contorno.</summary>
    private static readonly Dictionary<string, (int Letter, int Edge)> Inks = new()
    {
        ["RUN!"] = (0xFB4628, 0xFDF0C8), ["DAY 5"] = (0xFCEA40, 0x030101), ["BOOM!"] = (0xFEDA3D, 0xA31503), ["The door behind us had never been there."] = (0xEEE8FB, 0x0A021A),
        ["HOW DARE YOU LAY A HAND ON THE YOUNG MASTER!"] = (0xF63636, 0xFCFAF9), ["ARE YOU PICKING A FIGHT WITH ME?!"] = (0xFCFAFA, 0xB5001C),
    };

    private static bool Alike(int a, int b) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255)) < 60;

    /// <summary>O que falta ou saiu errado numa das paginas conhecidas (verdade.json).</summary>
    internal static List<string> Check(string name, Page page)
    {
        if (Environment.GetEnvironmentVariable("FOTOS") is { Length: > 0 } folder)
        {
            Save(page, $"{folder}\\pagina-{name}.png");
            foreach (var b in page.Blocks.Where(b => b.State == BlockState.Translated))
                Console.WriteLine($"OLHAR {name} letra {b.Letter:F1} haste {b.Stem:F3} traco {b.Contrast:F2} peso {b.Weight} face {b.Face} cor {b.Foreground:X6} contorno {b.Outline:X6} fundo {b.Background:X6} desenho {b.Behind?.Colors.IsDrawing} | {b.Text}");
        }
        var wrong = new List<string>();
        using var truth = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "verdade.json")));
        foreach (var item in truth.RootElement.GetProperty(name).EnumerateArray())
        {
            var b = item.GetProperty("box").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var box = new RectI(b[0], b[1], b[2], b[3]);
            string kind = item.GetProperty("kind").GetString()!, text = item.GetProperty("text").GetString()!;
            if (Inks.TryGetValue(text, out var ink) && page.Blocks.FirstOrDefault(x => x.Text.Replace('-', ' ') == text) is { } drawn)
            {
                if (!Alike(drawn.Foreground, ink.Letter) || drawn.Outline < 0 || !Alike(drawn.Outline, ink.Edge)) wrong.Add($"{name} [{kind}] {text}: cor {drawn.Foreground:X6}, contorno {drawn.Outline:X6}");
                if (drawn.Behind is not { Colors.IsDrawing: true }) wrong.Add($"{name} [{kind}] {text}: o desenho atras dele nao volta inteiro");
                if (text is "BOOM!" or "RUN!" && drawn.Face != TextLook.Shout) wrong.Add($"{name} [{kind}] {text}: letra {drawn.Face}");
            }
            if (kind is "menu" or "url" or "som" or "nome") continue;
            // O mesmo texto pode aparecer varias vezes ("Reply"): vale o que esta mais perto do lugar.
            var block = page.Blocks.Where(x => x.State == BlockState.Translated).OrderBy(x => Math.Abs(x.Bounds.CenterX - box.CenterX) + Math.Abs(x.Bounds.CenterY - box.CenterY)).MaxBy(x => Near(x.Text, text));
            // Duas frases, cada uma na sua legenda, dizem o mesmo que juntas.
            if (block != null && TextGrouper.EndsSentence(block.Text) && page.Blocks.Any(x => x != block && x.State == BlockState.Translated && Near(block.Text + " " + x.Text, text) >= .95)) continue;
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
            static string Letters(string s) => string.Concat(s.ToLowerInvariant().Replace('0', 'o').Where(char.IsLetterOrDigit));
            static HashSet<string> Grams(string s) => Enumerable.Range(0, Math.Max(0, s.Length - 2)).Select(i => s.Substring(i, 3)).ToHashSet();
            var (x, y) = (Letters(a), Letters(b));
            if (x == y) return 1;
            var (p, q) = (Grams(x), Grams(y));
            return p.Count == 0 || q.Count == 0 ? 0 : 2.0 * p.Count(q.Contains) / (p.Count + q.Count);
        }
    }
}
