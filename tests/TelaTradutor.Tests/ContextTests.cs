using System.Text;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Nomes e termos do jogo, quem fala, e a memoria da conversa. Perfis sempre em pasta temporaria.</summary>
public static class ContextTests
{
    private static OcrLine Line(string text, int x, int y, int w, int h) => new()
    {
        Text = text, Bounds = new RectI(x, y, w, h), Box = RotatedBox.FromRect(new RectI(x, y, w, h)),
        Confidence = 0.95f, DetectionScore = 0.9f,
    };

    private static TermSet Set(params Term[] terms) => new(terms, Array.Empty<Correction>());

    private static GameContext Playing(params Term[] terms)
    {
        var game = new GameContext();
        game.Open("jogo");
        foreach (var t in terms) Equal(null, game.SaveTerm(t), "guardar " + t.Source);
        return game;
    }

    private static void WithStore(Action<ProfileStore, string> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "tt-perfis-" + Guid.NewGuid());
        try { body(new ProfileStore(folder), folder); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void WithService(ITranslationProvider provider, GameContext game, Action<TranslationService, LruCache<string, TranslationResult>> body, string target = "pt-BR")
    {
        var cache = new LruCache<string, TranslationResult>(1000);
        var service = new TranslationService(provider, null, target, cache, concurrency: 1, game: game);
        try { body(service, cache); }
        finally { service.DisposeAsync().AsTask().Wait(); }
    }

    private static string Ask(TranslationService service, string text)
    {
        text = TextFilters.ForTranslation(text);
        TranslationResult result = null!;
        if (!service.TryGetCached(text, out result)) service.SetWanted(new[] { text });
        Assert(SpinWait.SpinUntil(() => service.TryGetCached(text, out result), 5000), $"'{text}' nao foi traduzido");
        return result.Text;
    }

    public static void Run()
    {
        Matching();
        CommonWords();
        Sentences();
        Learning();
        Profiles();
        Corrections();
        SpeakerGenders();
        Labels();
        Corners();
        Memory();
    }

    // ------------------------------------------------------------------ achar os termos

    private static void Matching()
    {
        Test("termos: o mais longo ganha, e palavra inteira em katakana e em letras latinas", () =>
        {
            var set = Set(new("ユウタ", "Yuta"), new("ユウタロウ", "Yutaro"), new("レン", "Ren"), new("Ana", "Ana"), new("光", "Hikari"));
            Equal("Yutaroは強い", set.Find("ユウタロウは強い")!.Written());
            Equal("YutaとRenは強い", set.Find("ユウタとレンは強い")!.Written());
            Equal(null, set.Find("フレンドを呼ぶ"), "レン dentro de フレンド");
            Equal(null, set.Find("レンガを積む"), "レン dentro de レンガ");
            Equal(null, set.Find("Bananas are good"), "Ana dentro de Banana");
            Equal("[[0]] is here", set.Find("ANA is here")!.Marked(), "sem diferenciar maiusculas");
            Equal("Hikariは走る", set.Find("光は走る")!.Written(), "kanji vale por trecho");
        });

        Test("termos: texto que e so nome e pontuacao nao vai ao tradutor", () =>
        {
            var set = Set(new("ティファ", "Tifa"), new("クラウド", "Cloud"), new("ストライフ", "Strife"));
            Equal("Tifa", set.NamesOnly("ティファ"));
            Equal("Tifa!", set.NamesOnly("ティファ!"));
            Equal("Cloud Strife", set.NamesOnly("クラウド・ストライフ"));
            Equal("\"Tifa, Cloud.\"", set.NamesOnly("「ティファ、クラウド。」"));
            Equal(null, set.NamesOnly("ティファさん"));
        });

        Test("termos: espaco entre letras latinas coladas", () =>
        {
            var set = Set(new("ポーション", "Poção"), new("ナイトソード", "Espada da Noite"));
            Equal("HP Poçãoを使う", set.Find("HPポーションを使う")!.Written());
            Equal("Poção ×3を手に入れた", set.Find("ポーション×3を手に入れた")!.Written().Replace("Poção×", "Poção ×"));
        });

        Test("termos: marcadores voltam todos, uma vez cada", () =>
        {
            var hits = Set(new("Hope", "Hope"), new("Rain", "Rain")).Find("Hope told Rain that Hope was right.")!;
            Equal("[[0]] told [[1]] that [[0]] was right.", hits.Marked());
            Equal("Hope disse a Rain que Hope estava certa.", hits.Unmark("[[0]] disse a [[1]] que [[ 0 ]] estava certa."));
            Equal(null, hits.Unmark("[[0]] disse a [[1]] que estava certa."), "faltou um");
            Equal(null, hits.Unmark("[[0]] disse a [[1]] e a [[2]] que [[0]] estava certa."), "marcador inventado");
            Equal(null, hits.Unmark("[0]] disse a [[1]] que [[0]] estava certa."), "marcador quebrado");
        });

        Test("termos: a conferencia aceita plural e acento, e conserta a grafia do nome", () =>
        {
            var things = Set(new("ポーション", "Poção"), new("月の剣", "Lâmina Lunar")).Find("ポーションと月の剣")!;
            Assert(things.KeptIn("Ganhei 3 Poções e as Lâminas Lunares!"), "plural");
            Assert(!things.KeptIn("Ganhei 3 garrafas e a Lâmina Lunar!"), "sumiu um");
            var names = Set(new("ユウタ", "Yuta"), new("レン", "Ren")).Find("ユウタとレン")!;
            Equal("Yuta e Ren foram embora.", names.Repair("Yuuta e Len foram embora."));
            Equal("A chuva caiu.", names.Repair("A chuva caiu."), "palavra que nao e o nome fica");
            Equal("「Yutaが来た」", names.Repair("「Yuutaが来た」"), "resto de japones colado no nome fica");
            var sisters = Set(new("アナ", "Ana"), new("アンナ", "Anna")).Find("アナとアンナ")!;
            Equal("Anna chegou.", sisters.Repair("Anna chegou."), "o nome de outro termo nao e trocado");
            Assert(Set(new Term("ユリ", "Yuri")).Find("ユリは")!.KeptIn("Yuri foi") && !Set(new Term("アナ", "Ana")).Find("アナは")!.KeptIn("A banana sumiu"), "so palavra inteira conta");
        });

        Test("nomes: o som separa transliteracao de traducao (respostas reais do Google)", () =>
        {
            foreach (var (kana, latin) in new[]
            {
                ("ユウタ", "Yuta"), ("ティファ", "tifa"), ("レン", "Ren"), ("レン", "Len"), ("セシル", "cecil"), ("アリス", "Alice"),
                ("エルザ", "Elza"), ("エルザ", "Elsa"), ("ミサキ", "Misaki"), ("タケシ", "Takeshi"), ("ユウキ", "Yuki"), ("リオン", "Rion"),
            }) Assert(NameSound.SameName(kana, latin), $"{kana} e {latin} sao o mesmo nome");
            foreach (var (kana, other) in new[]
            {
                ("クラウド", "nuvem"), ("ジュン", "junho"), ("ゲーム", "jogo"), ("ポーション", "poção"), ("ドア", "porta"), ("レイン", "chuva"),
            }) Assert(!NameSound.SameName(kana, other), $"{kana} e {other} nao soam igual");
            Equal("Yuta", NameSound.Spell("ユウタ"));
            Equal("Jun", NameSound.Spell("ジュン"));
        });
    }

    // ------------------------------------------------------------------ A5c

    private static void CommonWords()
    {
        Test("palavra comum: so vale quando a fala a usa como nome", () =>
        {
            var set = Set(new Term("晨曦", "Chenxi") { CommonWord = true }, new Term("하늘", "Haneul") { CommonWord = true }, new Term("ヒカリ", "Hikari") { CommonWord = true },
                new Term("光", "Hikaru") { CommonWord = true }, new Term("Hope", "Hope") { CommonWord = true });
            Equal(null, set.Find("晨曦照在山顶上"), "a luz da manha");
            Equal(null, set.Find("하늘에 구름 한 점 없네요"), "o ceu");
            Equal("Chenxi,快走!", set.Find("晨曦,快走!")?.Written(), "chamada no comeco");
            Equal("Haneul 씨, 가요", set.Find("하늘 씨, 가요")?.Written(), "com tratamento");
            // Os outros sinais.
            Assert(set.Find("快走,晨曦!") != null, "chamada no fim");
            Assert(set.Find("晨曦") != null && set.Find("【晨曦】") != null, "o texto inteiro, ou o rotulo");
            Assert(set.Find("하늘아, 가자") != null && set.Find("하늘아래 땅") == null, "아 so quando fecha a palavra");
            Assert(set.Find("ヒカリさんは来た") != null && set.Find("光先輩を呼ぶ") != null, "japones com tratamento");
            Assert(set.Find("ヒカリが差しこむ") == null && set.Find("光が見える") == null, "a luz");
            Assert(set.Find("I told Hope to wait.") != null && set.Find("There is still hope.") == null, "em letras latinas, maiuscula no meio da frase");
        });

        Test("palavra comum: sem a marca, vale sempre; aceitar sugestao nao marca", () =>
        {
            Equal("Chenxi照在山顶上", Set(new Term("晨曦", "Chenxi")).Find("晨曦照在山顶上")!.Written());
            var game = Playing();
            Equal(null, game.Accept("ヒカリ", "Hikari"));
            Assert(!game.Terms.Single().CommonWord, "nada e marcado sozinho");
        });
    }

    // ------------------------------------------------------------------ frases com termos

    private static void Sentences()
    {
        Test("frase: termo em letras latinas, com idioma dito, e a correta volta na primeira", () =>
        {
            var game = Playing(new("クラウド", "Cloud"), new("ティファ", "Tifa"));
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t == "CloudはTifaに花をあげた。" ? "Cloud deu uma flor para Tifa." : "pt:" + t };
            WithService(provider, game, (service, _) =>
            {
                Equal("Cloud deu uma flor para Tifa.", Ask(service, "クラウドはティファに花をあげた。"));
                Equal(1, provider.Log.Count, "pedidos");
                Equal("ja", provider.Log[0].Source, "idioma de origem dito");
                Assert(service.TryGetCached("クラウドはティファに花をあげた。", out var r) && r.DetectedLanguage == "ja", "o idioma nao fica vazio");
            });
        });

        Test("frase: nome traduzido na primeira vai com marcador, junto com o texto simples", () =>
        {
            // Caso medido: Rain, escrito em letras latinas, voltou "a chuva".
            var game = Playing(new Term("レイン", "Rain"));
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t.StartsWith("Rain") ? "A chuva foi embora." : t.StartsWith("[[0]]") ? "[[0]] foi embora." : "Raine partiu." };
            WithService(provider, game, (service, _) =>
            {
                Equal("Rain foi embora.", Ask(service, "レインは去った。"));
                Equal(2, provider.Log.Count, "pedidos");
                Equal("[[0]]は去った。|レインは去った。", string.Join('|', provider.Log[1].Texts));
            });
        });

        Test("frase: marcador perdido cai na traducao simples, e o marcador nunca aparece", () =>
        {
            var game = Playing(new Term("レイン", "Rain"), new Term("Hope", "Hope"));
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t.Contains("[[") ? "[ [0] ] foi embora." : t.StartsWith("Rain") ? "A chuva foi." : t.StartsWith("Hope") ? "Esperança se foi." : "Ele foi embora." };
            WithService(provider, game, (service, _) =>
            {
                Equal("Ele foi embora.", Ask(service, "レインは去った。"));
                Equal("Esperança se foi.", Ask(service, "Hope is gone."));
                Equal(4, provider.Log.Count, "dois pedidos por texto, no maximo");
            });
        });

        Test("frase: em letras latinas, so marcador, no mesmo lote e em automatico", () =>
        {
            var game = Playing(new Term("Hope", "Hope"));
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t.Replace("[[0]] is waiting", "[[0]] está esperando").Replace("Open the door", "Abra a porta") };
            WithService(provider, game, (service, _) =>
            {
                service.SetWanted(new[] { "Hope is waiting.", "Open the door." });
                Assert(SpinWait.SpinUntil(() => service.TryGetCached("Open the door.", out TranslationResult _), 5000), "o lote nao voltou");
                Equal("Hope está esperando.", Ask(service, "Hope is waiting."));
                Equal("Abra a porta.", Ask(service, "Open the door."));
                Equal(1, provider.Log.Count, "um lote so");
                Equal(null, provider.Log[0].Source);
            });
        });

        Test("frase: o mesmo nome sai igual em todas as falas, mesmo com o tradutor variando", () =>
        {
            var game = Playing(new Term("ユウタ", "Yuta"));
            string[] forms = { "Yuuta", "Yuta", "YUTA", "Yūta" };
            int n = 0;
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => $"{forms[n++ % 4]} disse: {t.Length}." };
            WithService(provider, game, (service, _) =>
            {
                var all = Enumerable.Range(0, 8).Select(i => Ask(service, "ユウタは" + new string('歩', i + 1) + "いた。")).ToList();
                Assert(all.All(t => t.StartsWith("Yuta ")), string.Join('|', all));
                Equal(8, provider.Log.Count, "nenhum pedido a mais");
            });
        });

        Test("frase: so o principal medido recebe o termo; nos outros a grafia e consertada na volta", () =>
        {
            var game = Playing(new Term("ユウタ", "Yuta"), new Term("キミ", "Kimi"));
            var provider = new ScriptedProvider { Reply = _ => "Yuuta saiu." };
            WithService(provider, game, (service, _) =>
            {
                Equal("Yuta saiu.", Ask(service, "ユウタは出かけた。"));
                Equal("ユウタは出かけた。", provider.Texts.Single(), "o texto vai como esta na tela");
                Equal("Kimi", Ask(service, "キミ"), "texto inteiro vale em qualquer servico");
                Equal(1, provider.Sent);
            });
            // A reserva da cadeia recebe so os textos, mesmo com o principal aceitando termos.
            var google = new ScriptedProvider { AppliesTerms = true, Fail = true };
            var backup = new ScriptedProvider { Reply = _ => "Yuuta saiu." };
            WithService(new FallbackProvider(google, backup), game, (service, _) =>
            {
                Assert(service.WritesNames("ユウタは出かけた。"), "o principal escreve os nomes");
                Equal("Yuta saiu.", Ask(service, "ユウタは出かけた。"));
                Equal("Yutaは出かけた。", google.Texts.Single());
                Equal("ユウタは出かけた。", backup.Texts.Single());
                // E o que a IA pergunta antes de entrar: sobre a legenda da reserva ela nao foi medida.
                Assert(!service.WritesNames("ユウタは出かけた。") && !service.WritesNames("ユウタが来た。"), "a reserva nao escreve os nomes");
                Assert(service.WritesNames("雨が降っている。"), "sem nome no texto tanto faz quem responde");
            });
        });

        Test("frase: a IA fica sabendo do nome em maiusculas e do idioma que o termo prova, como o tradutor", () =>
        {
            var game = Playing(new Term("Rose", "Rosa"), new Term("光", "Hikari"), new Term("ユウタ", "Yuta"));
            var text = TextFilters.ForTranslation("TALK TO ROSE");
            game.NoteCapitals(text);
            WithService(new ScriptedProvider(), game, (service, _) => Assert(!service.WritesNames(text), "este servico nao escreve Rosa"));
            WithService(new ScriptedProvider { AppliesTerms = true }, game, (service, _) =>
            {
                Assert(service.WritesNames(text), "este escreve");
                Equal("ja", service.SourceOf("光、参上。"));
                Equal(null, service.SourceOf("夜明参上。"), "sem termo nem sessao japonesa, o servico detecta");
            });
        });

        Test("frase: mudar a lista so refaz os textos em que o termo aparece", () =>
        {
            var game = Playing();
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => t.Contains("Cloud") ? "Cloud chegou." : t.Contains("クラウド") ? "A nuvem chegou." : "pt:" + t };
            WithService(provider, game, (service, _) =>
            {
                Equal("A nuvem chegou.", Ask(service, "クラウドが来た。"));
                Ask(service, "雨が降っている。");
                int before = service.Revision;
                Equal(null, game.SaveTerm(new("クラウド", "Cloud")));
                Assert(service.Revision != before, "a tela precisa saber que mudou");
                Assert(!service.TryGetCached("クラウドが来た。", out TranslationResult _), "a antiga nao serve mais");
                Assert(service.TryGetCached("雨が降っている。", out TranslationResult _), "o texto sem o termo continua valendo");
                Equal("Cloud chegou.", Ask(service, "クラウドが来た。"));
                Equal(3, provider.Sent, "pedidos");
                Equal(null, game.RemoveTerm("クラウド"));
                Equal("A nuvem chegou.", Ask(service, "クラウドが来た。"));
                Equal(3, provider.Sent, "a traducao de antes do termo ainda estava guardada");
            });
        });

        Test("frase: traducao antiga em que o nome ja saiu certo e aproveitada", () =>
        {
            var game = Playing();
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = _ => "Yuuta chegou." };
            WithService(provider, game, (service, _) =>
            {
                Ask(service, "ユウタが来た。");
                Equal(null, game.SaveTerm(new("ユウタ", "Yuta")));
                Equal("Yuta chegou.", Ask(service, "ユウタが来た。"));
                Equal(1, provider.Sent);
            });
        });

        Test("frase: termo e numero juntos continuam com um molde so", () =>
        {
            var game = Playing(new Term("ポーション", "Poção"));
            var provider = new ScriptedProvider { AppliesTerms = true, Reply = t => "Ganhei " + string.Concat(t.Where(char.IsAsciiDigit)) + " Poções!" };
            WithService(provider, game, (service, _) =>
            {
                Equal("Ganhei 3 Poções!", Ask(service, "ポーションを3個手に入れた!"));
                Equal("Ganhei 7 Poções!", Ask(service, "ポーションを7個手に入れた!"));
                Equal(1, provider.Sent, "pedidos");
            });
        });

        Test("traduzir de novo: pergunta ao outro servico, troca a legenda e na vez seguinte volta", () =>
        {
            var google = new ScriptedProvider { Reply = _ => "Primeira." };
            var other = new ScriptedProvider { Reply = _ => "Segunda." };
            WithService(new FallbackProvider(google, other), Playing(), (service, cache) =>
            {
                Equal("Primeira.", Ask(service, "行くぞ。"));
                int before = service.Revision;
                Equal("Segunda.", service.RetranslateAsync("行くぞ。").Result);
                Assert(service.Revision != before, "a tela precisa saber que mudou");
                Equal("Segunda.", Ask(service, "行くぞ。"));
                Equal(1, google.Sent, "o principal nao e perguntado outra vez");
                var path = Path.Combine(Path.GetTempPath(), "tt-" + Guid.NewGuid() + ".dat");
                try
                {
                    new TranslationMemory(path).Save(cache);
                    var saved = new LruCache<string, TranslationResult>(100);
                    new TranslationMemory(path).Load(saved);
                    Equal("Primeira.", string.Join('|', saved.Export().Select(e => e.Value.Text)), "so a primeira vai para o arquivo; a do outro servico, nao");
                }
                finally { File.Delete(path); }
                Equal("Primeira.", service.RetranslateAsync("行くぞ。").Result);
                Equal("Primeira.", Ask(service, "行くぞ。"));
            });
        });
    }

    // ------------------------------------------------------------------ nomes aprendidos

    /// <summary>Faz o papel do ciclo: mostra os textos e responde as palavras perguntadas.</summary>
    private static List<string> Watch(GameContext game, Dictionary<string, string> google, params (string Text, bool Speaker)[] seen)
    {
        var asked = new List<string>();
        foreach (var (text, speaker) in seen)
        {
            game.Observe(TextFilters.ForTranslation(text), speaker);
            foreach (var word in game.Unanswered())
            {
                asked.Add(word);
                game.Answer(word, google[word]);
            }
        }
        return asked;
    }

    private static readonly Dictionary<string, string> Google = new()
    {
        ["ユウタ"] = "Yuta", ["ティファ"] = "tifa", ["クラウド"] = "nuvem", ["ジュン"] = "junho", ["レン"] = "Ren", ["エルザ"] = "Elza",
        ["ギルド"] = "guilda", ["ソード"] = "espada", ["勇者"] = "Herói", ["Hope"] = "Esperança", ["セシル"] = "cecil",
    };

    private static void Learning()
    {
        Test("nomes aprendidos: tres falas bastam, e a grafia fica fixa na sessao", () =>
        {
            var game = Playing();
            Equal(0, Watch(game, Google, ("ユウタが来た。", false), ("ユウタは強い。", false), ("ユウタは強い。", false)).Count, "a mesma fala duas vezes conta uma");
            Equal("ユウタ", string.Join(',', Watch(game, Google, ("ユウタと行く。", false))));
            var s = game.Suggestions.Single();
            Equal(new Suggestion("ユウタ", "Yuta", 3, SuggestionOrigin.Repeated, true), s);
            Equal("Yutaはどこだ", game.Active.Find("ユウタはどこだ")!.Written(), "ja vale para as falas seguintes");
            Equal(0, Watch(game, Google, ("ユウタを呼ぶ。", false)).Count, "perguntado uma vez so");
        });

        Test("nomes aprendidos: tratamento ou rotulo bastam uma vez", () =>
        {
            var game = Playing();
            Watch(game, Google, ("レンさんはどこ?", false), ("エルザ", true));
            Equal("エルザ:Elza:Speaker,レン:Ren:Honorific", string.Join(',', game.Suggestions.OrderBy(s => s.Source, StringComparer.Ordinal).Select(s => $"{s.Source}:{s.Proposal}:{s.Origin}")));
            Assert(game.Suggestions.All(s => s.InUse), "as duas valem");
        });

        Test("nomes aprendidos: palavra comum e esquecida, e emprestimo nem e perguntado", () =>
        {
            var game = Playing();
            var asked = Watch(game, Google, ("ソードを取る。", false), ("ソードがある。", false), ("ソードを売る。", false), ("ソードだ。", false),
                ("アイテムを取る。", false), ("アイテムだ。", false), ("アイテムがある。", false), ("システム", true));
            Equal("ソード", string.Join(',', asked));
            Equal(0, game.Suggestions.Count, "sugestoes");
            Equal(null, game.Active.Find("ソードを取る。"));
        });

        Test("nomes aprendidos: nome que tambem e palavra vira so sugestao", () =>
        {
            var game = Playing();
            Watch(game, Google, ("クラウド", true), ("ジュンくん、待って!", false), ("ティファが来た。", false), ("ティファ、行こう。", false), ("ティファだ。", false));
            Equal("クラウド:Kuraudo,ジュン:Jun,ティファ:Tifa", string.Join(',', game.Suggestions.OrderBy(s => s.Source, StringComparer.Ordinal).Select(s => $"{s.Source}:{s.Proposal}")));
            Assert(game.Suggestions.All(s => !s.InUse), "nenhuma vale sem a pessoa aceitar");
            Equal(null, game.Active.Find("クラウドが来た。"));
            Equal(null, game.Accept("クラウド", "Cloud", Gender.Masculine));
            Equal("Cloudが来た。", game.Active.Find("クラウドが来た。")!.Written());
            Equal(null, game.Accept("ティファ"), "aceitar como proposto");
            Equal("Tifa", game.Terms.Single(t => t.Source == "ティファ").Target);
            Equal("ジュン", string.Join(',', game.Suggestions.Select(s => s.Source)), "o aceito sai das sugestoes");
        });

        Test("nomes aprendidos: rotulo em kanji ou letras latinas so sugere", () =>
        {
            var game = Playing();
            Watch(game, Google, ("勇者", true), ("Hope", true));
            Equal("Hope:Hope,勇者:Herói", string.Join(',', game.Suggestions.OrderBy(s => s.Source, StringComparer.Ordinal).Select(s => $"{s.Source}:{s.Proposal}")));
            Assert(game.Suggestions.All(s => !s.InUse), "sem leitura para comparar, nada vale sozinho");
        });

        Test("sugestoes: dispensada nao volta, nem na proxima sessao; esquecer mantem o que a pessoa fez", () => WithStore((store, _) =>
        {
            var game = new GameContext(store);
            game.Open("jogo");
            Equal(null, game.SaveTerm(new("光", "Hikari")));
            Watch(game, Google, ("ユウタくん!", false), ("レンくん!", false));
            Equal(null, game.Dismiss("ユウタ"));
            Equal(null, game.Active.Find("ユウタが来た。"), "a grafia aprendida deixa de valer");
            Equal("レン", string.Join(',', game.Suggestions.Select(s => s.Source)));
            int before = game.Version;
            game.Forget();
            Assert(game.Version != before, "a tela precisa saber");
            Equal(0, game.Suggestions.Count, "o aprendido some");
            Equal(null, game.Active.Find("レンが来た。"));
            Equal("光", game.Terms.Single().Source, "o que a pessoa escreveu fica");
            Watch(game, Google, ("ユウタくん、走れ!", false));
            Equal(0, game.Suggestions.Count, "dispensada nao volta");
            var next = new GameContext(store);
            next.Open("jogo");
            Watch(next, Google, ("ユウタくん、走れ!", false));
            Equal(0, next.Suggestions.Count, "nem depois de fechar o programa");
        }));

        Test("nomes aprendidos: trocar de jogo guarda cada um com o seu", () =>
        {
            var game = Playing();
            Watch(game, Google, ("ユウタくん!", false));
            game.Open("outro");
            Equal(0, game.Suggestions.Count);
            Equal(null, game.Active.Find("ユウタが来た。"));
            game.Open("jogo");
            Equal(1, game.Suggestions.Count, "voltar ao jogo nao perde o que foi aprendido");
        });
    }

    // ------------------------------------------------------------------ perfil

    private static void Profiles()
    {
        Test("perfil: grava so o que a pessoa fez, e volta igual", () => WithStore((store, folder) =>
        {
            var game = new GameContext(store);
            Equal(true, game.SaveTerm(new("クラウド", "Cloud")) != null, "sem jogo nao ha onde guardar");
            game.Open("FF7Remake.exe");
            Equal(new GameInfo("ff7remake", "FF7Remake"), game.Current);
            game.Observe("ひみつの会話です。", false);
            Watch(game, Google, ("ユウタくん!", false));
            Assert(!Directory.Exists(folder), "so jogar nao cria arquivo");
            Equal(null, game.SaveTerm(new Term("クラウド", " Cloud ", Gender.Masculine) { CommonWord = true }));
            Equal(null, game.SetDefaultSpeaker(Gender.Feminine));
            Equal(null, game.Correct("はい。", "Pode deixar.", "pt-BR"));
            var file = File.ReadAllText(Path.Combine(folder, "ff7remake.json"));
            Assert(file.Contains("クラウド") && !file.Contains("ユウタ") && !file.Contains("Yuta") && !file.Contains("会話"), "arquivo: " + file);
            var again = new GameContext(store);
            again.Open("ff7remake");
            Equal(new Term("クラウド", "Cloud", Gender.Masculine) { CommonWord = true }, again.Terms.Single());
            Equal(Gender.Feminine, again.DefaultSpeaker);
            Equal(new Correction("はい。", "Pode deixar.", "pt-BR"), again.Corrections.Single());
            Equal(new GameInfo("ff7remake", "FF7Remake"), again.SavedGames().Single());
            Equal(null, again.RemoveTerm("クラウド"));
            Equal(null, again.SetDefaultSpeaker(Gender.None));
            Equal(null, again.RemoveCorrection("はい。", "pt-BR"));
            Assert(!File.Exists(Path.Combine(folder, "ff7remake.json")), "perfil vazio nao deixa arquivo");
        }));

        Test("perfil: a mudanca vai para o jogo pedido, sem mexer no que esta em uso", () => WithStore((store, folder) =>
        {
            var game = new GameContext(store);
            game.Open("jogo a");
            game.Open("jogo b");
            int version = game.Version;
            Equal(null, game.SaveTerm(new Term("クラウド", "Cloud"), game: "jogo a"));
            Equal(null, game.Correct("はい。", "Pode deixar.", "pt-BR", "jogo a"));
            Equal($"0 False True {version}", $"{game.Terms.Count} {game.IsCorrected("はい。", "pt-BR")} {game.IsCorrected("はい。", "pt-BR", "jogo a")} {game.Version}");
            Equal("Cloud Pode deixar.", $"{store.Load("jogo a", "", out _, out _).Terms.Single().Target} {store.Load("jogo a", "", out _, out _).Corrections.Single().Translation}");
            game.Open("jogo a");
            Equal("Cloud", game.Terms.Single().Target);
        }));

        Test("perfil: sem conseguir gravar, a mudanca vale na sessao e o jogo diz que ela nao foi para o disco", () => WithStore((store, folder) =>
        {
            var game = new GameContext(store);
            game.Open("jogo");
            File.WriteAllText(folder, "");
            try { Equal(game.SaveTerm(new Term("クラウド", "Cloud")), game.Problem); }
            finally { File.Delete(folder); }
            Assert(game.Problem != null && game.Terms.Count == 1, "vale agora");
            game.Forget();
            Assert(game.Problem != null, "esquecer nao grava");
            game.Open("outro");
            Equal(null, game.Problem, "e so daquele jogo");
            game.Open("jogo");
            Equal(null, game.SetDefaultSpeaker(Gender.Feminine));
            Equal(null, game.Problem, "gravou");
            Equal("Cloud", store.Load("jogo", "", out _, out _).Terms.Single().Target, "com tudo o que faltava");
        }));

        Test("perfil: editar, repetir e recusar com um aviso claro", () =>
        {
            var game = Playing(new Term("クラウド", "Cloud"), new Term("ティファ", "Tifa"));
            Equal(null, game.SaveTerm(new("ＣＬＯＵＤ", "Cloud")), "largura dupla");
            Equal("CLOUD", game.Terms[2].Source);
            Equal(null, game.SaveTerm(new("cloud", "Clodoaldo")), "o mesmo nome altera");
            Equal(3, game.Terms.Count);
            Equal(null, game.SaveTerm(new("クラウディア", "Cláudia"), replacing: "クラウド"));
            Equal("クラウディア", game.Terms[0].Source, "a linha fica no lugar");
            Assert(game.SaveTerm(new("ティファ", "X"), replacing: "クラウディア") != null, "nao engole outra linha");
            foreach (var bad in new[] { new Term("", "X"), new Term("X", ""), new Term("の", "de"), new Term("a", "b"), new Term("123", "X"), new Term(new string('ア', 61), "X") })
                Assert(game.SaveTerm(bad) != null, "deveria recusar " + bad);
            Equal(null, game.SaveTerm(new("光", "Hikari")), "um kanji pode ser nome");
        });

        Test("perfil: arquivo ilegivel e guardado de lado, nunca apagado", () => WithStore((store, folder) =>
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "jogo.json");
            File.WriteAllText(path, "{ \"Terms\": [ {\"Source\": \"クラ");
            var game = new GameContext(store);
            game.Open("jogo");
            Equal(0, game.Terms.Count);
            Equal(null, game.SaveTerm(new("レン", "Ren")));
            Assert(File.ReadAllText(path + ".antigo").Contains("クラ"), "o arquivo da pessoa continua la");
            Assert(File.ReadAllText(path).Contains("レン"), "e o novo grava normal");
        }));

        Test("perfil: nome de processo vira nome de arquivo seguro", () =>
        {
            Equal("jogo", ProfileStore.KeyFor("Jogo.exe"));
            Equal("a_b_c", ProfileStore.KeyFor("a/b:c"));
            Equal("con_", ProfileStore.KeyFor("CON"));
            Equal("..", ProfileStore.KeyFor("..") is "" ? ".." : ProfileStore.KeyFor(".."), "pontos nao sobem de pasta");
        });

        Test("jogo em foco: Alt+Tab rapido nao troca; voltar ao jogo e rapido; o Windows nao conta", () =>
        {
            var game = new GameContext();
            var watcher = new GameWatcher(game);
            watcher.See("explorer", 0);
            Equal(null, game.Current);
            watcher.See("jogo", 100);
            Equal("jogo", game.Current!.Key, "a primeira janela vale na hora");
            watcher.See("chat", 1000);
            watcher.See("chat", 1000 + GameWatcher.NewGameMs - 1);
            watcher.See("jogo", 6000);
            Equal("jogo", game.Current!.Key, "passagem rapida");
            watcher.See("chat", 10_000);
            watcher.See("", 12_000);
            watcher.See("chat", 13_000);
            watcher.See("chat", 13_000 + GameWatcher.NewGameMs - 1);
            Equal("jogo", game.Current!.Key, "o tempo recomeca quando outra janela passa na frente");
            watcher.See("chat", 13_000 + GameWatcher.NewGameMs);
            Equal("chat", game.Current!.Key);
            watcher.See("jogo", 20_000);
            watcher.See("jogo", 20_000 + GameWatcher.KnownGameMs);
            Equal("jogo", game.Current!.Key, "jogo conhecido volta logo");
        });

        Test("interface: Changed chega pelo contexto dado, fora da thread do ciclo", () =>
        {
            var ui = new Recorder();
            var game = new GameContext(null, ui);
            int calls = 0;
            game.Changed += () => calls++;
            game.Open("jogo");
            game.SaveTerm(new("レン", "Ren"));
            Equal(0, calls, "nada direto na thread de quem mudou");
            ui.Run();
            Equal(2, calls);
        });
    }

    private sealed class Recorder : SynchronizationContext
    {
        private readonly List<Action> _posted = new();
        public override void Post(SendOrPostCallback d, object? state) => _posted.Add(() => d(state));
        public void Run() { foreach (var a in _posted.ToList()) a(); _posted.Clear(); }
    }

    // ------------------------------------------------------------------ correcoes

    private static void Corrections()
    {
        Test("correcao: ganha do cache e do tradutor, na hora, so naquele idioma", () =>
        {
            var game = Playing(new Term("はい", "Sim"));
            var provider = new ScriptedProvider();
            WithService(provider, game, (service, _) =>
            {
                Ask(service, "行くぞ。");
                Equal(null, game.Correct("行くぞ。", "Vamos nessa.", "pt-BR"));
                Equal("Vamos nessa.", Ask(service, "行くぞ。"));
                Equal(null, game.Correct("はい", "Pois não", "pt-BR"));
                Equal("Pois não", Ask(service, "はい"), "ganha tambem do termo");
                Equal(null, game.Correct("GAME OVER", "Fim de jogo", "pt-BR"));
                Equal("Fim de jogo", Ask(service, "GAME OVER"), "do jeito que esta no historico");
                Equal(1, provider.Sent, "nada foi pedido de novo");
                Equal(null, game.RemoveCorrection("行くぞ。", "pt-BR"));
                Equal("pt:行くぞ。", Ask(service, "行くぞ。"));
            });
            WithService(provider, game, (service, _) => Equal("pt:GAME OVER".ToLowerInvariant(), Ask(service, "GAME OVER").ToLowerInvariant(), "outro idioma"), target: "es");
        });
    }

    // ------------------------------------------------------------------ genero de quem fala

    private static void SpeakerGenders()
    {
        Test("genero: nas legendas gravadas, exatamente as 24 mudam", () =>
        {
            using var stream = typeof(ContextTests).Assembly.GetManifestResourceStream("legendas-gravadas.txt")!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            int changed = 0, total = 0;
            var wrong = new List<string>();
            while (reader.ReadLine() is { } line)
            {
                var parts = line.Split('\t').Select(p => p.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\\", "\\")).ToArray();
                var expected = parts.Length > 1 ? parts[1] : parts[0];
                var got = SpeakerGender.Feminine(parts[0]);
                total++;
                if (got != parts[0]) changed++;
                if (got != expected) wrong.Add($"'{parts[0]}' -> '{got}'");
            }
            Equal("", string.Join(" | ", wrong), "diferente do esperado");
            Equal(325, total, "legendas");
            Equal(24, changed, "mudadas");
        });

        Test("genero: 60 frases novas sobre outros ou sobre coisas ficam como estao", () =>
        {
            var changed = OtherPeople.Where(s => SpeakerGender.Feminine(s) != s).Select(s => $"'{s}' -> '{SpeakerGender.Feminine(s)}'").ToList();
            Equal(60, OtherPeople.Length);
            Equal("", string.Join(" | ", changed));
        });

        Test("genero: frases novas de quem fala", () =>
        {
            foreach (var (before, after) in new[]
            {
                ("Estou morto de fome.", "Estou morta de fome."), ("Não estou pronto ainda.", "Não estou pronta ainda."),
                ("Fiquei muito feliz e nervoso.", "Fiquei muito feliz e nervoso."), ("Fui preso ontem.", "Fui presa ontem."),
                ("Muito obrigado, senhor!", "Muito obrigada, senhor!"), ("Eu não era tão corajoso.", "Eu não era tão corajosa."),
                ("Eu mesmo vou.", "Eu mesma vou."), ("Moro sozinho aqui.", "Moro sozinha aqui."), ("ESTOU PRONTO!", "ESTOU PRONTA!"),
            }) Equal(after, SpeakerGender.Feminine(before));
        });

        Test("genero: vem do nome no perfil; sem rotulo, do padrao; sem marca, nada", () =>
        {
            var game = Playing(new Term("ティファ", "Tifa", Gender.Feminine), new Term("クラウド", "Cloud"));
            Equal(Gender.Feminine, game.GenderOf("ティファ"));
            Equal(Gender.None, game.GenderOf("クラウド"));
            Equal(Gender.None, game.GenderOf("ユウタ"));
            Equal(Gender.None, game.GenderOf(null));
            game.SetDefaultSpeaker(Gender.Feminine);
            Equal(Gender.Feminine, game.GenderOf(null));
            Equal(Gender.None, game.GenderOf("ユウタ"), "o padrao nao vale para quem tem rotulo");
        });
    }

    private static readonly string[] OtherPeople =
    {
        "Ele está cansado.", "Você está pronto?", "O castelo ficou destruído.", "O velho estava sozinho na cabana.", "Ele foi obrigado a sair.",
        "Ele se sentiu obrigado.", "Meu irmão ficou preocupado.", "O portão está fechado.", "Você parece surpreso.", "Seu pai está vivo.",
        "O rei foi traído.", "Encontrei o menino sozinho.", "Não vou deixar o Ren sozinho.", "Estou com medo.", "Estou no caminho certo.",
        "Fui direto para casa.", "Estou falando sério.", "Vou logo.", "Sou amigo dele.", "Sou o dono deste lugar.",
        "Sou um soldado do reino.", "Fui aluno desta escola.", "Estou vendo um gato.", "Estou quase chegando.", "Isso está errado.",
        "Tudo ficou escuro.", "O barco está pronto para partir.", "Quem está ferido?", "O cavalo está cansado.", "Este livro é antigo.",
        "Você foi escolhido.", "Meu mestre está morto.", "Ele disse que estava perdido.", "O anel foi roubado.", "Eu era o segundo da fila.",
        "Era um dia bonito.", "Estava frio e escuro.", "O jantar está servido.", "O inimigo ficou furioso.", "Sou velho amigo do prefeito.",
        "Fui até o mercado comprar trigo.", "Estou dentro do castelo.", "Estou perto do rio.", "Fui médico durante a guerra.", "O bebê ficou quieto.",
        "Você ficou louco?", "O feitiço foi quebrado.", "Estou sem tempo.", "O tesouro está escondido na caverna.", "Ele voltou sozinho.",
        "Você veio sozinho?", "O vento está gelado.", "Eu, mesmo assim, fui embora.", "Eu mesmo assim quero ir.", "Meu avô era muito rígido.",
        "O menino estava assustado.", "Estou esperando o próximo trem.", "O mago está exausto.", "Fui sempre contra isso.", "Ando devagar por aqui.",
    };

    // ------------------------------------------------------------------ rotulo e furigana

    private static string Texts(IEnumerable<TextBlock> blocks) => string.Join('|', blocks.Select(b => b.Text));

    /// <summary>Caixa de dialogo com o nome e a fala na MESMA altura de letra, uma linha em cima da outra.</summary>
    private static OcrLine[] Box(string name, params string[] lines) =>
        lines.Prepend(name).Select((t, i) => Line(t, 100, 100 + i * 30, Math.Max(24, t.Length * (t.Any(TextGrouper.IsCjk) ? 24 : 12)), 24)).ToArray();

    private static void Labels()
    {
        Test("rotulo: aspa embaixo separa o nome e diz quem fala", () =>
        {
            var blocks = new SpeakerLabels().Group(Box("ユウタ", "「昨日の夜、光を見たんだ。」"));
            Equal("ユウタ|「昨日の夜、光を見たんだ。」", Texts(blocks));
            Assert(blocks[0].IsLabel && blocks[1].Speaker == "ユウタ" && !blocks[1].IsLabel, "quem fala");
            Equal("Yuta", new SpeakerLabels().Group(Box("Yuta", "\"I saw a light.\""))[1].Speaker);
        });

        Test("rotulo: nome entre colchetes", () =>
        {
            var blocks = new SpeakerLabels().Group(Box("【村の長老】", "北の森へ行くのじゃ。"));
            Equal("【村の長老】|北の森へ行くのじゃ。", Texts(blocks));
            Equal("村の長老", blocks[1].Speaker, "sem a moldura");
        });

        Test("rotulo: nome do perfil ja separa na primeira caixa", () =>
        {
            var game = Playing(new Term("王女", "Princesa", Gender.Feminine));
            var blocks = new SpeakerLabels(game.IsName).Group(Box("王女", "一人でここまで来ました。"));
            Equal("王女|一人でここまで来ました。", Texts(blocks));
            Equal(Gender.Feminine, game.GenderOf(blocks[1].Speaker));
        });

        Test("rotulo: aprendido na segunda caixa, ja na mesma leitura", () =>
        {
            var labels = new SpeakerLabels();
            Equal(1, labels.Group(Box("ユウタ", "昨日の夜、光を見たんだ。")).Count, "na primeira nao ha como saber");
            var second = labels.Group(Box("ユウタ", "もちろん行くよ。"));
            Equal("ユウタ|もちろん行くよ。", Texts(second));
            Equal("ユウタ", second[1].Speaker);
            Equal("ユウタ|駅の前で待ってい", Texts(labels.Group(Box("ユウタ", "駅の前で待ってい"))), "e vale com a fala ainda sendo digitada");
            Equal("Old man|Come closer, child.", Texts(Twice("Old man", "The night is dark.", "Come closer, child.")));
        });

        Test("rotulo: fala digitada em duas linhas nao ensina a propria primeira linha", () =>
        {
            var labels = new SpeakerLabels();
            const string second = "雨が降るから傘を持って。";
            for (int n = 1; n <= second.Length; n++) labels.Group(Box("明日はきっと", second[..n]));
            Equal("明日はきっと雨が降るから傘を持って。", Texts(labels.Group(Box("明日はきっと", second))));
        });

        Test("rotulo: narracao antes de citacao continua junta", () =>
        {
            foreach (var (upper, lower) in new[]
            {
                ("彼は静かに言った", "「もう遅い。」"), ("そして王は、", "「行け。」と叫んだ。"), ("He said", "\"we are late.\""), ("The old sign read", "\"no entry.\""),
            }) Equal(1, new SpeakerLabels().Group(Box(upper, lower)).Count, upper);
        });

        Test("rotulo: titulo fixo sobre lista que rola nao e quem fala", () =>
        {
            var labels = new SpeakerLabels();
            foreach (var item in new[] { "ポーション", "エーテル", "毒消し", "テント" })
                Assert(labels.Group(Box("アイテム", item)).All(b => b.Speaker == null && !b.IsLabel), item);
        });

        Test("rotulo: as duas frases da mesma caixa sao da mesma pessoa", () =>
        {
            var blocks = new SpeakerLabels(t => t == "ユウタ").Group(Box("ユウタ", "昨日の夜、光を見たんだ。", "君も行くかい？"));
            Equal(3, blocks.Count);
            Assert(blocks[1].Speaker == "ユウタ" && blocks[2].Speaker == "ユウタ", "quem fala");
        });

        Test("furigana: leitura em cima do kanji nao entra na frase", () =>
        {
            Equal("今日は学校へ行く。", Texts(TextGrouper.Group(new[] { Line("今日は学校へ行く。", 100, 100, 300, 34), Line("きょう", 102, 84, 60, 14), Line("がっこう", 200, 84, 66, 14), Line("い", 300, 84, 14, 14) })));
        });

        Test("furigana: linha de verdade em kana acima de outra maior fica", () =>
        {
            var main = Line("今日は学校へ行く。", 100, 100, 300, 34);
            Equal(2, TextGrouper.Group(new[] { Line("ねえ", 100, 76, 44, 22), main }).Count, "letra so um pouco menor");
            Equal(2, TextGrouper.Group(new[] { Line("ねえ", 100, 66, 40, 18), main }).Count, "longe demais");
            Equal(2, TextGrouper.Group(new[] { Line("ねえねえ", 60, 82, 80, 16), main }).Count, "para fora da largura");
            Equal(2, TextGrouper.Group(new[] { Line("ねえ", 100, 84, 36, 14), Line("はやく いこうよ！", 100, 100, 300, 34) }).Count, "linha de baixo sem kanji");
        });
    }

    private static List<TextBlock> Twice(string name, string first, string second)
    {
        var labels = new SpeakerLabels();
        labels.Group(Box(name, first));
        return labels.Group(Box(name, second));
    }

    // ------------------------------------------------------------------ fala digitada

    private static void Corners() => Test("fala digitada: o primeiro pedaco espera so no canto conhecido, curto e sem ponto", () =>
    {
        var corners = new TypingCorners();
        Assert(!corners.IsFirstPiece(Speech("もち")), "sem canto conhecido nada espera");
        corners.Remember(Speech("昨日の夜、森で"));
        Assert(corners.IsFirstPiece(Speech("もち")) && corners.IsFirstPiece(Speech("Of cou", x: 74, y: 565)), "comeco de fala");
        Assert(!corners.IsFirstPiece(Speech("行くよ。")), "fala curta completa sai na hora");
        Assert(!corners.IsFirstPiece(Speech("もちろん一緒に行くつもりだったけど今日は")), "fala comprida que ja apareceu inteira");
        Assert(!corners.IsFirstPiece(Speech("もち", y: 300)) && !corners.IsFirstPiece(Speech("もち", x: 400)), "outro lugar da tela");

    });

    // ------------------------------------------------------------------ memoria da conversa

    private static TextBlock Speech(string text, string? speaker = "ユウタ", int x = 70, int y = 560) => new()
    {
        Bounds = new RectI(x, y, 600, 34), Text = text, Lines = new(), Confidence = 0.95f, LineHeight = 34, Speaker = speaker, State = BlockState.Translated,
    };

    private static void Memory()
    {
        static string Lines(DialogueMemory m) => string.Join('|', m.Recent.Select(l => l.Original + "=" + l.Shown));

        Test("conversa: falas na ordem, com quem falou e o que foi mostrado", () =>
        {
            var memory = new DialogueMemory();
            var first = Speech("行こう。");
            memory.Add(first, "Vamos.", "jogo", 1000);
            memory.Add(Speech("待って。", "ミカ"), "Espere.", "jogo", 3000);
            Equal("行こう。=Vamos.|待って。=Espere.", Lines(memory));
            Equal("ミカ", memory.Recent[1].Speaker);
            memory.Add(first, "Vamos lá.", "jogo", 3500);
            Equal("行こう。=Vamos lá.|待って。=Espere.", Lines(memory), "legenda refeita troca a fala no lugar");
            for (int i = 0; i < 20; i++) memory.Add(Speech($"話{(char)('あ' + i)}。"), "x", "jogo", 4000 + i);
            Equal(12, memory.Recent.Count, "so as ultimas");
        });

        Test("conversa: a fala que cresceu substitui o pedaco", () =>
        {
            var memory = new DialogueMemory();
            memory.Add(Speech("昨日の夜"), "Ontem à noite", null, 0);
            memory.Add(Speech("昨日の夜、光を見た。"), "Ontem à noite vi uma luz.", null, 500);
            Equal("昨日の夜、光を見た。=Ontem à noite vi uma luz.", Lines(memory));

            // O jogo parou num ponto e continuou a mesma fala: ela ja vinha crescendo quando o pedaco ganhou legenda.
            memory.Add(Speech("先に行ったよ。"), "Já foi.", null, 2000);
            var grown = Speech("先に行ったよ。すぐ戻るって。");
            grown.GrowingSince = 1500;
            Equal("昨日の夜、光を見た。", string.Join('|', memory.Before(grown, null, 2600).Select(l => l.Original)), "o pedaco nao e contexto dela mesma");
            memory.Add(grown, "Já foi. Volta logo.", null, 2600);
            var next = Speech("先に行ったよ。すぐ戻るって。本当かな。");
            next.GrowingSince = 3000;
            Equal(2, memory.Before(next, null, 3500).Count, "digitada depois da legenda da outra: e outra fala");
        });

        Test("conversa: a caixa que some e volta e a letra lida diferente sao a mesma fala; dita de novo depois, e outra", () =>
        {
            string Before(DialogueMemory m, TextBlock b) => string.Join('|', m.Before(b, null, 100).Select(l => l.Original));
            var memory = new DialogueMemory();
            memory.Add(Speech("どこだ。", null), "Cadê?", null, 0);
            memory.Add(Speech("先に行ったよ。", null, y: 540), "a", null, 10);
            memory.Add(Speech("時間がないよ。", null, y: 600), "b", null, 20);
            Equal("どこだ。", Before(memory, Speech("先に行ったよ。", null, y: 540)), "a de cima volta");
            Equal("どこだ。|先に行ったよ。", Before(memory, Speech("時間がないよ。", null, y: 600)), "a de baixo volta");
            Equal("どこだ。|先に行ったよ。", Before(memory, Speech("時聞がないよ。", null, y: 600)), "uma letra lida diferente");
            memory.Add(Speech("時聞がないよ。", null, y: 600), "c", null, 30);
            Equal("どこだ。=Cadê?|先に行ったよ。=a|時聞がないよ。=c", Lines(memory), "releitura troca a fala no lugar");

            memory.Clear();
            foreach (var text in new[] { "はい。", "本当に行くのか？" }) memory.Add(Speech(text, null), "x", null, 40);
            Equal("はい。|本当に行くのか？", Before(memory, Speech("はい。", null)), "respondeu a mesma coisa de novo");
            Equal("はい。|本当に行くのか？", Before(memory, Speech("本当に行くのか。", null)), "resposta com as palavras da pergunta");
            memory.Add(Speech("一緒に行きましょう。", "ミカ"), "x", null, 50);
            Equal(3, memory.Before(Speech("一緒に行きましょう。", "ユウタ"), null, 60).Count, "outra pessoa diz o mesmo");
        });

        Test("conversa: sem quem fale, vale a pontuacao de fala, inclusive frase dividida em duas caixas", () =>
        {
            foreach (var text in new[] { "村の子供たちが、", "山下那座桥，", "ああ、疲れた……", "「もう行くの」", "行こう。" }) Assert(DialogueMemory.IsDialogue(Speech(text, null)), text);
            foreach (var text in new[] { "ニューゲーム", "Load Game", "この村に伝わる歌は", "10,", "…", "残り3…" }) Assert(!DialogueMemory.IsDialogue(Speech(text, null)), text);
        });

        Test("conversa: zera com pausa longa, outra caixa, outro idioma ou outro jogo", () =>
        {
            void Clears(string why, Action<DialogueMemory> next, int expected = 1)
            {
                var memory = new DialogueMemory();
                memory.Add(Speech("行こうよ。"), "Vamos.", "jogo", 0);
                next(memory);
                Equal(expected, memory.Recent.Count, why);
            }
            Clears("nada mudou", m => m.Add(Speech("待ってよ。"), "Espere.", "jogo", 1000), 2);
            Clears("so kanji continua japones", m => m.Add(Speech("無理無理"), "Impossível.", "jogo", 1000), 2);
            Clears("segunda linha da caixa", m => m.Add(Speech("待ってよ。", y: 612), "Espere.", "jogo", 1000), 2);
            Clears("pausa", m => m.Add(Speech("待ってよ。"), "Espere.", "jogo", DialogueMemory.PauseMs + 1));
            Clears("outra caixa", m => m.Add(Speech("待ってよ。", y: 60), "Espere.", "jogo", 1000));
            Clears("outro idioma", m => m.Add(Speech("Wait for me."), "Espere.", "jogo", 1000));
            Clears("outro jogo", m => m.Add(Speech("待ってよ。"), "Espere.", "outro", 1000));
            Clears("limpar", m => m.Clear(), 0);
        });

        Test("conversa: menu, placar e rotulo ficam de fora", () =>
        {
            var memory = new DialogueMemory();
            foreach (var text in new[] { "ニューゲーム", "HP 120 / 300.", "Options" }) memory.Add(Speech(text, speaker: null), "x", null, 0);
            var label = Speech("ユウタ", speaker: null);
            label.IsLabel = true;
            memory.Add(label, "Yuta", null, 0);
            Equal(0, memory.Recent.Count);
            var game = Playing();
            game.Dialogue.Add(Speech("行こう。"), "Vamos.", "jogo", 0);
            game.Forget();
            Equal(0, game.Dialogue.Recent.Count, "esquecer apaga a conversa");
        });
    }
}
