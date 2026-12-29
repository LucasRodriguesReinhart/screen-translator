using System.Diagnostics;
using System.Drawing;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>A legenda rapida no ciclo inteiro, com o tradutor levando 1500 ms (o Google numa fala nova em japones) e a IA, 300.</summary>
public static partial class Offline
{
    private const int SlowTranslator = 1500, QuickAi = 300;

    /// <summary>Textos soltos na tela, cada um no seu lugar: nenhum e contexto do outro.</summary>
    private static PixelBuffer Spread(params (string Text, int X, int Y)[] texts) => Draw(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(36, 44, 64));
        foreach (var (text, x, y) in texts) Text(g, text, 34, Color.White, x, y, "Yu Gothic UI");
    });

    private static ContextRefiner Quick(GameContext game, ScriptedAi ai, bool fast = true) => new(game, ai, () => "m", _diagnostics, fast: () => fast);

    /// <summary>As legendas por que um texto passou, na ordem; "(nada)" = teve legenda e ficou sem.</summary>
    private static string Journey(IEnumerable<Snapshot> seen, string original)
    {
        var list = new List<string>();
        foreach (var s in seen)
        {
            var shown = s.Captions.FirstOrDefault(c => c.Text.Contains(original[..^1]))?.Text;
            if (shown == null && (list.Count == 0 || !s.Regions.Any(r => r.Original == original))) continue;
            if (list.Count == 0 || list[^1] != (shown ?? "(nada)")) list.Add(shown ?? "(nada)");
        }
        return string.Join(" > ", list);
    }

    /// <summary>Quatro falas novas sem contexto (cada uma num canto); devolve o caminho de cada legenda e quanto a primeira demorou.</summary>
    private static (string[] Journeys, double Median) Barks(ScriptedAi? ai, bool fast = true, bool offline = false)
    {
        var lines = new[] { "灯台の明かりが消えた。", "橋がまた落ちたんだって", "だれも鍵を持っていないよ", "今夜は星がきれいだね。" };
        var game = new GameContext();
        game.Open("jogo");
        var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = SlowTranslator, Fail = offline };
        using var run = new Session(Spread(), provider, interval: 100, likeDxgi: true, game: game, refiner: ai == null ? null : Quick(game, ai, fast));
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(400);
        var journeys = new List<string>();
        var delays = new List<double>();
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            lock (run.History) run.History.Clear();
            var watch = Stopwatch.StartNew();
            run.Frame = Spread((line, 70, i % 2 == 0 ? 60 : 560));
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(line[..^1])), 8000, line);
            delays.Add(watch.Elapsed.TotalMilliseconds);
            Thread.Sleep(SlowTranslator + 500);
            lock (run.History) journeys.Add(Journey(run.History, line));
        }
        delays.Sort();
        return (journeys.Select((j, i) => j.Replace(lines[i], "")).ToArray(), (delays[1] + delays[2]) / 2);
    }

    private static void FastCaption()
    {
        void Told(string name, (string[] Journeys, double Median) told, string expected)
        {
            Console.WriteLine($"   {name}: primeira legenda em {told.Median:F0} ms; {string.Join(" | ", told.Journeys)}");
            Assert(told.Journeys.All(j => j == expected), $"{name}: esperado '{expected}' em todas, obtido {string.Join(" | ", told.Journeys)}");
        }
        var alone = Barks(null);
        Told("sem IA", alone, "pt:");
        var off = Barks(new ScriptedAi { DelayMs = QuickAi }, fast: false);
        Told("desligada", off, "pt:");
        var quick = Barks(new ScriptedAi { DelayMs = QuickAi });
        Told("ligada", quick, "IA: > pt:");
        Assert(quick.Median < alone.Median - (SlowTranslator - QuickAi) / 2, $"a primeira legenda nao adiantou: {alone.Median:F0} e {quick.Median:F0} ms");
        Told("tradutor fora do ar", Barks(new ScriptedAi { DelayMs = QuickAi }, offline: true), "IA:");
        foreach (var (name, ai) in new (string, ScriptedAi)[]
        {
            ("IA fora do ar", new() { Refuse = _ => AiRejection.Unreachable }), ("IA quebrada", new() { Broken = true }), ("IA muda", new() { DelayMs = 60_000, LimitMs = 1000 }),
        })
        {
            var told = Barks(ai);
            Told(name, told, "pt:");
            Assert(told.Median < alone.Median + 250, $"{name}: a primeira legenda atrasou de {alone.Median:F0} para {told.Median:F0} ms");
        }
        Together();
        TypedFast();
        MovingFast();
        MenuFast();
    }

    /// <summary>
    /// Cinco falas de uma vez, um texto por pedido e tres pedidos por vez: os dois que esperam na fila do tradutor nao saem
    /// dela porque o rascunho ja apareceu. Depois a caixa some e volta, e nenhuma legenda muda mais.
    /// </summary>
    private static void Together()
    {
        var texts = new[] { "灯台の明かりが消えた。", "橋がまた落ちたんだって", "だれも鍵を持っていないよ", "今夜は星がきれいだね。", "船はもう出てしまった。" };
        var page = Spread(texts.Select((t, i) => (t, 70 + i % 2 * 630, 20 + i / 2 * 290)).ToArray());
        var game = new GameContext();
        game.Open("jogo");
        var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = 900, MaxItems = 1 };
        var ai = new ScriptedAi { DelayMs = 100 };
        using var run = new Session(Spread(), provider, interval: 100, likeDxgi: true, game: game, refiner: Quick(game, ai));
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(400);
        run.Frame = page;
        run.Wait(s => s.Captions.Count(c => c.Text.StartsWith("pt:")) == 5, 8000, "as cinco do tradutor");
        List<Snapshot> seen;
        lock (run.History) seen = run.History.ToList();
        var journeys = texts.Select(t => Journey(seen, t).Replace(t, "")).ToList();
        Console.WriteLine($"   cinco de uma vez: {string.Join(" | ", journeys)}; {provider.Sent} pedidos ao tradutor, {ai.Asked} a IA");
        Assert(journeys.All(j => j is "IA: > pt:" or "pt:") && journeys.Count(j => j.StartsWith("IA:")) >= 3, "caminho das legendas");
        Equal(5, provider.Sent, "pedidos ao tradutor");
        int asked = ai.Asked;
        run.Frame = Spread();
        run.Wait(s => s.Blocks == 0, 5000, "tela vazia");
        lock (run.History) run.History.Clear();
        run.Frame = page;
        run.Wait(s => s.Displayed == 5, 5000, "as cinco de volta");
        Thread.Sleep(600);
        lock (run.History) seen = run.History.ToList();
        Equal("pt:|pt:|pt:|pt:|pt:", string.Join('|', texts.Select(t => Journey(seen, t).Replace(t, ""))), "a caixa que voltou");
        Equal(asked, ai.Asked, "pedidos da caixa que voltou");
    }

    /// <summary>Fala digitada letra a letra: so a completa vai a IA, e a segunda frase da cena, com contexto, fica com a dela.</summary>
    private static void TypedFast()
    {
        var game = new GameContext();
        game.Open("jogo");
        game.SaveTerm(new Term("ミカ", "Mika"));
        var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = SlowTranslator };
        var ai = new ScriptedAi { DelayMs = QuickAi };
        using var run = new Session(DialogueFrame("ミカ", ""), provider, interval: 100, likeDxgi: true, game: game, refiner: Quick(game, ai));
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(600);
        var speeches = new[] { "昨日の夜、あの森で不思議な光を見たんだ", "もちろん行くけど、先生には内緒だよ。" };
        var delays = new List<long>();
        foreach (var (speech, expected) in speeches.Zip(new[] { "IA: > pt:", "IA:" }))
        {
            lock (run.History) run.History.Clear();
            for (int n = 1; n <= speech.Length; n++) { run.Frame = DialogueFrame("ミカ", speech[..n]); Thread.Sleep(45); }
            var watch = Stopwatch.StartNew();
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(speech[..^1])), 8000, speech);
            delays.Add(watch.ElapsedMilliseconds);
            Thread.Sleep(SlowTranslator + 500);
            lock (run.History) Equal(expected, Journey(run.History, speech).Replace(speech, ""), speech);
        }
        Console.WriteLine($"   digitada: da ultima letra ate a legenda, {string.Join(" e ", delays)} ms; pedidos a IA: {ai.Texts}");
        Equal(string.Join('|', speeches), ai.Texts, "so a fala completa vai a IA");
        Equal("IA:" + speeches[1], game.Dialogue.Recent[^1].Shown, "conversa");
        Equal("pt:" + speeches[0], game.Dialogue.Recent[^2].Shown, "conversa");
    }

    /// <summary>
    /// Com o cenario andando sem parar, o rascunho sai antes da leitura seguinte, como a traducao que chega: nada pisca, e a
    /// troca continua sendo uma so.
    /// </summary>
    private static void MovingFast()
    {
        const string speech = "灯台の明かりが消えた。";
        int tick = 0;
        PixelBuffer Frame(string text) => Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(24, 40, 60));
            for (int k = 0; k < 12; k++) g.FillRectangle(Brushes.SteelBlue, (k * 110 + tick * 7) % 1300, 40 + k * 9, 26, 40);
            Text(g, text, 34, Color.White, 200, 590, "Yu Gothic UI");
        });
        var game = new GameContext();
        game.Open("jogo");
        var ai = new ScriptedAi { DelayMs = QuickAi };
        using var run = new Session(Frame(""), new ScriptedProvider { DelayMs = SlowTranslator, AppliesTerms = true }, interval: 100, likeDxgi: true, game: game, refiner: Quick(game, ai));
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(400);
        long first = -1;
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < SlowTranslator + 1500)
        {
            tick++;
            run.Frame = Frame(speech);
            if (first < 0 && run.Latest.Captions.Any(c => c.Text.Contains(speech[..^1]))) first = watch.ElapsedMilliseconds;
            Thread.Sleep(20);
        }
        string journey;
        lock (run.History) journey = Journey(run.History, speech).Replace(speech, "");
        Console.WriteLine($"   cenario andando: primeira legenda em {first} ms; {journey}");
        Equal("IA: > pt:|1", $"{journey}|{ai.Asked}", "cenario andando");
    }

    /// <summary>Tela de menu nas quatro linguas: nada dela vai a IA.</summary>
    private static void MenuFast()
    {
        var game = new GameContext();
        game.Open("jogo");
        var ai = new ScriptedAi { DelayMs = QuickAi };
        using var run = new Session(Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(36, 44, 64));
            string[][] menus = [["はじめから", "つづきから", "装備を変更する", "ゲームを終了する"], ["New Game", "Load Game", "Return to the main menu", "Press E to open the door"],
                ["开始游戏", "继续游戏", "返回主菜单", "我的背包管理"], ["새 게임 시작하기", "이어서 하기", "메인 메뉴로 돌아가기", "다음 페이지"]];
            string[] fonts = ["Yu Gothic UI", "Segoe UI", "Microsoft YaHei", "Malgun Gothic"];
            for (int m = 0; m < 4; m++)
                for (int i = 0; i < 4; i++) Text(g, menus[m][i], 28, Color.White, 60 + m % 2 * 600, 40 + m / 2 * 340 + i * 60, fonts[m]);
        }), new ScriptedProvider { DelayMs = SlowTranslator, AppliesTerms = true }, interval: 100, likeDxgi: true, game: game, refiner: Quick(game, ai));
        var s = run.Wait(s => s.Displayed >= 14 && s.Pending == 0, 60000, "menus");
        Console.WriteLine($"   menus: {s.Displayed} textos, {ai.Asked} pedidos a IA {ai.Texts}");
        Equal(0, ai.Asked, "menu foi a IA: " + ai.Texts);
    }
}
