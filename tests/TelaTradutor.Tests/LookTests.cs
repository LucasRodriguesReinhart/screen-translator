using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>A leitura da aparencia do original: fundo sem as letras, cor, contorno, peso e espaco livre.</summary>
internal static class LookTests
{
    private const string Phrase = "The harbour lights went out one by one";

    private static Brush Paint(int rgb) => new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    /// <summary>Desenha com o WPF e devolve a tela e a caixa do texto, com a folga que o detector de texto deixa.</summary>
    internal static (PixelBuffer Frame, RectI Bounds, int LineHeight) Page(Brush background, Brush ink, double size, int weight, string family = "Inter", string text = Phrase,
        Pen? outline = null, Action<DrawingContext>? extra = null)
    {
        const int width = 1200, height = 300;
        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        var face = family == "Inter" ? OverlayText.LoadBrand(weight) : family == "Noto Serif" ? OverlayText.LoadBook(weight) : new Typeface(new FontFamily(family), FontStyles.Normal, FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal);
        var words = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, ink, null, TextFormattingMode.Ideal, 1);
        int line = (int)Math.Round(size * 1.47);
        var at = new Point(100, 100 + (line - words.Height) / 2);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(background, null, new Rect(0, 0, width, height));
            extra?.Invoke(dc);
            if (outline != null) dc.DrawGeometry(null, outline, words.BuildGeometry(at));
            dc.DrawText(words, at);
        }
        var sheet = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        sheet.Render(visual);
        var frame = new PixelBuffer(width, height);
        sheet.CopyPixels(frame.Data, width * 4, 0);
        int pad = line / 8;
        return (frame, new RectI(100 - pad, 100, (int)Math.Ceiling(words.Width) + 2 * pad, line), line);
    }

    private static int Apart(int a, int b) => Math.Max(Math.Max(Math.Abs((a >> 16 & 255) - (b >> 16 & 255)), Math.Abs((a >> 8 & 255) - (b >> 8 & 255))), Math.Abs((a & 255) - (b & 255)));

    private static void Save(int[] colors, int width, int height, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, colors, width * 4)));
        using var file = System.IO.File.Create(path);
        encoder.Save(file);
    }

    public static void Run()
    {
        Test("aparencia: cor e peso das letras, claras ou escuras, de 12 a 48 px", () =>
        {
            foreach (var (paper, ink) in new[] { (0xFFFFFF, 0x101010), (0xF6EFDF, 0x5A2D0C), (0x101418, 0xE8E8E8), (0x2060C0, 0xFFE14D) })
                foreach (double size in new[] { 12, 15, 18, 24, 48.0 })
                    foreach (int weight in new[] { 400, 600, 700 })
                    {
                        var (frame, bounds, line) = Page(Paint(paper), Paint(ink), size, weight);
                        var look = TextLook.Of(frame, bounds, [], line);
                        var where = $"{paper:X6} {ink:X6} {size} px {weight}: {look}";
                        Equal(paper, look.Background, where);
                        Assert(Apart(ink, look.Foreground) <= (size < 16 ? 40 : 16), where);
                        Assert(weight == 400 ? look.Weight == 400 : look.Weight >= 600, where);
                        Equal(-1, look.Outline, where);
                    }
        });

        Test("aparencia: a letra de livro se conhece pelos tracos finos, e a pagina toda decide", () =>
        {
            foreach (var (paper, ink) in new[] { (0xFFFFFF, 0x101010), (0x101418, 0xE8E8E8) })
                foreach (double size in new[] { 15, 24, 26, 34, 48.0 })
                    foreach (int weight in new[] { 400, 700 })
                        foreach (var family in new[] { "Inter", "Noto Serif" })
                        {
                            var (frame, bounds, line) = Page(Paint(paper), Paint(ink), size, weight, family);
                            var look = TextLook.Of(frame, bounds, [], line, texts: [Phrase]);
                            Assert(size < 20 ? look.Contrast == 0 : look.Contrast > 0 && look.Contrast < 0.62 == (family != "Inter"), $"{family} {weight} {size} px {paper:X6}: {look}");
                        }

            // As letras do proprio Windows, so para conhecer.
            foreach (var family in new[] { "Times New Roman", "Georgia", "Cambria", "Arial", "Segoe UI", "Verdana", "Calibri" })
                Console.WriteLine($"       {family}: " + string.Join("  ", from weight in new[] { 400, 700 } from size in new[] { 18.0, 24, 36 }
                    let page = Page(Brushes.White, Brushes.Black, size, weight, family) select $"{TextLook.Of(page.Frame, page.Bounds, [], page.LineHeight, texts: [Phrase]).Contrast:F2}"));

            Core.Text.TextBlock Words(int y, int width, float contrast, float stem = 0.1f)
            {
                var block = CaptionTests.Block("words", new RectI(40, y, width, 26), "palavras");
                (block.Letter, block.Stem, block.Contrast, block.Weight, block.Room) = (17, stem, contrast, TextLook.Heft(stem, width > 26 * TextLook.Prose), block.Bounds);
                return block;
            }
            int[] Faces(params Core.Text.TextBlock[] blocks) { TextLook.Book(blocks); return [.. blocks.Select(b => b.Face)]; }
            // O titulo em negrito, dois paragrafos, um deles na duvida, uma palavra pequena demais para dizer e o botao em outra letra.
            Assert(Faces(Words(10, 120, 0.5f, 0.14f), Words(100, 600, 0.5f), Words(200, 600, 0.64f), Words(300, 60, 0), Words(400, 100, 0.8f)).SequenceEqual([701, 401, 401, 401, 0]), "romance");
            Assert(Faces(Words(10, 120, 0.5f, 0.14f), Words(100, 600, 0.8f), Words(200, 600, 0.6f), Words(300, 60, 0)).SequenceEqual([701, 0, 0, 0]), "pagina comum com titulo de livro");
        });

        Test("aparencia: a letra miuda e suave na tela nao vira contorno de outra", () =>
        {
            var wrong = new List<string>();
            foreach (var (paper, ink) in new[] { (0xFFFFFF, 0x101010), (0xF6EFDF, 0x5A2D0C), (0x101418, 0xE8E8E8), (0x2060C0, 0xFFE14D) })
                foreach (double size in new[] { 9, 10, 11, 12, 13, 14, 16.0 })
                    foreach (int weight in new[] { 400, 600, 700 })
                        foreach (int soft in new[] { 0, 1, 2 })
                        {
                            var (frame, bounds, line) = Page(Paint(paper), Paint(ink), size, weight);
                            // Como sai em telas de outras densidades: cada ponto um pouco misturado com os dos lados.
                            var sharp = (byte[])frame.Data.Clone();
                            for (int i = 4; i + 7 < sharp.Length && soft > 0; i++) frame.Data[i] = (byte)((soft * (sharp[i - 4] + sharp[i + 4]) + (8 - 2 * soft) * sharp[i]) / 8);
                            var look = TextLook.Of(frame, bounds, [], line);
                            if (look.Outline >= 0) wrong.Add($"{paper:X6} {ink:X6} {size} px {weight}, {soft}: {look.Foreground:X6} com {look.Outline:X6}");
                        }
            Assert(wrong.Count == 0, string.Join("; ", wrong));
        });

        Test("aparencia: letra com contorno, sobre cor lisa e sobre degrade", () =>
        {
            var sky = new LinearGradientBrush(Color.FromRgb(0x50, 0x70, 0x90), Color.FromRgb(0x90, 0x80, 0x70), 0);
            foreach (Brush back in new Brush[] { Paint(0x708090), sky })
                foreach (var (ink, edge) in new[] { (0xFFFFFF, 0x000000), (0x000000, 0xFFFFFF), (0xFFE040, 0x201000) })
                {
                    var (frame, bounds, line) = Page(back, Paint(ink), 30, 700, outline: new Pen(Paint(edge), 5) { LineJoin = PenLineJoin.Round });
                    var look = TextLook.Of(frame, bounds, [], line);
                    Assert(look.Outline >= 0 && Apart(look.Outline, edge) < 40 && Apart(look.Foreground, ink) < 40, $"{ink:X6} com {edge:X6}: {look.Foreground:X6} com {look.Outline:X6}");
                }
        });

        Test("aparencia: o fundo sai liso, sem sombra das letras, e segue o degrade", () =>
        {
            var plain = Page(Paint(0xF6EFDF), Brushes.Black, 24, 400);
            Assert(Backdrop.Behind(plain.Frame, plain.Bounds.Inflate(2, 1), plain.LineHeight) is { IsFlat: true } flat && flat[0, 0] == 0xF6EFDF, "papel");

            foreach (double angle in new[] { 0.0, 90, 35 })
                foreach (double size in new[] { 16.0, 24, 60 })
                    foreach (var ink in new[] { Brushes.White, Brushes.Black })
                    {
                        var sky = new LinearGradientBrush(Color.FromRgb(0x2F, 0x7B, 0xF2), Color.FromRgb(0xC9, 0x92, 0x60), angle);
                        var (frame, bounds, line) = Page(sky, ink, size, 700, text: size > 40 ? "The harbour lights" : Phrase);
                        var (empty, _, _) = Page(sky, ink, size, 700, text: " ");
                        var box = bounds.Inflate(2, 1);
                        var colors = new int[box.W * box.H];
                        Backdrop.Behind(frame, box, line, ink == Brushes.White ? 0xFFFFFF : 0).Fill(colors, box.W, box.H);
                        int worst = 0;
                        for (int i = 0; i < colors.Length; i++)
                        {
                            int at = ((box.Y + i / box.W) * empty.Width + box.X + i % box.W) * 4;
                            worst = Math.Max(worst, Apart(colors[i], empty.Data[at + 2] << 16 | empty.Data[at + 1] << 8 | empty.Data[at]));
                        }
                        Assert(worst <= 8, $"angulo {angle}, letra {size}: ate {worst} niveis do fundo de verdade");
                    }
        });

        Test("aparencia: a letra ganha contorno so onde o fundo tem o tom dela", () =>
        {
            int Rim(string from, string to, int ink)
            {
                var (frame, bounds, line) = Page(new LinearGradientBrush((Color)ColorConverter.ConvertFromString(from), (Color)ColorConverter.ConvertFromString(to), 90), Brushes.White, 24, 700);
                return Backdrop.Behind(frame, bounds.Inflate(2, 60), line, 0xFFFFFF).Rim(ink);
            }
            Equal(-1, Rim("#2F7BF2", "#C99260", 0xFFFFFF));
            Equal(0x101214, Rim("#F0EEE8", "#401000", 0xFFFFFF));
            Equal(0xFFFFFF, Rim("#401000", "#F0EEE8", 0x301010));
            Equal(-1, Backdrop.Flat(0xEEEEEE).Rim(0xFFFFFF), "fundo liso fica como o original");
        });

        Test("aparencia: dois fundos iguais sao o mesmo, para a legenda nao ser desenhada de novo", () =>
        {
            var sky = new LinearGradientBrush(Color.FromRgb(0x2F, 0x7B, 0xF2), Color.FromRgb(0xC9, 0x92, 0x60), 35);
            var (frame, bounds, line) = Page(sky, Brushes.White, 24, 700);
            Backdrop a = Backdrop.Behind(frame, bounds, line), b = Backdrop.Behind(frame, bounds, line);
            Assert(!ReferenceEquals(a, b) && a.Equals(b) && a.GetHashCode() == b.GetHashCode() && !a.IsFlat, "iguais");
            Assert(!a.Equals(Backdrop.Behind(frame, bounds.Offset(200, 40), line)) && !Backdrop.Flat(1).Equals(Backdrop.Flat(2)), "diferentes");
            // Na beira da tela nada estoura.
            foreach (var edge in new[] { new RectI(0, 0, 60, 20), new RectI(1150, 290, 200, 60), new RectI(-20, 10, 50, 1), new RectI(2000, 2000, 10, 10) })
            {
                Backdrop.Behind(frame, edge, 24).Fill(new int[edge.W * edge.H], edge.W, edge.H);
                TextLook.Of(frame, edge, [], 24);
            }
        });

        Test("aparencia: por cima de um desenho, so as letras somem", () =>
        {
            void Scene(DrawingContext dc)
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x5F, 0x9A, 0xE8), Color.FromRgb(0xD8, 0xA8, 0x88), 90), null, new Rect(0, 0, 1200, 300));
                dc.DrawEllipse(Paint(0xF2C870), null, new Point(330, 170), 90, 70);
                dc.DrawGeometry(Paint(0x1E4078), null, Geometry.Parse("M430,300 L560,110 L700,300 Z"));
                dc.DrawGeometry(Paint(0x7A3B30), null, Geometry.Parse("M640,300 L760,90 L930,300 Z"));
            }
            var bad = new List<string>();
            var times = new List<double>();
            foreach (double size in new[] { 18.0, 18.5, 25.5, 28, 44 })
                foreach (var (ink, edge, shadow, other) in new[] { (0xFFFFFF, 0x101820, 0, -1), (0xFFFFFF, -1, 0, -1), (0xFFF0A0, -1, 3, -1), (0xFFFFFF, -1, 7, -1), (0x101010, -1, 0, -1), (0xFFFFFF, -1, 0, 0x7CE040) })
                {
                    // Nestes tamanhos as hastes de um "h" caem tao juntas que a palavra de outra cor ja deixou restos.
                    if (size % 1 != 0 && other < 0) continue;
                    // Com sombra que se afasta das letras, e com uma palavra de outra cor no meio.
                    void Extra(DrawingContext dc)
                    {
                        Scene(dc);
                        FormattedText Words(Brush brush) => new(Phrase, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, OverlayText.LoadBrand(700), size, brush, null, TextFormattingMode.Ideal, 1);
                        double top = 100 + ((int)Math.Round(size * 1.47) - Words(Brushes.White).Height) / 2;
                        for (int i = 1; i <= shadow; i++) dc.DrawText(Words(new SolidColorBrush(Color.FromArgb(60, 0, 0, 0))), new Point(100 + i, top + i));
                        if (other < 0) return;
                        var two = Words(Paint(ink));
                        two.SetForegroundBrush(Paint(other), 12, 6);
                        dc.DrawText(two, new Point(100, top));
                    }
                    var pen = edge < 0 ? null : new Pen(Paint(edge), Math.Max(3, size / 7)) { LineJoin = PenLineJoin.Round };
                    var (frame, bounds, line) = Page(Brushes.White, Paint(ink), size, 700, outline: pen, extra: Extra);
                    if (other >= 0) frame = Page(Brushes.White, Paint(ink), size, 700, text: " ", extra: Extra).Frame;
                    var (empty, _, _) = Page(Brushes.White, Paint(ink), size, 700, text: " ", extra: Scene);
                    var box = bounds.Inflate(6, 4);
                    // A cor e a da letra, e nao a do sol atras dela; so contorno e sombra viram contorno.
                    var look = TextLook.Of(frame, bounds, [], line);
                    Assert(Apart(look.Foreground, ink) < 40 && (edge >= 0 ? Apart(look.Outline, edge) < 40 : look.Outline < 0 || shadow > 0 && Apart(look.Outline, 0) < 90), $"letra {size} {ink:X6}, contorno {edge:X}, sombra {shadow}: {look.Foreground:X6} com {look.Outline:X6}");
                    var behind = Backdrop.Behind(frame, box, line, look.Foreground, look.Outline);
                    for (int i = 0; i < 8; i++)
                    {
                        var watch = Stopwatch.StartNew();
                        Backdrop.Behind(frame, box, line, look.Foreground, look.Outline);
                        if (size > 40) times.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    var colors = new int[box.W * box.H];
                    behind.Fill(colors, box.W, box.H);
                    int off = 0, own = 0, wrong = 0;
                    for (int i = 0; i < colors.Length; i++)
                    {
                        int at = ((box.Y + i / box.W) * empty.Width + box.X + i % box.W) * 4;
                        int away = Apart(colors[i], empty.Data[at + 2] << 16 | empty.Data[at + 1] << 8 | empty.Data[at]);
                        if (away > 40) off++;
                        if (!behind.IsDrawing || !behind.Shows(i)) continue;
                        own++;
                        if (away > 20) wrong++;
                    }
                    var where = $"letra {size} {ink:X6}, contorno {(edge < 0 ? "nenhum" : edge.ToString("X6"))}, sombra {shadow}{(other < 0 ? "" : ", duas cores")}: {100 * off / colors.Length}% longe do fundo, {100 * own / colors.Length}% da propria tela, {wrong} pontos com resto de letra";
                    if (Environment.GetEnvironmentVariable("FOTOS") is { Length: > 0 } folder)
                    {
                        Console.WriteLine("       " + where);
                        Save(colors, box.W, box.H, $"{folder}\\{size}-{bad.Count}-{ink:X6}-{shadow}-{other}.png");
                    }
                    // Letra miuda deixa a malha seguir quase tudo.
                    if (size > 20 && shadow < 7 && own * 3 < colors.Length || wrong * 300 > colors.Length || off * 5 > colors.Length) bad.Add(where);
                }
            times.Sort();
            Console.WriteLine($"       um titulo de 870 x 73 pontos: {times[times.Count / 2]:F1} ms");
            Assert(bad.Count == 0, string.Join("; ", bad));
        });

        Test("aparencia: com o desenho quase da cor do contorno, tambem so as letras somem", () =>
        {
            void Night(DrawingContext dc)
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x24, 0x04, 0x02), Color.FromRgb(0x36, 0x12, 0x08), 90), null, new Rect(0, 0, 1200, 300));
                for (int x = 60; x < 1200; x += 120) dc.DrawGeometry(Paint(0x4C2210), null, Geometry.Parse($"M{x},0 L{x + 40},0 L{x + 90},300 L{x + 30},300 Z"));
                dc.DrawGeometry(Paint(0x9A5030), null, Geometry.Parse("M640,300 L700,130 L760,300 Z"));
            }
            var bad = new List<string>();
            foreach (double size in new[] { 28.0, 44, 70 })
            {
                var text = size > 60 ? "NO REGRETS" : Phrase;
                var (frame, bounds, line) = Page(Brushes.White, Paint(0xFCE046), size, 700, text: text, outline: new Pen(Paint(0x3B1304), Math.Max(3, size / 7)) { LineJoin = PenLineJoin.Round }, extra: Night);
                var (empty, _, _) = Page(Brushes.White, Paint(0xFCE046), size, 700, text: " ", extra: Night);
                var box = bounds.Inflate(6, 4);
                var behind = Backdrop.Behind(frame, box, line, 0xFCE046, 0x3B1304);
                var colors = new int[box.W * box.H];
                behind.Fill(colors, box.W, box.H);
                int off = 0, own = 0;
                for (int i = 0; i < colors.Length; i++)
                {
                    int at = ((box.Y + i / box.W) * empty.Width + box.X + i % box.W) * 4;
                    if (Apart(colors[i], empty.Data[at + 2] << 16 | empty.Data[at + 1] << 8 | empty.Data[at]) > 20) off++;
                    if (behind.IsDrawing && behind.Shows(i)) own++;
                }
                // Entre letras miudas sobra pouco desenho: ali basta a malha seguir o tom dele.
                var where = $"{size} px: {100f * off / colors.Length:F1}% longe do desenho, {100 * own / colors.Length}% da propria tela";
                Console.WriteLine("       " + where);
                if (off * 25 > colors.Length || size > 40 && own * 3 < colors.Length) bad.Add(where);
            }
            Assert(bad.Count == 0, string.Join("; ", bad));
        });

        Test("aparencia: num balao so as letras saem, e as pontas e o desenho ficam", () =>
        {
            int Seen(PixelBuffer frame, int x, int y) => (y * frame.Width + x) * 4 is var at ? frame.Data[at + 2] << 16 | frame.Data[at + 1] << 8 | frame.Data[at] : 0;
            // Um balao de grito: as pontas do desenho entram no papel, bem perto do texto.
            void Scream(DrawingContext dc)
            {
                dc.DrawRectangle(Paint(0x241238), null, new Rect(0, 0, 1200, 300));
                dc.DrawRectangle(Brushes.White, null, new Rect(40, 60, 660, 130));
                for (int x = 70; x < 640; x += 60)
                    foreach (var (start, tip) in new[] { (60, 88), (190, 154) }) dc.DrawGeometry(Paint(0x241238), new Pen(Brushes.Black, 3), Geometry.Parse($"M{x},{start} L{x + 20},{tip} L{x + 40},{start}"));
            }
            var (frame, bounds, line) = Page(Brushes.White, Brushes.Black, 28, 700, extra: Scream);
            var box = bounds.Inflate(24, 26);
            var text = bounds.Inflate(line * 3 / 5, line / 6);
            var behind = Backdrop.Behind(frame, box, line, 0, -1, text, new PaperShape([new RectI(0, 0, box.W, box.H)]));
            Assert(behind.IsDrawing, "o desenho volta inteiro");
            var colors = new int[box.W * box.H];
            behind.Fill(colors, box.W, box.H);
            for (int i = 0; i < colors.Length; i++)
            {
                int x = box.X + i % box.W, y = box.Y + i / box.W, was = Seen(frame, x, y);
                if (x >= text.X && x < text.Right && y >= text.Y && y < text.Bottom) Assert(Apart(colors[i], 0xFFFFFF) < 60, $"letra em {x} {y}: {colors[i]:X6}");
                else Assert(Apart(colors[i], was) < 6, $"ponta em {x} {y}: {colors[i]:X6} era {was:X6}");
            }

            // Um balao redondo: os cantos da caixa sao o desenho em volta, e nada dele entra no papel.
            void Round(DrawingContext dc)
            {
                dc.DrawRectangle(Paint(0x241238), null, new Rect(0, 0, 1200, 300));
                dc.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 4), new Point(170, 120), 120, 50);
            }
            var round = Page(Brushes.White, Brushes.Black, 28, 700, text: "Wait here", extra: Round);
            var whole = new RectI(54, 76, 232, 88);
            var bands = new List<RectI>();
            for (int y = whole.Y; y < whole.Bottom; y += 4)
            {
                double far = Math.Max(Math.Abs(y - 120), Math.Abs(y + 4 - 120)) / 47.0;
                int half = (int)(116 * Math.Sqrt(1 - far * far)) - 3;
                bands.Add(new RectI(170 - half - whole.X, y - whole.Y, 2 * half, 4));
            }
            var paper = Backdrop.Behind(round.Frame, whole, round.LineHeight, 0, -1, round.Bounds.Inflate(round.LineHeight * 3 / 5, round.LineHeight / 6), new PaperShape(bands));
            Assert(paper.IsFlat && paper[0, 0] == 0xFFFFFF, $"papel liso: {paper.Columns} x {paper.Rows}, {paper[0, 0]:X6}");
        });

        Test("aparencia: por cima de uma faixa da cor da letra, a faixa continua ali", () =>
        {
            void Cup(DrawingContext dc)
            {
                dc.DrawRectangle(Paint(0x5A1408), null, new Rect(0, 0, 1200, 300));
                dc.DrawGeometry(Paint(0xF4EEE4), null, Geometry.Parse("M0,84 L1200,60 L1200,124 L0,148 Z"));
            }
            foreach (double size in new[] { 28.0, 40 })
            {
                var (frame, bounds, line) = Page(Brushes.White, Brushes.White, size, 700, outline: new Pen(Paint(0x101214), 5) { LineJoin = PenLineJoin.Round }, extra: Cup);
                var (empty, _, _) = Page(Brushes.White, Brushes.White, size, 700, text: " ", extra: Cup);
                var box = bounds.Inflate(20, 20);
                var behind = Backdrop.Behind(frame, box, line, 0xFFFFFF, 0x101214, bounds.Inflate(line * 3 / 5, line / 6));
                Assert(behind.IsDrawing, "o desenho volta inteiro");
                var colors = new int[box.W * box.H];
                behind.Fill(colors, box.W, box.H);
                int off = 0;
                for (int i = 0; i < colors.Length; i++)
                {
                    int at = ((box.Y + i / box.W) * empty.Width + box.X + i % box.W) * 4;
                    if (Apart(colors[i], empty.Data[at + 2] << 16 | empty.Data[at + 1] << 8 | empty.Data[at]) > 60) off++;
                }
                Assert(off * 10 < colors.Length, $"{100 * off / colors.Length}% longe do desenho, letra {size}");
            }
        });

        Test("aparencia: o tamanho da letra sai da tinta, com qualquer folga na caixa", () =>
        {
            foreach (double size in new[] { 12.0, 14, 16, 20, 28, 40 }) foreach (int weight in new[] { 400, 700 })
            {
                var (frame, bounds, line) = Page(Brushes.White, Brushes.Black, size, weight);
                foreach (int slack in new[] { 0, (int)(size * 0.15) })
                {
                    float letter = TextLook.Of(frame, bounds.Inflate(slack, slack), [], line + 2 * slack, texts: [Phrase]).Letter;
                    Assert(Math.Abs(letter / size - 1) < (size < 16 ? 0.13 : size < 24 ? 0.08 : 0.06), $"letra {size} peso {weight} folga {slack}: {letter}");
                }
            }
        });

        Test("aparencia: uma letra lida como maiuscula por engano nao encolhe a linha", () =>
        {
            foreach (double size in new[] { 16.0, 18, 20, 22, 24, 27, 30, 34, 40 })
                foreach (var text in new[] { "we saw no one near us", "We saw no one near us" })
                {
                    var (frame, bounds, line) = Page(Brushes.White, Brushes.Black, size, 400, text: text);
                    float letter = TextLook.Of(frame, bounds, [], line, texts: ["We saw no one near us"]).Letter;
                    Assert(Math.Abs(letter / size - 1) < 0.08, $"{text} {size}: {letter}");
                }
        });

        Test("aparencia: o espaco livre vai ate a borda do balao, e nao passa dela", () =>
        {
            var balloon = new Rect(60, 70, 640, 120);
            var (frame, bounds, line) = Page(Paint(0x3070D0), Brushes.Black, 24, 400,
                extra: dc => dc.DrawRoundedRectangle(Brushes.White, new Pen(Brushes.Black, 2), balloon, 40, 40));
            var room = TextLook.Of(frame, bounds, [], line).Room;
            Assert(room.Contains(bounds) && room.X >= 60 && room.Y >= 70 && room.Right <= 700 && room.Bottom <= 190, $"dentro do balao: {room}");
            Assert(room.W > bounds.W + 40 && room.H > bounds.H + 20, $"usa o espaco: {room}, texto {bounds}");
        });

        Test("aparencia: a ponta de um texto la de baixo nao tira o lugar de um titulo ao lado", () =>
        {
            var (frame, bounds, line) = Page(Brushes.White, Brushes.Black, 24, 700, text: "Season 2 release date confirmed", extra: dc => dc.DrawRectangle(Brushes.Black, null, new Rect(560, 148, 12, 60)));
            var room = TextLook.Of(frame, bounds, [], line).Room;
            Assert(room.Right > bounds.Right + 180 && room.Bottom >= bounds.Bottom && room.Bottom <= 148, $"{room}, texto {bounds}");
        });

        Test("aparencia: ler uma pagina cheia custa pouco", () =>
        {
            var (frame, bounds, line) = Page(Paint(0xF6EFDF), Brushes.Black, 24, 400);
            void All()
            {
                for (int i = 0; i < 40; i++)
                {
                    TextLook.Of(frame, bounds, [], line);
                    Backdrop.Behind(frame, bounds, line);
                }
            }
            All();
            var watch = Stopwatch.StartNew();
            All();
            Console.WriteLine($"       40 trechos: {watch.Elapsed.TotalMilliseconds:F1} ms");
            Assert(watch.ElapsedMilliseconds < 60, $"{watch.ElapsedMilliseconds} ms");
        });
    }

    public static void Calibrate()
    {
        foreach (var family in new[] { "Inter", "Segoe UI", "Arial", "Times New Roman", "Georgia", "Verdana", "Calibri", "Cambria", "Consolas", "Comic Sans MS" })
            foreach (int weight in new[] { 400, 600, 700 })
                Console.WriteLine($"{family,-16} {weight}: " + string.Join("  ", new[] { 12.0, 14, 16, 20, 28, 40 }.Select(size =>
                {
                    var (frame, bounds, line) = Page(Brushes.White, Brushes.Black, size, weight, family);
                    var (night, _, _) = Page(Paint(0x101418), Paint(0xE8E8E8), size, weight, family);
                    var (day, dark) = (TextLook.Of(frame, bounds, [], line, texts: [Phrase]), TextLook.Of(night, bounds, [], line, texts: [Phrase]));
                    return $"{day.Stem:F3}/{dark.Stem:F3} {day.Letter / size:F2}/{dark.Letter / size:F2}";
                })));
    }
}
