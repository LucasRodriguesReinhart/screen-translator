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

/// <summary>Cenarios do caminho da traducao (o ciclo e a leitura ficam em Offline.cs).</summary>
public static partial class Offline
{
    private static PixelBuffer CounterFrame(int score, int hp) => Draw(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
        Text(g, "Press E to open the door", 20, Color.White, 980, 590);
        Text(g, $"Score: {score}", 26, Color.White, 30, 520);
        Text(g, $"HP {hp} / 300", 26, Color.White, 30, 590);
    });

    /// <summary>Nome e fala na mesma fonte e colados, como em muitos RPGs: o caso em que o nome virava parte da frase.</summary>
    private static PixelBuffer SameSizeFrame(string name, string text) => Draw(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(36, 44, 64));
        using var box = new SolidBrush(Color.FromArgb(14, 16, 30));
        g.FillRectangle(box, 40, 500, 1200, 190);
        Text(g, name, 34, Color.Gold, 70, 515, "Yu Gothic UI");
        Text(g, text, 34, Color.White, 70, 560, "Yu Gothic UI");
    });

    private static void Speakers()
    {
        var provider = new FakeProvider { DelayMs = 100 };
        var game = new GameContext();
        game.Open("jogo");
        using var run = new Session(SameSizeFrame("ユウタ", "昨日の夜、光を見たんだ。"), provider, interval: 100, likeDxgi: true, game: game);
        run.Wait(s => s.Displayed > 0 && s.Pending == 0, 60000, "primeira fala");
        Console.WriteLine($"   primeira caixa: {string.Join(" | ", run.Latest.Regions.Select(r => r.Original))}");
        foreach (var (name, text, key) in new[]
        {
            ("ユウタ", "もちろん一緒に行くよ。", "もちろん"), ("ユウタ", "でも先生には内緒だ。", "内緒"), ("ミカ", "「早く来てね。」", "早く"),
        })
        {
            run.Frame = SameSizeFrame(name, text);
            var s = run.Wait(x => x.Captions.Any(c => c.Text.Contains(key)) && x.Pending == 0, 10000, text);
            Assert(s.Regions.Any(r => r.Original == name) && s.Regions.All(r => r.Original == name || !r.Original.Contains(name)),
                "nome colado na fala: " + string.Join(" | ", s.Regions.Select(r => r.Original)));
            Thread.Sleep(300);
        }
        var talk = game.Dialogue.Recent;
        Console.WriteLine($"   conversa: {string.Join(" | ", talk.Select(l => $"{l.Speaker ?? "?"}: {l.Original}"))}");
        Equal("ユウタ,ユウタ,ミカ", string.Join(',', talk.TakeLast(3).Select(l => l.Speaker)), "quem falou");
        // "pt:ユウタ" nao soa como ユウタ para a regra: aqui so interessa que o nome foi percebido.
        Assert(game.Suggestions.Any(s => s.Source == "ユウタ" && s.Origin == SuggestionOrigin.Speaker), "o nome do rotulo vira sugestao");
    }

    /// <summary>
    /// A pessoa inclui um termo com a fala na tela: a legenda e trocada sem sumir em nenhum quadro, e o
    /// texto sem o termo nao e pedido de novo.
    /// </summary>
    private static void LiveTerm()
    {
        var game = new GameContext();
        game.Open("jogo");
        var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = 300, MaxItems = 16 };
        using var run = new Session(DialogueFrame("ティファ", "「クラウドが森で待っている。」"), provider, interval: 100, likeDxgi: true, game: game);
        run.Wait(s => s.Displayed >= 2 && s.Pending == 0, 60000, "primeira tela");
        int sent = provider.Sent;
        lock (run.History) run.History.Clear();
        var watch = Stopwatch.StartNew();
        Equal(null, game.SaveTerm(new Term("クラウド", "Cloud")));
        run.Wait(s => s.Captions.Any(c => c.Text.Contains("pt:「Cloudが")), 5000, "fala com o termo");
        Console.WriteLine($"   do termo salvo ate a legenda nova: {watch.ElapsedMilliseconds} ms (o tradutor de mentira leva 300)");
        Equal(sent + 1, provider.Sent, "so a fala com o termo e pedida");
        Equal(null, game.Correct("「クラウドが森で待っている。」", "Cloud espera na mata.", "pt-BR"));
        run.Wait(s => s.Captions.Any(c => c.Text.Contains("Cloud espera na mata.")), 2000, "correcao");
        Equal(null, game.SaveTerm(new Term("ティファ", "Tifa")));
        run.Wait(s => s.Captions.Any(c => c.Text == "Tifa"), 2000, "nome no rotulo");
        Equal(sent + 1, provider.Sent, "correcao e rotulo nao gastam pedido");
        List<Snapshot> seen;
        lock (run.History) seen = run.History.ToList();
        Equal(0, seen.Count(s => s.Displayed < 2), "quadros em que alguma legenda sumiu");
    }

    private const string Holding = "Esperando a fala";

    /// <summary>O placar que ganha um digito (99 e 100) ou muda depressa nao pode ser tomado por fala sendo digitada.</summary>
    private static void FastCounters()
    {
        static PixelBuffer Frame(int score) => Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(18, 24, 38));
            Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
            Text(g, $"SCORE {score}", 30, Color.White, 60, 520);
        });
        foreach (var (from, every, count) in new[] { (95, 1000, 12), (101, 150, 40) })
        {
            using var run = new Session(Frame(from), new FakeProvider { DelayMs = 250 }, interval: 100, likeDxgi: true);
            run.Wait(s => s.Displayed >= 2 && s.Pending == 0, 60000, "primeira tela");
            lock (run.History) run.History.Clear();
            for (int i = 1; i <= count; i++) { run.Frame = Frame(from + i); Thread.Sleep(every); }
            List<RegionReport> read;
            lock (run.History) read = run.History.SelectMany(s => s.Regions).Where(r => r.Original.StartsWith("SCORE")).ToList();
            int empty = read.Count(r => r.Translation == null);
            Console.WriteLine($"   {from} a {from + count}, um valor a cada {every} ms: contador lido {read.Count} vezes, {empty} sem legenda");
            Assert(read.Count > 0, "contador nao foi lido");
            Equal(0, empty, "contador sem legenda");
        }
    }

    /// <summary>
    /// Legendas que surgem inteiras e sem ponto final, com o cenario andando atras: esperar por letras
    /// que nao vem atrasava cada uma em perto de um segundo. A comparacao e com a espera desligada: o
    /// movimento em si ja custa releituras, e isso nao e da espera.
    /// </summary>
    private static void MovingScenery()
    {
        string[] lines =
        {
            "We should leave before dawn", "The bridge has fallen again", "Nobody opened that door", "Bring the lantern with you", "They crossed the frozen lake",
            "Every tower burned last night", "Hide behind the old wagon", "Your brother sent this letter", "Stay close and keep quiet", "The captain wants an answer",
        };
        var medians = new List<long>();
        foreach (var (moving, wait) in new[] { (false, true), (true, false), (true, true) })
        {
            int tick = 0;
            string current = "";
            PixelBuffer Frame() => Draw(1280, 720, g =>
            {
                g.Clear(Color.FromArgb(24, 40, 60));
                if (moving)
                    for (int k = 0; k < 24; k++)
                    {
                        using var b = new SolidBrush(Color.FromArgb(30 + k * 2, 60, 80));
                        g.FillRectangle(b, (k * 60 + tick * 7) % 1300, 480 + k * 9 % 200, 26, 40);
                    }
                if (current.Length > 0) Text(g, current, 34, Color.White, 200, 590);
            });
            using var run = new Session(Frame(), new FakeProvider { DelayMs = 100 }, interval: 100, likeDxgi: true, waitForTyping: wait);
            run.Wait(s => s.State is EngineState.Running, 60000, "motor");
            Thread.Sleep(800);
            var delays = new List<long>();
            int held = 0;
            foreach (var line in lines)
            {
                current = line;
                long shown = -1;
                lock (run.History) run.History.Clear();
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 2000)
                {
                    tick++;
                    run.Frame = Frame();
                    if (shown < 0 && run.Latest.Captions.Any(c => c.Text.Contains(line[^9..]))) shown = watch.ElapsedMilliseconds;
                    Thread.Sleep(20);
                }
                Assert(shown >= 0, "sem legenda: " + line);
                delays.Add(shown);
                lock (run.History) if (run.History.Any(s => s.Regions.Any(r => r.Reason?.StartsWith(Holding) == true))) held++;
            }
            delays.Sort();
            medians.Add(delays[delays.Count / 2]);
            Console.WriteLine($"   fundo {(moving ? "em movimento" : "parado")}, espera {(wait ? "ligada" : "desligada")}: ate a legenda, mediana {medians[^1]} ms, maximo {delays[^1]} ms; seguradas a toa: {held} de {lines.Length}");
            Equal(0, held, "legendas inteiras seguradas como se fossem digitadas");
        }
        Assert(medians[2] <= medians[1] + 150, "a espera pela digitacao atrasa legendas inteiras");
    }

    private static void Nameplates()
    {
        foreach (var name in new[] { "ユイ", "さくら" })
            foreach (var (small, big, below) in new[] { (20, 36, 26), (20, 34, 22), (18, 34, 24), (22, 38, 30), (18, 32, 28), (20, 36, 34) })
            {
                using var run = new Session(Draw(1280, 720, g =>
                {
                    g.Clear(Color.FromArgb(36, 44, 64));
                    Text(g, name, small, Color.Gold, 74, 540, "Yu Gothic UI");
                    Text(g, "明日は雨が降るらしいよ。", big, Color.White, 70, 540 + below, "Yu Gothic UI");
                }), new FakeProvider { DelayMs = 50 }, interval: 100, likeDxgi: true);
                var seen = run.Wait(s => s.Displayed > 0 && s.Pending == 0, 60000, "placa");
                Assert(seen.Regions.Any(r => r.Original == name), $"{name} ({small} px sobre {big} px, distancia {below}) sumiu: {string.Join(" | ", seen.Regions.Select(r => $"{r.Original} {r.Bounds}"))}");
            }
        Console.WriteLine("   12 disposicoes de nome pequeno sobre a fala: nenhum nome sumiu");
    }

    /// <summary>As palavras que podem ser nome sao perguntadas juntas, depois das falas, e nao uma por pedido.</summary>
    private static void ManyNames()
    {
        var game = new GameContext();
        game.Open("jogo");
        var provider = new FakeProvider { DelayMs = 100 };
        using var run = new Session(Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(36, 44, 64));
            Text(g, "ユウタさんとミカさんとレンさんが来た。", 34, Color.White, 70, 300, "Yu Gothic UI");
            Text(g, "カイトさんとサヤさんとノボルさんは帰った。", 34, Color.White, 70, 480, "Yu Gothic UI");
        }), provider, interval: 100, likeDxgi: true, game: game);
        run.Wait(s => s.Displayed >= 2 && s.Pending == 0, 60000, "falas");
        run.Wait(_ => game.Suggestions.Count >= 6, 5000, "seis sugestoes");
        List<string> asked;
        lock (provider.Batches) asked = provider.Batches.Select(b => string.Join(' ', b)).ToList();
        Console.WriteLine("   pedidos: " + string.Join(" | ", asked));
        Equal(1, asked.Count(b => !b.Contains('さ')), "pedidos so de nomes");
    }

    private sealed record Told(string Captions, double Median, int Blank);

    /// <summary>Cinco falas seguidas; devolve as legendas que passaram pela tela, na ordem, e quanto cada primeira demorou.</summary>
    private static Told Tell(ScriptedAi? ai)
    {
        var speeches = new[] { "ネイナはどこにいるの。", "あいつなら先に行ったよ。", "一人で大丈夫かしら。", "心配はいらないさ。", "それなら急ぎましょう。" };
        var game = new GameContext();
        game.Open("jogo");
        // Nome conhecido: o rotulo nao se junta a fala. Sem genero, a primeira fala da cena nao tem por que ir a IA.
        game.SaveTerm(new Term("ミカ", "Mika"));
        var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = 200 };
        var refiner = ai == null ? null : new ContextRefiner(game, ai, () => "m", _diagnostics);
        using var run = new Session(DialogueFrame("ミカ", ""), provider, interval: 100, likeDxgi: true, game: game, refiner: refiner);
        run.Wait(s => s.State is EngineState.Running, 60000, "motor");
        Thread.Sleep(400);
        var captions = new List<string>();
        var delays = new List<double>();
        int blank = 0;
        foreach (var speech in speeches)
        {
            lock (run.History) run.History.Clear();
            var watch = Stopwatch.StartNew();
            run.Frame = DialogueFrame("ミカ", speech);
            bool Shows(Snapshot s) => s.Regions.Any(r => r.Original == speech && r.Translation != null);
            run.Wait(Shows, 8000, speech);
            delays.Add(watch.Elapsed.TotalMilliseconds);
            Thread.Sleep(700);
            List<Snapshot> seen;
            lock (run.History) seen = run.History.SkipWhile(s => !Shows(s)).ToList();
            blank += seen.Count(s => !s.Captions.Any(c => c.Text.Contains(speech[..^1])));
            string? last = null;
            foreach (var s in seen)
                if (s.Regions.FirstOrDefault(r => r.Original == speech)?.Translation is { } now && now != last) captions.Add(last = now);
        }
        delays.Sort();
        return new Told(string.Join(" | ", captions), delays[delays.Count / 2], blank);
    }

    /// <summary>
    /// A primeira legenda com a IA fora do ar, muda, quebrada ou recusada e a mesma, e sai no mesmo tempo, de quando nao ha IA.
    /// Lenta, ela troca a legenda no lugar uma vez; rapida, a legenda ja nasce dela, sem troca nenhuma na tela.
    /// </summary>
    private static void Refined()
    {
        var alone = Tell(null);
        Console.WriteLine($"   sem IA: primeira legenda em {alone.Median:F0} ms; {alone.Captions}");
        foreach (var (name, ai) in new (string, ScriptedAi)[]
        {
            ("fora do ar", new() { Refuse = _ => AiRejection.Unreachable }), ("quebrada", new() { Broken = true }),
            ("muda", new() { DelayMs = 60_000, LimitMs = 1000 }), ("recusada", new() { DelayMs = 100, Refuse = _ => AiRejection.LostTerm }),
        })
        {
            var told = Tell(ai);
            Console.WriteLine($"   {name}: primeira legenda em {told.Median:F0} ms, {ai.Asked} pedidos");
            Assert(ai.Asked >= 2, name + ": a IA nem foi usada");
            Equal(alone.Captions, told.Captions, name + ": legendas");
            Equal(0, told.Blank, name + ": quadros sem legenda");
            // Folga larga: a maquina de teste roda outras coisas. O que importa e nao somar o tempo da IA (1 s na muda).
            Assert(told.Median < alone.Median + 250, $"{name}: a primeira legenda atrasou de {alone.Median:F0} para {told.Median:F0} ms");
        }
        var slow = Tell(new ScriptedAi { DelayMs = 450 });
        Console.WriteLine($"   lenta: primeira legenda em {slow.Median:F0} ms; {slow.Captions}");
        Equal(0, slow.Blank, "lenta: quadros sem legenda");
        Equal(alone.Captions.Split(" | ")[0] + " | " + string.Join(" | ", alone.Captions.Split(" | ").Skip(1).Select(c => c + " | IA:" + c["pt:".Length..])), slow.Captions, "lenta: uma troca por fala");
        Assert(slow.Median < alone.Median + 250, "lenta: a primeira legenda atrasou");
        var quick = Tell(new ScriptedAi { DelayMs = 30 });
        Console.WriteLine($"   rapida: primeira legenda em {quick.Median:F0} ms; {quick.Captions}");
        Equal(0, quick.Blank, "rapida: quadros sem legenda");
        Equal(5, quick.Captions.Split(" | ").Length, "rapida: trocas na tela");
        Equal(4, quick.Captions.Split(" | ").Count(c => c.StartsWith("IA:")), "rapida: falas da IA");
    }

    /// <summary>
    /// A legenda da IA e o que acontece em volta dela: a correcao da pessoa ganha da resposta que ainda vinha; nome aprendido
    /// sozinho nao troca a legenda; a caixa de duas falas que some e volta ja volta com as mesmas legendas; e a resposta
    /// inutil do tradutor nao apaga a legenda que nasceu da IA.
    /// </summary>
    private static void RefinedChanges()
    {
        static PixelBuffer Two(string? upper, string? lower) => Draw(1280, 720, g =>
        {
            g.Clear(Color.FromArgb(36, 44, 64));
            Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
            if (upper != null) Text(g, upper, 34, Color.White, 70, 515, "Yu Gothic UI");
            if (lower != null) Text(g, lower, 34, Color.White, 70, 600, "Yu Gothic UI");
        });
        var game = new GameContext();
        game.Open("jogo");
        const string useless = "そろそろ帰りましょう。";
        var provider = new ScriptedProvider { AppliesTerms = true, DelayMs = 200, Reply = t => t == "バレット" ? "Barrett" : t == useless ? t : "pt:" + t };
        var ai = new ScriptedAi { DelayMs = 500 };
        var refiner = new ContextRefiner(game, ai, () => "m", _diagnostics);
        using var run = new Session(Two(null, "ネイナはどこにいるの。"), provider, interval: 100, likeDxgi: true, game: game, refiner: refiner);
        run.Wait(s => s.Regions.Any(r => r.Original == "ネイナはどこにいるの。" && r.Translation != null), 60000, "primeira fala");

        // As legendas por que a fala passou, na ordem, ate a tela sossegar.
        string Passed(string speech)
        {
            List<Snapshot> seen;
            lock (run.History) seen = run.History.ToList();
            var list = new List<string>();
            foreach (var s in seen)
                if (s.Regions.FirstOrDefault(r => r.Original == speech) is { } region && (region.Translation ?? (list.Count > 0 ? "(nada)" : null)) is { } now && (list.Count == 0 || list[^1] != now)) list.Add(now);
            return string.Join(" > ", list);
        }
        void Show(PixelBuffer frame) { lock (run.History) run.History.Clear(); run.Frame = frame; }
        void Reach(string speech, string caption) => run.Wait(s => s.Regions.Any(r => r.Original == speech && r.Translation == caption), 8000, $"{speech} como {caption}");

        const string first = "あいつなら先に行ったよ。";
        Show(Two(null, first));
        Reach(first, "pt:" + first);
        Equal(null, game.Correct(first, "Ela já foi.", "pt-BR"));
        Reach(first, "Ela já foi.");
        Thread.Sleep(1200);
        Equal($"pt:{first} > Ela já foi.", Passed(first), "correcao com a resposta a caminho");

        foreach (var speech in new[] { "バレットが来たんだ。", "バレットは強いからね。" }) { Show(Two(null, speech)); Reach(speech, "IA:" + speech); }
        const string third = "それでもバレットを待つのか。";
        Show(Two(null, third));
        ai.DelayMs = 100;
        Reach(third, "IA:" + third);
        Assert(SpinWait.SpinUntil(() => game.Active.Find(third) != null, 5000), "o nome nao foi aprendido");
        Thread.Sleep(1000);
        Console.WriteLine($"   nome aprendido com a fala na tela: {Passed(third)}");
        Assert(Passed(third).EndsWith("IA:" + third) && Passed(third).Split("IA:").Length == 2, "a legenda da IA foi e voltou: " + Passed(third));

        const string upper = "先に行ってくれるかな。", lower = "もう時間がないからね。";
        Show(Two(upper, lower));
        Reach(upper, "IA:" + upper);
        Reach(lower, "IA:" + lower);
        int asked = ai.Asked;
        Show(Two(null, null));
        run.Wait(s => !s.Regions.Any(r => r.Original == upper || r.Original == lower), 5000, "caixa escondida");
        Show(Two(upper, lower));
        Reach(upper, "IA:" + upper);
        Reach(lower, "IA:" + lower);
        Thread.Sleep(600);
        Equal($"IA:{upper} / IA:{lower}", $"{Passed(upper)} / {Passed(lower)}", "a caixa que voltou");
        Equal(asked, ai.Asked, "pedidos da caixa que voltou");

        (ai.DelayMs, provider.DelayMs) = (30, 700);
        Show(Two(null, useless));
        Reach(useless, "IA:" + useless);
        Thread.Sleep(900);
        Equal(null, game.SaveTerm(new Term("ゼル", "Zell")));
        Thread.Sleep(600);
        Equal("IA:" + useless, Passed(useless), "resposta inutil do tradutor");
    }

    private static bool IsCounter(string text) => text.StartsWith("Score") || text.StartsWith("HP");

    /// <summary>
    /// Placar e vida mudando de valor: um pedido por molde, nao um por valor, e a legenda do
    /// valor novo sai na mesma leitura, sem ficar um tempo vazia esperando o tradutor.
    /// </summary>
    private static void Counters()
    {
        const int values = 10;
        var provider = new FakeProvider { DelayMs = 250 };
        using var run = new Session(CounterFrame(1250, 120), provider, interval: 100, likeDxgi: true);
        run.Wait(s => s.Displayed >= 4 && s.Pending == 0, 60000, "primeira tela");
        lock (run.History) run.History.Clear();

        var delays = new List<long>();
        for (int i = 1; i < values; i++)
        {
            int score = 1250 + i * 37, hp = 120 - i * 7;
            var watch = Stopwatch.StartNew();
            run.Frame = CounterFrame(score, hp);
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(score.ToString())) && s.Captions.Any(c => c.Text.Contains($"HP {hp} ")),
                10000, $"legendas de {score} e {hp}");
            delays.Add(watch.ElapsedMilliseconds);
            Thread.Sleep(250);
        }

        List<Snapshot> seen;
        lock (run.History) seen = run.History.ToList();
        List<string> sent;
        lock (provider.Batches) sent = provider.Batches.SelectMany(b => b).Where(IsCounter).ToList();
        var read = seen.SelectMany(s => s.Regions).Select(r => r.Original).Where(IsCounter).Distinct().ToList();
        int patterns = read.Append("Score: 1250").Append("HP 120 / 300")
            .Select(t => NumberTemplate.Pattern(TextFilters.ForTranslation(t), "pt-BR")).Distinct().Count();
        // Trecho do contador lido e ainda sem legenda: e o que o jogador veria piscar a cada valor.
        int waiting = seen.Sum(s => s.Regions.Count(r => IsCounter(r.Original) && r.Translation == null));
        int wrong = seen.Sum(s => s.Regions.Count(r => IsCounter(r.Original) && r.Translation != null &&
                                                      r.Translation != "pt:" + TextFilters.ForTranslation(r.Original)));
        delays.Sort();
        Console.WriteLine($"   {values} valores de placar e de vida ({read.Count} textos lidos apos o primeiro): {sent.Count} pedidos ao tradutor, {patterns} moldes");
        Console.WriteLine($"   da troca do numero ate as duas legendas novas: mediana {delays[delays.Count / 2]} ms, maximo {delays[^1]} ms");
        Console.WriteLine($"   leituras com o contador sem legenda: {waiting}; legendas com numero errado: {wrong}");
        Equal(0, wrong, "legenda com numero que nao e o da tela");
        Equal(patterns, sent.Count, "pedidos (um por molde)");
        Equal(0, waiting, "contador sem legenda esperando o tradutor");
    }
}
