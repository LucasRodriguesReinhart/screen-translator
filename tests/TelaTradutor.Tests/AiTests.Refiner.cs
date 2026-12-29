using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Text;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>IA de mentira: responde o que o roteiro mandar, depois do tempo que ele mandar.</summary>
public sealed class ScriptedAi : IContextTranslator
{
    public readonly List<AiRequest> Requests = new();
    public Func<AiRequest, string> Reply = r => "IA:" + r.Text;
    public Func<AiRequest, AiRejection> Refuse = _ => AiRejection.None;
    public int HttpStatus;
    public TimeSpan? RetryAfter;
    public int DelayMs, LimitMs = int.MaxValue, Canceled;
    public bool Broken;

    public int Asked { get { lock (Requests) return Requests.Count; } }
    public string Texts { get { lock (Requests) return string.Join('|', Requests.Select(r => r.Text)); } }

    public async Task<AiResult> TranslateAsync(AiRequest request, CancellationToken ct = default)
    {
        lock (Requests) Requests.Add(request);
        if (Broken) throw new InvalidOperationException("defeito de mentira");
        try { await Task.Delay(Math.Min(DelayMs, LimitMs), ct); }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref Canceled);
            return new AiResult(null, AiRejection.Canceled, default);
        }
        var why = DelayMs >= LimitMs ? AiRejection.Timeout : Refuse(request);
        return new AiResult(why == AiRejection.None ? Reply(request) : null, why, TimeSpan.FromMilliseconds(Math.Min(DelayMs, LimitMs))) { HttpStatus = HttpStatus, RetryAfter = RetryAfter };
    }
}

public static partial class AiTests
{
    private static DiagnosticsService Quiet() => new(Path.Combine(Path.GetTempPath(), "tt-testes-logs"));

    /// <summary>Um ContextRefiner com o jogo, a IA de mentira e a tela na mao do teste.</summary>
    private sealed class Scene
    {
        public readonly GameContext Game = new();
        public readonly ScriptedAi Ai = new();
        public readonly DiagnosticsService Diagnostics = Quiet();
        public readonly ContextRefiner Refiner;
        public readonly List<TextBlock> Screen = new();
        public string? Model = "m";
        public bool NamesWritten = true;
        public int Restarts, Changes;

        /// <summary>A legenda rapida: desligada, vale tudo o que ja valia antes dela.</summary>
        public bool Fast;

        public Scene(RefinerLimits? limits = null, string? source = null, bool fast = false)
        {
            Fast = fast;
            Game.Open("jogo");
            Refiner = new ContextRefiner(Game, Ai, () => Model, Diagnostics, limits, () => { Restarts++; return true; }, () => Fast);
            Refiner.Changed += () => Interlocked.Increment(ref Changes);
            Refiner.Enter("pt-BR", _ => source, _ => NamesWritten);
        }

        public static TextBlock Speech(string text, string? speaker = null, string? caption = null, int y = 560, string? language = null) => new()
        {
            Bounds = new RectI(70, y, 600, 34), Text = text, Lines = new(), Confidence = 0.95f, LineHeight = 34, Speaker = speaker,
            State = caption == null ? BlockState.Translating : BlockState.Translated, Translation = caption, Plain = caption, SourceLanguage = language,
        };

        /// <summary>Uma fala que ja passou, com a legenda dela.</summary>
        public void Past(string text, string shown, string? speaker = null) =>
            Game.Dialogue.Add(Speech(text, speaker, shown), shown, "jogo", Environment.TickCount64);

        /// <summary>O que o ciclo faz com o que Look devolve.</summary>
        public int Look()
        {
            Refiner.Hear(Screen);
            var ready = Refiner.Look(Screen.Where(b => b.State != BlockState.Rejected).ToList());
            foreach (var (block, text) in ready)
            {
                (block.State, block.Translation, block.Plain) = (BlockState.Translated, text, text);
                Game.Dialogue.Add(block, text, "jogo", Environment.TickCount64);
            }
            return ready.Count;
        }

        /// <summary>O que o ciclo faz quando chega a resposta do tradutor (null = uma que nao serve de legenda).</summary>
        public void Translate(TextBlock block, string? caption, string? language = null)
        {
            var kept = block.State == BlockState.Translated || caption == null ? Refiner.Kept(block, useless: caption == null) : null;
            if ((kept ?? caption) is not { } shown) block.State = BlockState.Rejected;
            else
            {
                (block.State, block.Translation, block.Plain, block.SourceLanguage) = (BlockState.Translated, shown, shown, language);
                Game.Dialogue.Add(block, shown, "jogo", Environment.TickCount64);
                if (kept == null) Refiner.TranslatorShown(TextFilters.ForTranslation(block.Text));
            }
            block.AwaitsTranslator = false;
            Look();
        }

        public TextBlock Show(string text, string? speaker = null, string? caption = null, int y = 560, string? language = null)
        {
            Screen.Clear();
            var block = Speech(text, speaker, caption, y, language);
            // No ciclo o texto e ouvido assim que e lido, antes de qualquer legenda.
            block.Spoken = Fast && SpokenLine.Is(block, [block]);
            Screen.Add(block);
            Look();
            return block;
        }

        public void WaitAnswer(int count = 1) => Assert(SpinWait.SpinUntil(() => Volatile.Read(ref Changes) >= count, 5000), $"a IA nao respondeu ({Changes} de {count})");
        public int this[AiCount what] => Diagnostics.Ai[what];
    }

    private static void Refiner()
    {
        Test("ia segunda etapa: so pede fala que depende do que veio antes", () =>
        {
            void Asks(bool expected, string text, string? speaker = "ミカ", string? caption = null, bool past = true, string? source = null, string? language = null, Action<Scene>? change = null)
            {
                var scene = new Scene(source: source);
                if (past) scene.Past(TextFilters.GuessLanguage(text) == null ? "Where is she?" : "ネイナはどこだ。", "Cadê ela?");
                change?.Invoke(scene);
                scene.Show(text, speaker, caption, language: language);
                bool asked = SpinWait.SpinUntil(() => scene.Ai.Asked > 0, expected ? 3000 : 60);
                Equal(expected, asked, $"'{text}' de {speaker ?? "ninguem"}");
            }
            Asks(true, "先に行ったよ。");
            Asks(true, "先に行ったよ", "ミカ");
            Asks(true, "先に行ったよ。", null);
            Asks(true, "「先に行ったよ」", null);
            Asks(false, "先に行ったよ", null); // sem falante e sem ponto: pode ser menu
            Asks(false, "先に行ったよ。", past: false);
            Asks(true, "疲れたよ。", past: false, change: s => s.Game.SaveTerm(new Term("ミカ", "Mika", Gender.Feminine)));
            Asks(false, "疲れたよ。", past: false, change: s => s.Game.SaveTerm(new Term("ミカ", "Mika")));
            Asks(false, "はい。");
            Asks(true, "Keep going.", source: "en");
            Asks(false, "Yes.", source: "en");
            Asks(false, new string('あ', 151) + "。");
            Asks(true, new string('あ', 148) + "。");
            // Em letras latinas a lingua so vem com a primeira legenda.
            Asks(false, "She went ahead.");
            Asks(true, "She went ahead.", caption: "Ele foi na frente.", language: "en");
            Asks(false, "先に行ったよ。", change: s => s.Model = null);
        });

        Test("ia segunda etapa: so entra sobre legenda que ja leva os nomes, e nunca sobre a correcao da pessoa", () =>
        {
            void Never(string why, Action<Scene> change)
            {
                var scene = new Scene();
                scene.Past("どこだ。", "Onde?");
                change(scene);
                scene.Show("ティファが行ったよ。", "ミカ", "Tifa foi.");
                Thread.Sleep(60);
                Equal(0, scene.Ai.Asked, why);
            }
            Never("tradutor que nao escreve os nomes", s => s.NamesWritten = false);
            Never("correcao", s => s.Game.Correct("ティファが行ったよ。", "A Tifa já foi.", "pt-BR"));
            Never("traduzir de novo", s => s.Refiner.Drop("ティファが行ったよ。"));
        });

        Test("ia segunda etapa: troca no lugar, uma vez so, e a conversa guarda o que ficou", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ？", "Cadê a Neina?", "隊長");
            scene.Ai.Reply = _ => "ela já foi na frente.";
            var block = scene.Show("あいつなら、先に行ったよ。", null, "Ele foi primeiro.");
            Equal("Ele foi primeiro.", block.Translation, "a legenda fica enquanto a IA pensa");
            scene.WaitAnswer();
            Equal(1, scene.Look());
            Equal("Ela já foi na frente.", block.Translation, "com a maiuscula da primeira");
            for (int i = 0; i < 5; i++) Equal(0, scene.Look(), "de novo");
            Equal(1, scene.Ai.Asked);
            Equal("Ela já foi na frente.", scene.Game.Dialogue.Recent[^1].Shown);
            var request = scene.Ai.Requests[0];
            Equal("ja|あいつなら、先に行ったよ。|隊長|ネイナはどこだ？|Cadê a Neina?", $"{request.SourceLanguage}|{request.Text}|{request.Previous[0].Speaker}|{request.Previous[0].Source}|{request.Previous[0].Shown}");
            Equal(1, scene[AiCount.Swapped]);
            Equal("IA: 1 pedido, 0 legendas primeiro, 1 troca", scene.Diagnostics.Ai.Summary);
        });

        Test("ia segunda etapa: igual fora pontuacao e caixa nao troca; recusa deixa a legenda", () =>
        {
            var scene = new Scene();
            scene.Past("行くのか。", "Você vai?");
            scene.Ai.Reply = _ => "ela já foi";
            var block = scene.Show("もう行ったよ。", null, "Ela já foi!");
            scene.WaitAnswer();
            Equal(0, scene.Look());
            Equal("Ela já foi!", block.Translation);
            Equal(1, scene[AiCount.Same]);
            scene.Ai.Refuse = _ => AiRejection.LostTerm;
            block = scene.Show("まだ来ないよ。", null, "Ainda não veio.");
            Assert(SpinWait.SpinUntil(() => scene.Diagnostics.Ai[AiRejection.LostTerm] == 1, 3000), "recusa sem conta");
            Equal(0, scene.Look());
            Equal("Ainda não veio.", block.Translation);
            Assert(scene.Diagnostics.Report().Contains("nome perdido 1"), scene.Diagnostics.Report());
        });

        Test("ia segunda etapa: se a IA responde antes do tradutor, a legenda ja nasce dela", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.Reply = _ => "Ela já foi.";
            var block = scene.Show("先に行ったよ。");
            scene.WaitAnswer();
            Equal(1, scene.Look());
            Equal(BlockState.Translated, block.State);
            Equal("Ela já foi.", block.Translation);
            Equal("1/0", $"{scene[AiCount.First]}/{scene[AiCount.Swapped]}");
            Equal("Ela já foi.", scene.Refiner.Kept(block), "a do tradutor, quando chega, nao a derruba");
        });

        Test("ia segunda etapa: depois do prazo da fala nao troca, mas a resposta fica guardada", () =>
        {
            var scene = new Scene(new RefinerLimits { Total = TimeSpan.FromMilliseconds(120) });
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 300;
            var block = scene.Show("先に行ったよ。", null, "Ele foi.");
            scene.WaitAnswer();
            Equal(0, scene.Look());
            Equal("Ele foi.", block.Translation);
            Equal(1, scene[AiCount.Late]);
            // A mesma fala, no mesmo lugar da conversa: sem pedido novo, e na mesma passada.
            scene.Game.Dialogue.Clear();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            Equal("IA:先に行ったよ。", scene.Show("先に行ったよ。", null, "Ele foi.").Translation);
            Equal(1, scene.Ai.Asked);
            // Com outra fala antes, o contexto e outro: pede de novo.
            scene.Game.Dialogue.Clear();
            scene.Past("隊長はどこだ。", "Cadê o capitão?");
            scene.Show("先に行ったよ。", null, "Ele foi.");
            Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 2, 3000), "outro contexto usou a resposta guardada");
        });

        Test("ia segunda etapa: o prazo vale na hora de trocar, e nao na de responder", () =>
        {
            var scene = new Scene(new RefinerLimits { Total = TimeSpan.FromMilliseconds(300) });
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            var block = scene.Show("先に行ったよ。", null, "Ele foi.");
            scene.WaitAnswer();
            Thread.Sleep(350);
            Equal(0, scene.Look(), "trocou depois do prazo");
            Equal("Ele foi.", block.Translation);
            Equal(1, scene[AiCount.Late]);
        });

        Test("ia segunda etapa: o que a pessoa decide com o pedido a caminho vale mais que a resposta", () =>
        {
            void Stays(string why, Action<Scene> decide)
            {
                var scene = new Scene();
                scene.Past("ネイナはどこだ。", "Cadê a Neina?");
                scene.Ai.DelayMs = 300;
                var block = scene.Show("先に行ったよ。", null, "Ele foi.");
                Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 1, 3000), why + ": nem pediu");
                decide(scene);
                for (int i = 0; i < 12; i++) { Equal(0, scene.Look(), why); Thread.Sleep(40); }
                Equal("Ele foi.", block.Translation, why);
                Equal("1/1", $"{scene.Ai.Asked}/{scene.Ai.Canceled}", why + ": pedidos/cancelados");
                Equal(null, scene.Refiner.Kept(block), why);
            }
            Stays("correcao", s => s.Game.Correct("先に行ったよ。", "Ela já foi.", "pt-BR"));
            Stays("traduzir de novo", s => s.Refiner.Drop("先に行ったよ。"));
            Stays("IA desligada", s => s.Model = null);
            Stays("a legenda veio da reserva, sem os nomes", s => s.NamesWritten = false);

            // Desligar cancela na hora, sem esperar o ciclo olhar a tela.
            var off = new Scene();
            off.Past("ネイナはどこだ。", "Cadê a Neina?");
            off.Ai.DelayMs = 60_000;
            off.Show("先に行ったよ。", null, "Ele foi.");
            Assert(SpinWait.SpinUntil(() => off.Ai.Asked == 1, 3000), "nem pediu");
            off.Refiner.ModelChanged();
            Equal(0, off.Ai.Canceled, "o mesmo modelo segue");
            off.Model = null;
            off.Refiner.ModelChanged();
            Assert(SpinWait.SpinUntil(() => off.Ai.Canceled == 1, 3000), "o pedido continuou depois de desligar");
        });

        Test("ia segunda etapa: nome mudado com o pedido a caminho: a resposta velha nao aparece, e sai outra com o nome novo", () =>
        {
            var scene = new Scene();
            scene.Game.SaveTerm(new Term("ティファ", "Tifa"));
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 200;
            scene.Ai.Reply = r => r.Terms[0].Target + " já foi na frente.";
            var block = scene.Show("ティファが行ったよ。", null, "Tifa foi.");
            Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 1, 3000), "nem pediu");
            scene.Game.SaveTerm(new Term("ティファ", "Tina"));
            // O tradutor esta fora do ar: ninguem mais passa por aqui alem do Look.
            var seen = new HashSet<string>();
            Assert(SpinWait.SpinUntil(() => { scene.Look(); seen.Add(block.Translation!); return block.Translation!.StartsWith("Tina"); }, 3000), "ficou " + block.Translation);
            Equal("Tifa foi.|Tina já foi na frente.", string.Join('|', seen));
            Equal("2/1", $"{scene.Ai.Asked}/{scene.Ai.Canceled}");
            // Ja com a legenda da IA na tela, outro nome salvo tambem pede de novo sozinho.
            scene.Game.SaveTerm(new Term("ティファ", "Tifany"));
            Assert(SpinWait.SpinUntil(() => { scene.Look(); return block.Translation!.StartsWith("Tifany"); }, 3000), "ficou " + block.Translation);
        });

        Test("ia segunda etapa: nome que o programa aprende sozinho nao mexe na legenda que ja esta na tela", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            foreach (var text in new[] { "バレットが来た。", "バレットは強い。", "バレットを待つ。" }) scene.Game.Observe(text, false);
            var block = scene.Show("それでもバレットを待つのか。", null, "Ainda espera?");
            scene.WaitAnswer();
            scene.Look();
            scene.Game.Answer("バレット", "Barrett");
            Assert(scene.Game.Active.Find(block.Text) != null, "o teste precisa de um nome aprendido");
            Equal("IA:それでもバレットを待つのか。", scene.Refiner.Kept(block));
            scene.Look();
            Thread.Sleep(60);
            Equal(1, scene.Ai.Asked, "pediu de novo por causa do nome aprendido");
            // A pessoa escolhe a grafia: ai sim.
            scene.Game.Accept("バレット", "Barret");
            Equal(null, scene.Refiner.Kept(block));
            scene.Look();
            scene.WaitAnswer(2);
            Equal("Barret", scene.Ai.Requests[1].Terms.Single().Target);
        });

        Test("ia segunda etapa: a caixa que some e volta, ou uma letra lida diferente, nao vira contexto dela mesma", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            void Box()
            {
                scene.Screen.Clear();
                scene.Look();
                foreach (var (text, y) in new[] { ("先に行ってくれるかな。", 540), ("もう時間がないからね。", 580) })
                {
                    var block = Scene.Speech(text, null, "pt:" + text, y);
                    scene.Screen.Add(block);
                    // Como o ciclo: a legenda do tradutor entra na conversa antes de a IA olhar.
                    scene.Game.Dialogue.Add(block, block.Translation!, "jogo", Environment.TickCount64);
                }
            }
            Box();
            scene.Look();
            scene.WaitAnswer(2);
            scene.Look();
            Assert(scene.Screen.All(b => b.Translation!.StartsWith("IA:")), "as duas da IA");
            Box();
            Equal(2, scene.Look(), "voltaram com a legenda da IA na mesma passada");
            Equal(2, scene.Ai.Asked, "pediu de novo: " + scene.Ai.Texts);
            Equal(3, scene.Game.Dialogue.Recent.Count, "falas repetidas na conversa");
            var last = scene.Show("もう時聞がないからね。", null, "Sem tempo.", 580);
            scene.WaitAnswer(3);
            Equal("ネイナはどこだ。|先に行ってくれるかな。", string.Join('|', scene.Ai.Requests[2].Previous.Select(p => p.Source)));
        });

        Test("ia segunda etapa: fora dos pares medidos nao pede, seja qual for o servidor", () =>
        {
            foreach (var (source, target) in new[] { ("fr", "pt-BR"), ("ja", "es"), ("ja", "pt-PT") })
            {
                var scene = new Scene(source: source);
                scene.Refiner.Enter(target, _ => source, _ => true);
                scene.Past("ネイナはどこだ。", "Cadê a Neina?");
                scene.Show("先に行ったよ。", null, "Ele foi.");
                Thread.Sleep(60);
                Equal(0, scene.Ai.Asked, $"{source} para {target}");
            }
        });

        Test("ia segunda etapa: um pedido por vez, a mais nova primeiro, e o que saiu da tela e cancelado", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 150;
            scene.Show("一つ目の話だよ。", null, "a", y: 540);
            Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 1, 3000), "primeira");
            scene.Screen.Add(Scene.Speech("二つ目の話だよ。", null, "b", 580));
            scene.Screen.Add(Scene.Speech("三つ目の話だよ。", null, "c", 620));
            scene.Look();
            Thread.Sleep(60);
            Equal(1, scene.Ai.Asked, "um por vez");
            scene.WaitAnswer(3);
            Equal("一つ目の話だよ。|三つ目の話だよ。|二つ目の話だよ。", scene.Ai.Texts);

            scene.Ai.DelayMs = 60_000;
            scene.Show("四つ目の話だよ。", null, "d");
            Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 4, 3000), "quarta");
            scene.Ai.DelayMs = 0;
            scene.Show("五つ目の話だよ。", null, "e");
            scene.WaitAnswer(4);
            Equal(1, scene.Ai.Canceled);
            Equal(1, scene[AiCount.Gone]);
            Equal(0, scene.Refiner.State.HttpStatus);
        });

        Test("ia segunda etapa: a fala de baixo espera a legenda da de cima", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 100;
            scene.Screen.Add(Scene.Speech("先に行ったよ。", y: 540));
            scene.Screen.Add(Scene.Speech("もう遅いからね。", y: 580));
            scene.Look();
            Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 1, 3000), "a de cima sai ja");
            scene.WaitAnswer();
            Equal("先に行ったよ。", scene.Ai.Texts);
            Equal(1, scene.Look());
            scene.Look();
            scene.WaitAnswer(2);
            Equal("IA:先に行ったよ。", scene.Ai.Requests[1].Previous[^1].Shown, "contexto da de baixo");
        });

        Test("ia segunda etapa: o nome de quem fala que some e volta na leitura nao troca a legenda", () =>
        {
            foreach (var text in new[] { "先に行ったよ。", "先に行ったよ" })
            {
                var scene = new Scene();
                scene.Ai.Reply = r => $"IA[{r.Speaker}]:{r.Text}";
                scene.Past("ネイナはどこだ。", "Cadê a Neina?");
                var block = scene.Show(text, "ミカ", "Já foi.");
                scene.WaitAnswer();
                Equal(1, scene.Look(), "a troca");
                foreach (var speaker in new[] { null, "ミカ", null, "ミカ" })
                {
                    block.Speaker = speaker;
                    Equal(0, scene.Look(), $"'{text}': trocou de novo com o nome '{speaker}'");
                    Equal($"IA[ミカ]:{text}", scene.Refiner.Kept(block), "continua a da IA");
                }
                Equal(1, scene.Ai.Asked, "um pedido so");
                block.Speaker = "隊長";
                scene.Look();
                Assert(SpinWait.SpinUntil(() => scene.Ai.Asked == 2, 3000), "outra pessoa e outra fala");
            }
            // O nome so apareceu depois: antes da resposta, o pedido sai de novo com ele; depois dela, fica como esta.
            var late = new Scene();
            late.Past("ネイナはどこだ。", "Cadê a Neina?");
            var line = late.Show("先に行ったよ。", null, "Já foi.");
            late.WaitAnswer();
            Equal(1, late.Look());
            line.Speaker = "ミカ";
            Equal(0, late.Look(), "nome atrasado");
            Thread.Sleep(50);
            Equal(1, late.Ai.Asked, "nao pergunta de novo");
        });

        Test("ia segunda etapa: 3 estouros pausam, pausam mais, e depois religam o servidor", () =>
        {
            // Prazo folgado: com a maquina ocupada um pedido pode demorar a sair, e fora do prazo ele nem conta como estouro.
            var scene = new Scene(new RefinerLimits { Total = TimeSpan.FromSeconds(30), Pauses = [TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(800)] });
            int paused = 0;
            scene.Refiner.StateChanged += () => { if (scene.Refiner.State.Paused) Interlocked.Increment(ref paused); };
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            (scene.Ai.DelayMs, scene.Ai.LimitMs) = (5, 5);
            int n = 0;
            void Three()
            {
                int before = scene.Ai.Asked;
                for (int i = 1; i <= 3; i++)
                {
                    int want = before + i;
                    scene.Show($"話{(char)('あ' + n++)}をしよう。", null, "x");
                    Assert(SpinWait.SpinUntil(() => scene.Diagnostics.Ai[AiRejection.Timeout] == want, 3000), "estouro " + want);
                }
            }
            Three();
            // A conta sobe um instante antes de a pausa valer: quem le de fora espera por ela.
            Assert(SpinWait.SpinUntil(() => Volatile.Read(ref paused) == 1, 3000), "sem pausa depois de 3");
            scene.Show("休みの間の話だよ。", null, "x");
            Thread.Sleep(80);
            int asked = scene.Ai.Asked;
            // So vale se a pausa nao acabou no meio (maquina parada por mais que os 600 ms dela).
            if (scene.Refiner.State.Paused) Equal(3, asked, "pediu na pausa");
            Assert(SpinWait.SpinUntil(() => !scene.Refiner.State.Paused, 3000), "a pausa nao acabou");
            // A que esperava ainda esta no prazo dela e sai agora; some da tela para nao entrar na conta.
            scene.Screen.Clear();
            scene.Look();
            Equal(0, scene.Restarts);
            Three();
            Assert(SpinWait.SpinUntil(() => Volatile.Read(ref paused) == 2, 3000), "sem a segunda pausa");
            Assert(SpinWait.SpinUntil(() => !scene.Refiner.State.Paused, 3000), "a segunda pausa nao acabou");
            Three();
            Assert(SpinWait.SpinUntil(() => scene.Restarts == 1, 3000), "nao religou");
            scene.Ai.LimitMs = int.MaxValue;
            scene.Show("最後の話をしよう。", null, "x");
            Assert(SpinWait.SpinUntil(() => scene.Look() == 1, 3000), "nao voltou ao normal");
        });

        Test("ia segunda etapa: 429 espera o que o servidor pediu, e mediana alta diz placa ocupada", () =>
        {
            var scene = new Scene(new RefinerLimits { Window = 3, SlowMs = 20 });
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 40;
            for (int i = 1; i <= 3; i++) { scene.Show($"話{(char)('あ' + i)}をしよう。", null, "x"); scene.WaitAnswer(i); }
            Assert(SpinWait.SpinUntil(() => scene.Refiner.State is { Slow: true, Paused: false, TypicalMs: >= 40 }, 2000), scene.Refiner.State.ToString());
            (scene.Ai.Refuse, scene.Ai.HttpStatus, scene.Ai.RetryAfter) = (_ => AiRejection.Http, 429, TimeSpan.FromMilliseconds(400));
            scene.Show("待てと言われたよ。", null, "x");
            Assert(SpinWait.SpinUntil(() => scene.Refiner.State is { Paused: true, HttpStatus: 429 }, 2000), "429 nao pausou: " + scene.Refiner.State);
            scene.Show("まだ待っているよ。", null, "x");
            Thread.Sleep(60);
            Equal(4, scene.Ai.Asked, "insistiu depois do 429");
            Assert(SpinWait.SpinUntil(() => !scene.Refiner.State.Paused, 2000), "a espera nao acabou");
            scene.Refiner.Resume();
            Equal(new RefinerState(), scene.Refiner.State);
        });

        Test("ia segunda etapa: IA que quebra nao sai do lugar dela", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.Broken = true;
            var block = scene.Show("先に行ったよ。", null, "Ele foi.");
            Assert(SpinWait.SpinUntil(() => scene.Diagnostics.Ai[AiRejection.Unreachable] == 1, 3000), "sem conta");
            Equal(0, scene.Look());
            Equal("Ele foi.", block.Translation);
            scene.Ai.Broken = false;
            scene.Show("まだ来ないよ。", null, "Ainda não veio.");
            scene.WaitAnswer();
            Equal(1, scene.Look(), "a fila seguiu viva");
        });

        Test("ia segunda etapa: nome novo na fala da tela pede de novo; outro nome, nao", () =>
        {
            var scene = new Scene();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            var block = scene.Show("ティファが行ったよ。", null, "Tifa foi.");
            scene.WaitAnswer();
            scene.Look();
            Equal("IA:ティファが行ったよ。", scene.Refiner.Kept(block));
            scene.Game.SaveTerm(new Term("バレット", "Barret"));
            Equal("IA:ティファが行ったよ。", scene.Refiner.Kept(block), "nome que nao aparece");
            scene.Game.SaveTerm(new Term("ティファ", "Tifa", Gender.Feminine));
            Equal(null, scene.Refiner.Kept(block), "nome que aparece");
            scene.Look();
            scene.WaitAnswer(2);
            Equal("Tifa Feminine", string.Join(' ', scene.Ai.Requests[1].Terms.Select(t => $"{t.Target} {t.Gender}")));
            scene.Look();
            scene.Refiner.Drop("ティファが行ったよ。");
            Equal(null, scene.Refiner.Kept(block), "traduzir de novo");
            scene.Look();
            Thread.Sleep(60);
            Equal(2, scene.Ai.Asked);
        });

        Test("ia segunda etapa: quem fala e mulher, sobre o jogo e so ideogramas em cena japonesa", () =>
        {
            var scene = new Scene();
            scene.Game.SaveTerm(new Term("ミカ", "Mika", Gender.Feminine));
            Equal(null, scene.Game.SetNote("  RPG\n medieval "));
            scene.Past("大丈夫なの？", "Tudo bem?");
            scene.Ai.Reply = _ => "Estou cansado.";
            var block = scene.Show("疲労困憊。", "ミカ", "Exausta.");
            scene.WaitAnswer();
            scene.Look();
            Equal("Estou cansada.", block.Translation);
            Equal("ja|RPG medieval|ミカ", $"{scene.Ai.Requests[0].SourceLanguage}|{scene.Ai.Requests[0].Game}|{scene.Ai.Requests[0].Speaker}");
            Assert(scene.Game.SetNote(new string('a', 301)) != null, "nota sem limite");
        });

        Test("ia segunda etapa: o nome dentro de uma fala toda em maiusculas vai no pedido", () =>
        {
            var scene = new Scene(source: "en");
            scene.Game.SaveTerm(new Term("Rose", "Rosa"));
            scene.Past("Where is she?", "Cadê ela?");
            scene.Game.NoteCapitals(TextFilters.ForTranslation("TALK TO ROSE FIRST!"));
            scene.Show("TALK TO ROSE FIRST!", "Mika");
            scene.WaitAnswer();
            Equal("Rose=Rosa", string.Join('|', scene.Ai.Requests[0].Terms.Select(t => $"{t.Source}={t.Target}")));
        });

        Test("ia segunda etapa: mexer no perfil de outro jogo nao derruba a legenda; trocar de jogo, sim", () =>
        {
            var scene = new Scene();
            scene.Game.SetNote("RPG medieval");
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            var block = scene.Show("先に行ったよ。", "ミカ", "Foi na frente.");
            scene.WaitAnswer();
            scene.Look();
            Equal(null, scene.Game.SetNote("nave espacial", "outro"));
            Equal("RPG medieval", scene.Game.Note);
            Equal("IA:先に行ったよ。", scene.Refiner.Kept(block));
            scene.Game.Open("outro");
            Equal("nave espacial", scene.Game.Note);
            Equal(null, scene.Refiner.Kept(block), "a nota e a conversa eram do jogo anterior");
        });
    }
}
