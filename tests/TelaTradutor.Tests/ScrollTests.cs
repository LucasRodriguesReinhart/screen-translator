using System.Diagnostics;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Ler rolando a pagina: perceber a rolagem, ler so o que apareceu, na ordem certa, e nao esperar uma placa de video ocupada.</summary>
public static class ScrollTests
{
    private const int Wide = 960, High = 640, Header = 60, Menu = 160;

    /// <summary>
    /// Uma pagina comprida vista de "top" para baixo, com um cabecalho e um menu que nao rolam. As linhas de texto sao riscos ao acaso, de
    /// 20 pontos de altura a cada 40, sobre fundo liso.
    /// </summary>
    private static PixelBuffer View(int top, int seed = 7)
    {
        var frame = new PixelBuffer(Wide, High);
        Array.Fill(frame.Data, (byte)240);
        void Row(int y, int left, int right, int key)
        {
            var random = new Random(key);
            for (int x = left; x < right; x++) if (random.Next(3) == 0) frame.Data.AsSpan((y * Wide + x) * 4, 3).Clear();
        }
        for (int y = 0; y < High; y++)
        {
            int page = top + y;
            if (y >= Header && page % 40 < 20) Row(y, Menu + 40, Wide - 40, seed * 100_000 + page);
            if (y >= Header && y % 60 is > 20 and < 40) Row(y, 20, Menu - 20, 5_000_000 + y);
            if (y < Header && y is > 20 and < 40) Row(y, 40, 500, 6_000_000 + y);
        }
        return frame;
    }

    private static readonly RectI All = new(0, 0, Wide, High);

    private static OcrLine Line(string text, int x, int y, int w, int h) => new()
    {
        Text = text, Bounds = new RectI(x, y, w, h), Box = RotatedBox.FromRect(new RectI(x, y, w, h)), Confidence = 1, DetectionScore = 1,
    };

    private static ScrollMap Read(PixelBuffer frame)
    {
        var map = new ScrollMap();
        map.See(frame, All);
        map.Paid(All);
        return map;
    }

    public static void Run()
    {
        Test("rolagem: a pagina anda e o cabecalho e o menu ficam; so falta ler o que apareceu", () =>
        {
            var map = Read(View(400));
            Equal(0, map.Owed().Count, "tudo lido");
            Equal(-120, map.Follow(View(520), All), "desceu 120: o texto subiu");
            var owed = map.Owed();
            Assert(owed.Count > 0 && owed.All(b => b.Y >= High - 120 - 20 && b.X >= Menu), "so o fim da pagina: " + string.Join(" ", owed));
            Assert(owed.Max(b => b.Bottom) > High - 30, "ate embaixo: " + string.Join(" ", owed));
            foreach (var band in owed) map.Paid(band);
            Equal(0, map.Owed().Count, "lido");
            Equal(80, map.Follow(View(440), All), "subiu 80");
            owed = map.Owed();
            Assert(owed.Count > 0 && owed.All(b => b.Bottom <= Header + 80 + 20 && b.X >= Menu), "agora o que saiu de baixo do cabecalho: " + string.Join(" ", owed));
        });

        Test("rolagem: o que faltava ler anda junto, e o que ja foi lido nao volta a faltar", () =>
        {
            var map = Read(View(400));
            for (int top = 410; top <= 600; top += 10) Equal(-10, map.Follow(View(top), All), "quadro a quadro");
            var owed = map.Owed();
            Assert(owed.Count > 0 && owed.All(b => b.Y >= High - 200 - 20), "os 200 pontos que apareceram: " + string.Join(" ", owed));
            Assert(owed.Sum(b => b.H) >= 100, "e nao so os ultimos 10: " + string.Join(" ", owed));
            Assert(map.Follow(View(400), All) == 200, "de volta ao comeco");
            Assert(map.Owed().All(b => b.Bottom <= Header + 220), "o que passou por baixo do cabecalho saiu da tela e precisa ser lido: " + string.Join(" ", map.Owed()));
        });

        Test("rolagem: nem outra pagina, nem fala nova, nem tela que escurece parecem rolagem", () =>
        {
            var page = View(400);
            Equal(0, Read(page).Follow(View(400, seed: 8), All), "outra pagina");
            Equal(0, Read(page).Follow(View(400 + High), All), "a pagina seguinte inteira");
            Equal(0, Read(page).Follow(View(400), All), "a mesma tela");
            var dark = View(400);
            for (int i = 0; i < dark.Data.Length; i++) dark.Data[i] /= 2;
            Equal(0, Read(page).Follow(dark, All), "escureceu");
            var speech = View(400);
            View(1000).Crop(new RectI(200, 100, 600, 60)).Data.CopyTo(speech.Data, 0);
            Equal(0, Read(page).Follow(speech, All), "um pedaco mudou");
            Equal(0, Read(page).Follow(new PixelBuffer(Wide, High / 2), All), "outro tamanho");
            // Um papel listrado cabe em qualquer lugar: nao diz para onde andou.
            PixelBuffer Stripes(int from)
            {
                var frame = new PixelBuffer(Wide, High);
                for (int y = 0; y < High; y++) if ((y + from) % 16 < 8) Array.Fill(frame.Data, (byte)200, y * Wide * 4, Wide * 4);
                return frame;
            }
            Equal(0, Read(Stripes(0)).Follow(Stripes(3), All), "papel listrado");
        });

        Test("rolagem: a linha, o balao e o trecho vao junto", () =>
        {
            var balloon = new Balloon(100, 10, .8f, [20, 80, 10, 90, 20, 80]);
            var moved = balloon.Moved(-40);
            Equal(balloon.Span(105, 115), moved.Span(65, 75), "o mesmo balao, mais em cima");
            var line = Line("Good morning", 20, 105, 60, 12);
            (line.Balloon, line.Letter) = (balloon, 11);
            var up = line.Moved(-40, moved);
            Equal((new RectI(20, 65, 60, 12), line.Box.Cy - 40, "Good morning", 11f), (up.Bounds, up.Box.Cy, up.Text, up.Letter), "a linha");
            Assert(up.Balloon == moved, "no balao que andou");
            var block = new TextBlock { Text = line.Text, Confidence = 1, Bounds = line.Bounds, Lines = [line], LineHeight = 12, Balloon = balloon };
            block.Move(-40, [up]);
            Equal((new RectI(20, 65, 60, 12), up), (block.Bounds, block.Lines[0]), "o trecho");
            Assert(block.Balloon == moved, "e o balao dele");
        });

        Test("rolagem: a mesma linha noutra altura, ponto por ponto", () =>
        {
            PixelBuffer before = View(400), now = View(440);
            var place = new RectI(200, 200, 400, 20);
            Assert(ScrollMap.Same(before, now, place, -40), "subiu 40");
            Assert(!ScrollMap.Same(before, now, place, -39), "e nao 39");
            Assert(!ScrollMap.Same(before, now, place, 500), "fora da tela");
            now.Data[((180) * Wide + 300) * 4] ^= 1;
            Assert(!ScrollMap.Same(before, now, new RectI(200, 220, 400, 20), -40), "um ponto de outra cor");
            now.Data[((170) * Wide + 300) * 4 + 3] ^= 1;
            Assert(ScrollMap.Same(before, now, new RectI(200, 205, 400, 10), -40), "o quarto byte nao e cor");
        });

        Test("leitura em levas: o meio da tela primeiro, sem partir um paragrafo, e os menus no fim", () =>
        {
            DetectedBox Box(int x, int y, int w = 400) => new(RotatedBox.FromRect(new RectI(x, y, w, 24)), 1);
            var menu = Enumerable.Range(0, 5).Select(i => Box(20, 100 + i * 60, 120)).ToList();
            var paragraphs = Enumerable.Range(0, 6).SelectMany(p => Enumerable.Range(0, 5).Select(i => Box(400, 80 + p * 200 + i * 30))).ToList();
            var boxes = menu.Concat(paragraphs.AsEnumerable().Reverse()).ToList();
            var area = new RectI(0, 0, 1920, 1300);
            var plan = ReadingPlan.Order(boxes, area, 12);
            Equal(boxes.Count, plan.Sum(p => p.Count), "todas as linhas");
            Equal(boxes.Count, plan.SelectMany(p => p).Distinct().Count(), "cada uma uma vez");
            Assert(plan[0].Count is >= 5 and <= 10 && plan[0].All(b => b.Box.Bounds.X == 400) && plan[0].Min(b => b.Box.Bounds.Y) == 80, "a primeira leva e pequena, e e o comeco do texto");
            Assert(plan.SelectMany(p => p).SkipWhile(b => b.Box.Bounds.X == 400).All(b => b.Box.Bounds.X == 20), "o menu fica para o fim");
            foreach (var paragraph in paragraphs.Chunk(5)) Equal(1, plan.Count(p => paragraph.Any(p.Contains)), "um paragrafo numa leva so");
            var last = paragraphs[^5..];
            Assert(last.All(ReadingPlan.Order(boxes, area, 12, last.Contains)[0].Contains), "o que ja foi lido antes sai na primeira");
            Equal(0, ReadingPlan.Order([], area, 12).Count, "nada a ler");
            Equal(1, ReadingPlan.Order(paragraphs[..5], area, 1).Count, "um paragrafo maior que a leva vai inteiro");
        });

        Test("placa de video ocupada: tem um prazo, perde a vez para o processador e a recupera", () =>
        {
            int[] full = [1, 3, 1000, 1000], half = [1, 3, 500, 1000];
            var pace = new SparePace();
            Assert(pace.Ask(full, 0, out int wait) && wait == Timeout.Infinite, "sem medida do processador, espera a placa");
            pace.Spare(200, full);
            Assert(pace.Ask(full, 0, out wait) && wait == 200, "o prazo e o tempo do processador: " + wait);
            Assert(pace.Ask(half, 0, out wait) && wait == 100, "em proporcao ao tamanho: " + wait);
            pace.Card(40, full);
            Assert(pace.Ask(full, 0, out wait) && wait is > 80 and < 200, "placa rapida: prazo mais curto: " + wait);
            Assert(!pace.Behind, "a placa e a mais rapida");
            pace.Card(3000, full);
            Assert(pace.Behind, "travou: " + pace);
            Assert(pace.Ask(full, 10_000, out wait) && wait == 0, "mede de novo, sem esperar por ela");
            Assert(!pace.Ask(full, 10_000 + SparePace.ProbeMs - 1, out _), "e so de tempos em tempos");
            for (int i = 0; i < 3; i++) pace.Card(40, full);
            Assert(!pace.Behind && pace.Ask(full, 10_001, out wait) && wait > 0, "voltou ao normal: " + pace);
        });

        Test("letras que o leitor sempre troca: reticencias, parentese e nome colado", () =>
        {
            foreach (var (read, right) in new[]
            {
                (".…. so annoying", "... so annoying"), ("Well.…", "Well..."), ("Well…", "Well…"), ("Che's so annoying.)", "(he's so annoying.)"),
                ("Che said so.", "Che said so."), ("Chess (the game)", "Chess (the game)"), ("Chess club)", "Chess club)"),
                ("r/books·há 8 h", "r/books · há 8 h"), ("u/oldreader • 5h", "u/oldreader • 5h"), ("@dailysci·4h", "@dailysci · 4h"), ("Lost Places·890K views", "Lost Places·890K views"),
            }) Equal(right, Tidy.Line(read), read);
        });

        Test("trechos: uma linha curta lida um pouco torta segue sendo da mesma fala", () =>
        {
            var first = Line("もちろん行くよ。でも危ないから、先生には内緒にし", 70, 560, 790, 44);
            var box = new RotatedBox(146, 636, 158, 46, 0.09f);
            Assert(box.Bounds.H > 44 * 1.3, "a caixa reta em volta dela e bem mais alta");
            var second = new OcrLine { Bounds = box.Bounds, Box = box, Text = "ておこう。", Confidence = 0.95f, DetectionScore = 0.9f };
            Equal(1, TextGrouper.Group([first, second]).Count, "uma fala so");
        });

        Test("trechos: a contagem embaixo de uma postagem nao e o fim da frase", () =>
        {
            List<string> Texts(params OcrLine[] lines) => TextGrouper.Group(lines).Select(b => b.Text).ToList();
            var post = Texts(Line("unpopular opinion: the villain was", 200, 100, 420, 26), Line("right the whole time", 200, 134, 250, 26), Line("12", 232, 170, 24, 20));
            Equal("unpopular opinion: the villain was right the whole time|12", string.Join("|", post), "a contagem fica fora");
            Equal(1, Texts(Line("She had not slept since the winter of", 200, 100, 420, 26), Line("1912", 200, 134, 60, 26)).Count, "um ano no fim de um paragrafo fica");
        });
    }
}
