using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Casos em que a primeira versao dos nomes, dos rotulos e dos numeros errava, achados por quem tentou
/// quebra-la. Cada um reprovava antes do conserto.
/// </summary>
public static class ContextEdgeTests
{
    private static TermSet Set(params Term[] terms) => new(terms, Array.Empty<Correction>());

    private static GameContext Playing(params Term[] terms)
    {
        var game = new GameContext();
        game.Open("jogo");
        foreach (var t in terms) Equal(null, game.SaveTerm(t), "guardar " + t.Source);
        return game;
    }

    private static void With(ITranslationProvider provider, GameContext? game, Action<TranslationService, LruCache<string, TranslationResult>> body)
    {
        var cache = new LruCache<string, TranslationResult>(1000);
        var service = new TranslationService(provider, null, "pt-BR", cache, concurrency: 1, game: game);
        try { body(service, cache); }
        finally { service.DisposeAsync().AsTask().Wait(); }
    }

    private static string Ask(TranslationService service, string text)
    {
        TranslationResult result = null!;
        if (!service.TryGetCached(text, out result)) service.SetWanted(new[] { text });
        Assert(SpinWait.SpinUntil(() => service.TryGetCached(text, out result), 5000), $"'{text}' nao foi traduzido");
        return result.Text;
    }

    private static void WithFolder(Action<string> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "tt-perfis-" + Guid.NewGuid());
        try { body(folder); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static bool Throws<T>(Func<Task> action) where T : Exception
    {
        try { action().GetAwaiter().GetResult(); return false; }
        catch (T) { return true; }
    }

    public static void Run()
    {
        Words();
        Spelling();
        Brackets();
        Failures();
        Sessions();
        Numbers();
        Genders();
        Labels();
        Typing();
        Profiles();
    }

    // ------------------------------------------------------------------ termo dentro de outra palavra

    private static void Words()
    {
        Test("termos: kanji, hiragana e coreano nao trocam o meio de outra palavra", () =>
        {
            var set = Set(new("光", "Hikari"), new("愛", "Ai"), new("空", "Sora"), new("静", "Shizuka"), new("奏", "Kanade"), new("光の剣", "Espada da Luz"),
                new("さくら", "Sakura"), new("ゆい", "Yui"), new("하늘", "Haneul"), new("별", "Byeol"));
            foreach (var text in new[]
            {
                "観光に行く", "光線を放つ", "光る石", "光一が来た", "愛している", "愛される人", "空いている席", "静かに歩け", "静かな森", "奏でる音", "日光が強い",
                "かゆいところ", "まばゆい", "밤하늘을 봐", "별로 안 좋아", "하늘색 옷", "观光团来了",
            }) Equal(null, set.Find(text)?.Written(), text);
            foreach (var (text, sent) in new[]
            {
                ("光は走る", "Hikariは走る"), ("光、行こう", "Hikari、行こう"), ("光さんと愛が来た", "HikariさんとAiが来た"), ("空から聞いた", "Soraから聞いた"),
                ("静だった", "Shizukaだった"), ("この光を見て", "このHikariを見て"), ("今日さくらが来た", "今日Sakuraが来た"), ("ねえさくら、待って", "ねえさくら、待って"),
                ("하늘이 왔다", "Haneul이 왔다"), ("하늘은 어디?", "Haneul은 어디?"), ("별아, 가자", "Byeol아, 가자"), ("光の剣を取れ", "Espada da Luzを取れ"),
            }) Equal(sent, set.Find(text)?.Written() ?? text, text);
            // O termo comprido nao cabe em 剣士; o curto, seguido de particula, sim.
            Equal("Hikariの剣士", set.Find("光の剣士")!.Written());
            Equal(null, Set(new Term("光の剣", "Espada da Luz")).Find("光の剣士"));
            Equal("Heróis達", Set(new Term("勇者", "Heróis")).Find("勇者達")!.Written().Replace(" ", ""));
            Equal("Chenxi照在山顶上", Set(new Term("晨曦", "Chenxi")).Find("晨曦照在山顶上")!.Written(), "em chines tudo se encosta");
        });

        Test("termos: nome que tambem e palavra inglesa, em minuscula, fica como esta", () =>
        {
            var set = Set(new Term("Rose", "Rose"), new Term("potion", "Poção"));
            Equal(null, set.Find("The sun rose over the hill."));
            Assert(set.Find("Talk to Rose.") != null && set.Find("ROSE is here") != null && set.Find("where is rose") != null, "nome");
            Assert(set.Find("A Potion fell.") != null && set.Find("Use a potion.") != null, "termo escrito em minuscula vale dos dois jeitos");
            // Tela em maiusculas: o texto chega em caixa de frase, e ali "rose" e o nome.
            var game = Playing(new Term("Rose", "Rose"));
            var text = TextFilters.ForTranslation("TALK TO ROSE");
            Equal(null, game.Find(text));
            game.NoteCapitals(text);
            Equal("Talk to [[0]]", game.Find(text)!.Marked());
        });
    }

    // ------------------------------------------------------------------ grafia do nome

    private static void Spelling()
    {
        Test("nomes: palavra portuguesa que soa como o nome nao e trocada, e o marcador resolve", () =>
        {
            foreach (var (source, target, text, reply) in new[]
            {
                ("ナオ", "Nao", "ナオ、行かないで。", "Não vá."), ("セラ", "Sera", "セラは来るかな。", "Será que ela vem?"), ("セイラ", "Seira", "セイラは来るかな。", "Será que ela vem?"),
                ("セイラ", "Seira", "セイラは来るよ。", "Sei que ela vem."), ("サラ", "Sara", "サラは待合室にいる。", "Sala de espera."), ("ベル", "Bell", "ベルに地図を見せよう。", "Ver o mapa."),
                ("カイ", "Kai", "カイ、逃げろ!", "Cai fora!"), ("ヴェラ", "Vera", "ヴェラは朝だと言った。", "Bela manhã, disse ela."),
            })
            {
                var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t.Contains("[[0]]") ? "[[0]] certo." : reply };
                With(provider, Playing(new Term(source, target)), (service, _) =>
                {
                    Equal(target + " certo.", Ask(service, text), text);
                    Equal(2, provider.Log.Count, "pedidos: " + text);
                });
                Equal(reply, Set(new Term(source, target)).Find(text)!.Repair(reply), "sem marcador, a frase fica como veio");
            }
        });

        Test("nomes: 60 nomes comuns contra 100 palavras portuguesas, nenhuma troca no comeco da frase", () =>
        {
            var names = new[]
            {
                "セラ:Sera", "セイラ:Seira", "サラ:Sara", "ベル:Beru", "カイ:Kai", "ヴェラ:Vera", "セル:Seru", "ビア:Bia", "カラ:Kara", "レイ:Rei", "ベム:Bemu", "マル:Maru", "モラ:Mora",
                "ファラ:Fara", "ルア:Rua", "エラ:Era", "バラ:Bara", "ローラ:Rora", "ロザ:Roza", "コブラ:Kobura", "アルマ:Aruma", "リーザ:Riza", "カルマ:Karuma", "アリ:Ari", "ヴァレ:Vare",
                "ナオ:Nao", "ミナ:Mina", "マナ:Mana", "リナ:Rina", "レオ:Leo", "ルカ:Luca", "ノア:Noa", "ユキ:Yuki", "ケン:Ken", "ジン:Jin", "ソラ:Sora", "リン:Rin", "ラン:Ran", "ミオ:Mio", "アイ:Ai",
                "エマ:Ema", "アンナ:Anna", "ロラ:Lola", "マリ:Mari", "ダン:Dan", "テオ:Teo", "トム:Tom", "マオ:Mao", "ニコ:Nico", "リコ:Rico", "タラ:Tara", "カナ:Kana", "ハナ:Hana", "サヤ:Saya",
                "マヤ:Maya", "ルナ:Luna", "シン:Shin", "ゼロ:Zero", "ミラ:Mira", "リラ:Lira",
            };
            var words = ("Sela Cera Será Sala Ver Cai Bela Vela Ser Via Cara Ré Lê Lei Bem Vem Mar Mal Morra Fala Lua Ela Vara Bala Rola Rosa Cobra Arma Alma Risa Calma Vale Não Sim Sei Seu Sua São Sem " +
                         "Só Se Si Nada Nem No Na Nos Mais Mas Mão Meu Minha Me Muito Para Por Pare Pois Pode Porta Quem Que Quando Rei Rir Rio Rua Luz Luta Lá Li Lhe Já Isso Isto Hoje Hora Foi Fui Faz Fim Eu Ele Era Está " +
                         "Então Dia Dê Deu Dá Com Como Coma Casa Caro Carro Boa Bom Aqui Agora Ali Ainda Ano Amo").Split(' ');
            Equal(60, names.Length);
            var wrong = new List<string>();
            foreach (var name in names)
            {
                var part = name.Split(':');
                var hits = Set(new Term(part[0], part[1])).Find(part[0] + "だ")!;
                foreach (var word in words)
                    // Igual letra por letra ao nome ("Rei", "Rua") nao ha como separar.
                    if (!word.Equals(part[1], StringComparison.OrdinalIgnoreCase) && hits.Repair(word + " aqui.") != word + " aqui.") wrong.Add($"{part[1]}: {word}");
            }
            Equal("", string.Join(", ", wrong));
        });

        Test("nomes: maiuscula, acento e outra transliteracao voltam com a grafia escolhida", () =>
        {
            string Fix(string source, string target, string text) => Set(new Term(source, target)).Find(source + "だ")!.Repair(text);
            Equal("Yuta disse a Yuta.", Fix("ユウタ", "Yuta", "YUTA disse a Yūta."));
            Equal("Fale com a Tifa.", Fix("ティファ", "Tifa", "Fale com a tifa."));
            Equal("Achei uma rosa para Rosa.", Fix("ローザ", "Rosa", "Achei uma rosa para ROSA."));
            Equal("Chamem Cláudia!", Fix("クラウディア", "Cláudia", "Chamem Claudia!"));
            Equal("Monica voltou.", Fix("モニカ", "Monica", "Mônica voltou."));
            Equal("Eu vi Ren.", Fix("レン", "Ren", "Eu vi Len."));
            Equal("Kai fugiu.", Fix("カイ", "Kai", "KAI fugiu."));
            Equal("Poção usada. Uma poção.", Fix("ポーション", "poção", "POÇÃO usada. Uma poçao."));
        });
    }

    // ------------------------------------------------------------------ colchete do proprio jogo

    private static void Brackets() => Test("termos: colchete que ja era do texto nao derruba o marcador", () =>
    {
        var provider = new ScriptedProvider
        {
            AppliesTerms = true,
            Reply = t => t.Replace("Pick up the", "Pegar a").Replace("[Quest] Talk to", "[Missão] Fale com").Replace("joined", "entrou"),
        };
        With(provider, Playing(new Term("Moon Blade", "Lâmina Lunar"), new Term("Tifa", "Tifa")), (service, _) =>
        {
            Equal("[E] Pegar a Lâmina Lunar", Ask(service, "[E] Pick up the Moon Blade"));
            Equal("[Missão] Fale com Tifa", Ask(service, "[Quest] Talk to Tifa"));
            Equal("[Tifa] entrou", Ask(service, "[Tifa] joined"));
            Equal(3, provider.Log.Count, "um pedido por texto");
        });
        var hits = Set(new Term("Tifa", "Tifa")).Find("[E] Talk to Tifa")!;
        Equal(null, hits.Unmark("[E Fale com [[0]]"), "colchete a menos e marcador que pode ter quebrado");
        Equal(null, hits.Unmark("[E] Fale com [[0]"));
    });

    // ------------------------------------------------------------------ servico que falha no meio

    /// <summary>Responde certo aos primeiros pedidos e falha depois.</summary>
    private sealed class FailsLater(int good, bool limited) : ITranslationProvider
    {
        public int Calls, WarmUps;
        public string Name => "Principal";
        public int MaxItems => 16;
        public int MaxChars => 10_000;
        public bool AppliesTerms => true;
        public Task WarmUpAsync(CancellationToken ct) { WarmUps++; return Task.CompletedTask; }
        public Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct) =>
            ++Calls > good ? throw new TranslationException("limite", rateLimited: limited)
                : Task.FromResult<IReadOnlyList<TranslationResult>>(texts.Select(t => new TranslationResult(t.Contains("[[") ? "O marcador sumiu." : "ok:" + t, null)).ToList());
    }

    private static void Failures()
    {
        Test("termos: falha na segunda pergunta nao joga fora o que ja voltou certo", () =>
        {
            var primary = new FailsLater(good: 1, limited: true);
            var backup = new ScriptedProvider { Reply = t => "bk:" + t };
            var chain = new FallbackProvider(primary, backup);
            With(chain, Playing(new Term("Hope", "Hope")), (service, cache) =>
            {
                var texts = "Open the door|Close the gate|Light the fire|Read the sign|Hope is gone".Split('|');
                service.SetWanted(texts);
                foreach (var text in texts[..4]) Assert(SpinWait.SpinUntil(() => service.TryGetCached(text, out var r) && r.Text == "ok:" + text && !r.FromBackup, 5000), text);
                Assert(service.TryGetCached(texts[4], out var pending) && pending.FromBackup, "a fala com o nome fica com a primeira resposta so ate o servico voltar");
                Equal(0, backup.Sent, "nada foi para a reserva");
                Assert(chain.UsingBackup, "o limite poe o principal de descanso");
            });
            // Sem cadeia, o mesmo: guarda o que veio e acusa o limite.
            var alone = new FailsLater(good: 1, limited: true);
            With(alone, Playing(new Term("Hope", "Hope")), (service, _) =>
            {
                service.SetWanted(new[] { "Open the door", "Hope is gone" });
                Assert(SpinWait.SpinUntil(() => service.Health == ServiceHealth.RateLimited, 5000), "limite");
                Assert(service.TryGetCached("Open the door", out var r) && r.Text == "ok:Open the door", "guardada");
            });
        });

        Test("limite de uso: em descanso, o principal nao recebe nem 'traduzir de novo' nem conferencia de conexao", () =>
        {
            var primary = new FailsLater(good: 0, limited: true);
            var backup = new ScriptedProvider { Reply = t => "bk:" + t };
            var chain = new FallbackProvider(primary, backup);
            With(chain, null, (service, _) =>
            {
                Equal("bk:Hello", Ask(service, "Hello"));
                int calls = primary.Calls, warm = primary.WarmUps;
                Assert(Throws<TranslationException>(() => service.RetranslateAsync("Hello")), "a pessoa recebe a explicacao");
                chain.WarmUpAsync(default).Wait();
                Equal(calls, primary.Calls, "pedidos ao principal");
                Equal(warm, primary.WarmUps, "conexoes ao principal");
            });
        });

        Test("traduzir de novo: cliques repetidos fazem um pedido so, e um limite novo renova o descanso", () =>
        {
            var first = new ScriptedProvider { Reply = _ => "Primeira." };
            var other = new ScriptedProvider { Reply = _ => "Segunda.", DelayMs = 200 };
            With(new FallbackProvider(first, other), null, (service, _) =>
            {
                Ask(service, "Hello");
                Task.WaitAll(Enumerable.Range(0, 5).Select(_ => service.RetranslateAsync("Hello")).ToArray<Task>());
                Equal(1, other.Sent);
            });
            // Descanso por falha comum: a pessoa pode insistir; se vier um limite, ele passa a valer.
            var primary = new FailsLater(good: 0, limited: false);
            var chain = new FallbackProvider(primary, new ScriptedProvider());
            With(chain, null, (service, _) =>
            {
                Ask(service, "Hello");
                Assert(Throws<TranslationException>(() => service.RetranslateAsync("Hello")), "falhou de novo");
                Equal(2, primary.Calls, "falha comum: o pedido da pessoa sai");
            });
        });

        Test("traduzir de novo: a primeira traducao continua no arquivo", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".dat");
            With(new FallbackProvider(new ScriptedProvider { Reply = _ => "Primeira." }, new ScriptedProvider { Reply = _ => "Segunda." }), null, (service, cache) =>
            {
                Ask(service, "Hello");
                Equal("Segunda.", service.RetranslateAsync("Hello").Result);
                Equal("Segunda.", Ask(service, "Hello"));
                new TranslationMemory(path).Save(cache);
            });
            var again = new LruCache<string, TranslationResult>(100);
            new TranslationMemory(path).Load(again);
            File.Delete(path);
            Equal("Primeira.", string.Join('|', again.Export().Select(e => e.Value.Text)));
        });
    }

    // ------------------------------------------------------------------ troca de jogo

    private static readonly string[] Japanese = { "昨日の夜、森で光を見た。", "もちろん行くよ。", "わかった。じゃあ明日。" };

    private static void Sessions()
    {
        Test("troca de jogo: o idioma, os rotulos e os cantos sao de cada jogo, e 'esquecer' apaga", () =>
        {
            var game = Playing();
            var provider = new ScriptedProvider();
            With(provider, game, (service, _) =>
            {
                foreach (var line in Japanese) Ask(service, line);
                Ask(service, "先生");
                Equal("ja", provider.Log[^1].Source, "jogo japones");
                var labels = game.Labels;
                var corners = game.Corners;
                game.Open("jogocn");
                Ask(service, "先生");
                Equal(null, provider.Log[^1].Source, "o jogo seguinte comeca do zero");
                Assert(game.Labels != labels && game.Corners != corners, "rotulos e cantos");
                game.Open("jogo");
                Equal(labels, game.Labels, "voltar ao jogo nao perde o que foi aprendido");
                Ask(service, "了解");
                Equal("ja", provider.Log[^1].Source);
                game.Forget();
                Assert(game.Labels != labels, "esquecer");
                Ask(service, "最高");
                Equal(null, provider.Log[^1].Source, "esquecer");
            });
        });

        Test("idioma da sessao: chines simplificado nunca e pedido como japones", () =>
        {
            var session = new SessionLanguage();
            foreach (var line in Japanese) session.Observe(line);
            foreach (var text in new[] { "你好,欢迎来到这里", "这是什么东西", "请选择难度", "我们走吧", "开始游戏" }) Equal(null, session.SourceFor(text), text);
            foreach (var text in new[] { "先生", "最高", "了解", "愛人", "魔法使", "戦闘開始", "国会議員", "体力回復" }) Equal("ja", session.SourceFor(text), text);
        });

        Test("idioma da sessao: virar japonesa avisa a tela, e o que so tem kanji e conferido", () =>
        {
            With(new ScriptedProvider(), null, (service, cache) =>
            {
                Ask(service, "最高");
                int before = service.Revision;
                foreach (var line in Japanese) service.TryGetCached(line, out _);
                Assert(service.Revision != before, "a tela precisa saber");
                Assert(!service.TryGetCached("最高", out _), "pedida de novo, agora como japones");
            });
        });

        Test("termo em texto so de kanji: chines so com prova; japones se a lista tem kana", () =>
        {
            string? SourceFor(string text, params Term[] terms)
            {
                var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t + " Princesa Chenxi" };
                With(provider, Playing(terms), (service, _) => Ask(service, text));
                return provider.Log[0].Source;
            }
            Equal(null, SourceFor("王女誘拐事件", new Term("王女", "Princesa")), "nenhuma prova: o servico decide");
            Equal("ja", SourceFor("王女誘拐事件", new Term("王女", "Princesa"), new Term("ユウタ", "Yuta")));
            Equal("zh-CN", SourceFor("晨曦说得对", new Term("晨曦", "Chenxi")));
        });
    }

    // ------------------------------------------------------------------ numeros

    private static void Numbers()
    {
        Test("numeros: hora com a parte do dia nao vira molde", () =>
        {
            foreach (var text in new[] { "Meet me at 12:30 PM", "Opens 9am", "3 a.m.", "午後3時に集合", "朝7時", "下午3点见", "오후 3시", "3 in the morning", "8 o'clock" })
                Equal(null, NumberTemplate.Pattern(text, "pt-BR"), text);
            Equal(null, NumberTemplate.Learn("3時に集合", "Encontro às 3 da tarde"), "parte do dia so na traducao");
            Assert(NumberTemplate.Pattern("Time 03:25", "pt-BR") != null && NumberTemplate.Pattern("3 amps", "pt-BR") != null && NumberTemplate.Pattern("残り時間 03:25", "pt-BR") != null, "relogio e contador continuam");
            var provider = new ScriptedProvider { Reply = t => t == "12:30 PM" ? "12h30" : "15h45" };
            With(provider, null, (service, _) =>
            {
                Equal("12h30", Ask(service, "12:30 PM"));
                Equal("15h45", Ask(service, "3:45 PM"));
            });
        });

        Test("numeros: numero por extenso no meio nao ensina molde", () =>
        {
            Equal(null, NumberTemplate.Learn("Two players, 2 lives each", "2 jogadores, duas vidas cada"));
            Equal(null, NumberTemplate.Learn("Both have 2 lives", "Os dois têm 2 vidas"));
            Assert(NumberTemplate.Learn("Two players, 3 lives each", "Dois jogadores, 3 vidas cada") != null, "o extenso e de outro valor");
        });

        Test("numeros: numero que faz parte do nome nao muda de lugar", () =>
        {
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t.Replace("beats", "vence").Replace("Unit", "Unidade") };
            With(provider, Playing(new Term("Unit 2", "Esquadrão 2")), (service, _) =>
            {
                Equal("Esquadrão 2 vence Unidade 3", Ask(service, "Unit 2 beats Unit 3"));
                Equal("Unidade 3 vence Esquadrão 2", Ask(service, "Unit 3 beats Unit 2"));
            });
        });
    }

    // ------------------------------------------------------------------ genero

    private static void Genders() => Test("genero: so adjetivo e participio mudam; nenhuma palavra e inventada", () =>
    {
        var kept = new[]
        {
            "Sou capitão da guarda.", "Sou guardião deste templo.", "Fiquei então em casa.", "Estou embaixo da ponte.", "Estou debaixo da mesa.", "Estou nisso há anos.",
            "Fui alvo de uma emboscada.", "Sou alvo fácil.", "Sou vosso rei.", "Estou abaixo do nível.", "Sou nosso líder.", "Sou fruto da guerra.", "Sou destino.", "Sou milho.",
            "Sou produto deles.", "Fui testemunho disso.", "Sou dinheiro para eles.", "Estou contudo aqui.", "Sou portanto culpada.", "Estou entretanto viva.", "Eu era apoio deles.",
            "Sou reforço.", "Sou bicho do mato.", "Sou lixo.", "Ando adentro.", "Fui passado para trás.", "Sou estado.",
        };
        Equal("", string.Join(" | ", kept.Where(s => s != "Fui passado para trás." && SpeakerGender.Feminine(s) != s).Select(SpeakerGender.Feminine)));
        foreach (var (before, after) in new[]
        {
            ("Estou meio perdido.", "Estou meio perdida."), ("Estou nervoso.", "Estou nervosa."), ("Estou bêbado.", "Estou bêbada."), ("Fui sozinho.", "Fui sozinha."),
            ("Fiquei calmo.", "Fiquei calma."), ("Sou culpado.", "Sou culpada."), ("Estou exausto.", "Estou exausta."), ("Estou curioso.", "Estou curiosa."),
        }) Equal(after, SpeakerGender.Feminine(before));
    });

    // ------------------------------------------------------------------ rotulos

    private static OcrLine Line(string text, int x, int y, int w, int h) => new()
    {
        Text = text, Bounds = new RectI(x, y, w, h), Box = RotatedBox.FromRect(new RectI(x, y, w, h)), Confidence = 0.95f, DetectionScore = 0.9f,
    };

    private static OcrLine[] Box(params string[] lines) =>
        lines.Select((t, i) => Line(t, 100, 100 + i * 30, Math.Max(24, t.Length * (t.Any(TextGrouper.IsCjk) ? 24 : 12)), 24)).ToArray();

    private static string Texts(IEnumerable<TextBlock> blocks) => string.Join('|', blocks.Select(b => b.Text));

    private static void Labels()
    {
        Test("rotulo: caixa estreita com duas falas que comecam igual nao ensina nada", () =>
        {
            foreach (var (upper, first, second, whole) in new[]
            {
                ("I want to", "go home with you.", "beat the final boss.", "I want to beat the final boss."),
                ("Do you have", "a moment to talk?", "something to say to me?", "Do you have something to say to me?"),
                ("でも俺は", "お前を信じているぞ。", "絶対に諦めないからな。", "でも俺は絶対に諦めないからな。"),
            })
            {
                var labels = new SpeakerLabels();
                labels.Group(Box(upper, first));
                var blocks = labels.Group(Box(upper, second));
                Equal(whole, Texts(blocks));
                Equal(null, blocks[0].Speaker);
            }
            // Ensinado por engano, desaprende na primeira frase que continua nele.
            var wrong = new SpeakerLabels();
            wrong.Group(Box("The guards", "Halt! Who goes there?"));
            Equal(2, wrong.Group(Box("The guards", "Nobody gets past us.")).Count);
            Equal("The guards ran away from the castle.", Texts(wrong.Group(Box("The guards", "ran away from the castle."))));
        });

        Test("rotulo: narracao antes ou depois de uma citacao continua junta", () =>
        {
            foreach (var (upper, lower) in new[]
            {
                ("そして", "「行こう」と彼は言った。"), ("すると", "「待て!」という声がした。"), ("Suddenly", "\"Stop!\" echoed in the hall."), ("ユウタ", "「行こう」と彼は言った。"),
            })
            {
                var blocks = new SpeakerLabels().Group(Box(upper, lower));
                Equal(1, blocks.Count, upper);
                Equal(null, blocks[0].Speaker, upper);
            }
            Equal("ユウタ", new SpeakerLabels().Group(Box("ユウタ", "「行こう」「早く!」"))[1].Speaker, "so citacoes");
            Equal("ユウタ", new SpeakerLabels().Group(Box("ユウタ", "「まだ話の途中"))[1].Speaker, "ainda sem a aspa de fechar");
        });

        Test("rotulo: nome pequeno em kana sobre a fala nao e furigana", () =>
        {
            var main = Line("明日は雨が降るらしいよ。", 100, 100, 430, 35);
            Equal("ユイ|明日は雨が降るらしいよ。", Texts(TextGrouper.Group(new[] { Line("ユイ", 104, 74, 40, 20), main })));
            Equal("さくら|先生が呼んでいたよ。", Texts(TextGrouper.Group(new[] { Line("さくら", 100, 67, 60, 20), Line("先生が呼んでいたよ。", 100, 100, 350, 35) })));
            Equal("明日は雨が降るらしいよ。", Texts(TextGrouper.Group(new[] { Line("あした", 102, 82, 66, 16), Line("あめ", 208, 82, 32, 16), Line("ふ", 278, 82, 16, 16), main })), "leitura de verdade");
            Equal(2, new SpeakerLabels(t => t == "さくら").Group(new[] { Line("さくら", 102, 84, 60, 14), main }).Count, "nome conhecido, em qualquer tamanho");
        });

        Test("conversa: a mesma palavra dita por duas pessoas sao duas falas", () =>
        {
            var memory = new DialogueMemory();
            TextBlock Say(string text, string who) => new() { Bounds = new RectI(70, 560, 600, 34), Text = text, Lines = new(), Confidence = 0.95f, LineHeight = 34, Speaker = who };
            memory.Add(Say("うん。", "ユウタ"), "Sim.", null, 0);
            memory.Add(Say("うん。行こう。", "ミカ"), "Sim. Vamos.", null, 500);
            memory.Add(Say("うん。行こう。早く。", "ミカ"), "Sim. Vamos. Rápido.", null, 900);
            Equal(3, memory.Recent.Count);
        });
    }

    // ------------------------------------------------------------------ digitacao

    private static void Typing()
    {
        static TextBlock Block(string text, int w) => new() { Bounds = new RectI(60, 520, w, 36), Text = text, Lines = new() { Line(text, 60, 520, w, 36) }, Confidence = 0.95f, LineHeight = 36 };

        Test("digitacao: contador que ganha um digito nao e fala crescendo", () =>
        {
            Assert(TypingGate.IsCounter(Block("SCORE 99", 150), Block("SCORE 100", 170)), "contador");
            Assert(TypingGate.IsCounter(Block("HP 9 / 300", 170), Block("HP 120 / 300", 210)), "vida");
            Assert(!TypingGate.IsCounter(Block("I have 3", 150), Block("I have 3 apples", 260)), "fala");
            Assert(!TypingGate.IsCounter(Block("昨日の夜", 150), Block("昨日の夜、森", 220)), "sem numeros");
        });

        Test("digitacao: so tinta da cor do texto depois da ultima letra conta como letra nova", () =>
        {
            PixelBuffer Frame(int scenery, bool letter)
            {
                var frame = new PixelBuffer(640, 200);
                void Fill(int x, int y, int w, int h, byte r, byte g, byte b)
                {
                    for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) { int k = (j * 640 + i) * 4; (frame.Data[k], frame.Data[k + 1], frame.Data[k + 2]) = (b, g, r); }
                }
                Fill(0, 0, 640, 200, 24, 40, 60);
                for (int i = 0; i < 8; i++) Fill((scenery + i * 80) % 600, 60, 26, 80, 70, 90, 120);
                for (int i = 0; i < 6; i++) Fill(100 + i * 30, 85, 8, 28, 255, 255, 255);
                if (letter) Fill(284, 85, 8, 28, 255, 255, 255);
                return frame;
            }
            var block = new TextBlock { Bounds = new RectI(98, 82, 180, 34), Text = "lllllll", Lines = new() { Line("lllllll", 98, 82, 180, 34) }, Confidence = 0.95f, LineHeight = 34 };
            Assert(!FreshLetters.Appeared(Frame(0, false), Frame(14, false), block), "cenario andando atras do texto");
            Assert(FreshLetters.Appeared(Frame(0, false), Frame(14, true), block), "letra nova, com o cenario andando");
            Assert(!FreshLetters.Appeared(Frame(0, true), Frame(0, true), block), "nada mudou");
        });
    }

    // ------------------------------------------------------------------ perfil

    private static void Profiles()
    {
        Test("perfil: arquivo preso por outro programa nao vira lista vazia nem e trocado", () => WithFolder(folder =>
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "jogo.json");
            var writer = new GameContext(new ProfileStore(folder));
            writer.Open("jogo");
            for (int i = 0; i < 100; i++) Equal(null, writer.SaveTerm(new Term("名前" + (char)('ア' + i % 80) + (char)('ア' + i / 80), "Nome")));
            var game = new GameContext(new ProfileStore(folder));
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                game.Open("jogo");
                Assert(game.Problem != null, "a pessoa precisa saber");
                Assert(game.SaveTerm(new("レン", "Ren")) != null, "nada e gravado enquanto a lista nao abre");
            }
            Equal(null, game.SaveTerm(new("レン", "Ren")));
            Equal(null, game.Problem);
            Equal(101, game.Terms.Count);
            Equal(0, Directory.GetFiles(folder, "*.antigo").Length);
        }));

        Test("perfil: danificado duas vezes, as duas copias ficam", () => WithFolder(folder =>
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "jogo.json");
            foreach (var content in new[] { "{ quebrado 1", "null", "{\"Terms\":[{\"Source\":\"レン\"}]}" })
            {
                File.WriteAllText(path, content);
                var game = new GameContext(new ProfileStore(folder));
                game.Open("jogo");
                Equal(null, game.SaveTerm(new("ユウタ", "Yuta")));
                Equal("ユウタ", game.Terms.Single().Source);
            }
            Equal(3, Directory.GetFiles(folder, "*.antigo").Select(File.ReadAllText).Distinct().Count());
        }));

        Test("perfil: vazio dentro do arquivo nao derruba, e pasta que nao existe e avisada", () => WithFolder(folder =>
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "jogo.json"), "{\"Dismissed\":[null,\"\"],\"Terms\":[null]}");
            var game = new GameContext(new ProfileStore(folder));
            game.Open("jogo");
            Equal(null, game.SaveTerm(new("レン", "Ren")));
            var free = Enumerable.Range('D', 'Z' - 'D' + 1).Select(c => (char)c).First(c => !Directory.Exists(c + ":\\"));
            var lost = new GameContext(new ProfileStore(free + ":\\nada\\perfis"));
            lost.Open("jogo");
            Assert(lost.SaveTerm(new("レン", "Ren")) != null, "nao gravou e disse que deu certo");
        }));

        Test("perfil: a mudanca vai para o jogo da pagina, mesmo com outro em foco", () => WithFolder(folder =>
        {
            var game = new GameContext(new ProfileStore(folder));
            game.Open("jogo a");
            game.Open("jogo b");
            Equal(null, game.SaveTerm(new("レン", "Ren"), game: "jogo a"));
            Equal(null, game.Correct("はい。", "Pois não.", "pt-BR", game: "jogo a"));
            Equal(0, game.Terms.Count, "o jogo em uso nao muda");
            Assert(!File.Exists(Path.Combine(folder, "jogo b.json")), "nem o arquivo dele");
            game.Open("jogo a");
            Equal("レン", game.Terms.Single().Source);
            Equal("Pois não.", game.Corrections.Single().Translation);
        }));

        Test("perfil: programa de nome generico leva a pasta do jogo", () =>
        {
            Equal("Game (Conto da Lua)", GameWatcher.NameFor("Game", @"C:\Jogos\Conto da Lua\Game.exe"));
            Assert(ProfileStore.KeyFor(GameWatcher.NameFor("Game", @"C:\Jogos\Outro\Game.exe")) != ProfileStore.KeyFor(GameWatcher.NameFor("Game", @"C:\Jogos\Conto da Lua\Game.exe")), "dois jogos");
            Equal("nw (Terceiro)", GameWatcher.NameFor("nw", @"D:\Terceiro\bin\win64\nw.exe"));
            Equal("FF7Remake", GameWatcher.NameFor("FF7Remake", @"D:\x\FF7Remake.exe"), "nome proprio continua como era");
            Equal("Game", GameWatcher.NameFor("Game", null));
            Equal("FF7Remake", GameWatcher.OfWindow("FF7Remake", "Final"));
            Equal(null, GameWatcher.OfWindow("rpg2003", "janela que nao existe"), "com ela fechada nao se sabe qual jogo e");
            Equal("con_.jogo", ProfileStore.KeyFor("con.jogo.exe"));
        });
    }
}
