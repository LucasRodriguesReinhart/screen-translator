using System.Text.Json;
using TelaTradutor.App;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Servico que responde sempre com o mesmo erro HTTP; nada sai para a internet.</summary>
public sealed class Refusing(System.Net.HttpStatusCode status) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(status));
}

public sealed class FakeProvider : ITranslationProvider
{
    public readonly List<string[]> Batches = new();
    public int DelayMs;
    public int FailFirst;
    public int EmptyFirst;
    public string Name => "Falso";
    public int MaxItems => 10;
    public int MaxChars => 1000;

    public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
    {
        lock (Batches) Batches.Add(texts.ToArray());
        if (DelayMs > 0) await Task.Delay(DelayMs, ct);
        if (FailFirst > 0) { FailFirst--; throw new TranslationException("falha simulada"); }
        if (EmptyFirst > 0) { EmptyFirst--; return texts.Select(_ => new TranslationResult("", "")).ToList(); }
        return texts.Select(t => new TranslationResult("pt:" + t, "xx")).ToList();
    }
}

public static class UnitTests
{
    private static OcrLine Line(string text, int x, int y, int w, int h, float confidence = 0.95f, bool vertical = false) => new()
    {
        Text = text, Bounds = new RectI(x, y, w, h), Box = RotatedBox.FromRect(new RectI(x, y, w, h)),
        Confidence = confidence, DetectionScore = 0.9f, Vertical = vertical,
    };

    private static TextBlock Block(string text, RectI r, string? translation = null, int lineHeight = 0) => new()
    {
        Bounds = r, Text = text, Lines = new(), Confidence = 0.95f, LineHeight = lineHeight == 0 ? r.H : lineHeight,
        Translation = translation, State = translation == null ? BlockState.Recognized : BlockState.Translated,
    };

    private static readonly ITextMeasurer Measurer = new WpfTextMeasurer("pt-BR");

    private static void NoOverlap(LayoutResult layout)
    {
        var c = layout.Captions;
        for (int i = 0; i < c.Count; i++)
            for (int j = i + 1; j < c.Count; j++)
                Assert(!c[i].Box.Intersects(c[j].Box), $"legendas sobrepostas: {c[i].Box} e {c[j].Box}");
    }

    public static void Run()
    {
        Test("geometria: intersecao, uniao e IoU", () =>
        {
            var a = new RectI(0, 0, 10, 10);
            var b = new RectI(5, 0, 10, 10);
            Equal(new RectI(5, 0, 5, 10), a.Intersect(b));
            Equal(new RectI(0, 0, 15, 10), a.Union(b));
            Assert(Math.Abs(a.IoU(b) - 50.0 / 150) < 1e-9, "IoU");
        });

        Test("detector: mapa de probabilidade vira uma caixa expandida", () =>
        {
            var map = new float[200 * 100];
            for (int y = 40; y < 52; y++)
                for (int x = 30; x < 130; x++) map[y * 200 + x] = 0.9f;
            var boxes = DbPostProcessor.Extract(map, 200, 100, 0.2f, 0.45f, 1.4f);
            Equal(1, boxes.Count, "caixas");
            var r = boxes[0].Box.Bounds;
            Assert(r.Contains(new RectI(30, 40, 100, 12)) && r.W < 130 && r.H < 36, "caixa " + r);
            Equal(0f, boxes[0].Box.Angle, "angulo");
        });

        Test("detector: ruido fraco e ignorado", () =>
        {
            var map = new float[64 * 64];
            for (int i = 0; i < map.Length; i += 7) map[i] = 0.1f;
            Equal(0, DbPostProcessor.Extract(map, 64, 64, 0.2f, 0.45f, 1.4f).Count);
        });

        Test("dicionario: valores YAML com aspas", () =>
        {
            Equal("'", CharDictionary.Unquote("''''"));
            Equal("\"", CharDictionary.Unquote("'\"'"));
            Equal("\u3000", CharDictionary.Unquote("\"\\u3000\""));
            Equal("a", CharDictionary.Unquote("a"));
        });

        Test("arabe: ordem logica preservando numeros", () =>
        {
            Equal("مرحبا", TextRecognizer.ArabicOrder("ابحرم"));
            Assert(TextRecognizer.ArabicOrder("123 بحرم").EndsWith("123"), "numero deve ficar na ordem");
            Equal("Hello", TextRecognizer.ArabicOrder("Hello"));
        });

        Test("agrupamento: paragrafo japones vira um bloco sem espacos", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("今日はとてもいい天気なので、", 100, 100, 320, 24),
                Line("公園へ散歩に行きました。", 100, 130, 280, 24),
            });
            Equal(1, blocks.Count, "blocos");
            Equal("今日はとてもいい天気なので、公園へ散歩に行きました。", blocks[0].Text);
        });

        Test("agrupamento: itens de menu curtos nao se juntam", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("New game", 100, 100, 90, 20), Line("Continue", 100, 124, 88, 20), Line("Options", 100, 148, 80, 20),
            });
            Equal(3, blocks.Count, "blocos");
        });

        Test("agrupamento: pedacos da mesma linha se unem; colunas distantes nao", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("Press any", 100, 100, 90, 20), Line("key", 196, 100, 30, 20), Line("Exit", 600, 100, 40, 20),
            });
            Equal(2, blocks.Count, "blocos");
            Assert(blocks.Any(b => b.Text == "Press any key"), "uniao dos pedacos");
        });

        Test("agrupamento: colunas verticais na ordem direita-esquerda", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("名前はまだ無い", 100, 60, 30, 200, vertical: true),
                Line("吾輩は猫である", 142, 60, 30, 200, vertical: true),
            });
            Equal(1, blocks.Count, "blocos");
            Equal("吾輩は猫である名前はまだ無い", blocks[0].Text);
        });

        Test("agrupamento: frases encerradas e quebras intencionais ficam separadas", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("The quick brown fox jumps over the lazy dog.", 100, 100, 344, 17),
                Line("Press any key to continue your adventure", 100, 121, 330, 17),
                Line("Settings were saved", 100, 142, 160, 17),
                Line("Another independent notice here", 100, 163, 250, 17),
            });
            Assert(blocks.Count >= 3, "blocos " + blocks.Count);
        });

        Test("agrupamento: frase quebrada em duas linhas continua junta", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("This update improves the overall stability of the", 100, 100, 380, 18),
                Line("application and fixes several known problems.", 100, 122, 350, 18),
            });
            Equal(1, blocks.Count, "blocos");
        });

        Test("agrupamento: fala de dialogo em linhas curtas vira uma frase", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("明日は", 100, 100, 72, 24),
                Line("雨が降るから", 100, 128, 144, 24),
                Line("傘を持ってね。", 100, 156, 168, 24),
            });
            Equal(1, blocks.Count, "blocos");
            Equal("明日は雨が降るから傘を持ってね。", blocks[0].Text);
        });

        Test("agrupamento: menu japones sem pontuacao continua separado", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("ニューゲーム", 100, 100, 144, 24), Line("コンティニュー", 100, 130, 168, 24), Line("オプション", 100, 160, 120, 24),
            });
            Equal(3, blocks.Count, "blocos");
        });

        Test("agrupamento: frase em ingles quebrada no meio continua junta", () =>
        {
            var blocks = TextGrouper.Group(new[]
            {
                Line("Press the button", 100, 100, 130, 18), Line("to open the door.", 100, 122, 140, 18),
            });
            Equal(1, blocks.Count, "blocos");
            Equal("Press the button to open the door.", blocks[0].Text);
        });

        Test("agrupamento: a frase que para no meio segue na linha de baixo, mesmo lida com maiuscula", () =>
        {
            OcrLine Row(string text, int y, int w, float letter)
            {
                var line = Line(text, 65, y, w, 48);
                line.Letter = letter;
                return line;
            }
            string Texts(params OcrLine[] lines) => string.Join('|', TextGrouper.Group(lines).Select(b => b.Text));
            Equal("other side of the ocean, and asked her to Come back.", Texts(Row("other side of the ocean, and asked her to", 1322, 862, 38), Row("Come back.", 1386, 227, 46)));
            Equal("The lighthouse keeper|Every evening the ships went home.", Texts(Row("The lighthouse keeper", 1322, 862, 46), Row("Every evening the ships went home.", 1386, 700, 38)), "um titulo e o texto dele");
        });

        Test("kana: leitura em romaji", () =>
        {
            Equal("kimi", Kana.Romaji("キミ"));
            Equal("toukyou", Kana.Romaji("とうきょう"));
            Equal("chotto", Kana.Romaji("ちょっと"));
            Equal("shashin", Kana.Romaji("しゃしん"));
            Equal("koohii", Kana.Romaji("コーヒー"));
            Equal("fan", Kana.Romaji("ファン"));
            Equal("gi", Kana.ReadSymbol('ぎ'));
            Equal("(tsu)", Kana.ReadSymbol('っ'));
            Equal("(ya)", Kana.ReadSymbol('ゃ'));
            Equal("(longo)", Kana.ReadSymbol('ー'));
            Equal("wo", Kana.ReadSymbol('を'));
        });

        Test("kana: kanji parecido com katakana so e trocado entre katakana", () =>
        {
            Equal("キミ", Kana.FixKatakanaLookalikes("キ三"));
            Equal("カード", Kana.FixKatakanaLookalikes("力ード"));
            Equal("三月", Kana.FixKatakanaLookalikes("三月"));
            Equal("力を", Kana.FixKatakanaLookalikes("力を"));
            // Um nome inteiro de letras iguais a kanji: nenhuma palavra se escreve assim.
            Equal("ミカ", Kana.FixKatakanaLookalikes("三力"));
            Equal("チエ", Kana.FixKatakanaLookalikes("千工"));
            // Palavra curta: o leitor escolhe entre desenhos iguais, e so onde ha katakana ou um kanji parecido.
            foreach (var word in new[] { "ミカ", "三力", "ヒO", "エ川", "ミミ", "メニュー", "三三" }) Assert(Kana.Short(word), word);
            foreach (var word in new[] { "TO", "OUT", "ミ", "一ト", "武器", "三人", "うん", "三三三三三", "アイテムメニュー" }) Assert(!Kana.Short(word), word);
            Equal("ヒロ", string.Concat("ヒO".Select(Kana.Shape)));
            foreach (var word in new[] { "三千", "二口", "八才", "一力", "人力", "力" }) Equal(word, Kana.FixKatakanaLookalikes(word));
            Equal('っ', Kana.ToSmall('つ'));
            Equal('ゃ', Kana.ToSmall('や'));
            Equal('か', Kana.ToSmall('か') == 'ゕ' ? 'か' : 'か');
        });

        Test("grade: casas viram trechos de leitura, sem unir vizinhos", () =>
        {
            OcrLine Cell(string t, int x, int y) => new()
            {
                Text = t, Bounds = new RectI(x, y, 44, 44), Box = RotatedBox.FromRect(new RectI(x, y, 44, 44)),
                Confidence = 0.9f, DetectionScore = 1, GridCell = true,
            };
            var blocks = TextGrouper.Group(new[] { Cell("あ", 100, 100), Cell("い", 150, 100), Cell("か", 100, 146) });
            Equal(3, blocks.Count, "blocos");
            Assert(blocks.All(b => b.ReadingOnly), "todas sao leitura");
            Equal("a", TextFilters.Reading("あ"));
            var icon = TextGrouper.Group(new[] { new OcrLine { Text = "つ", Bounds = new RectI(900, 10, 40, 36), Box = RotatedBox.FromRect(new RectI(900, 10, 40, 36)), Confidence = 0.87f, DetectionScore = 1 } }).Single();
            Assert(icon.ReadingOnly && TextFilters.RejectReason(icon, 0.55f) != null, "icone lido como letra deve ser recusado");
        });

        Test("grade: tabela de kana corrige ご lido como で, sem tocar no resto", () =>
        {
            // Bloco da direita da tela de nome: linhas = consoante, colunas = vogal.
            string[] rows = { "がぎぐげで", "ざじすぜぞ", "だぢづでど", "ばびぶべぼ", "ぱぴぷぺぽ" };
            var texts = new List<string>();
            var positions = new List<(int, int)>();
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < 5; c++) { texts.Add(rows[r][c].ToString()); positions.Add((c, r)); }
            var array = texts.ToArray();
            KanaGrid.TableCorrection(array, positions.ToArray(), new double[] { 576, 630, 686, 741, 796 });
            Equal("ご", array[4], "ご");
            Equal("ず", array[7], "ず");
            Equal(23, array.Zip(texts).Count(p => p.First == p.Second), "as outras 23 continuam iguais");

            // Linha mista (っゃゅょゎ): sem maioria clara, nada muda.
            var mixed = new[] { "っ", "ゃ", "ゅ", "ょ", "ゎ", "ま", "み", "む", "め", "も" };
            var mixedPos = Enumerable.Range(0, 10).Select(i => (i % 5, i / 5)).ToArray();
            var copy = (string[])mixed.Clone();
            KanaGrid.TableCorrection(copy, mixedPos, new double[] { 576, 630, 686, 741, 796 });
            Assert(copy.SequenceEqual(mixed), "trocou letra sem evidencia: " + string.Join("", copy));
        });

        Test("grade: texto vertical comum nao e picado em letras", () =>
        {
            OcrLine Column(string t, int x) => new()
            {
                Text = t, Bounds = new RectI(x, 100, 30, 30 * t.Length), Box = RotatedBox.FromRect(new RectI(x, 100, 30, 30 * t.Length)),
                Confidence = 0.95f, DetectionScore = 1, Vertical = true,
            };
            var lines = new[] { Column("きのうはあめでした", 400), Column("そとにでたくない", 360), Column("ほんをよんでいた", 320), Column("ねこがねている", 280) };
            Assert(lines.Average(l => Kana.TableLikeness(l.Text)) < 0.55, "frases reais parecem tabela");
            Assert(Kana.TableLikeness("あかさたなはまやら") > 0.9 && Kana.TableLikeness("かきくけこ") > 0.9, "tabela");
            var result = KanaGrid.Split(new PixelBuffer(800, 600), lines, null!, Array.Empty<bool>());
            Equal(4, result.Count, "linhas");
            Assert(result.All(l => !l.GridCell), "nada vira casa");
        });

        Test("grade: selo de leitura dentro da casa, letra a vista", () =>
        {
            var cells = new List<TextBlock>();
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 5; c++)
                {
                    var b = Block("か", new RectI(300 + c * 55, 300 + r * 45, 44, 44), "ka");
                    b.ReadingOnly = true;
                    cells.Add(b);
                }
            var layout = LayoutEngine.Arrange(new RectI(0, 0, 1920, 1080), cells, Measurer, new LayoutOptions());
            Equal(20, layout.Captions.Count, "selos");
            NoOverlap(layout);
            foreach (var c in layout.Captions)
            {
                Assert(c.Badge && c.Source.Contains(c.Box), "selo fora da casa: " + c.Box);
                Assert(c.Box.Area < c.Source.Area / 2, "selo grande demais: " + c.Box);
            }
        });

        Test("texto limpo antes de traduzir", () =>
        {
            Equal("HP 120/300", TextFilters.CleanForTranslation("ＨＰ １２０／３００"));
            Equal("カナ", TextFilters.CleanForTranslation("ｶﾅ"));
            Equal("今日はいい天気", TextFilters.CleanForTranslation("今日は いい天気"));
            Equal("Hello world", TextFilters.CleanForTranslation("Hello world"));
            Equal("づぶぷ", TextFilters.CleanForTranslation("『づぶぷ"));
            Equal("「こんにちは」", TextFilters.CleanForTranslation("「こんにちは」"));
            Equal("こんにちは", TextFilters.CleanForTranslation("こんにちは」"));
            Equal("(tsu)", TextFilters.CleanForTranslation("(tsu)"));
            Equal("“I would have waited.\"", TextFilters.CleanForTranslation("“I would have waited.\""), "a aspa que abriu a fala fica");
            Equal("“And then he left.", TextFilters.CleanForTranslation("“And then he left."));
            Equal("こんにちは", TextFilters.CleanForTranslation("“こんにちは"));
            Equal("Settings were saved.", TextFilters.ForTranslation("Settings were saved."));
        });

        Test("maiusculas de jogo vao em caixa de frase", () =>
        {
            Equal("Game over", TextFilters.ForTranslation("GAME OVER"));
            Equal("NPC", TextFilters.ForTranslation("NPC"));
            Equal("It wasn't me. I swear I'm innocent!", TextFilters.ForTranslation("IT WASN'T ME. I SWEAR I'M INNOCENT!"), "cada frase comeca com maiuscula");
            Equal("Press E", TextFilters.ForTranslation("Press E"));
        });

        Test("filtros: motivos de rejeicao explicitos, CJK isolado marcado como incerto", () =>
        {
            Assert(TextFilters.RejectReason(Block("12:45 / 100%", new(0, 0, 90, 20)), 0.5f) != null, "numeros");
            Assert(TextFilters.RejectReason(Block("https://exemplo.com/a", new(0, 0, 90, 20)), 0.5f) != null, "url");
            foreach (var line in new[] { "Nora Bell @norabell 2h", "Daily Science @dailysci · 4h", "Theo @theo _draws 6h", "u/ana · 3 h", "Mira Lee @mira.reads", "Daily Science@dailysci·4h" }) Assert(TextFilters.RejectReason(Block(line, new(0, 0, 300, 20)), 0.5f) != null, line);
            foreach (var text in new[] { "and/or", "Thanks @ana", "I love this @ana", "w/ milk and sugar" }) Assert(TextFilters.RejectReason(Block(text, new(0, 0, 300, 20)), 0.5f) == null, text);
            Assert(TextFilters.RejectReason(Block("出", new(0, 0, 20, 20)), 0.5f) == null, "kanji unico e traduzivel");
            foreach (var time in new[] { "200m", "3:47 A.M.", "3:47 A.M,", "11 pm", "7.30pm" }) Equal("Número ou medida", TextFilters.RejectReason(Block(time, new(0, 0, 40, 20)), 0.5f), time);
            foreach (var text in new[] { "I am", "3:47 A.M. again", "2 AM club" }) Assert(TextFilters.RejectReason(Block(text, new(0, 0, 300, 20)), 0.5f) == null, text);
            Assert(TextFilters.IsUncertain(Block("出", new(0, 0, 20, 20))), "kanji unico e incerto");
            var weak = Block("abc", new(0, 0, 20, 20));
            weak.Confidence = 0.3f;
            Assert(TextFilters.RejectReason(weak, 0.5f) != null, "baixa confianca");
        });

        Test("layout: 80 textos densos, sem sobreposicao e sem perda silenciosa", () =>
        {
            var screen = new RectI(0, 0, 1920, 1080);
            var blocks = new List<TextBlock>();
            for (int row = 0; row < 20; row++)
                for (int col = 0; col < 4; col++)
                    blocks.Add(Block("Sample source text", new RectI(40 + col * 470, 20 + row * 26, 200, 20),
                        "Texto traduzido de exemplo bem mais comprido"));
            var layout = LayoutEngine.Arrange(screen, blocks, Measurer, new LayoutOptions());
            Equal(80, layout.Captions.Count + layout.NotShown.Count, "todo texto tem destino");
            Assert(layout.Captions.Count >= 76, $"exibidas {layout.Captions.Count}/80");
            NoOverlap(layout);
            Assert(layout.Captions.All(c => screen.Contains(c.Box)), "legenda fora da tela");
            Assert(layout.Captions.All(c => c.Box.Inflate(2, 40).Intersects(c.Source)), "legenda longe do original");
        });

        Test("layout: grade apertada de textos curtos com traducoes longas", () =>
        {
            var blocks = new List<TextBlock>();
            for (int row = 0; row < 6; row++)
                for (int col = 0; col < 5; col++)
                    blocks.Add(Block("看板", new RectI(300 + col * 120, 200 + row * 40, 60, 16), "Letreiro da loja"));
            var layout = LayoutEngine.Arrange(new RectI(0, 0, 1920, 1080), blocks, Measurer, new LayoutOptions());
            Equal(30, layout.Captions.Count, "exibidas");
            NoOverlap(layout);
            Assert(layout.Captions.All(c => c.Box.Inflate(4, 4).Intersects(c.Source)), "legenda solta do original");
        });

        Test("layout: ruido de baixa confianca nao bloqueia legenda, numero sim", () =>
        {
            var screen = new RectI(0, 0, 400, 120);
            var target = Block("看板", new RectI(10, 10, 40, 20), "Letreiro da loja inteira");
            TextBlock Noise(string reason) { var n = Block("x#", new RectI(0, 0, 400, 120)); n.State = BlockState.Rejected; n.Reason = reason; return n; }
            var withNoise = LayoutEngine.Arrange(screen, new[] { target, Noise("Leitura pouco confiável (30%)") }, Measurer, new LayoutOptions());
            Assert(withNoise.Captions.Count == 1, "ruido nao deveria bloquear");
            Equal(0, withNoise.NotShown.Count, "sem espaco");
        });

        Test("layout automatico: com espaco livre, fica logo abaixo e nao cobre o original", () =>
        {
            var source = new RectI(200, 200, 220, 30);
            var layout = LayoutEngine.Arrange(new RectI(0, 0, 1920, 1080),
                new[] { Block("今日はいい天気ですね", source, "Hoje o tempo está bom, não é?") }, Measurer, new LayoutOptions { Mode = DisplayMode.Auto });
            var c = layout.Captions.Single();
            Assert(!c.Replaces && c.Box.Y >= source.Bottom && c.Box.Y <= source.Bottom + 4, "posicao " + c.Box);
        });

        Test("layout automatico: sem espaco abaixo, substitui no lugar", () =>
        {
            var blocks = new[]
            {
                Block("first line of text", new RectI(100, 100, 200, 22), "primeira linha"),
                Block("second line of text", new RectI(100, 124, 200, 22), "segunda linha"),
            };
            var layout = LayoutEngine.Arrange(new RectI(0, 0, 800, 600), blocks, Measurer, new LayoutOptions { Mode = DisplayMode.Auto });
            var first = layout.Captions.Single(c => c.BlockId == blocks[0].Id);
            Assert(first.Replaces || first.Box.Bottom <= 100, "nao pode cobrir a linha de baixo: " + first.Box);
            NoOverlap(layout);
        });

        Test("layout: modos substituir e abaixo; escala 125% e 150% mantem associacao", () =>
        {
            foreach (var scale in new[] { 1.0, 1.25, 1.5 })
            {
                var source = new RectI((int)(300 * scale), (int)(200 * scale), (int)(180 * scale), (int)(24 * scale));
                var block = Block("Settings saved", source, "Configurações salvas");
                var screen = new RectI(0, 0, 1920, 1080);
                var replace = LayoutEngine.Arrange(screen, new[] { block }, Measurer, new LayoutOptions { Mode = DisplayMode.Replace, DpiScale = scale }).Captions.Single();
                Assert(replace.Replaces && replace.Box.CoveredBy(source.Inflate(40, 20)) > 0.6, $"substituir {scale}: {replace.Box}");
                var below = LayoutEngine.Arrange(screen, new[] { block }, Measurer, new LayoutOptions { Mode = DisplayMode.Below, DpiScale = scale }).Captions.Single();
                Assert(!below.Replaces && below.Box.Y >= source.Bottom, $"abaixo {scale}: {below.Box}");
                Assert(below.FontPx >= 10 * scale - 0.01, "fonte minima acompanha a escala");
            }
        });

        Test("layout: monitor com origem negativa e regiao recortada", () =>
        {
            var screen = new RectI(500, 300, 640, 360);
            var layout = LayoutEngine.Arrange(screen, new[] { Block("abc def", new RectI(1100, 640, 40, 18), "uma tradução bem longa aqui") },
                Measurer, new LayoutOptions());
            Assert(layout.Captions.All(c => screen.Contains(c.Box)), "dentro da regiao");
        });

        Test("google: os dois formatos de resposta", () =>
        {
            var auto = GoogleWebProvider.Parse(JsonDocument.Parse("[[\"Ola &amp; tchau\",\"ja\"],[\"B\",\"en\"]]").RootElement, 2, false);
            Equal("Ola & tchau", auto[0].Text);
            Equal("ja", auto[0].DetectedLanguage);
            var fixedSource = GoogleWebProvider.Parse(JsonDocument.Parse("[\"A\",\"B\"]").RootElement, 2, true);
            Equal("B", fixedSource[1].Text);
        });

        Test("traducao: lotes, sem pedidos repetidos, cache", () =>
        {
            var provider = new FakeProvider();
            var cache = new LruCache<string, TranslationResult>(100);
            var service = new TranslationService(provider, null, "pt", cache);
            // Letras, nao numeros: textos que so mudam no numero viram molde e so um deles e enviado.
            var texts = Enumerable.Range(0, 25).Select(i => "t" + (char)('a' + i)).ToList();
            service.SetWanted(texts.Concat(texts).ToList());
            Assert(SpinWait.SpinUntil(() => texts.All(t => service.TryGetCached(t, out _)), 3000), "nao traduziu tudo");
            Equal(25, provider.Batches.Sum(b => b.Length), "textos enviados");
            Assert(provider.Batches.All(b => b.Length <= 10), "tamanho do lote");
            int calls = provider.Batches.Count;
            service.SetWanted(texts);
            Thread.Sleep(100);
            Equal(calls, provider.Batches.Count, "cache deveria evitar reenvio");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: o que saiu da tela e cancelado antes do envio", () =>
        {
            var provider = new FakeProvider { DelayMs = 300 };
            var service = new TranslationService(provider, null, "pt", new(100), concurrency: 1);
            service.SetWanted(Enumerable.Range(0, 30).Select(i => "old" + (char)('A' + i)).ToList());
            Thread.Sleep(80);
            service.SetWanted(new[] { "new" });
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("new", out _), 3000), "novo nao chegou");
            Assert(provider.Batches.Sum(b => b.Count(t => t.StartsWith("old"))) <= 10, "textos obsoletos enviados");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: falha informa o erro e tenta de novo depois da espera", () =>
        {
            var provider = new FakeProvider { FailFirst = 1 };
            var service = new TranslationService(provider, null, "pt", new(100), concurrency: 1);
            service.SetWanted(new[] { "a" });
            Assert(SpinWait.SpinUntil(() => service.LastError != null, 2000), "erro nao registrado");
            Equal(ServiceHealth.Offline, service.Health);
            service.SetWanted(new[] { "a" });
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("a", out _), 6000), "nao tentou de novo");
            Equal(ServiceHealth.Online, service.Health);
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: resposta vazia nao e guardada e e pedida de novo", () =>
        {
            var provider = new FakeProvider { EmptyFirst = 1 };
            var service = new TranslationService(provider, null, "pt", new(100), concurrency: 1);
            service.SetWanted(new[] { "a" });
            Assert(SpinWait.SpinUntil(() => provider.Batches.Count == 1, 2000), "primeiro pedido");
            Thread.Sleep(100);
            Assert(!service.TryGetCached("a", out _), "resposta vazia foi guardada");
            service.SetWanted(new[] { "a" });
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("a", out var r) && r.Text == "pt:a", 5000), "nao pediu de novo");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: vazio repetido desiste depois de tres tentativas", () =>
        {
            var provider = new FakeProvider { EmptyFirst = 99 };
            var service = new TranslationService(provider, null, "pt", new(100), concurrency: 1);
            Assert(SpinWait.SpinUntil(() => { service.SetWanted(new[] { "a" }); Thread.Sleep(100); return service.TryGetCached("a", out _); }, 12000), "nunca desistiu");
            Equal(3, provider.Batches.Count, "tentativas");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("layout: traducao vazia aparece como nao exibida, com motivo", () =>
        {
            var block = Block("abc def", new RectI(100, 100, 80, 20), "x");
            block.Translation = "";
            var layout = LayoutEngine.Arrange(new RectI(0, 0, 800, 600), new[] { block }, Measurer, new LayoutOptions());
            Equal("Tradução vazia", layout.NotShown[block.Id]);
        });

        Test("traducao: DeepL so aceita chave do plano gratuito", () =>
        {
            foreach (var key in new[] { null, "abc-chave-paga" })
            {
                try
                {
                    ProviderFactory.Create(ProviderKind.DeepL, new HttpClient(), key, null);
                    Assert(false, "deveria recusar " + key);
                }
                catch (TranslationException ex) { Assert(ex.Message.Contains("chave") || ex.Message.Contains("Free"), ex.Message); }
            }
            Assert(ProviderFactory.Create(ProviderKind.DeepL, new HttpClient(), "abc:fx", null).Name.Contains("Free"), "chave gratuita");
        });

        Test("preferencias: quem ja usava passa ao tradutor do computador e a legenda no lugar, uma vez so", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            foreach (var (stored, provider, display) in new[]
            {
                ("{ \"Provider\": \"Azure\" }", ProviderKind.Local, DisplayMode.Replace),
                ("{ \"Version\": 2, \"Provider\": \"GoogleWeb\", \"Display\": \"Auto\" }", ProviderKind.Local, DisplayMode.Replace),
                ("{ \"Version\": 2, \"Provider\": \"DeepL\", \"Display\": \"Below\" }", ProviderKind.DeepL, DisplayMode.Below),
                // Depois da mudanca a escolha e da pessoa.
                ("{ \"Version\": 3, \"Provider\": \"GoogleWeb\", \"Display\": \"Auto\" }", ProviderKind.GoogleWeb, DisplayMode.Auto),
            })
            {
                File.WriteAllText(path, stored);
                var opened = new SettingsService(path).Current;
                Equal((provider, display), (opened.Provider, opened.Display), stored);
            }
            File.Delete(path);
        });

        Test("reserva MyMemory: resposta, limite diario e aviso", () =>
        {
            var ok = MyMemoryProvider.Parse(JsonDocument.Parse("{\"responseData\":{\"translatedText\":\"Onde &amp; fica?\",\"detectedLanguage\":\"es\"},\"responseStatus\":200,\"quotaFinished\":false}").RootElement, "M");
            Equal("Onde & fica?", ok.Text);
            Equal("es", ok.DetectedLanguage);
            foreach (var body in new[]
            {
                "{\"responseData\":{\"translatedText\":\"x\"},\"responseStatus\":200,\"quotaFinished\":true}",
                "{\"responseData\":{\"translatedText\":\"MYMEMORY WARNING: YOU USED ALL AVAILABLE FREE TRANSLATIONS\"},\"responseStatus\":200}",
                "{\"responseData\":{\"translatedText\":\"\"},\"responseStatus\":429}",
            })
            {
                try { MyMemoryProvider.Parse(JsonDocument.Parse(body).RootElement, "M"); Assert(false, "deveria acusar limite"); }
                catch (TranslationException ex) { Assert(ex.RateLimited, "limite: " + ex.Message); }
            }
        });

        Test("reserva: 401 e 403 de servico sem chave passam para a reserva; so o DeepL culpa a chave", () =>
        {
            foreach (var status in new[] { System.Net.HttpStatusCode.Unauthorized, System.Net.HttpStatusCode.Forbidden })
            {
                using var http = new HttpClient(new Refusing(status));
                var backup = new FakeProvider();
                var fallback = new FallbackProvider(new GoogleWebProvider(http), backup);
                Equal("pt:a", fallback.TranslateAsync(new[] { "a" }, null, "pt", default).Result[0].Text);
                Assert(fallback.UsingBackup, "o principal descansa");

                var service = new TranslationService(new FallbackProvider(new GoogleWebProvider(http), new MyMemoryProvider(http)), null, "pt", new LruCache<string, TranslationResult>(10));
                service.SetWanted(new[] { "a" });
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (service.Health == ServiceHealth.Unknown && clock.ElapsedMilliseconds < 5000) Thread.Sleep(10);
                Equal(ServiceHealth.RateLimited, service.Health, "sem chave nao ha chave recusada");
                Assert(!service.LastError!.Contains("chave"), service.LastError!);
                service.DisposeAsync().AsTask().Wait();

                try { new DeepLProvider(http, "x:fx").TranslateAsync(new[] { "a" }, null, "pt", default).Wait(); Assert(false, "deveria recusar"); }
                catch (AggregateException ex) { Assert(ex.InnerException is TranslationException { BadCredentials: true }, "DeepL: a chave"); }
            }
        });

        Test("reserva: principal falha, a reserva traduz e o principal descansa", () =>
        {
            var primary = new FakeProvider { FailFirst = 1 };
            var backup = new FakeProvider();
            var fallback = new FallbackProvider(primary, backup);
            var first = fallback.TranslateAsync(new[] { "a" }, null, "pt", default).Result;
            Equal("pt:a", first[0].Text);
            Equal(1, backup.Batches.Count, "reserva usada");
            Assert(fallback.UsingBackup && fallback.Name.Contains("reserva"), "nome indica a reserva");
            fallback.TranslateAsync(new[] { "b" }, null, "pt", default).Wait();
            Equal(1, primary.Batches.Count, "principal descansando");
        });

        TranslationTests.Run();
        LocalTranslationTests.Run();
        PageTests.Run();
        ContextTests.Run();
        LearningTests.Run();
        ContextEdgeTests.Run();

        Test("mudancas: quadro igual nao reprocessa; mudanca local gera faixa", () =>
        {
            var detector = new ChangeDetector();
            var frame = new PixelBuffer(640, 480);
            Assert(detector.Compare(frame, frame.Bounds).ChangedFraction == 1, "primeiro quadro e tudo novo");
            Assert(!detector.Compare(frame, frame.Bounds).Any, "quadro identico");
            frame.Data[(200 * 640 + 100) * 4] = 255;
            var change = detector.Compare(frame, frame.Bounds);
            Assert(change.Any && change.ChangedFraction < 0.05 && change.Bands.Count == 1, "uma faixa");
            Assert(change.Bands[0].Y <= 200 && change.Bands[0].Bottom > 200 && change.Bands[0].W == 640, "faixa " + change.Bands[0]);
        });

        Test("preferencias: gravacao, leitura e chave protegida", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            var settings = new SettingsService(path);
            settings.Current.TargetLanguage = "es";
            settings.Current.SetKey(ProviderKind.DeepL, "segredo-123:fx");
            settings.Save();
            Assert(!File.ReadAllText(path).Contains("segredo"), "chave em texto puro no disco");
            var again = new SettingsService(path);
            Equal("es", again.Current.TargetLanguage);
            Equal("segredo-123:fx", again.Current.GetKey(ProviderKind.DeepL));
            File.WriteAllText(path, "{ quebrado");
            var broken = new SettingsService(path);
            Assert(broken.LoadError != null && broken.Current.TargetLanguage == "pt-BR", "arquivo corrompido volta ao padrao");
            // Preferencias da versao 1: o antigo padrao 0,55 sobe; valor escolhido fica.
            File.WriteAllText(path, "{ \"MinConfidence\": 0.55 }");
            Equal(0.7f, new SettingsService(path).Current.MinConfidence);
            File.WriteAllText(path, "{ \"MinConfidence\": 0.4 }");
            Equal(0.4f, new SettingsService(path).Current.MinConfidence);
            File.WriteAllText(path, "{ \"Version\": 2, \"MinConfidence\": 0.55 }");
            Equal(0.55f, new SettingsService(path).Current.MinConfidence);
            File.Delete(path);
        });

        Test("preferencias: arquivo preso ao abrir nao e apagado, e recebe so o que mudou depois", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            var first = new SettingsService(path);
            first.Current.SetKey(ProviderKind.DeepL, "segredo-123:fx");
            first.Current.ExcludedProcesses = ["MeuBanco"];
            first.Current.IntervalMs = 500;
            first.Save();
            var saved = File.ReadAllText(path);

            SettingsService late;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                late = new SettingsService(path);
                Assert(late.LoadError != null && late.Current.IntervalMs == 300, "por enquanto o padrao");
                late.Current.TargetLanguage = "es";
                Assert(!late.Save(), "disse que gravou");
            }
            Equal(saved, File.ReadAllText(path), "ainda preso: nada foi gravado");
            Assert(late.LoadError != null && late.Save() && late.LoadError == null, "gravou, e o aviso sai");
            foreach (var now in new[] { late.Current, new SettingsService(path).Current })
            {
                Equal("segredo-123:fx", now.GetKey(ProviderKind.DeepL), "chave");
                Equal("MeuBanco", string.Join(",", now.ExcludedProcesses), "programas");
                Equal((500, "es"), (now.IntervalMs, now.TargetLanguage), "o que estava la, e o que a pessoa mudou");
            }
            late.Current.IntervalMs = 300;
            late.Save();
            Equal(300, new SettingsService(path).Current.IntervalMs, "dali em diante grava como sempre");

            // Preso so por um instante: nem se percebe.
            var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            var release = Task.Delay(80).ContinueWith(_ => held.Dispose());
            Equal("es", new SettingsService(path).Current.TargetLanguage);
            release.Wait();
            File.Delete(path);
        });

        Test("preferencias: opcao desconhecida nao leva o resto; arquivo estragado fica guardado de lado", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            File.WriteAllText(path, "{ \"Version\": 2, \"Accent\": \"Lilac\", \"Theme\": \"Dark\", \"ExcludedProcesses\": [\"MeuBanco\"], \"Display\": { \"novo\": 1 } }");
            var newer = new SettingsService(path);
            Equal((AccentColor.Blue, AppTheme.Dark, Core.Layout.DisplayMode.Replace), (newer.Current.Accent, newer.Current.Theme, newer.Current.Display));
            Assert(newer.LoadError == null && newer.Current.ExcludedProcesses.Single() == "MeuBanco", "o resto vale");

            foreach (var broken in new[] { "{ \"TargetLanguage\": \"es\", quebrado", "{ \"IntervalMs\": \"muito\" }", "{ \"Region\": null, \"Region\": null }", "", "[]" })
            {
                File.WriteAllText(path, broken);
                var damaged = new SettingsService(path);
                Assert(damaged.LoadError != null, "sem aviso: " + broken);
                Equal(broken, File.ReadAllText(path), "so abrir nao mexe no arquivo");
                damaged.Save();
                Equal(broken, File.ReadAllText(path + ".antigo"), "o original fica guardado");
                Assert(new SettingsService(path).LoadError == null, "o novo abre");
            }
            File.Delete(path);
            File.Delete(path + ".antigo");
        });

        Test("preferencias: luz e abertura tem padrao, gravam e um arquivo antigo abre sem elas", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            // Arquivo da versao 7.0: nao conhece a luz nem a abertura.
            File.WriteAllText(path, "{ \"Version\": 2, \"Theme\": \"Dark\", \"ReduceMotion\": true }");
            var old = new SettingsService(path);
            Assert(old.LoadError == null, "arquivo antigo abre");
            Equal(AppTheme.Dark, old.Current.Theme, "o que ja existia continua");
            Equal(AccentColor.Blue, old.Current.Accent, "luz padrao");
            Assert(old.Current.ShowIntro && !old.Current.IntroSeen, "abertura ligada e ainda nao vista");
            (old.Current.Accent, old.Current.ShowIntro, old.Current.IntroSeen) = (AccentColor.Copper, false, true);
            old.Save();
            var again = new SettingsService(path).Current;
            Equal(AccentColor.Copper, again.Accent, "luz gravada");
            Assert(!again.ShowIntro && again.IntroSeen, "abertura gravada");
            Equal(AccentColor.Copper, again.Clone().Accent, "copia");
            File.WriteAllText(path, "{ \"Accent\": 42 }");
            Equal(AccentColor.Blue, new SettingsService(path).Current.Accent, "numero fora da lista volta ao padrao");
            File.Delete(path);
        });

        Test("preferencias: valores fora do alcance dos controles entram na faixa deles", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            string Read(string interval, string scale, string fixedFont, string opacity, string confidence, string sensitivity, string minFont)
            {
                File.WriteAllText(path, $"{{ \"Version\": 2, \"IntervalMs\": {interval}, \"FontScale\": {scale}, \"FixedFontSize\": {fixedFont}, \"BackgroundOpacity\": {opacity}, " +
                                        $"\"MinConfidence\": {confidence}, \"Sensitivity\": {sensitivity}, \"MinFontSize\": {minFont} }}");
                var s = new SettingsService(path).Current;
                return FormattableString.Invariant($"{s.IntervalMs} {s.FontScale} {s.FixedFontSize} {s.BackgroundOpacity} {s.MinConfidence} {s.Sensitivity} {s.MinFontSize}");
            }
            Equal("100 0.7 0 0.8 0.3 0.25 7", Read("50", "0.6", "-3", "0.4", "0.2", "0.2", "5"), "baixos demais");
            Equal("2000 1.8 32 1 0.9 0.7 16", Read("5000", "2", "50", "3", "0.95", "0.8", "20"), "altos demais");
            Equal("150 1.25 18 0.8 0.6 0.4 9", Read("150", "1.25", "18", "0.8", "0.6", "0.4", "9"), "dentro da faixa ficam como estao");
            File.Delete(path);
        });

        Test("copia unica: quem abre enquanto a primeira fecha fica anotado", () =>
        {
            string name = @"Local\TelaTradutor.teste." + Guid.NewGuid().ToString("N");
            int signals = 0;
            using (var first = new SingleInstance(name))
            {
                first.Listen(() => Interlocked.Increment(ref signals));
                first.StopListening();
                Assert(!first.CalledAgain(), "ninguem chamou");
                using (var second = new SingleInstance(name)) Assert(!second.IsFirst, "a primeira ainda esta aberta");
                Thread.Sleep(150);
                Equal(0, Volatile.Read(ref signals), "fechando, a janela nao e chamada");
                Assert(first.CalledAgain(), "o pedido fica guardado ate o fim");
                Assert(!first.CalledAgain(), "e vale uma vez so");
            }
            using var next = new SingleInstance(name);
            Assert(next.IsFirst, "depois de fechar, a proxima e a primeira");
        });

        Test("copia unica: percebe a versao anterior aberta e nao deixa ela abrir depois", () =>
        {
            string name = @"Local\TelaTradutor.teste." + Guid.NewGuid().ToString("N"), older = name + ".antiga";
            // Como a 7.0 faz.
            using (new Mutex(true, older, out bool alone))
            using (var current = new SingleInstance(name, older))
            {
                Assert(alone, "a antiga abriu primeiro");
                Assert(current.IsFirst && current.OlderIsOpen, "a nova percebe a antiga");
            }
            using (var current = new SingleInstance(name, older))
            {
                Assert(current.IsFirst && !current.OlderIsOpen, "sem a antiga, abre");
                using var late = new Mutex(true, older, out bool alone);
                Assert(!alone, "a antiga ve que o programa ja esta aberto");
            }
        });

        Test("copia unica: a segunda avisa a primeira e sai", () =>
        {
            string name = @"Local\TelaTradutor.teste." + Guid.NewGuid().ToString("N");
            using var first = new SingleInstance(name);
            Assert(first.IsFirst, "a primeira copia e a dona");
            int signals = 0;
            first.Listen(() => Interlocked.Increment(ref signals));
            bool Told(int times) => SpinWait.SpinUntil(() => Volatile.Read(ref signals) >= times, 3000);
            Thread.Sleep(150);
            Equal(0, Volatile.Read(ref signals), "sem outra copia, ninguem avisa");
            using (var second = new SingleInstance(name))
                Assert(!second.IsFirst, "a segunda percebe que ja existe uma");
            Assert(Told(1), "a primeira foi avisada");
            using (var third = new SingleInstance(name))
                Assert(!third.IsFirst, "a terceira tambem");
            Assert(Told(2), "cada copia nova avisa de novo");
        });

        Test("privacidade: o registro nao leva a pasta do usuario", () =>
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var dir = Path.Combine(Path.GetTempPath(), "tt-registro-" + Guid.NewGuid().ToString("N"));
            try
            {
                var log = new DiagnosticsService(dir) { ToDisk = true };
                log.Log("Falha", new IOException($@"arquivo '{home.ToUpperInvariant()}\a.json' e '{home.Replace('\\', '/')}/b.gguf'"));
                var written = string.Join("\n", log.Recent()) + string.Concat(Directory.GetFiles(dir).Select(File.ReadAllText));
                Assert(!written.Contains(home, StringComparison.OrdinalIgnoreCase) && !written.Contains(home.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase), "a pasta apareceu");
                Assert(written.Contains(@"%USERPROFILE%\a.json") && written.Contains("%USERPROFILE%/b.gguf"), "o resto do caminho fica");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        });

        Test("privacidade: sem a pessoa pedir, o registro fica so na memoria e o arquivo que ja existe nao muda", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "tt-registro-" + Guid.NewGuid().ToString("N"));
            try
            {
                var log = new DiagnosticsService(dir);
                var server = Path.Combine(dir, "ia-servidor.log");
                bool on = false;
                var ai = new AiServerLog(server, () => on);
                log.Log("primeira");
                ai.Write("primeira");
                Assert(!Directory.Exists(dir) && log.Recent().Single().EndsWith("primeira"), "de fabrica, nem a pasta e criada");
                (log.ToDisk, on) = (true, true);
                log.Log("segunda");
                ai.Write("segunda");
                string[] files = { log.LogPath, server };
                foreach (var file in files)
                    Assert(File.ReadAllText(file) is var text && text.Contains("segunda") && !text.Contains("primeira"), "ligado, grava dali em diante: " + file);
                var before = files.Select(File.ReadAllText).ToArray();
                (log.ToDisk, on) = (false, false);
                log.Log("terceira");
                ai.Write("terceira");
                Assert(files.Select(File.ReadAllText).SequenceEqual(before), "desligado, o que estava gravado fica e nada entra");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        });

        Test("privacidade: sem o registro, a janela escolhida vale so ate fechar e a que ja estava gravada fica", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".json");
            try
            {
                (string, string) Stored() => new SettingsService(path).Current is var c ? (c.WindowTitle, c.WindowProcess) : default;
                var settings = new SettingsService(path);
                void Choose(string title, string process)
                {
                    (settings.Current.WindowTitle, settings.Current.WindowProcess) = (title, process);
                    settings.Save();
                }
                Assert(!settings.Current.KeepLog, "de fabrica, desligado");
                Choose("Jogo A", "a");
                Equal(("", ""), Stored(), "a primeira escolha nao vai para o disco");
                Equal("Jogo A", settings.Current.WindowTitle, "mas vale na sessao");

                // Preferencias da 7.0 ou da 8.0: a janela ja esta no arquivo.
                File.WriteAllText(path, "{ \"Version\": 2, \"WindowTitle\": \"Antigo\", \"WindowProcess\": \"antigo\" }");
                settings = new SettingsService(path);
                Choose("Jogo B", "b");
                Equal(("Antigo", "antigo"), Stored(), "a gravada antes nao e apagada nem trocada");
                settings.Current.KeepLog = true;
                settings.Save();
                Equal(("Jogo B", "b"), Stored(), "ligado, grava");
                settings.Current.KeepLog = false;
                Choose("Jogo C", "c");
                Equal(("Jogo B", "b"), Stored(), "desligado de novo, para na ultima gravada");
            }
            finally { File.Delete(path); }
        });

        Test("privacidade: palavras sensiveis so como palavra inteira", () =>
        {
            Assert(LiveTranslator.ContainsWord("Banco do Brasil - Conta", "banco"), "banco");
            Assert(!LiveTranslator.ContainsWord("Bancoimagem de fotos", "banco"), "parte de palavra");
            Assert(LiveTranslator.ContainsWord("Digite sua senha", "senha"), "senha");
            var words = new AppSettings { SensitiveTitles = new() { " ", "x", "banco " } };
            Equal("banco ", LiveTranslator.SensitiveWord(words, "Banco do Brasil - Conta"), "a palavra da lista");
            Equal(null, LiveTranslator.SensitiveWord(words, "Meu jogo x"), "palavra curta demais ou vazia nao conta");
        });

        Test("digitacao: so o texto que cresce no mesmo lugar espera", () =>
        {
            var a = Block("昨日の夜、あの", new RectI(70, 560, 240, 40));
            var b = Block("昨日の夜、あの森で不", new RectI(70, 560, 340, 40));
            Assert(TypingGate.IsGrowth(a, b), "cresceu");
            Assert(!TypingGate.IsGrowth(b, a), "encolheu");
            Assert(TypingGate.IsGrowth(Block("昨日の夜、あσ", a.Bounds), b), "ultima letra lida pela metade");
            Assert(!TypingGate.IsGrowth(a, Block("もちろん行くよ。でも危ない", b.Bounds)), "fala nova");
            Assert(!TypingGate.IsGrowth(a, Block("昨日の夜、あの森で不", new RectI(70, 300, 340, 40))), "outro lugar");
            Assert(TypingGate.IsGrowth(Block("I will never", new RectI(20, 20, 200, 30)), Block("I will never give up", new RectI(20, 20, 320, 60), lineHeight: 30)), "segunda linha");
        });

        Test("digitacao: a legenda do comeco so fica se o texto novo comeca mesmo pelo antigo", () =>
        {
            bool Continues(string old, string now)
            {
                var (a, b) = (Block(old, new RectI(70, 560, 240, 40)), Block(now, new RectI(70, 560, 340, 40)));
                Assert(TypingGate.IsGrowth(a, b), $"{old} e {now}: espera do mesmo jeito");
                return TypingGate.Continues(a, b);
            }
            var typed = new[] { ("え", "えっと、昨日"), ("昨日の", "昨日の夜、あの森"), ("昨日の夜、あσ", "昨日の夜、あの森で不"), ("I will never", "I will never give up"), ("うん。", "うん。行こう。") };
            var other = new[] { ("ミカ", "ユウタ"), ("え？", "灯台の明かりが消えた。"), ("はい。", "はやく橋を渡ってくれ。"), ("What?", "What are you doing?"), ("On", "Off"), ("武器", "アクセサリー") };
            Equal("", string.Join(" | ", typed.Where(p => !Continues(p.Item1, p.Item2))), "a mesma fala");
            Equal("", string.Join(" | ", other.Where(p => Continues(p.Item1, p.Item2))), "outro texto no lugar");
        });

        Test("digitacao: libera depois de parar, antes se terminou a frase", () =>
        {
            var b = Block("昨日の夜、あの森で", new RectI(70, 560, 340, 40));
            Equal(0, TypingGate.Remaining(b, 1000), "nao estava crescendo");
            b.GrewAt = 1000; b.GrowingSince = 1000;
            Equal(TypingGate.SettleMs, TypingGate.Remaining(b, 1000));
            Equal(0, TypingGate.Remaining(b, 1000 + TypingGate.SettleMs));
            b.Text += "見た。」";
            Equal(TypingGate.SettleAfterPeriodMs, TypingGate.Remaining(b, 1000));
            b.Text += "a"; b.GrewAt = 1000 + TypingGate.MaxHoldMs;
            Equal(0, TypingGate.Remaining(b, 1000 + TypingGate.MaxHoldMs), "nao espera para sempre");
        });

        Test("memoria de traducoes: guarda criptografado e volta igual", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".dat");
            var memory = new TranslationMemory(path);
            var cache = new LruCache<string, TranslationResult>(10);
            Equal(0, memory.Load(cache), "arquivo ausente");
            cache.Add("k1", new TranslationResult("texto secreto", "ja"));
            cache.Add("k2", new TranslationResult("outro", null));
            memory.Save(cache);
            Assert(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("secreto"), "texto puro no disco");
            var again = new LruCache<string, TranslationResult>(10);
            Equal(2, memory.Load(again));
            Assert(again.TryGet("k1", out var hit) && hit.Text == "texto secreto" && hit.DetectedLanguage == "ja", "conteudo");
            File.WriteAllText(path, "quebrado");
            Equal(0, memory.Load(again), "arquivo corrompido");
            memory.Delete();
            Assert(!File.Exists(path), "apagar");
        });

        Test("memoria de traducoes: arquivo preso nao se perde, e apagar diz se apagou", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".dat");
            var old = new LruCache<string, TranslationResult>(100);
            for (int i = 0; i < 50; i++) old.Add("k" + i, new TranslationResult("velho " + i, "ja"));
            new TranslationMemory(path).Save(old);

            var memory = new TranslationMemory(path);
            var session = new LruCache<string, TranslationResult>(100);
            session.Add("k7", new TranslationResult("mais novo", "ja"));
            session.Add("novo", new TranslationResult("desta sessao", "ja"));
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Equal(0, memory.Load(session), "preso");
                bool told = false;
                try { memory.Save(session); } catch (IOException) { told = true; }
                Assert(told, "gravou por cima do que nao leu");
                Assert(!memory.Delete(), "disse que apagou");
            }
            // Delete desistiu do que havia no arquivo; quem so tentou ler, nao.
            memory = new TranslationMemory(path);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) memory.Load(session);
            memory.Save(session);
            var again = new LruCache<string, TranslationResult>(100);
            Equal(51, new TranslationMemory(path).Load(again), "as de antes e a nova");
            Assert(again.TryGet("k7", out var hit) && hit.Text == "mais novo", "a desta sessao vale mais");

            File.WriteAllText(path + ".tmp", "gravacao interrompida");
            Assert(memory.Delete() && !File.Exists(path) && !File.Exists(path + ".tmp"), "apagar");
            Assert(memory.Delete(), "nada a apagar tambem serve");
        });

        Test("mudancas: pixels da propria janela nao contam", () =>
        {
            var frame = new PixelBuffer(300, 200);
            var detector = new ChangeDetector();
            var own = new[] { new RectI(60, 60, 100, 50) };
            detector.Compare(frame, frame.Bounds, own);
            var moved = new PixelBuffer(300, 200);
            for (int x = 70; x < 150; x++) moved.Data[(80 * 300 + x) * 4] = 200;
            Assert(!detector.Compare(moved, moved.Bounds, own).Any, "animacao da propria janela");
            moved = new PixelBuffer(300, 200, (byte[])moved.Data.Clone());
            moved.Data[(58 * 300 + 70) * 4] = 200; // mesmo bloco, fora da janela
            Assert(detector.Compare(moved, moved.Bounds, own).Any, "vizinho da janela");
        });

        Test("palavra curta cortada por uma janela do programa", () =>
        {
            TextBlock Block(int w, int lines = 1, bool vertical = false) => new()
            {
                Bounds = vertical ? new RectI(100, 50, 30, w) : new RectI(100, 50, w, 30), Text = "する", Confidence = 1, Vertical = vertical,
                Lines = Enumerable.Repeat(Line("する", 100, 50, w, 30), lines).ToList(),
            };
            Assert(TextFilters.CutProbes(Block(60)).SequenceEqual(new[] { (90, 65), (170, 65) }), "dos lados da palavra");
            Assert(TextFilters.CutProbes(Block(60, vertical: true)).SequenceEqual(new[] { (115, 40), (115, 120) }), "vertical: em cima e embaixo");
            Equal(0, TextFilters.CutProbes(Block(400)).Count, "frase comprida continua sendo traduzida");
            Equal(0, TextFilters.CutProbes(Block(60, lines: 2)).Count, "paragrafo tambem");
        });

        Test("historico: a correcao troca a linha no lugar e a traducao de antes fica guardada nela", () =>
        {
            var log = new HistoryLog();
            RegionReport[] One(string original, string translation) => new[] { new RegionReport(1, default, original, translation, "Exibido", null, 1, "ja") };
            log.Add(One("はじめから", "Novo jogo"), now: DateTime.Now, "pt-BR");
            log.Add(One("つづきから", "Continuar"), now: DateTime.Now, "pt-BR");
            var entry = log.Entries[1];
            log.Rewrite(entry, "Do zero", entry.Translation);
            Equal("Continuar|Do zero", string.Join("|", log.Entries.Select(e => e.Translation)));
            // O texto volta a tela: sobe para o topo e continua sabendo o que havia antes da correcao.
            log.Add(One("はじめから", "Do zero"), now: DateTime.Now, "pt-BR");
            Equal("Do zero Novo jogo", $"{log.Entries[0].Translation} {log.Entries[0].Before}");
            // O mesmo original em outro idioma de destino e outra linha.
            log.Rewrite(log.Entries[0] with { Target = "en" }, "From scratch", null);
            Equal("Do zero", log.Entries[0].Translation);
        });

        Test("ajustes: ligar a IA com contexto escolhe o servidor proprio quando ha endereco", () =>
        {
            var s = new AppSettings();
            s.UseContextAi(true);
            Equal(ContextAiMode.Local, s.ContextAi);
            s.ContextAiBaseUrl = "http://127.0.0.1:8080";
            s.UseContextAi(true);
            Equal(ContextAiMode.Custom, s.ContextAi);
            s.UseContextAi(false);
            Equal(ContextAiMode.Off, s.ContextAi);
        });

        Test("historico: guarda o que aparece, sem repetir o que continua na tela", () =>
        {
            static RegionReport Seen(string original, string? translation) => new(1, default, original, translation, "Exibido", null, 1, "ja");
            var log = new HistoryLog();
            var now = new DateTime(2026, 1, 1, 22, 30, 0);
            Equal("Novo jogo", log.Add(new[] { Seen("はじめから", "Novo jogo"), Seen("120", "120"), Seen("あ", "a"), Seen("lendo", null) }, now)!.Translation);
            Equal(1, log.Entries.Count, "numeros, letras soltas e textos sem traducao ficam de fora");
            Assert(log.Add(new[] { Seen("はじめから", "Novo jogo") }, now) == null, "continua na tela");
            Assert(log.Add(new[] { Seen("はじめから", "Começar do zero") }, now) == null, "legenda trocada nao e fala nova");
            // Legenda rapida: a da IA aparece sem a lingua, que so chega com a resposta do tradutor.
            var quick = new HistoryLog();
            quick.Add(new[] { Seen("先に行ったよ。", "Ela já foi.") with { Language = null } }, now);
            quick.Add(new[] { Seen("先に行ったよ。", "Ela já foi.") }, now);
            Equal("1 ja", $"{quick.Entries.Count} {quick.Entries[0].Language}", "a lingua que chegou depois");
            Equal("1 Começar do zero", $"{log.Entries.Count} {log.Entries[0].Translation}", "a legenda que ficou");
            log.Add(new[] { Seen("昨日の夜", "Ontem") }, now);
            log.Add(new[] { Seen("昨日の夜、光を見た。", "Ontem vi uma luz.") }, now);
            Equal(2, log.Entries.Count, "a fala que cresceu substitui o pedaco");
            log.Add(new[] { Seen("はじめから", "Novo jogo") }, now);
            Equal(2, log.Entries.Count, "texto repetido sobe em vez de duplicar");
            Equal("はじめから", log.Entries[0].Original);
            Assert(HistoryLog.AsText(log.Entries).StartsWith("[22:30] 昨日の夜、光を見た。"), "copia na ordem em que aconteceu");
            for (int i = 0; i < HistoryLog.Limit + 20; i++) log.Add(new[] { Seen("texto " + i, "t" + i) }, now);
            Equal(HistoryLog.Limit, log.Entries.Count, "limite");
        });

        CaptionTests.Run();
        LookTests.Run();
        ReadingTests.Run();

        Test("legenda: a nova se abre, a que so mudou troca direto", () =>
        {
            // Longe de qualquer monitor: nada aparece para quem esta usando o computador.
            using var overlay = new OverlayWindow();
            overlay.Cover(new RectI(-30000, -30000, 400, 200));
            var style = new CaptionStyle(1);
            var a = new Caption(1, new RectI(10, 10, 300, 30), "Primeira", 16, false, default, 0, 0, false);
            overlay.Render(new[] { a }, style, animate: true);
            int At(int height) => Enumerable.Range(10, 300).Count(x => overlay.PixelAt(x, height) == 0x0B0B0F);
            Assert(overlay.PixelAt(200, 25) == 0xFFFFFF && overlay.PixelAt(300, 25) == 0xFFFFFF, "o original ja se apagou");
            Equal(0, At(25), "as letras ainda estao aparecendo");
            var b = a with { Text = "Primeira fala" };
            overlay.Render(new[] { b }, style, animate: true);
            Assert(At(25) > 0, "troca no mesmo lugar e imediata");
            var c = new Caption(2, new RectI(10, 100, 300, 30), "Outra", 16, false, default, 0, 0, false);
            overlay.Render(new[] { b, c }, style, animate: true);
            overlay.Render(new[] { b, c }, style, animate: true);
            Assert(At(115) > 0, "nova leitura termina a abertura pendente");
            overlay.Render(new[] { b }, style, animate: true);
            Equal(LayeredWindow.KeyColor, overlay.PixelAt(20, 115), "a que saiu some por inteiro");
        });

        Test("diagnostico: percentis", () =>
        {
            var sorted = Enumerable.Range(1, 100).Select(i => (double)i).ToArray();
            Equal(50.0, DiagnosticsService.Percentile(sorted, 0.5));
            Equal(95.0, DiagnosticsService.Percentile(sorted, 0.95));
        });
        SpeedTests.Run();
        ScrollTests.Run();
        CaptureTests.Run();
    }
}
