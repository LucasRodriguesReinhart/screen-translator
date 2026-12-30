using System.IO.Compression;
using System.Text;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Reading;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>O que vem antes da tela do Leitor: abrir livros, textos e paginas fotografadas em paragrafos, e a ordem de traduzir.</summary>
internal static class ReadingTests
{
    private static string Shape(Book book) => string.Join(" | ", book.Pieces.Select(p => (p.Kind switch { PieceKind.Title => "#", PieceKind.Break => "~", _ => "" }) + p.Text.Replace("\n", "/")));

    private static string Temp(string name, byte[] content)
    {
        var folder = Directory.CreateTempSubdirectory("tt-leitor-").FullName;
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static string Problem(Action open)
    {
        try { open(); }
        catch (ReadingException ex) { return ex.Message; }
        return "abriu";
    }

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in files)
                using (var writer = new StreamWriter(zip.CreateEntry(name).Open())) writer.Write(text);
        return memory.ToArray();
    }

    private const string Container = "<?xml version=\"1.0\"?><container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"OEBPS/livro.opf\" media-type=\"application/oebps-package+xml\"/></rootfiles></container>";
    private const string Package = """
        <?xml version="1.0"?><package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>The Garden</dc:title></metadata>
        <manifest><item id="c2" href="Text/cap%202.xhtml" media-type="application/xhtml+xml"/><item id="c1" href="Text/cap1.xhtml" media-type="application/xhtml+xml"/><item id="capa" href="capa.jpg" media-type="image/jpeg"/><item id="nota" href="nota.xhtml" media-type="application/xhtml+xml"/></manifest>
        <spine><itemref idref="capa"/><itemref idref="c1"/><itemref idref="nota" linear="no"/><itemref idref="c2"/></spine></package>
        """;

    private static byte[] Garden(params (string, string)[] more) => Zip([("mimetype", "application/epub+zip"), ("META-INF/container.xml", Container), ("OEBPS/livro.opf", Package),
        ("OEBPS/Text/cap1.xhtml", "<html><head><title>x</title><style>p > a { color: red }</style></head><body><h1>Chapter 1</h1><p>It was <i>late</i>.</p><hr/><p>Rain&nbsp;fell &amp; fell.</p></body></html>"),
        ("OEBPS/Text/cap 2.xhtml", "<html><body><h2>Two</h2><p>The end.</p></body></html>"), ("OEBPS/nota.xhtml", "<p>note</p>"), .. more]);

    public static void Run()
    {
        Test("leitor: texto com a margem quebrada volta a ser paragrafo", () =>
        {
            var book = Book.FromText("""
                It is a truth universally acknowledged, that a single man in possession
                of a good fortune, must be in want of a wife.

                However little known the feelings or views of such a man may be on his
                first entering a neighbourhood, this truth is so well fixed in the minds
                of the surrounding families, that he is considered as the rightful prop-
                erty of some one or other of their daughters.
                """);
            Equal(2, book.Pieces.Count, Shape(book));
            Equal("It is a truth universally acknowledged, that a single man in possession of a good fortune, must be in want of a wife.", book.Pieces[0].Text);
            Assert(book.Pieces[1].Text.Contains("the rightful property of some one"), "palavra partida no fim da linha: " + book.Pieces[1].Text);
            Equal("It is a truth universally acknowledged, that a single…", book.Title, "nome do texto colado");
        });

        Test("leitor: cada linha e um paragrafo, verso continua verso e o recuo abre paragrafo", () =>
        {
            Equal("He looked at the door and waited for a long time. | \"Who is there?\" | Nobody answered him, and the wind went on.",
                Shape(Book.FromText("He looked at the door and waited for a long time.\n\"Who is there?\"\nNobody answered him, and the wind went on.")));
            Equal("Tyger Tyger, burning bright,/In the forests of the night; | What immortal hand or eye,/Could frame thy fearful symmetry?",
                Shape(Book.FromText("Tyger Tyger, burning bright,\nIn the forests of the night;\n\nWhat immortal hand or eye,\nCould frame thy fearful symmetry?")));
            Equal(2, Book.FromText("    The first paragraph of this very old book goes on until the margin\nand then it stops here, in the middle of everything that we know about\n    The second one begins with an indent and also goes on to the margin\nand stops.").Pieces.Count);
            Equal("吾輩は猫である。 | 名前はまだ無い。", Shape(Book.FromText("吾輩は猫である。\r\n名前はまだ無い。")));
        });

        Test("leitor: titulos, pausas e o que o Gutenberg poe em volta do livro", () =>
        {
            Equal("#CHAPTER I | #The door | It began. | ~ | It went on. | #第三章 猫 | 終わり。 | #IV | Last.",
                Shape(Book.FromText("The Project Gutenberg eBook\n\n*** START OF THE PROJECT GUTENBERG EBOOK CATS ***\n\nCHAPTER I\n\nThe door\n\nIt began.\n\n* * *\n\nIt went on.\n\n***\n\n第三章 猫\n\n終わり。\n\nIV\n\nLast.\n\n*** END OF THE PROJECT GUTENBERG EBOOK CATS ***\n\nLicence text.")));
            foreach (var title in new[] { "Chapter One", "Capítulo 3", "PART TWO", "Prologue", "THE LAST WOLF", "12", "제1장", "Глава 2" }) Assert(Book.LooksLikeTitle(title), title);
            foreach (var plain in new[] { "Part of the reason was fear", "He left.", "NO!", "Act now and save", "Introduction to the history of the old world was his favourite", "猫" })
                Assert(!Book.LooksLikeTitle(plain), plain);
        });

        Test("leitor: um paragrafo enorme e partido entre frases, sem perder nada", () =>
        {
            var long1 = string.Join(' ', Enumerable.Range(0, 120).Select(i => $"Sentence number {i} is here to be read."));
            var book = Book.FromText(long1);
            Assert(book.Pieces.Count > 3 && book.Pieces.All(p => p.Text.Length < 1200), book.Pieces.Count + " pedacos");
            Equal(long1, string.Join(' ', book.Pieces.Select(p => p.Text)));
        });

        Test("leitor: pagina da web, mesmo com marca errada", () =>
        {
            var (pieces, title) = Markup.Read("""
                <!DOCTYPE html><html><head><title>My &amp; story</title><script>if (a < b) document.write("<p>no</p>")</script></head>
                <body><nav><ul><li>Menu</li></ul></nav><h1 title="a > b">Hello <br/> world</h1><p>First <b>bold</b>
                line<p>Second one<br>new verse<br><br>third<div>5 < 6 and <ruby>漢<rt>かん</rt></ruby>字</div><!-- <p>nada</p> --><p></p>&#8220;Yes&#8221;
                """);
            Equal("My & story", title);
            Equal("Hello/world|First bold line|Second one/new verse|third|5 < 6 and 漢字|“Yes”", string.Join('|', pieces.Select(p => p.Text.Replace('\n', '/'))));
            Equal(PieceKind.Title, pieces[0].Kind);
            string First(string html) => Markup.Read(html).Pieces is [var piece, ..] ? piece.Text : "";
            Equal("|texto|a <", $"{First("<p")}|{First("<a href='x>texto")}|{First("a <")}", "marcas cortadas no fim e aspas sem par");
        });

        Test("leitor: livro EPUB na ordem do indice", () =>
        {
            var path = Temp("jardim.epub", Garden());
            var book = Book.Open(path);
            Equal("The Garden", book.Title);
            Equal("#Chapter 1 | It was late. | ~ | Rain fell & fell. | #Two | The end.", Shape(book));
            Assert(Problem(() => Book.Open(Temp("a.epub", Garden(("META-INF/encryption.xml", "<encryption><CipherReference URI=\"OEBPS/Text/cap1.xhtml\"/></encryption>"))))).Contains("proteção contra cópia"), "com protecao");
            Equal("The Garden", Book.Open(Temp("a.epub", Garden(("META-INF/encryption.xml", "<encryption><CipherReference URI=\"OEBPS/fontes/a.otf\"/></encryption>")))).Title, "so a letra e cifrada: abre");
            Equal("O arquivo está danificado ou incompleto.", Problem(() => Book.Open(Temp("a.epub", [1, 2, 3, 4]))));
            Equal("O arquivo está danificado ou incompleto.", Problem(() => Book.Open(Temp("a.epub", Zip(("nada.txt", "x"))))));
        });

        Test("leitor: o que nao abre diz por que", () =>
        {
            Assert(Problem(() => Book.Open(Temp("a.pdf", "%PDF"u8.ToArray()))).Contains("ligue a tradução da tela"), "PDF");
            Assert(Problem(() => Book.Open(Temp("a.exe", [0x4D, 0x5A, 0, 0, 3, 0]))).Contains("não é um texto"), "programa");
            Equal("O arquivo não está mais no lugar de antes.", Problem(() => Book.Open(Path.Combine(Path.GetTempPath(), "nao-existe-tt", "a.txt"))));
            Equal("Não há texto para ler aqui.", Problem(() => Book.FromText(" \n 12 \n --- ")));
        });

        Test("leitor: textos antigos com letra de outra lingua", () =>
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            foreach (var (page, text) in new[]
            {
                (65001, "Ação à mão, 猫"), (1252, "Le garçon était déjà là, près de la fenêtre."), (932, "吾輩は猫である。名前はまだ無い。どこで生れたかとんと見当がつかぬ。"),
                (949, "옛날 옛적에 호랑이가 살았습니다. 그는 배가 고팠다."), (936, "从前有一座山，山上有一座庙，庙里有一个老和尚。"), (1251, "Все счастливые семьи похожи друг на друга."), (1200, "plain UTF-16"),
            })
            {
                var encoding = Encoding.GetEncoding(page);
                Equal(text, TextEncoding.Decode([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]), "pagina de codigo " + page);
            }
        });

        Test("leitor: foto de pagina com titulo e duas colunas sai na ordem de ler", () =>
        {
            OcrLine Line(int x, int y, int w, int h, string text) => new() { Bounds = new RectI(x, y, w, h), Box = RotatedBox.FromRect(new RectI(x, y, w, h)), Text = text, Confidence = .95f, DetectionScore = .9f };
            var book = PageText.Read(
            [
                Line(100, 40, 800, 60, "The Old Lighthouse"),
                Line(80, 160, 400, 28, "The keeper climbed the stairs every"), Line(80, 196, 400, 28, "night with a lamp in his hand."),
                Line(80, 280, 400, 28, "One night the lamp went out and the"), Line(80, 316, 400, 28, "whole coast was dark until the"),
                Line(540, 160, 400, 28, "morning came over the water and the"), Line(540, 196, 400, 28, "ships went home."),
                Line(540, 280, 400, 28, "Nobody ever told him about it."), Line(500, 900, 30, 24, "17"),
            ], "foto");
            Equal("#The Old Lighthouse | The keeper climbed the stairs every night with a lamp in his hand. | One night the lamp went out and the whole coast was dark until the morning came over the water and the ships went home. | Nobody ever told him about it.", Shape(book));
            Equal("Não encontrei texto nesta imagem.", Problem(() => PageText.Read([], "foto")));
            // Titulo sem letra que desce: a linha sai da altura do texto, mas as letras sao mais largas.
            Equal("#Down the Rabbit-Hole | There was nothing so very remarkable in that; nor did Alice think it so very much out of the way.", Shape(PageText.Read(
            [
                Line(120, 90, 480, 43, "Down the Rabbit-Hole"), Line(160, 230, 640, 42, "There was nothing so very remarkable in that;"), Line(110, 282, 700, 42, "nor did Alice think it so very much out of the way."),
            ], "foto")));
        });

        Test("leitor: traduz primeiro o que esta na tela, depois adiante, e para", () =>
        {
            var pieces = Enumerable.Range(0, 400).Select(i => new Piece(i == 52 ? "" : $"Paragraph {i} " + new string('x', 180), i == 52 ? PieceKind.Break : PieceKind.Body)).ToList();
            var asked = new List<string>();
            using var feed = new ReadingFeed(pieces, (texts, _) => { asked.AddRange(texts.Select(t => t.Split(' ')[1])); return Task.FromResult<IReadOnlyList<string>>(texts.Select(t => "PT " + t).ToList()); });
            var arrived = new List<int>();
            feed.Arrived += arrived.AddRange;
            feed.Look(50, 54);
            Equal("50,51,53,54,55", string.Join(',', asked.Take(5)), "a comecar pela primeira linha a vista");
            Equal(null, feed[52], "a pausa nao vai ao tradutor");
            Assert(feed[50]!.StartsWith("PT Paragraph 50") && feed[80] != null && feed[45] != null && feed[120] == null && feed[20] == null, $"adiante e um pouco atras: {arrived.Min()} a {arrived.Max()}");
            int before = asked.Count;
            feed.Look(51, 55);
            Assert(asked.Count - before <= 2, "andar uma linha pede so o que falta");
        });

        Test("leitor: falha do tradutor avisa e a proxima olhada tenta de novo", () =>
        {
            int calls = 0;
            using var feed = new ReadingFeed([new Piece("One"), new Piece("Two")], (texts, _) => ++calls == 1 ? throw new InvalidOperationException("sem rede") : Task.FromResult<IReadOnlyList<string>>(texts.Select(t => t == "Two" ? " " : "Um").ToList()));
            Exception? failed = null;
            feed.Failed += ex => failed = ex;
            feed.Look(0, 1);
            Equal("sem rede", failed?.Message);
            feed.Look(0, 1);
            Equal("Um|Two", $"{feed[0]}|{feed[1]}", "resposta vazia: fica o original");
        });

        Test("leitor: continuar lendo guarda onde parou, sem repetir, e esquece", () =>
        {
            var path = Path.Combine(Directory.CreateTempSubdirectory("tt-leitor-").FullName, "leituras.json");
            var shelf = new Shelf(path);
            for (int i = 0; i < 10; i++) shelf.Keep(new ShelfItem($@"C:\livros\{i}.epub", "Livro " + i, i, 101));
            shelf.Keep(new ShelfItem(@"c:\LIVROS\5.epub", "Livro 5", 50, 101) { Language = "ja" });
            var again = new Shelf(path);
            Equal(Shelf.Limit, again.Items.Count);
            Equal("Livro 5 50% ja", $"{again.Items[0].Title} {again.Items[0].Percent}% {again.Items[0].Language}");
            Equal(1, again.Items.Count(i => i.Title == "Livro 5"));
            foreach (var item in again.Items.ToList()) again.Remove(item.Path);
            Assert(!File.Exists(path), "sem livros, sem arquivo");
            File.WriteAllText(path, "[{\"Path\":null}, null, 3");
            Equal(0, new Shelf(path).Items.Count, "arquivo estragado");
        });
    }
}
