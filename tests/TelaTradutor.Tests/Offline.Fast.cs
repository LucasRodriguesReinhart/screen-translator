using System.Diagnostics;
using System.Drawing;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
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
        Told("ligada", quick, "IA:");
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
    /// dela porque a da IA ja apareceu. Depois a caixa some e volta, e cada fala volta com a legenda que tinha.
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
        run.Wait(s => s.Displayed == 5 && s.Pending == 0 && provider.Sent == 5, 8000, "as cinco legendas e as cinco respostas");
        Thread.Sleep(1100);
        List<Snapshot> seen;
        lock (run.History) seen = run.History.ToList();
        var journeys = texts.Select(t => Journey(seen, t).Replace(t, "")).ToList();
        Console.WriteLine($"   cinco de uma vez: {string.Join(" | ", journeys)}; {provider.Sent} pedidos ao tradutor, {ai.Asked} a IA");
        Assert(journeys.All(j => j is "IA:" or "pt:") && journeys.Count(j => j.StartsWith("IA:")) >= 3, "caminho das legendas");
        Equal(5, provider.Sent, "pedidos ao tradutor");
        int asked = ai.Asked;
        run.Frame = Spread();
        run.Wait(s => s.Blocks == 0, 5000, "tela vazia");
        lock (run.History) run.History.Clear();
        run.Frame = page;
        run.Wait(s => s.Displayed == 5, 5000, "as cinco de volta");
        Thread.Sleep(600);
        lock (run.History) seen = run.History.ToList();
        Equal(string.Join('|', journeys), string.Join('|', texts.Select(t => Journey(seen, t).Replace(t, ""))), "a caixa que voltou");
        Equal(asked, ai.Asked, "pedidos da caixa que voltou");
    }

    /// <summary>Fala digitada letra a letra: so a completa vai a IA, e a conversa guarda a legenda que ficou.</summary>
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
        foreach (var speech in speeches)
        {
            lock (run.History) run.History.Clear();
            for (int n = 1; n <= speech.Length; n++) { run.Frame = DialogueFrame("ミカ", speech[..n]); Thread.Sleep(45); }
            var watch = Stopwatch.StartNew();
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(speech[..^1])), 8000, speech);
            delays.Add(watch.ElapsedMilliseconds);
            Thread.Sleep(SlowTranslator + 500);
            lock (run.History) Equal("IA:", Journey(run.History, speech).Replace(speech, ""), speech);
        }
        Console.WriteLine($"   digitada: da ultima letra ate a legenda, {string.Join(" e ", delays)} ms; pedidos a IA: {ai.Texts}");
        Equal(string.Join('|', speeches), ai.Texts, "so a fala completa vai a IA");
        Equal("IA:" + speeches[1], game.Dialogue.Recent[^1].Shown, "conversa");
        Equal("IA:" + speeches[0], game.Dialogue.Recent[^2].Shown, "conversa");
    }

    /// <summary>
    /// Com o cenario andando sem parar, a legenda da IA sai antes da leitura seguinte, como a traducao que chega: nada pisca
    /// e nada troca.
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
        Equal("IA:|1", $"{journey}|{ai.Asked}", "cenario andando");
    }

    private static (Session Run, GameContext Game) Quickly(ScriptedProvider provider, ScriptedAi ai, PixelBuffer first, bool fast = true)
    {
        var game = new GameContext();
        game.Open("jogo");
        var run = new Session(first, provider, interval: 100, likeDxgi: true, game: game, refiner: Quick(game, ai, fast));
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(400);
        return (run, game);
    }

    /// <summary>As legendas da tela inteira, na ordem em que cada conjunto apareceu; "(nada)" = nenhuma depois da primeira.</summary>
    private static List<string> Screens(Session run)
    {
        var list = new List<string>();
        lock (run.History)
            foreach (var s in run.History)
            {
                var now = s.Captions.Count == 0 ? "(nada)" : string.Join(" / ", s.Captions.OrderBy(c => c.Source.Y).Select(c => c.Text));
                if (list.Count == 0 ? s.Captions.Count > 0 : list[^1] != now) list.Add(now);
            }
        return list;
    }

    private static void FastScenes()
    {
        const string a = "灯台の明かりが消えた。", b = "船はもう出てしまった。";
        ScriptedProvider Slow() => new() { AppliesTerms = true, DelayMs = SlowTranslator };

        // Registro que rola, com a linha nova em cima ou em baixo. A tela inteira pode ficar um instante sem legendas quando
        // muda (a rolagem ja fazia isso); o que se confere e a legenda de cada fala depois de lida no lugar novo.
        foreach (bool above in new[] { true, false })
        {
            var ai = new ScriptedAi { DelayMs = 200 };
            var (run, _) = Quickly(Slow(), ai, Spread());
            using (run)
            {
                run.Frame = Spread((a, 70, 300));
                run.Wait(s => s.Displayed == 1, 8000, "a primeira");
                lock (run.History) run.History.Clear();
                run.Frame = above ? Spread((b, 70, 300), (a, 70, 390)) : Spread((a, 70, 210), (b, 70, 300));
                run.Wait(s => s.Displayed == 2, 8000, "as duas");
                Thread.Sleep(SlowTranslator + 500);
                string journey;
                lock (run.History) journey = Journey(run.History.Where(s => s.Blocks == 2), a);
                Console.WriteLine($"   registro, a nova {(above ? "em cima" : "em baixo")}: {journey}; pedidos a IA: {ai.Texts}");
                Equal($"IA:{a}|{a}|{b}", $"{journey}|{ai.Texts}", "a fala que mudou de lugar");
                Assert(run.History.Where(s => s.Blocks == 2).All(s => s.Captions.Any(c => c.Text.Contains(a[..^1]))), "sumiu por uma passada");
            }
        }

        // A fala para no meio e continua: a legenda do comeco fica ate sair a da fala inteira.
        foreach (int pause in new[] { 700, 1000, 1400 })
        {
            const string start = "昨日の夜、あの森で不思議な", end = "光を見たんだ。";
            var ai = new ScriptedAi { DelayMs = QuickAi };
            var (run, game) = Quickly(Slow(), ai, DialogueFrame("ミカ", ""));
            using (run)
            {
                game.SaveTerm(new Term("ミカ", "Mika"));
                for (int n = 1; n <= start.Length; n++) { run.Frame = DialogueFrame("ミカ", start[..n]); Thread.Sleep(40); }
                Thread.Sleep(pause);
                for (int n = 1; n <= end.Length; n++) { run.Frame = DialogueFrame("ミカ", start + end[..n]); Thread.Sleep(40); }
                Thread.Sleep(SlowTranslator + 700);
                var seen = Screens(run).Select(t => t.Split(" / ").FirstOrDefault(c => c.Contains("昨日")) ?? "(nada)").SkipWhile(t => t == "(nada)").ToList();
                seen = seen.Where((t, i) => i == 0 || seen[i - 1] != t).ToList();
                Console.WriteLine($"   pausa de {pause} ms no meio: {string.Join(" > ", seen)}");
                Equal($"IA:{start}{end}", seen[^1], "a que fica");
                Assert(!seen.Contains("(nada)") && seen.Count <= 2, "piscou: " + string.Join(" > ", seen));
                Equal(start + end, game.Dialogue.Recent[^1].Original, "conversa");
            }
        }

        // O tradutor cai durante a pausa: a legenda do comeco nao pisca a cada nova tentativa dele. Se a IA tambem recusa a fala
        // inteira, ela sai uma vez so, depois de mais tempo do que uma resposta normal levaria.
        foreach (bool refuses in new[] { false, true })
        {
            const string start = "昨日の夜、あの森で不思議な", end = "光を見たんだ。";
            var provider = Slow();
            var ai = new ScriptedAi { DelayMs = QuickAi };
            var (run, _) = Quickly(provider, ai, DialogueFrame("", ""));
            using (run)
            {
                for (int n = 1; n <= start.Length; n++) { run.Frame = DialogueFrame("", start[..n]); Thread.Sleep(40); }
                run.Wait(s => s.Captions.Any(c => c.Text == "IA:" + start), 8000, "a legenda do comeco");
                (provider.Fail, provider.DelayMs) = (true, 100);
                if (refuses) ai.Refuse = _ => AiRejection.Misread;
                for (int n = 1; n <= end.Length; n++) { run.Frame = DialogueFrame("", start + end[..n]); Thread.Sleep(40); }
                Thread.Sleep(3500);
                if (refuses)
                {
                    Assert(run.Latest.Captions.Any(c => c.Text == "IA:" + start), "saiu cedo demais: " + string.Join(" > ", Screens(run)));
                    Thread.Sleep(3500);
                }
                var seen = Screens(run);
                Console.WriteLine($"   tradutor fora do ar na pausa, IA {(refuses ? "recusa" : "responde")}: {string.Join(" > ", seen)}");
                Equal($"IA:{start} > {(refuses ? "(nada)" : $"IA:{start}{end}")}", string.Join(" > ", seen), "legenda do comeco");
            }
        }

        // Um texto curto da lugar a outro de uma vez, no mesmo canto. O novo nao e o antigo com mais letras: fica sem legenda
        // ate a dele chegar, e o que e de menu continua so com o tradutor. A leitura da letra solta ("e") tambem nao e legenda da fala.
        {
            var ai = new ScriptedAi { DelayMs = QuickAi };
            var (run, _) = Quickly(Slow(), ai, Spread());
            using (run)
                foreach (var (old, next) in new[] { ("え？", "灯台の明かりが消えた。"), ("What?", "What are you doing in my house?"), ("On", "Off"), ("ミカ", "ユウタ"), ("武器", "アクセサリー"), ("え", "えっと、橋がまた落ちたんだって。") })
                {
                    run.Frame = Spread((old, 70, 560));
                    run.Wait(s => s.Captions.Any(c => s.Regions.First(r => r.Id == c.BlockId).Original.Length <= old.Length), 8000, old);
                    lock (run.History) run.History.Clear();
                    run.Frame = Spread((next, 70, 560));
                    run.Wait(s => s.Captions.Any(c => c.Text.Contains(next[..^1])), 8000, next);
                    var seen = Screens(run);
                    Console.WriteLine($"   {old} da lugar a {next}: {string.Join(" > ", seen)}");
                    lock (run.History)
                        Equal("", string.Join(" | ", run.History.SelectMany(s => s.Captions.Where(c => s.Regions.First(r => r.Id == c.BlockId).Original.Length > old.Length).Select(c => c.Text))
                            .Where(t => !t.Contains(next[..^1])).Distinct()), "legenda do texto antigo em cima do novo");
                }
            Assert(!ai.Texts.Contains("アクセサリ"), "menu foi a IA: " + ai.Texts);
        }

        // Um grito no alto; a resposta atrasada do tradutor para ele nao apaga a conversa que comecou em baixo.
        {
            const string shout = "だれか助けてくれ。", first = "ネイナは昨日ここにいたよ。", second = "もう帰ったと思うけどね。";
            var ai = new ScriptedAi { DelayMs = 250 };
            var (run, _) = Quickly(Slow(), ai, Spread());
            using (run)
            {
                run.Frame = Spread((shout, 70, 40));
                Thread.Sleep(800);
                run.Frame = Spread((shout, 70, 40), (first, 70, 600));
                Thread.Sleep(1300);
                run.Frame = Spread((shout, 70, 40), (second, 70, 600));
                Thread.Sleep(1200);
                AiRequest asked;
                lock (ai.Requests) asked = ai.Requests.Last(r => r.Text == second);
                Console.WriteLine($"   grito e conversa: a segunda fala foi a IA depois de [{string.Join('|', asked.Previous.Select(p => p.Source))}]");
                Equal(first, string.Join('|', asked.Previous.Select(p => p.Source)), "contexto");
            }
        }

        // "Traduzir de novo": primeiro a do tradutor, que a da IA escondia; depois a do outro servico.
        foreach (int wait in new[] { 0, SlowTranslator + 300 })
        {
            var google = new ScriptedProvider { Name = "Google", DelayMs = SlowTranslator, Reply = _ => "A do Google." };
            var other = new ScriptedProvider { Name = "MyMemory", DelayMs = 50, Reply = _ => "A da MyMemory." };
            var game = new GameContext();
            game.Open("jogo");
            using var run = new Session(Spread(), new FallbackProvider(google, other), interval: 100, likeDxgi: true, game: game, refiner: Quick(game, new ScriptedAi { DelayMs = QuickAi, Reply = _ => "A da IA." }));
            run.Wait(s => s.State is EngineState.Running, 60000, "motor");
            Thread.Sleep(400);
            run.Frame = Spread((a, 70, 560));
            run.Wait(s => s.Captions.Any(c => c.Text == "A da IA."), 8000, "a da IA");
            Thread.Sleep(wait);
            Equal("A do Google.|1|0", $"{run.Again(a)}|{google.Sent}|{other.Sent}", "primeira vez");
            run.Wait(s => s.Captions.Any(c => c.Text == "A do Google."), 3000, "a do Google na tela");
            Equal("A da MyMemory.|1|1", $"{run.Again(a)}|{google.Sent}|{other.Sent}", "segunda vez");
            run.Wait(s => s.Captions.Any(c => c.Text == "A da MyMemory."), 3000, "a da MyMemory na tela");
        }
        Console.WriteLine("   Traduzir de novo: a do tradutor sem pedido novo, depois a do outro servico");

        // Com a opcao desligada no meio da sessao, a fala volta ja com a do tradutor: "Traduzir de novo" vai direto ao outro servico.
        {
            const string bare = "橋がまた落ちたんだって";
            var google = new ScriptedProvider { Name = "Google", DelayMs = 600, Reply = _ => "A do Google." };
            var other = new ScriptedProvider { Name = "MyMemory", DelayMs = 50, Reply = _ => "A da MyMemory." };
            var game = new GameContext();
            game.Open("jogo");
            bool on = true;
            var refiner = new ContextRefiner(game, new ScriptedAi { DelayMs = 100, Reply = _ => "A da IA." }, () => "m", _diagnostics, fast: () => Volatile.Read(ref on));
            using var run = new Session(Spread(), new FallbackProvider(google, other), interval: 100, likeDxgi: true, game: game, refiner: refiner);
            run.Wait(s => s.State is EngineState.Running, 60000, "motor");
            Thread.Sleep(400);
            run.Frame = Spread((bare, 70, 560));
            run.Wait(s => s.Captions.Any(c => c.Text == "A da IA.") && s.Pending == 0, 8000, "a da IA");
            Thread.Sleep(900);
            run.Frame = Spread();
            run.Wait(s => s.Blocks == 0, 5000, "tela vazia");
            Volatile.Write(ref on, false);
            run.Frame = Spread((bare, 70, 560));
            run.Wait(s => s.Captions.Any(c => c.Text == "A do Google."), 5000, "a do Google");
            Equal("A da MyMemory.|1", $"{run.Again(bare)}|{other.Sent}", "opcao desligada no meio da sessao");
        }

        // O bate-papo ja em portugues, num jogo em ingles: a legenda da IA nao fica em cima dele.
        {
            const string english = "Where did you put the lantern?", local = "Aperte start para jogar comigo.";
            var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = 300, Language = t => t == local ? "pt" : "en" };
            var ai = new ScriptedAi { DelayMs = 50 };
            var (run, _) = Quickly(provider, ai, Spread());
            using (run)
            {
                run.Frame = Spread((english, 70, 560));
                Thread.Sleep(900);
                run.Frame = Spread((english, 70, 560), (local, 70, 60));
                Thread.Sleep(1200);
                Equal("IA:" + english, string.Join('|', run.Latest.Captions.Select(c => c.Text)), "texto ja em portugues");
            }
        }
    }

    /// <summary>
    /// Doze falas novas, uma por vez, com o tradutor em 1700 ms e a IA em 440 (as medianas medidas com o Google e o modelo
    /// de verdade em japones). Da mudanca na tela ate a primeira legenda, e ate a que fica.
    /// </summary>
    private static void FastTimes()
    {
        string[] lines =
        [
            "灯台の明かりが消えた。", "橋がまた落ちたんだって。", "だれも鍵を持っていないよ。", "今夜は星がきれいだね。", "船はもう出てしまった。", "昨日の雨で道が崩れた。",
            "ここには誰も来ないよ。", "火を消さないでくれ。", "先生には内緒にしてね。", "あの山の向こうに村がある。", "もう帰る時間だよ。", "窓の外で音がしたんだ。",
        ];
        var medians = new Dictionary<bool, (double First, double Final)>();
        foreach (bool talk in new[] { false, true })
            foreach (bool fast in new[] { false, true })
            {
                var ai = new ScriptedAi { DelayMs = 440 };
                var watch = new Stopwatch();
                var (run, _) = Quickly(new() { AppliesTerms = true, DelayMs = 1700 }, ai, Spread(), fast);
                List<double> first = [], final = [];
                using (run)
                {
                    var marks = new List<(double At, string Text)>();
                    run.Published = s =>
                    {
                        var text = string.Join('|', s.Captions.Select(c => c.Text));
                        lock (marks) if (text.Length > 0 && (marks.Count == 0 || marks[^1].Text != text)) marks.Add((watch.Elapsed.TotalMilliseconds, text));
                    };
                    for (int i = 0; i < lines.Length; i++)
                    {
                        run.Frame = Spread();
                        run.Wait(s => s.Blocks == 0, 5000, "tela vazia");
                        Thread.Sleep(100);
                        lock (marks) marks.Clear();
                        watch.Restart();
                        // Conversa: a mesma caixa, e cada fala tem a de antes como contexto. Soltas: cada uma num canto.
                        run.Frame = Spread((lines[i], 70, talk ? 560 : i % 2 == 0 ? 60 : 560));
                        Thread.Sleep(2700);
                        lock (marks)
                        {
                            Assert(marks.Count > 0 && marks[^1].Text.EndsWith(lines[i]), "sem legenda: " + lines[i]);
                            first.Add(marks[0].At);
                            final.Add(marks[^1].At);
                        }
                    }
                }
                double Median(List<double> of) { var s = of.Order().ToList(); return (s[(s.Count - 1) / 2] + s[s.Count / 2]) / 2; }
                Console.WriteLine($"   {(talk ? "em conversa" : "soltas"),-11} {(fast ? "ligada" : "desligada"),-9}: primeira {Median(first):F0} ms (maior {first.Max():F0}), a que fica {Median(final):F0} ms (maior {final.Max():F0}); {lines.Length} falas, {ai.Asked} pedidos a IA");
                if (!talk) medians[fast] = (Median(first), Median(final));
            }
        Assert(medians[true].First < medians[false].First - 800 && medians[true].Final < medians[false].Final - 800, "a legenda rapida nao adiantou");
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
