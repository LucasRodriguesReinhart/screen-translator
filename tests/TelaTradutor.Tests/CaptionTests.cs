using System.Windows;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>As legendas sobre a tela: letra, tons, encaixe do texto e a abertura.</summary>
internal static class CaptionTests
{
    private const int Night = 0x1C1C1E, White = 0xFFFFFF, Ink = 0x0B0B0F, Orange = 0xF28C1E;

    internal static TextBlock Block(string text, RectI bounds, string translation) => new()
    {
        Text = text, Translation = translation, Bounds = bounds, Lines = new List<OcrLine>(), Confidence = 1, LineHeight = bounds.H,
        State = BlockState.Translated, Background = 0x203040, Foreground = 0xF0F0F0,
    };

    private static string FileOf(Typeface face) =>
        face.TryGetGlyphTypeface(out var glyphs) ? Path.GetFileName(glyphs.FontUri.ToString()).ToLowerInvariant() : "nenhuma";

    private static T OnThread<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() => { try { result = work(); } catch (Exception ex) { error = ex; } });
        thread.Start();
        thread.Join();
        return error == null ? result : throw error;
    }

    /// <summary>A legenda e desenhada inteira: nada encosta na borda da direita e uma caixa mais alta mostra o mesmo desenho.</summary>
    private static void Whole(Caption c, string where)
    {
        var style = new CaptionStyle(1, MatchColors: false, Dark: true);
        int[] Drawn(RectI box) => OverlayWindow.Rasterize(c with { Box = box, Uncertain = false }, style);
        int w = c.Box.W;
        var pixels = Drawn(c.Box);
        for (int y = 0; y < c.Box.H; y++) Equal(Night, pixels[y * w + w - 1], $"{where}: letra na borda direita de {c.Box}, {c.FontPx} px, '{c.Text}'");
        // Com folga o texto so desce: ponto por ponto e o mesmo desenho, e nada aparece fora do que a caixa justa mostra.
        // A suavizacao muda ate 3 niveis em 255 quando a linha de base (letra de reserva, segunda linha) cai entre dois pixels.
        var tall = Drawn(c.Box with { H = c.Box.H + 60 });
        static bool Near(int a, int b) => Math.Abs((a & 255) - (b & 255)) <= 4 && Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) <= 4 && Math.Abs((a >> 16) - (b >> 16)) <= 4;
        bool Same(int down)
        {
            for (int i = 0; i < tall.Length; i++)
                if (!Near(tall[i], i - down * w is var at && at >= 0 && at < pixels.Length ? pixels[at] : Night)) return false;
            return true;
        }
        Assert(Enumerable.Range(0, 61).Any(Same), $"{where}: letra cortada em {c.Box}, {c.FontPx} px, '{c.Text}'");
    }

    public static void Run()
    {
        Test("legenda: a Inter de verdade, nos tres pesos, sem Application e na thread do motor; senao, a legenda inteira em Segoe UI", () =>
        {
            Assert(Application.Current == null, "este teste vale sem Application");
            foreach (int weight in new[] { 400, 600, 700 })
            {
                Equal($"inter-{weight}.ttf", OnThread(() => FileOf(OverlayText.LoadBrand(weight))), "carregada na thread");
                foreach (var text in new[] { "Olá, você aí!", "É só um \"sonho\"… não?\nAÇÃO – R$ 10", "Muito obrigado (?)", "Cześć, żaba", "Được rồi", "Привет" })
                    Equal($"inter-{weight}.ttf", FileOf(OverlayText.FaceFor(text, weight)), text);
            }
            foreach (var text in new[] { "Salvar\nセーブ", "مرحبا", "Festa \U0001F389" })
                Equal("seguisb.ttf", FileOf(OverlayText.FaceFor(text)), text);
            // Uma troca calada daria a largura da outra letra.
            double Width(string family) => new FormattedText("Finalmente nos encontramos", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 40, Brushes.White, null, TextFormattingMode.Display, 1).Width;
            var drawn = OnThread(() => OverlayText.Measure("Finalmente nos encontramos", 40, 2000, false).Width);
            Assert(Math.Abs(drawn - Width("Segoe UI")) > 5, $"largura {drawn}, igual a da Segoe UI");
        });

        Test("legenda: Escuras, Claras e cores do original; placa redonda e marca de incerto", () =>
        {
            const int w = 200, h = 33;
            var box = new RectI(0, 0, w, h);
            var below = new Caption(1, box, "Ola", 16, false, box, 0x203040, White, false);
            var light = OverlayWindow.Rasterize(below, new CaptionStyle(1));
            var dark = OverlayWindow.Rasterize(below, new CaptionStyle(1, Dark: true));
            foreach (var (pixels, back) in new[] { (light, White), (dark, Night) })
            {
                foreach (int i in new[] { 0, w - 1, (h - 1) * w, h * w - 1, 15 * w + 150 }) Equal(back, pixels[i], "sem saber o que ha atras, fundo cheio ate os cantos");
                Assert(!pixels.Contains(LayeredWindow.KeyColor), "nenhum ponto deixa ver o original");
            }
            Assert(light.Contains(Ink) && dark.Contains(White), "texto escuro no claro e branco no escuro");

            // Sabendo o que ha atras, os cantos somem nele e a placa deixa passar um pouco dele.
            var rounded = OverlayWindow.Rasterize(below with { Behind = Backdrop.Flat(0x2060C0) }, new CaptionStyle(1, Dark: true));
            Equal(0x2060C0, rounded[0], "o canto e do fundo");
            int plate = rounded[15 * w + 150];
            Assert(plate != Night && (plate & 255) is > 0x1E and < 0x40, $"placa {plate:X6}");

            var replace = below with { Replaces = true, Uncertain = true };
            var imitated = OverlayWindow.Rasterize(replace, new CaptionStyle(1, Dark: true));
            Equal(0x203040, imitated[0], "no lugar do texto, a cor e a do original");
            Equal(Orange, imitated[5 * w + w - 6], "ponto laranja no canto");
            Equal(0x203040, imitated[12 * w + w - 5], "e pequeno");
            Equal(Night, OverlayWindow.Rasterize(replace, new CaptionStyle(1, MatchColors: false, Dark: true))[0], "sem imitar, o tom do tema");

            // A cor que o Windows torna transparente nunca sai de uma legenda.
            foreach (var behind in new[] { null, Backdrop.Flat(LayeredWindow.KeyColor) })
                Assert(!OverlayWindow.Rasterize(replace with { Background = LayeredWindow.KeyColor, Behind = behind }, new CaptionStyle(1)).Contains(LayeredWindow.KeyColor), "cor transparente");

            var badge = OverlayWindow.Rasterize(new Caption(1, new RectI(0, 0, 24, 16), "ka", 11, true, box, 0, 0, false, Badge: true) { Behind = Backdrop.Flat(0x203040) }, new CaptionStyle(1));
            var accent = ThemeManager.Light(AccentColor.Blue);
            Assert(badge[0] == 0x203040 && badge[3 * 24 + 12] == (accent.R << 16 | accent.G << 8 | accent.B), "etiqueta: pilula acesa");
        });

        Test("legenda: a traducao copia o contorno, o lado e o passo das linhas do original", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            static OcrLine Line(int x, int y, int w) => new() { Text = "words", Bounds = new RectI(x, y, w, 24), Box = RotatedBox.FromRect(new RectI(x, y, w, 24)), Confidence = 1, DetectionScore = 1 };
            TextBlock Lines(params (int X, int W)[] rows)
            {
                var lines = rows.Select((r, i) => Line(r.X, 100 + i * 36, r.W)).ToList();
                var bounds = lines.Aggregate(default(RectI), (all, l) => all.Union(l.Bounds));
                var block = Block("original words", bounds, "Uma traducao com tamanho parecido com o do original, em mais de uma linha.");
                (block.Lines, block.LineHeight, block.Weight, block.Outline) = (lines, 24, 700, 0x102030);
                return block;
            }
            Caption Place(TextBlock block) => LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { block }, measurer, new LayoutOptions()).Captions.Single();
            var left = Place(Lines((100, 400), (100, 390), (100, 180)));
            Assert(left.Align == TextAlign.Start && left.Weight == 700 && left.Outline == 0x102030, $"esquerda: {left}");
            Equal(36, left.Leading, "as linhas na altura das do original");
            Equal(112, left.Box.Y + left.Top!.Value + left.Leading / 2, "a primeira linha na altura da primeira");
            Equal(TextAlign.Center, Place(Lines((150, 300), (100, 400), (200, 200))).Align);
            Equal(TextAlign.End, Place(Lines((250, 250), (100, 400), (320, 180))).Align);
            var alone = Block("Play", new RectI(600, 300, 80, 24), "Jogar");
            alone.Room = new RectI(560, 290, 160, 44);
            Equal(TextAlign.Center, Place(alone).Align, "no meio de um botao");
            alone.Room = new RectI(596, 290, 200, 44);
            Equal(TextAlign.Center, Place(alone).Align, "no meio da tela");
            alone.Bounds = new RectI(300, 300, 80, 24);
            Equal(TextAlign.Start, Place(alone).Align, "solta");

            var tag = Block("Best decision ever.", new RectI(318, 272, 405, 60), "Melhor decisão de todos os tempos.");
            tag.Room = new RectI(284, 269, 473, 66);
            var tight = Place(tag);
            Assert(tag.Room.Contains(tight.Box) && tight.FontPx > 60 * .68f * .5f, $"numa etiqueta estreita, a letra encolhe e nunca sai dela: {tight}");

            // Contorno: em volta das letras, da cor dele, e nao no resto da caixa.
            var outlined = OverlayWindow.Rasterize(new Caption(1, new RectI(0, 0, 200, 50), "Ola", 30, true, default, 0x808080, White, false) { Outline = 0x000000 }, new CaptionStyle(1));
            Assert(outlined.Contains(0) && outlined.Contains(White) && outlined[0] == 0x808080, "letra branca de contorno preto");
        });

        Test("legenda: um paragrafo com uma linha a mais cresce para baixo com a letra e o passo dos outros; no balao, fica no meio", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            TextBlock Paragraph(string translation, RectI room, params RectI[] lines)
            {
                var block = Block("one of the lines", lines.Aggregate((a, b) => a.Union(b)), translation);
                block.Lines = lines.Select(l => new OcrLine { Bounds = l, Box = RotatedBox.FromRect(l), Text = "one of the lines", Confidence = 1, DetectionScore = 1 }).ToList();
                (block.Room, block.LineHeight) = (room, lines[0].H);
                return block;
            }
            TextBlock Body(int y, string translation) => Paragraph(translation, new RectI(0, y - 20, 600, 140), new RectI(40, y, 420, 26), new RectI(40, y + 30, 420, 26), new RectI(40, y + 60, 260, 26));
            const string Short = "Depois do jantar o velho saiu para ver o mar, como fazia todas as noites.";
            const string Long = "O faroleiro ficou acordado até o amanhecer, contando os navios que passavam ao longe, e nenhum deles respondeu ao sinal que ele tinha mandado do alto da torre.";
            var pages = LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { Body(100, Short), Body(250, Long), Body(400, Short) }, measurer, new LayoutOptions()).Captions.OrderBy(c => c.Box.Y).ToList();
            Equal(3, pages.Count);
            Assert(pages.Max(c => c.FontPx) - pages.Min(c => c.FontPx) < 0.5 && pages[1].FontPx >= 26 * 0.68f * 0.91f, "a mesma letra: " + string.Join(" ", pages.Select(c => c.FontPx)));
            Assert(pages[1].Box.H > 90 && pages[1].Box.Bottom + 6 < 400 && pages[1].Box.Y >= 245, $"mais alta, sem encostar no seguinte: {pages[1].Box}");

            // Uma linha solta, medida um pouco maior, nao deixa os paragrafos com letras diferentes.
            TextBlock Tight(int y, string translation) => Paragraph(translation, new RectI(0, y - 5, 600, 100), new RectI(40, y, 420, 26), new RectI(40, y + 30, 420, 26), new RectI(40, y + 60, 260, 26));
            var loose = Paragraph("Volta.", new RectI(0, 540, 600, 80), new RectI(40, 550, 130, 30));
            var article = new[] { Tight(100, Short), Tight(250, "O faroleiro ficou acordado até o amanhecer, contando os navios que passavam ao longe, e nenhum deles viu o sinal."), Tight(400, Short), loose };
            foreach (var text in article) text.Weight = 400;
            var mixed = LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), article, measurer, new LayoutOptions()).Captions.ToList();
            Assert(mixed.Count == 4 && mixed.Max(c => c.FontPx) - mixed.Min(c => c.FontPx) < 0.5, "com uma linha solta maior: " + string.Join(" ", mixed.Select(c => c.FontPx)));

            var balloon = Paragraph("Então temos de partir esta noite.", new RectI(260, 260, 240, 110), new RectI(300, 290, 160, 26), new RectI(299, 320, 162, 26));
            Equal(TextAlign.Center, LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { balloon }, measurer, new LayoutOptions()).Captions.Single().Align);
        });

        Test("legenda: o peso de um texto curto segue o do texto corrido parecido", () =>
        {
            TextBlock Text(int y, int width, float stem, int color = 0x202020)
            {
                var block = Block("words", new RectI(40, y, width, 26), "palavras");
                (block.Letter, block.Stem, block.Foreground, block.Background, block.Weight) = (17, stem, color, 0xFFFFFF, TextLook.Heft(stem, width > 26 * TextLook.Prose));
                return block;
            }
            var (small, title, other) = (Text(300, 120, 0.116f), Text(400, 120, 0.155f), Text(500, 120, 0.116f, 0xC03020));
            Equal(600, small.Weight);
            LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { Text(100, 600, 0.096f), Text(200, 600, 0.105f), small, title, other }, new WpfTextMeasurer("pt-BR"), new LayoutOptions());
            Equal(400, small.Weight);
            Equal(700, title.Weight, "negrito de verdade fica");
            Equal(600, other.Weight, "de outra cor, fica o que se mediu");
            // Uma caixa de aviso num romance: um pouco mais grossa e de outra cor, embora escura tambem.
            foreach (var (stem, weight) in new[] { (0.114f, 600), (0.104f, 400) })
            {
                var box = Text(400, 600, stem, 0x5A3C14);
                LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { Text(100, 600, 0.095f), Text(200, 600, 0.096f), Text(300, 600, 0.097f), box }, new WpfTextMeasurer("pt-BR"), new LayoutOptions());
                Equal(weight, box.Weight);
            }
        });

        Test("legenda: a traducao mais comprida usa o fundo liso em volta antes de encolher, e os itens ficam do mesmo tamanho", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            var word = Block("Save", new RectI(300, 300, 60, 24), "Configurações");
            Caption Place() => LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { word }, measurer, new LayoutOptions()).Captions.Single();
            word.Room = new RectI(290, 290, 200, 44);
            var roomy = Place();
            Assert(Math.Abs(roomy.FontPx - 24 * 0.68f) < 0.6 && word.Room.Contains(roomy.Box), $"no balao, a letra de sempre: {roomy}");

            word = Block("KEEP OUT", new RectI(300, 298, 110, 26), "ENTRADA PROIBIDA");
            word.Room = new RectI(280, 288, 150, 46);
            var inside = Place();
            Assert(word.Room.Contains(inside.Box) && inside.FontPx >= 26 * 0.68f * 0.67f, $"numa placa, a letra encolhe em vez de passar da borda: {inside}");

            string[] items = { "Mapa", "Itens", "Equipamentos e acessórios", "Sair", "Configurações gerais" };
            var menu = items.Select((text, i) => Block("Menu", new RectI(100, 100 + i * 32, 150, 24), text)).ToList();
            var sizes = LayoutEngine.Arrange(new RectI(0, 0, 252, 720), menu, measurer, new LayoutOptions()).Captions.Select(c => c.FontPx).ToList();
            Assert(sizes.Max() / sizes.Min() < 1.23, "letras parecidas: " + string.Join(" ", sizes));
        });

        Test("legenda: por cima de uma foto, duas palavras ficam numa linha e a palavra comprida nao atravessa a tela", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            Caption Place(string text, RectI at, string translation, RectI room)
            {
                var block = Block(text, at, translation);
                block.Room = room;
                return LayoutEngine.Arrange(new RectI(0, 0, 1080, 720), new[] { block }, measurer, new LayoutOptions()).Captions.Single();
            }
            // O fundo liso acaba logo depois do texto, e segue para baixo.
            var label = Place("Send message", new RectI(60, 600, 140, 30), "Enviar mensagem", new RectI(0, 596, 200, 100));
            Assert(label.Align == TextAlign.Start && label.Box.H < 30 * 1.5 && label.FontPx > 30 * 0.68f * 0.85f, $"uma palavra em cada linha: {label}");
            var shout = Place("NO REGRETS", new RectI(280, 300, 514, 120), "SEM ARREPENDIMENTOS", new RectI(280, 300, 514, 120));
            Assert(shout.Box.W <= 534 * 1.36 && shout.FontPx > 50, $"de um lado ao outro: {shout}");
        });

        Test("legenda: num quadrinho a fala sem balao fica no meio, e na margem so se as outras comecam nela", () =>
        {
            TextAlign[] Sides(params (string Text, RectI At, string Translation)[] said)
            {
                var blocks = said.Select(s => Block(s.Text, s.At, s.Translation)).ToList();
                foreach (var block in blocks) (block.Background, block.Foreground, block.Room) = (0xBEAFE6, 0x141219, new RectI(556, 276, 489, 400));
                // Dois baloes redondos no quadro ao lado: a pagina e de um quadrinho.
                foreach (int y in new[] { 100, 500 })
                {
                    var speech = Block("DID YOU SEE?", new RectI(100, y, 200, 40), "VOCÊ VIU?");
                    (speech.Room, speech.Balloon) = (new RectI(60, y - 40, 280, 120), new Balloon(y - 40, 8, 0.78f, Enumerable.Range(0, 30).Select(i => i % 2 == 0 ? 60 : 340).ToArray()));
                    blocks.Add(speech);
                }
                var captions = LayoutEngine.Arrange(new RectI(0, 0, 1080, 720), blocks, new WpfTextMeasurer("pt-BR"), new LayoutOptions()).Captions.Where(c => c.Box.X > 400).OrderBy(c => c.Box.Y).ToArray();
                Assert(blocks.All(b => b.Face == TextLook.Comic), "letra de quadrinho em todas");
                return captions.Select(c => c.Align).ToArray();
            }
            var hello = ("Good morning!", new RectI(620, 360, 359, 60), "Bom dia!");
            Assert(Sides(hello, ("Why do you look so tired?", new RectI(626, 480, 350, 56), "Por que essa cara de cansaço?")).All(a => a == TextAlign.Center), "da mesma largura que a de baixo");
            Equal(TextAlign.Center, Sides(hello).Single(), "sozinha");
            Equal(TextAlign.Start, Sides(hello, ("Why?", new RectI(622, 440, 120, 60), "Por quê?"))[0], "numa lista");
        });

        Test("legenda: no lugar de um texto em maiusculas, a traducao vai em maiusculas", () =>
        {
            string Shown(string text, string translation, DisplayMode mode = DisplayMode.Replace) =>
                LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { Block(text, new RectI(300, 300, 200, 30), translation) }, new WpfTextMeasurer("pt-BR"), new LayoutOptions { Mode = mode }).Captions.Single().Text;
            Equal("NÃO FUI EU!", Shown("IT WASN'T ME!", "Não fui eu!"));
            Equal("LIGADO", Shown("ON", "Ligado"));
            Equal("Não fui eu!", Shown("It wasn't me!", "Não fui eu!"));
            Equal("Aperte E", Shown("Press E", "Aperte E"));
            Equal("Eu", Shown("I", "Eu"), "uma letra so nao diz nada");
            Equal("Não fui eu!", Shown("IT WASN'T ME!", "Não fui eu!", DisplayMode.Below), "ao lado do original, a leitura mais facil");
        });

        Test("legenda: o original que vai junto fica apagado", () =>
        {
            var block = Block("やっと会えたね。", new RectI(100, 100, 300, 60), "Enfim nos vimos.");
            var options = new LayoutOptions { Mode = DisplayMode.Replace, ShowOriginal = true };
            var caption = LayoutEngine.Arrange(new RectI(0, 0, 800, 600), new[] { block }, new WpfTextMeasurer("pt-BR"), options).Captions.Single();
            Equal("やっと会えたね。", caption.Text[caption.OriginalAt..], "onde comeca o original");
            var style = new CaptionStyle(1, MatchColors: false, Dark: true);
            var pixels = OverlayWindow.Rasterize(caption, style);
            // As duas linhas nao tem a mesma altura em toda fonte: a de baixo comeca depois da ultima fileira sem tinta.
            var rows = Enumerable.Range(0, caption.Box.H).Select(y => pixels.Skip(y * caption.Box.W).Take(caption.Box.W).Max(p => p >> 8 & 0xFF) > 0x60).ToList();
            int half = caption.Box.W * (rows.LastIndexOf(false, rows.LastIndexOf(true)) + 1);
            // O ponto mais claro de cada metade: os tracos finos da letra japonesa nem sempre enchem um pixel inteiro com a cor deles.
            static int Brightest(IEnumerable<int> part) => part.Max(p => p >> 8 & 0xFF);
            int below = Brightest(pixels.Skip(half));
            Assert(pixels.Take(half).Contains(White) && below is > 0x80 and <= 0xA8, $"traducao branca, original apagado: {below:X}");
            Assert(Brightest(OverlayWindow.Rasterize(caption, style with { MatchColors = true }).Skip(half)) > 0xA8, "imitando as cores, uma cor so");
            Equal(0, LayoutEngine.Arrange(new RectI(0, 0, 800, 600), new[] { block }, new WpfTextMeasurer("pt-BR"), new LayoutOptions()).Captions.Single().OriginalAt, "sem original");
        });

        Test("legenda: a leitura entre parenteses so entra se couber a 12 px na altura do original", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            var screen = new RectI(0, 0, 800, 600);
            // Um menu com pouco espaco entre as linhas.
            List<TextBlock> Menu(int lineHeight, int neighbour) => new()
            {
                Block("セーブ", new RectI(100, 100, lineHeight * 3, lineHeight), "Salvar (seebu)"),
                Block("地図", new RectI(100, 100 - lineHeight - 6, lineHeight * 2, lineHeight), "Mapa"),
                Block("設定", new RectI(100, 100 + lineHeight + 6, lineHeight * 2, lineHeight), "Opções"),
                Block("装備", new RectI(neighbour, 100, 60, lineHeight), "Armas"),
            };
            Caption Save(List<TextBlock> blocks, LayoutOptions options) =>
                LayoutEngine.Arrange(screen, blocks, measurer, options).Captions.Single(c => c.BlockId == blocks[0].Id);

            var roomy = Save(Menu(24, 400), new LayoutOptions());
            Assert(roomy.Text == "Salvar (seebu)" && roomy.FontPx >= 12 && roomy.Box.H == 26 && roomy.Box.X == 98, $"cabe para a direita: {roomy}");
            var tight = Save(Menu(24, 178), new LayoutOptions());
            Assert(tight.Text == "Salvar" && tight.FontPx > 12, $"sem lugar, so a traducao, na letra dela: {tight}");
            var both = Save(Menu(24, 400), new LayoutOptions { ShowOriginal = true });
            Equal("Salvar\nセーブ", both.Text, "duas linhas com leitura nao cabem a 12 px");
            Equal("セーブ", both.Text[both.OriginalAt..]);
            // Um parentese que nao e a leitura fica.
            var other = Block("セーブ", new RectI(100, 100, 72, 24), "Salvar (o jogo)");
            Equal("Salvar (o jogo)", LayoutEngine.Arrange(screen, new[] { other }, measurer, new LayoutOptions()).Captions.Single().Text);
        });

        Test("legenda: pedir letra maior nunca da letra menor, e com espaco livre ela cresce", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            string[] items = { "Mapa", "Opções", "Mina", "Equipamento", "Voltar ao jogo", "Configurações" };
            // Um menu: linhas de 24 px a cada 36, a palavra original mais curta que a traducao.
            List<TextBlock> Menu() => items.Select((text, i) => Block("地図", new RectI(100, 60 + i * 36, 48, 24), text)).ToList();
            foreach (var mode in new[] { DisplayMode.Replace, DisplayMode.Auto })
            {
                var last = new float[items.Length];
                for (int percent = 70; percent <= 180; percent += 5)
                {
                    var menu = Menu();
                    var layout = LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), menu, measurer, new LayoutOptions { Mode = mode, FontScale = percent / 100f });
                    Equal(items.Length, layout.Captions.Count, $"{mode} {percent}%");
                    for (int i = 0; i < items.Length; i++)
                    {
                        float now = layout.Captions.Single(c => c.BlockId == menu[i].Id).FontPx;
                        Assert(now > last[i] - 0.5f, $"{mode}, '{items[i]}': {last[i]:F1} px, e a {percent}% {now:F1} px");
                        last[i] = now;
                        if (percent == 140) Assert(now > 24 * 0.68f * 1.2f, $"{mode}, '{items[i]}' a 140%: {now:F1} px com espaco livre ao lado");
                    }
                }
            }
        });

        Test("legenda: a marca de duvida so entra na letra de sempre e na mesma linha", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            static TextBlock Beside(int x, int y) => Block("設定", new RectI(x, y, 60, 24), "");
            Caption Save(int width, int neighbour)
            {
                var block = Block("地図", new RectI(100, 100, width, 24), "Mapa");
                block.Uncertain = true;
                var blocks = new[] { block, Beside(neighbour, 100), Beside(100, 72), Beside(100, 128) };
                foreach (var other in blocks.Skip(1)) other.State = BlockState.Recognized;
                return LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), blocks, measurer, new LayoutOptions { Mode = DisplayMode.Replace }).Captions.Single();
            }
            var tight = Save(48, 156);
            var sure = LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), new[] { Block("地図", new RectI(100, 100, 48, 24), "Mapa") }, measurer, new LayoutOptions { Mode = DisplayMode.Replace }).Captions.Single();
            Equal("Mapa", tight.Text, "sem lugar, so a traducao");
            Equal(sure.FontPx, tight.FontPx, "do mesmo tamanho de uma leitura certa");
            Assert(tight.Uncertain, "a duvida continua marcada no canto");
            var roomy = Save(48, 400);
            Equal("Mapa\u00A0(?)", roomy.Text, "cabe para a direita");
            Assert(Math.Abs(roomy.FontPx - 24 * 0.68f) < 0.01 && roomy.Box.H == 26, $"na letra de sempre, numa linha: {roomy}");
        });

        Test("legenda: o texto cabe na caixa e nenhuma palavra e partida, nas duas letras", () =>
        {
            var random = new Random(8);
            string[] words = { "Extraordinariamente", "a", "ponte", "caiu", "ontem,", "Responsabilidade", "à", "noite!", "Mina", "não", "équipement", "żaba" };
            int captions = 0;
            foreach (var mode in new[] { DisplayMode.Auto, DisplayMode.Below, DisplayMode.Replace })
                foreach (bool original in new[] { false, true })
                    foreach (var scale in new[] { 0.7f, 1f, 1.8f })
                    {
                        var blocks = Enumerable.Range(0, 24).Select(i => Block("原文のテキスト", new RectI(30 + i % 4 * 310, 20 + i / 4 * 115, 40 + random.Next(200), 16 + random.Next(24)),
                            string.Join(" ", Enumerable.Range(0, 1 + random.Next(6)).Select(_ => words[random.Next(words.Length)])))).ToList();
                        var layout = LayoutEngine.Arrange(new RectI(0, 0, 1280, 720), blocks, new WpfTextMeasurer("pt-BR"),
                            new LayoutOptions { Mode = mode, FontScale = scale, ShowOriginal = original });
                        foreach (var c in layout.Captions)
                        {
                            captions++;
                            int free = c.Box.W - 2 * c.Pad;
                            var (width, height) = OverlayText.Measure(c.Text, c.FontPx, free, false);
                            Assert(OverlayText.StaysInLine(c.Text) || OverlayText.Create(c.Text, c.FontPx, width, Brushes.White, false).MinWidth <= width + 0.01, $"a medida nao parte palavras: {c}");
                            Assert(height <= c.Box.H + 2, $"altura {height} em {c.Box.H}: {c.Text}");
                            Assert(width <= free + 2, $"largura {width} em {free}: {c.Text}");
                            Assert(!c.Replaces && !c.Box.Intersects(c.Source) || c.Replaces, "abaixo, o original continua a vista");
                        }
                    }
            Assert(captions > 300, $"legendas conferidas: {captions}");
        });

        Test("legenda: numa area estreita a letra diminui e nenhuma legenda sai cortada", () =>
        {
            var measurer = new WpfTextMeasurer("pt-BR");
            int captions = 0, broken = 0;
            foreach (var (w, h) in new[] { (64, 64), (100, 100), (220, 120), (300, 160) })
                foreach (var mode in Enum.GetValues<DisplayMode>())
                    foreach (float scale in new[] { 1f, 1.8f })
                        foreach (bool original in new[] { false, true })
                            foreach (var text in new[] { "Responsabilidade", "Equipamento", "Configurações", "A responsabilidade é sua" })
                            {
                                var area = new RectI(500, 300, w, h);
                                var block = Block("装備", new RectI(500 + w / 5, 300 + h / 4, w * 2 / 5, w > 200 ? 60 : 24), text);
                                var where = $"{w}x{h}, {mode}, letra {scale}, original {original}";
                                var layout = LayoutEngine.Arrange(area, new[] { block }, measurer, new LayoutOptions { Mode = mode, FontScale = scale, ShowOriginal = original });
                                Assert(layout.Captions.Count == 1, $"{where}: '{text}' sem legenda");
                                var c = layout.Captions[0];
                                Assert(area.Contains(c.Box), $"{where}: fora da area");
                                Whole(c, where);
                                captions++;
                                // Partir a palavra e so para a area em que ela nao cabe nem na menor letra.
                                if (OverlayText.Measure(c.Text, c.FontPx, c.Box.W - 2 * c.Pad, false).Width <= c.Box.W - 2 * c.Pad + 2) continue;
                                broken++;
                                Assert(OverlayText.Measure(c.Text, 8.5f, w - 8, false).Width > w - 8, $"{where}: '{text}' partida sem precisar");
                            }
            Assert(captions == 192 && broken > 0, $"{captions} legendas, {broken} com palavra partida");
        });

        Test("legenda: em tela cheia, a que fica no lugar cobre o original inteiro; a outra nao encosta nele", () =>
        {
            var random = new Random(31);
            string[] words = { "a", "ponte", "caiu", "ontem", "Responsabilidade", "à", "noite", "Mina", "não", "Configurações", "Được", "rồi", "żaba", "AÇÃO" };
            var area = new RectI(0, 0, 1280, 720);
            int inPlace = 0, beside = 0, notShown = 0;
            foreach (double dpi in new[] { 1, 1.5 })
                foreach (float scale in new[] { 1f, 1.4f })
                    foreach (bool original in new[] { false, true })
                        for (int round = 0; round < 6; round++)
                        {
                            var blocks = new List<TextBlock>();
                            for (int i = 0; i < 60; i++)
                            {
                                var bounds = new RectI(random.Next(1200), random.Next(690), 30 + random.Next(220), 16 + random.Next(30)).Intersect(area);
                                if (blocks.Any(b => b.Bounds.Inflate(3, 3).Intersects(bounds))) continue;
                                blocks.Add(Block("原文です", bounds, string.Join(" ", Enumerable.Range(0, 1 + random.Next(6)).Select(_ => words[random.Next(words.Length)]))));
                            }
                            var layout = LayoutEngine.Arrange(area, blocks, new WpfTextMeasurer("pt-BR"),
                                new LayoutOptions { Mode = (DisplayMode)(round % 3), DpiScale = dpi, FontScale = scale, ShowOriginal = original });
                            Equal(blocks.Count, layout.Captions.Count + layout.NotShown.Count, "todo texto tem destino");
                            notShown += layout.NotShown.Count;
                            foreach (var c in layout.Captions)
                            {
                                if (c.Replaces) inPlace++; else beside++;
                                Assert(c.Replaces ? c.Box.Contains(c.Source) : !c.Box.Intersects(c.Source), $"original pela metade: {c}");
                                Whole(c, "tela cheia");
                            }
                        }
            Console.WriteLine($"       no lugar {inPlace}, ao lado {beside}, sem lugar {notShown}");
            Assert(inPlace > 300 && beside > 300, $"no lugar {inPlace}, ao lado {beside}");
        });

        Test("legenda: numa caixa justa nenhum pedaco de letra e cortado", () =>
        {
            foreach (var text in new[] { "Opções\n設定", "Mapa\n地図", "Itens\n持ち物", "Ação, já!", "ÀÇgjpq", "AÇÃO", "Ấn Ỗi Ặc", "Được rồi\n設定", "إلى آخر مرحبًا", "हिन्दी में ठीक", "ที่นี่ ปู่ ญี่ปุ่น" })
                foreach (float font in new[] { 10f, 11.8f, 14f, 21f, 40f })
                    foreach (bool dark in new[] { true, false })
                    {
                        var (w, h) = OverlayText.Measure(text, font, 600, false);
                        int Ink(int height)
                        {
                            var pixels = OverlayWindow.Rasterize(new Caption(1, new RectI(0, 0, w + 8, height), text, font, true, default, 0, 0, false), new CaptionStyle(1, MatchColors: false, Dark: dark));
                            return pixels.Count(p => p != (dark ? Night : White));
                        }
                        int whole = Ink(h + 40);
                        // Um ponto quase invisivel pode aparecer ou nao, conforme a linha da folha em que a letra cai.
                        foreach (int extra in new[] { 0, 4, 9 }) Assert(Math.Abs(whole - Ink(h + extra)) <= 1, $"{text} em {font} px, folga {extra}: {whole} e {Ink(h + extra)}");
                    }
        });

        Test("legenda: a medida guardada e a da medicao inteira, sem partir palavras", () =>
        {
            foreach (var text in new[] { "Extraordinariamente a ponte", "Itens", "Salvar\nセーブ", "Não dá para voltar agora, a ponte caiu.", "WWWWWWWW iiii", "żaba nad rzeką ", "équipement équipement équipement a", "O guarda-chuva — disse — ficou lá; meia-noite…" })
                foreach (float font in new[] { 10f, 17.3f, 40f })
                    foreach (int width in new[] { 8, 60, 140, 900 })
                    {
                        var where = $"{text} {font} {width}";
                        var (w, h) = OverlayText.Measure(text, font, width, false);
                        if (OverlayText.StaysInLine(text))
                        {
                            // As linhas saem da conta das palavras: o desenho delas tem o tamanho que a conta deu.
                            int mark = text.IndexOf(' ') + 1, before = mark;
                            var lines = OverlayText.Lines(text, font, width, 600, ref mark);
                            var drawn = OverlayText.Create(lines, font, 5000, Brushes.White, false);
                            Assert(Math.Abs(drawn.Width - w) <= 1.5 && (int)Math.Ceiling(drawn.Height) == h, $"{where}: {drawn.Width:F1}x{drawn.Height} e a medida {w}x{h}");
                            Equal(string.Concat(text.Split([' ', '\n'])), string.Concat(lines.Split([' ', '\n'])), where);
                            Equal(text[before], lines[mark], "a marca acompanha a quebra");
                            Assert(lines.Split('\n').All(l => !l.Contains(' ') || OverlayText.Create(l, font, 5000, Brushes.White, false).Width <= width + 0.5), $"{where}: linha comprida demais");
                            continue;
                        }
                        var ft = OverlayText.Create(text, font, width, Brushes.White, false);
                        ft.MaxTextWidth = Math.Max(width, Math.Ceiling(ft.MinWidth));
                        var full = ((int)Math.Ceiling(ft.WidthIncludingTrailingWhitespace), (int)Math.Ceiling(ft.Height));
                        Equal(full, (w, h), where);
                        // O desenho usa a altura medida na largura que o texto ocupou.
                        if (full.Item1 < width)
                            Equal(Math.Ceiling(OverlayText.Create(text, font, full.Item1, Brushes.White, false).Height), (double)OverlayText.Measure(text, font, full.Item1, false).Height, "altura na largura ocupada");
                    }
        });

        Test("legenda: sobre um desenho, entre as letras continua a propria tela", () =>
        {
            var (frame, bounds, line) = LookTests.Page(new LinearGradientBrush(Color.FromRgb(0x20, 0x50, 0x90), Color.FromRgb(0xC0, 0x80, 0x50), 0), Brushes.White, 40, 700,
                extra: dc => dc.DrawEllipse(Brushes.Gold, null, new Point(420, 160), 90, 50));
            var at = new RectI(20, 30, bounds.W + 12, bounds.H + 8);
            var behind = Backdrop.Behind(frame, bounds.Inflate(6, 4), line, 0xFFFFFF);
            var caption = new Caption(1, at, "Oi", 40, true, default, 0x203040, White, false) { Behind = behind };
            var style = new CaptionStyle(1);
            var pixels = OverlayWindow.Rasterize(caption, style);
            int open = 0, covered = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i] == LayeredWindow.KeyColor) open++;
                if (!behind.Shows(i)) { covered++; Assert(pixels[i] != LayeredWindow.KeyColor, "onde havia letra o original nao aparece"); }
            }
            Assert(behind.IsDrawing && open * 3 > pixels.Length && covered * 5 > pixels.Length, $"{open} abertos e {covered} cobertos de {pixels.Length}");
            Assert(pixels.Contains(White), "a traducao");

            // Na mistura de quando a legenda chega tambem.
            using var overlay = new OverlayWindow();
            overlay.Cover(new RectI(-30000, -30000, 1200, 200));
            overlay.Render(new[] { caption }, style, animate: true);
            foreach (double progress in new[] { 0.3, 1 })
            {
                overlay.Open(progress);
                for (int i = 0; i < pixels.Length; i += 7)
                    Equal(pixels[i] == LayeredWindow.KeyColor, overlay.PixelAt(at.X + i % at.W, at.Y + i / at.W) == LayeredWindow.KeyColor, $"ponto {i} em {progress}");
            }
        });

        Test("legenda: a troca do original pela traducao e uma mistura que termina inteira", () =>
        {
            using var layer = new LayeredWindow(excludeFromCapture: false);
            layer.SetBounds(new RectI(-30000, -30000, 200, 100));
            var box = new RectI(10, 20, 150, 50);
            int[] from = Enumerable.Repeat(0x204060, box.W * box.H).ToArray(), to = Enumerable.Repeat(0xE0C0A0, box.W * box.H).ToArray();
            foreach (var (amount, expected) in new[] { (0.0, 0x204060), (0.5, 0x808080), (1.0, 0xE0C0A0) })
            {
                layer.CopyMix(from, to, box, amount);
                foreach (var (x, y) in new[] { (0, 0), (149, 49), (70, 20) }) Equal(expected, layer.PixelAt(box.X + x, box.Y + y), $"{amount}, ponto {x},{y}");
                Equal(LayeredWindow.KeyColor, layer.PixelAt(box.X - 1, box.Y), "fora da caixa nada muda");
            }
            layer.CopyMix(new int[box.W * box.H], Enumerable.Repeat(LayeredWindow.KeyColor * 2, box.W * box.H).ToArray(), box, 0.5);
            Equal(0, layer.PixelAt(20, 30), "a mistura nunca da a cor transparente");
            // Uma caixa que passa da borda da tela nao escreve fora dela.
            using var small = new LayeredWindow(excludeFromCapture: false);
            small.SetBounds(new RectI(-30000, -30000, 40, 30));
            var outside = new RectI(-5, -5, 60, 50);
            small.CopyMix(new int[60 * 50], new int[60 * 50], outside, 1);
            small.Copy(new int[60 * 50], outside);
            Equal(0, small.PixelAt(39, 29));
        });

        Test("legenda: quem muda de lugar, some ou volta fica certo na tela", () =>
        {
            using var overlay = new OverlayWindow();
            overlay.Cover(new RectI(-30000, -30000, 400, 200));
            var style = new CaptionStyle(1, MatchColors: false, Dark: true);
            var a = new Caption(1, new RectI(10, 10, 120, 30), "Itens", 16, true, default, 1, 2, false);
            var b = new Caption(2, new RectI(200, 10, 120, 30), "Mapa", 16, true, default, 1, 2, false);
            var expected = OverlayWindow.Rasterize(a, style);
            void Same(RectI at)
            {
                for (int y = 0; y < at.H; y++)
                    for (int x = 0; x < at.W; x++) Equal(expected[y * at.W + x], overlay.PixelAt(at.X + x, at.Y + y), $"ponto {x},{y}");
            }
            overlay.Render(new[] { a, b }, style);
            Same(a.Box);
            var moved = a with { Box = new RectI(14, 90, 120, 30), BlockId = 9 };
            overlay.Render(new[] { moved, b }, style);
            Same(moved.Box);
            Equal(LayeredWindow.KeyColor, overlay.PixelAt(12, 12), "o lugar antigo fica livre");
            overlay.ClearNow();
            Equal(LayeredWindow.KeyColor, overlay.PixelAt(210, 20), "tudo some");
            overlay.Render(new[] { a }, style);
            Same(a.Box);
            overlay.Render(new[] { a }, style with { Dark = false });
            Equal(White, overlay.PixelAt(10, 10), "outro tema redesenha");
        });

        Test("legenda: a previa dos Ajustes tem os tons escolhidos", () =>
        {
            var settings = new AppSettings { TargetLanguage = "pt-BR", Display = DisplayMode.Below, MatchColors = false, CaptionTheme = CaptionTheme.Dark, Accent = AccentColor.Coral };
            var image = CaptionPreview.Draw(500, 150, settings);
            var seen = new int[500 * 150];
            image.CopyPixels(seen, 500 * 4, 0);
            var colors = seen.Select(p => p & 0xFFFFFF).ToHashSet();
            Assert(colors.Contains(White) && colors.Any(c => (c >> 16) < 0x34 && (c & 255) is > 0x18 and < 0x34), "tons das legendas na previa");
        });

        Test("legenda: na previa dos Ajustes a legenda cresce a cada passo do tamanho e continua embaixo do original", () =>
        {
            var line = CaptionPreview.Line(CaptionPreview.Shift(468));
            float before = 0;
            int width = 0;
            for (int step = 0; step <= 22; step++)
            {
                float scale = 0.7f + step * 0.05f;
                var caption = CaptionPreview.Arrange(new RectI(0, 0, 468, 96), line, new AppSettings { TargetLanguage = "pt-BR", Display = DisplayMode.Below, FontScale = scale }).Single();
                Assert(!caption.Replaces && caption.Box.Y >= line.Bounds.Bottom, $"letra {scale:P0}: embaixo do original");
                Assert(caption.FontPx > before && caption.Box.W > width, $"letra {scale:P0}: {caption.FontPx} px, {caption.Box.W} de largura, antes {before} e {width}");
                // Na janela estreita a previa perde 12 px em cima e embaixo.
                Assert(caption.Box.Bottom <= 84, $"letra {scale:P0}: vai ate {caption.Box.Bottom}");
                (before, width) = (caption.FontPx, caption.Box.W);
            }
        });

        Test("legenda: a previa dos Ajustes mostra a legenda com qualquer opcao", () =>
        {
            foreach (int height in new[] { 96, 72 })
                foreach (var mode in Enum.GetValues<DisplayMode>())
                    foreach (var scale in new[] { 0.7f, 1, 1.8f })
                        foreach (bool original in new[] { false, true })
                        {
                            var settings = new AppSettings { TargetLanguage = "pt-BR", Display = mode, FontScale = scale, ShowOriginal = original, MatchColors = false, CaptionTheme = CaptionTheme.Light };
                            var placed = CaptionPreview.Arrange(new RectI(0, 0, 468, height), CaptionPreview.Line(CaptionPreview.Shift(468)), settings).Single();
                            var seen = new int[468 * height];
                            CaptionPreview.Draw(468, height, settings).CopyPixels(seen, 468 * 4, 0);
                            foreach (var (smallest, fixedSize) in new[] { (7, 0), (10, 0), (16, 0), (16, 14), (16, 32), (7, 32) })
                            {
                                (settings.MinFontSize, settings.FixedFontSize) = (smallest, fixedSize);
                                var captions = CaptionPreview.Arrange(new RectI(0, 0, 468, height), CaptionPreview.Line(CaptionPreview.Shift(468)), settings);
                                Assert(captions.Count == 1, $"previa sem legenda: {mode}, letra {scale}, menor {smallest}, fixa {fixedSize}, altura {height}");
                                Whole(captions[0], $"previa {height}, {mode}, letra {scale}, menor {smallest}, fixa {fixedSize}");
                            }
                            // A placa clara: dentro da caixa, quase tudo e quase branco.
                            int pale = Enumerable.Range(0, placed.Box.W * placed.Box.H).Count(i => (seen[(placed.Box.Y + i / placed.Box.W) * 468 + placed.Box.X + i % placed.Box.W] & 0xF0F0F0) >= 0xF0F0F0);
                            Assert(pale > placed.Box.Area / 2, $"{mode}, letra {scale}, original {original}, altura {height}: {pale} claros de {placed.Box.Area}");
                        }
        });
    }
}
