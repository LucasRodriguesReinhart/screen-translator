using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>O tradutor que roda no proprio computador: contas, frases, lingua, portugues do Brasil, download e a segunda opiniao.</summary>
public static class LocalTranslationTests
{
    /// <summary>O tradutor do ingles que vai com o programa.</summary>
    internal static string RealLanguages() => Path.Combine(AppContext.BaseDirectory, "idiomas");

    /// <summary>Entrega os arquivos pedidos (o fim do endereco) e pode falhar nas primeiras vezes. Nada sai para a internet.</summary>
    private sealed class Files(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        public int FailFirst, CutFirst;
        public readonly List<string> Asked = new();

        /// <summary>A ligacao cai no meio do arquivo.</summary>
        private sealed class Cut(byte[] body) : MemoryStream(body, 0, body.Length / 2)
        {
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
                Position < Length ? base.ReadAsync(buffer, ct) : throw new IOException("Unable to read data from the transport connection.");
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string name = request.RequestUri!.Segments[^1];
            lock (Asked) Asked.Add(name);
            if (Interlocked.Decrement(ref FailFirst) >= 0) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
            if (Interlocked.Decrement(ref CutFirst) >= 0) return Task.FromResult(new HttpResponseMessage { Content = new StreamContent(new Cut(files[name])) });
            return Task.FromResult(files.TryGetValue(name, out var body) ? new HttpResponseMessage { Content = new ByteArrayContent(body) } : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    /// <summary>Um tradutor a quem falta o frances. Coming: ele esta sendo baixado; sem isso, nao ha internet.</summary>
    private sealed class Lacking : ITranslationProvider
    {
        private readonly List<string> _asked = new();
        public TaskCompletionSource? Coming;
        public string Name => "Falta";
        public int MaxItems => 12;
        public int MaxChars => 4000;
        public PackProgress? Downloading { get; private set; }
        public int Asked(string text) { lock (_asked) return _asked.Count(t => t == text); }
        public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct)
        {
            lock (_asked) _asked.AddRange(texts);
            bool split = texts.Any(t => t.StartsWith("en"));
            if (!split)
            {
                if (Coming == null) throw new TranslationException("falta o idioma") { JustThese = true };
                Downloading = new PackProgress(LanguagePack.All[0], 1, 2);
                await Coming.Task.WaitAsync(ct);
                Downloading = null;
            }
            return texts.Select(t => split && t.StartsWith("fr") ? new TranslationResult(t, "fr") { Later = true } : new TranslationResult("pt:" + t, t[..2])).ToList();
        }
    }

    private static byte[] Zip(byte[] plain)
    {
        using var packed = new MemoryStream();
        using (var zip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true)) zip.Write(plain);
        return packed.ToArray();
    }

    private static PackFile Publish(Dictionary<string, byte[]> site, PackRole role, string name, byte[] plain)
    {
        site[name + ".gz"] = Zip(plain);
        return new PackFile(role, name + ".gz", site[name + ".gz"].Length, plain.Length, Convert.ToHexStringLower(SHA256.HashData(plain)));
    }

    private static string Folder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tt-idiomas-" + Guid.NewGuid().ToString("N"))).FullName;

    public static void Run()
    {
        Test("tradutor local: as frases se separam sem partir abreviacoes, falas e linhas", () =>
        {
            string Cut(string text) => string.Join("|", Sentences.Split(text).Select(p => p.Text));
            Equal("Mr. Darcy bowed.|She smiled!|\"Really?\" he asked.", Cut("Mr. Darcy bowed. She smiled! \"Really?\" he asked."));
            Equal("J. K. Rowling wrote it.|So did I.", Cut("J. K. Rowling wrote it. So did I."));
            Equal("Wait... what?|No.", Cut("Wait... what? No."));
            Equal("NO.|YOU CAN'T.", Cut("NO. YOU CAN'T."));
            Equal("See No. 5 and Vol. 2 now.|Swords, shields, etc.|We have it all.", Cut("See No. 5 and Vol. 2 now. Swords, shields, etc. We have it all."));
            Equal("行こう！|もう遅い。", Cut("行こう！もう遅い。"));
            Equal("「はい。」と彼は言った。|そして去った。", Cut("「はい。」と彼は言った。そして去った。"));
            Equal("Chapter 1|It rained.", Cut("Chapter 1\nIt rained."));
            // Nada se perde: as partes e os vaos refazem o texto.
            foreach (var text in new[] { "One. Two?  Three!\n\nFour", new string('a', 1000), "a, " + string.Concat(Enumerable.Repeat("palavra comum, ", 80)), "" })
                Equal(text, string.Concat(Sentences.Split(text).Select(p => p.Text + p.Gap)));
        });

        Test("tradutor local: aspas curvas no livro, aspas curvas na traducao", () =>
        {
            Assert(LocalText.Quotes("\"Você veio\", disse ela. (\"Sim.\") — \"Eu\"", "“You came,” she said.") == "“Você veio”, disse ela. (“Sim.”) — “Eu”", "curvas");
            Assert(LocalText.Quotes("“Sim\", disse ela, \"eu vim.”", "Yes") == "“Sim”, disse ela, “eu vim.”", "a resposta nao mistura as duas");
            Equal("“Ótimo”, pensou ele.", LocalText.Quotes("\"Ótimo\", pensou ele.", "‘Great,’ he thought."));
            Equal("“Espera—”", LocalText.Quotes("\"Espera—\"", "“Wait—”"));
            Equal("“Ele disse: ‘Corra’ para mim.”", LocalText.Quotes("\"Ele disse: ‘Corra' para mim.\"", "“He said ‘run’ to me.”"));
            Assert(LocalText.Quotes("\"Você veio\"", "\"You came\"") == "\"Você veio\"", "retas continuam retas");
        });

        Test("tradutor local: a lingua sai da escrita, das palavras pequenas ou do que veio antes", () =>
        {
            var guess = new LanguageGuess();
            foreach (var (language, text) in new[]
            {
                ("ja", "もう寝よう。"), ("ko", "안녕하세요"), ("zh-CN", "这个游戏很难"), ("zh-TW", "這個遊戲很難"), ("ru", "Привет, как дела?"), ("uk", "Як справи, друже? Її тут немає."), ("ar", "مرحبا بك"), ("hi", "नमस्ते दुनिया"),
                ("en", "The king is dead and the castle is ours."), ("es", "¿Dónde está el castillo que me dijiste?"), ("fr", "Je ne sais pas où est le château."), ("de", "Ich weiß nicht, wo das Schloss ist."),
                ("it", "Non so dove sia il castello della regina."), ("pl", "Nie wiem, gdzie jest ten zamek."), ("tr", "Bu kale çok güzel ve büyük değil mi?"), ("nl", "Ik weet niet waar het kasteel is."),
            }) Equal(language, guess.Of(text, "pt-BR"), text);
            var english = new LanguageGuess();
            Equal("en", english.Of("Continue", "pt-BR"), "sem nada antes, ingles");
            english.Of("¿Dónde está el castillo que me dijiste?", "pt-BR");
            Equal("es", english.Of("Continuar", "pt-BR"), "curto demais: a lingua da frase anterior");
            // A tela tem as duas linguas: o navegador em portugues e o quadrinho em ingles.
            english.Of("Você não vai acreditar no que aconteceu.", "pt-BR");
            Equal("en", english.Of("THE LAST TRAIN", "pt-BR"), "uma palavra do ingles e nenhuma do portugues");
            Equal("pt", english.Of("as casas", "pt-BR"), "o que e da pessoa continua sendo");
            foreach (var few in new[] { "la casa de", "el rey está", "HUH?", "MANA", "KIM DOKJA", "Sung Jin-Woo" })
                Assert(new LanguageGuess().Of(few, "pt-BR", l => l == "en") is "en" or "pt", "nao vale um download: " + few);
            // O balao de uma ou duas palavras comuns do ingles ficava sem traduzir.
            foreach (var few in new[] { "LIAR.", "Escape!", "Grandpa, come in.", "Dad?", "Die!", "A decade ago.", "I do, daddy.", "DESTROY IT!", "Don't climb.", "Get 'em!", "Let 'em go." }) Equal("en", new LanguageGuess().Of(few, "pt-BR"), few);
            foreach (var few in new[] { "Mais chocolate!", "Ele mora ali.", "Corra!", "Final feliz", "Não, Will!", "Me ajude", "Sou eu.", "Que dia!" }) Equal("pt", new LanguageGuess().Of(few, "pt-BR"), few);
            Equal("es", new LanguageGuess().Of("la casa de el rey no es muy grande", "pt-BR", l => l == "en"), "uma frase inteira basta");
        });

        Test("tradutor local: titulo de post e fala curta sao ingles numa tela com os menus em portugues", () =>
        {
            string[] menus = ["Início", "Pesquisar", "Curtir", "Comentar", "Compartilhar", "Responder", "Ver mais", "há 3 h", "Notificações", "Mensagens", "Seguindo", "Para você", "Curtido por ana e outras pessoas", "Ver tradução",
            "Próximo capítulo", "Capítulo 12", "Voltar", "Todos", "Mais lidas", "Adicionar aos favoritos", "Lista de capítulos"];
            string[] titles = ["Season 2 release date confirmed", "Homemade ramen from scratch", "Top 5 hidden gems on Steam", "Breaking: Strong earthquake hits northern Japan", "Best anime openings", "Story of my life", "Next chapter", "Latest updates"];
            string[] balloons = ["HUH?", "DAMN IT...", "WHAT?!", "NO!", "RUN!", "QUEST INFO", "YES", "SKILL ACTIVATED", "LEVEL UP!", "MY LADY!", "YOUNG MASTER!", "NOW.", "HE LOOKS.", "GO HOME.", "MONSTER!", "DIE!"];
            // Nesta ordem de proposito: os menus vem antes, e o que se le primeiro nao pode decidir o resto.
            string[] page = [.. menus, .. titles, .. balloons];
            var guess = new LanguageGuess();
            guess.Page(page, "pt-BR", l => l == "en");
            Equal("", string.Join(" | ", page.Where(t => guess.Of(t, "pt-BR", l => l == "en") != (menus.Contains(t) ? "pt" : "en"))));
        });

        Test("tradutor local: expressoes viram ingles simples antes de traduzir", () =>
        {
            foreach (var (from, to) in new[]
            {
                ("She's way out of your league.", "She's too good for you."),
                ("You owe me big time.", "You owe me a lot."),
                ("Don't look down on us!", "Don't despise us!"),
                ("I won't let you lay a finger on her.", "I won't let you touch her."),
                ("No one has ever cleared this floor alone.", "No one has ever completed this level alone."),
                ("He's going to kick your ass!", "He's going to beat you up!"),
                ("Hey, knock it off, you two!", "Hey, stop that, you two!"),
                ("AITA for leaving?", "Am I wrong for leaving?"),
                ("IDK what to do", "I don't know what to do"),
                ("This is the best one IMO.", "This is the best one, in my opinion."),
                ("TL;DR my dog did it", "In short: my dog did it"),
                ("I’m so tired rn", "I’m so tired right now"),
                ("Are you hitting  on me?", "Are you flirting with me?"),
                ("Now the tables have turned.", "Now the situation has changed."),
                ("Blood drained from her face.", "She turned pale."), ("He let out a breath he didn't know he was holding.", "He sighed with relief."), ("It dawned on me that I was alone.", "I realized that I was alone."),
                ("He's a pain in the neck.", "He's very annoying."), ("I have a pain in the neck.", "I have a pain in the neck."), ("She might have a point.", "She might be right."), ("It's coming this way!", "It's coming toward us!"),
                ("I fell for her.", "I fell in love with her."),
                ("We can beat it together.", "We can beat it together."),
                ("He fell for the trap.", "He fell for the trap."),
                ("Is my bad grade there?", "Is my bad grade there?"),
                ("Turn the page on the left.", "Turn the page on the left."),
                ("The stage clearly shook.", "The stage clearly shook."),
                ("I like the screw you bought.", "I like the screw you bought."),
                ("Until tomorrow", "Until tomorrow"),
                ("The drinks are on the house's table", "The drinks are on the house's table"),
                ("It's been ten years since that day.", "Ten years have passed since that day."),
                ("But it's only been a week since we started", "But only a week has passed since we started"),
                ("It has been more than a hundred years since the dragon was sealed.", "More than a hundred years have passed since the dragon was sealed."),
                ("It's been a few days since he left", "A few days have passed since he left"),
                ("It's been a while since we last talked.", "A while has passed since we last talked."),
                ("It's been so long since then", "A long time has passed since then"),
                ("It's been years since the war.", "Years have passed since the war."),
                ("It's been ten days since I ate anything.", "It's been ten days since I ate anything."),
                ("It's been years since anyone came here.", "It's been years since anyone came here."),
                ("It's been ten years. Since then", "It's been ten years. Since then"),
                ("I dunno, maybe.", "I don't know, maybe."), ("I make sure to finish my job.", "I always finish my job."), ("Make sure to lock it.", "Make sure to lock it."),
                ("Nobody dies on my watch.", "Nobody dies while I'm here."),
                ("", ""),
            }) Equal(to, Idioms.Plain(from));
            // Toda linha do arquivo vale: a expressao, com uma pessoa no lugar dela, e trocada.
            var lines = System.Text.Encoding.UTF8.GetString(Tongues.Resource("expressoes.txt")).Split('\n').Where(l => l.Contains('=') && l[0] != '#').ToArray();
            Program.Assert(lines.Length > 300, $"{lines.Length}");
            foreach (var line in lines)
            {
                var said = line[..line.IndexOf('=')].TrimStart('^').TrimEnd('$').Replace("{me}", "them").Replace("{my}", "their");
                // Igual dos dois lados: a que so tira a maiuscula de titulo.
                if (said == line[(line.IndexOf('=') + 1)..].TrimEnd('\r')) said = "The " + char.ToUpperInvariant(said[0]) + said[1..];
                var plain = Idioms.Plain(said);
                Program.Assert(plain != said && !plain.Contains('{') && plain.Trim().Length > 0, $"{line}: {plain}");
            }
        });

        Test("tradutor local: a palavra lida com uma letra trocada vira a que era", () =>
        {
            foreach (var (from, to) in new[]
            {
                ("The kinq is dead.", "The king is dead."), ("Every evering, tomorro and beautilul", "Every evening, tomorrow and beautiful"), ("I don't undersland, brotber.", "I don't understand, brother."),
                ("Thls is wiong", "This is wrong"), ("HE IS HUNGRV, THE MONSTCR!", "HE IS HUNGRY, THE MONSTER!"), ("Get dowm! Belleve me, pleaso.", "Get down! Believe me, please."), ("Openod", "Opened"), ("NO RERETS.", "NO REGRETS."),
                ("a conscius freind", "a conscious friend"),
                ("NOBODY GOFS DOWN", "NOBODY GOES DOWN"), ("Before the sun gofs down", "Before the sun goes down"), ("ARE YOV PICKING A FIGHT?", "ARE YOU PICKING A FIGHT?"),
                // As grudadas se separam.
                ("I have to go to bed earlytonight! Ofcourse.", "I have to go to bed early tonight! Of course."), ("Ifinally finished, and Ifinally slept", "I finally finished, and I finally slept"), ("WHATAREYOU doing", "WHATAREYOU doing"), ("WHATAREYOU DOING?", "WHAT ARE YOU DOING?"),
                ("HOW DARE YOU LAYA HAND ON HER", "HOW DARE YOU LAY A HAND ON HER"), ("TS BEEN TEN YEARS", "IT'S BEEN TEN YEARS"), ("MY NAMEISSEO-JUN.", "MY NAME IS SEO-JUN."), ("he was thinkin about callin her", "he was thinking about calling her"), ("Good mornin'! WHAT'RE YOU DOIN'?", "Good morning! WHAT'RE YOU DOING?"),
                ("'We begin again' within the 'cabin'", "'We begin again' within the 'cabin'"), ("Asher and Laya said hehe", "Asher and Laya said hehe"), ("the backdoor, moreover, a waypoint", "the backdoor, moreover, a waypoint"),
                // Nome, sigla, giria, palavra rara, endereco e o que tem mais de uma saida ficam.
                ("Kael and Dokja met Kinq there", "Kael and Dokja met Kinq there"), ("the NAVR file, NASA", "the NAVR file, NASA"), ("a lich, an orc and a wyvern with mana", "a lich, an orc and a wyvern with mana"),
                ("NAVER WEBTOON", "NAVER WEBTOON"), ("an impassible, flaying gacha noob", "an impassible, flaying gacha noob"),
                ("see kinq.com, @kinq, #kinq, kinq_1 and kinq-size", "see kinq.com, @kinq, #kinq, kinq_1 and kinq-size"), ("KRAK! THWIP! SHNK! FWOOSH!", "KRAK! THWIP! SHNK! FWOOSH!"),
                ("tather than a bcat", "tather than a bcat"),
            }) Equal(to, English.Mend(from));
        });

        Test("tradutor local: os tropecos do ingles dos quadrinhos", () =>
        {
            foreach (var (from, to) in new[]
            {
                ("To0 late.", "Too late."), ("N0BODY MOVES", "NOBODY MOVES"), ("S0 WHAT, B0SS?", "SO WHAT, BOSS?"), ("0kay, 200 km", "Okay, 200 km"), ("H20 has 0KB", "H20 has 0KB"),
                ("DONT TELL ME YOURE SCARED.", "DON'T TELL ME YOU'RE SCARED."),
                ("Ive been reborn", "I've been reborn"),
                ("IALWAYS HAVE.", "I ALWAYS HAVE."),
                ("NOT BEFOREI DIED.", "NOT BEFORE I DIED."),
                ("WORLD WAR III", "WORLD WAR III"), ("An SSS-RANK gate", "An SSS-RANK gate"), ("AAA games", "AAA games"), ("Louis XIII", "Louis XIII"), ("NOOOOOBODY", "NOBODY"),
                ("still an e-rank, an s-class hunter", "still an E-rank, an S-class hunter"), ("Pre-class and re-level", "Pre-class and re-level"),
                ("NOOOO!", "NO!"),
                ("HELLLP!", "HELP!"),
                ("I'LL COOL OFF", "I'LL COOL OFF"),
                ("His image is ideal.", "His image is ideal."),
                ("Wed, 10 am", "Wed, 10 am"),
                ("6OOD MORNING", "GOOD MORNING"), ("5TOP! 1T'S A TRAP", "STOP! IT'S A TRAP"), ("8OSS", "BOSS"), ("6 o'clock, 5 to 8", "6 o'clock, 5 to 8"), ("1-6et", "1-6et"),
                ("MY NAMEIS SEO-JUN.", "MY NAME IS SEO-JUN."), ("Itis in the inbox", "It is in the inbox"),
                ("GOOD MOMING!", "GOOD MORNING!"), ("Get 'em! GET ’EM!", "Get them! GET THEM!"),
                ("'Great, he thought.", "'Great,' he thought."), ("\"I can't go! Kai shouted angrily.", "\"I can't go!\" Kai shouted angrily."), ("“No, she said.", "\"No,\" she said."), ("\"No, he said.\"", "\"No, he said.\""), ("\"No, he said he would come.", "\"No, he said he would come."), ("Well, he thought.", "Well, he thought."),
                // As aspas curvas e as simples chegam ao modelo retas e duplas; o apostrofo fica.
                ("“Don’t,” he said.", "\"Don’t,\" he said."), ("‘Great,’ he thought.", "\"Great,\" he thought."), ("‘I can’t believe it.", "\"I can’t believe it."), ("He left me here.’", "He left me here.\""),
                ("‘The boys’ room is there,’ he said.", "\"The boys’ room is there,\" he said."), ("The ‘Sword Saint’ is here", "The \"Sword Saint\" is here"), ("“He said ‘run’ to me.”", "\"He said ‘run’ to me.\""), ("The boys’ room", "The boys’ room"), ("‘cause I said so", "‘cause I said so"),
                ("Retum the lantem", "Return the lantern"), ("It is time.", "It is time."),
            }) Equal(to, English.Mend(from));
            Equal(("Wait! Please", true), English.Steady("W-wait! Please"));
            Equal(("I'm sorry", true), English.Steady("I-I'm sorry"));
            Equal(("he is an E-rank", false), English.Steady("he is an E-rank"));
            Equal(("well-being, X-ray, T-shirt", false), English.Steady("well-being, X-ray, T-shirt"));
            Equal("E-espera!", English.Shake("Espera!"));
            Equal(0, LocalText.Capitals("The King"));
            Equal(12, LocalText.Capitals("THE KlNG IS DEAD"));
            foreach (var (english, answer) in new[] { ("...HUH?", "...Hã?"), ("TCH.", "Tsc."), ("KNOCK IT OFF!", "Para com isso!"), ("Don’t worry.", "Não se preocupe."), ("Save", "Salvar") }) Equal(answer, Brazilian.Instance.Phrase(english), english);
        });

        Test("tradutor local: o portugues sai do Brasil", () =>
        {
            foreach (var (from, to) in new[]
            {
                ("Ele está a fazer o jantar.", "Ele está fazendo o jantar."), ("O meu pai deu-me um livro.", "O meu pai me deu um livro."), ("Amo-te.", "Te amo."), ("Onde esteve? Procurei-te a noite toda!", "Onde esteve? Te procurei a noite toda!"), ("Senta-te.", "Sente-se."), ("Vou-te mostrar o mapa.", "Vou te mostrar o mapa."), ("Ela quer-me ver.", "Ela quer me ver."), ("Chama-me amanhã.", "Chama-me amanhã."),
                ("O telemóvel caiu no autocarro.", "O celular caiu no ônibus."), ("É um fenómeno económico.", "É um fenômeno econômico."), ("Porque você veio?", "Por que você veio?"), ("Vim porque quis.", "Vim porque quis."),
                ("O FACTO É ESSE", "O FATO É ESSE"), ("Começou a chover.", "Começou a chover."),
            }) Equal(to, Brazilian.Instance.Fix(from));
            foreach (var (english, from, to) in new[]
            {
                ("Where is the letter?", "Onde está a letra?", "Onde está a carta?"), ("The letters were lost.", "As letras foram perdidas.", "As cartas foram perdidas."), ("THE LETTER", "A LETRA", "A CARTA"),
                ("The letter I wrote was short.", "A letra que escrevi era curta.", "A carta que escrevi era curta."), ("The letter B is missing.", "Falta a letra B.", "Falta a letra B."),
                ("Write it in capital letters.", "Escreva em letras maiúsculas.", "Escreva em letras maiúsculas."), ("Her handwriting is bad.", "A letra dela é ruim.", "A letra dela é ruim."),
                ("An S-rank hunter!", "Um caçador de S-rank!", "Um caçador de rank S!"), ("E-CLASS", "UM E-CLASS", "UM CLASSE E"), ("Bring me his head.", "Traz-me a cabeça dele.", "Me traga a cabeça dele."),
                ("I'll protect you.", "Eu proteger-te-ei.", "Eu vou te proteger."), ("We will find him.", "Encontrá-lo-emos.", "Vamos encontrá-lo."), ("I would give her everything.", "Dar-lhe-ia tudo.", "Lhe daria tudo."), ("This guy is strong.", "Este tipo é forte.", "Este cara é forte."), ("What type of guy is he?", "Que tipo de homem é ele?", "Que tipo de homem é ele?"), ("Watch out, behind you!", "Cuidado, atrás de si!", "Cuidado, atrás de você!"),
                ("He looked behind himself.", "Ele olhou para trás de si.", "Ele olhou para trás de si."), ("I want to go with you.", "Quero ir consigo.", "Quero ir com você."), ("You idiot!", "Você idiota!", "Seu idiota!"), ("YOU FOOL!", "VOCÊ TOLO!", "SEU TOLO!"), ("Hold on tight!", "Segura-te com força!", "Segure-se com força!"), ("What is going on?", "O que se passa?", "O que está acontecendo?"),
                ("I have to get stronger.", "Tenho de ficar mais forte.", "Tenho que ficar mais forte."), ("There is something I need to tell you.", "Há uma coisa que preciso de lhe dizer.", "Há uma coisa que preciso lhe dizer."), ("I need sugar and a woman's touch.", "Preciso de açúcar.", "Preciso de açúcar."), ("I need air.", "Preciso de ar.", "Preciso de ar."),
                ("Stay away from this place.", "Fique longe deste sítio.", "Fique longe deste lugar."), ("I did it for you.", "Fiz por ti.", "Fiz por você."), ("YOUR SWORD", "A TUA ESPADA", "A SUA ESPADA"), ("Orders over $50", "Pedidos acima de US $ 50", "Pedidos acima de US$ 50"),
                ("They died trying.", "Morreram a tentar.", "Morreram tentando."), ("I can't get along with them.", "Não me consigo dar bem com eles.", "Não consigo me dar bem com eles."), ("I think I'm falling for you.", "Acho que me estou apaixonando.", "Acho que estou me apaixonando."), ("As you can see.", "Como se pode ver.", "Como se pode ver."), ("If I am dreaming, let me.", "Se estou sonhando, me deixe.", "Se estou sonhando, me deixe."), ("He will kill you.", "Ele te vai matar.", "Ele vai te matar."),
                ("Where is the woman?", "Onde está a mulher?", "Onde está a mulher?"), ("Where is the spoon?", "Onde fica a colher?", "Onde fica a colher?"), ("Keep me informed.", "Fique a par de tudo.", "Fique a par de tudo."), ("Where is the flower?", "Onde está a flor?", "Onde está a flor?"),
                ("I need to go to the bathroom.", "Preciso ir à casa de banho.", "Preciso ir ao banheiro."), ("Look at the screen.", "Olhe para o ecrã.", "Olhe para a tela."), ("Follow it to the letter.", "Siga ao pé da letra.", "Siga ao pé da letra."),
                ("Don't leave me!", "Não me deixes!", "Não me deixe!"), ("Hey, don't move!", "Ei, não te mexas!", "Ei, não se mexa!"), ("DON'T DO IT", "NÃO FAÇAS ISSO", "NÃO FAÇA ISSO"), ("Don't just stand there.", "Não apenas fique aí.", "Não apenas fique aí."), ("I don't have more.", "Não as tenho mais.", "Não as tenho mais."),
                ("I love this song.", "Eu adoro esta canção.", "Eu adoro esta música."), ("Sad songs", "Canções tristes", "Músicas tristes"), ("The concert is sold out.", "O concerto está esgotado.", "O show está esgotado."),
                ("A piano concert", "Um concerto de piano", "Um concerto de piano"), ("Oh my god, this is so cute!", "Meu Deus, isso é tão giro!", "Meu Deus, isso é tão fofo!"), ("We're doomed.", "Estamos tramados.", "Estamos ferrados."),
                ("I caught him red-handed.", "Apanhei-o em flagrante.", "Peguei-o em flagrante."), ("I got beaten.", "Apanhei.", "Apanhei."), ("We escaped.", "Escapámos por pouco.", "Escapamos por pouco."),
                ("All attributes have increased.", "Todos os estatutos aumentaram.", "Todos os atributos aumentaram."), ("He is the GOAT of football.", "Ele é o BODE do futebol.", "Ele é o MELHOR DE TODOS do futebol."),
                ("The goat ran.", "O bode correu.", "O bode correu."), ("Come on, calm down!", "Vá lá, calma!", "Vamos, calma!"), ("Your Highness, run!", "Sua Alta, fuja!", "Alteza, fuja!"),
                ("Marry me, and I'll give you the north.", "Casa comigo e eu dou-vos o norte.", "Casa comigo e eu te dou o norte."), ("I owe you one.", "Devo-vos uma.", "Te devo uma."),
                ("I give all of you my word.", "Dou-vos a minha palavra.", "Dou-vos a minha palavra."),
                ("I've been reborn as a slime.", "Renascido como um lodo.", "Renasci como um slime."), ("If you sell drugs, you will be caught.", "Se vender drogas, será apanhado.", "Se vender drogas, será pego."), ("Season 2 is out", "A 2a temporada saiu", "A 2ª temporada saiu"), ("Third floor", "3o andar", "3º andar"), ("From 2 a day to 10", "De 2 a 10", "De 2 a 10"),
                ("The Weakest Hero", "O herói mais fraca", "O herói mais fraco"), ("THE RICHEST GIRL", "A GAROTA MAIS RICO", "A GAROTA MAIS RICA"), ("It was a good sandwich.", "Foi uma boa sanduíche.", "Foi um bom sanduíche."), ("Eat your sandwich", "Come a sua sanduíche", "Come o seu sanduíche"), ("At sunset", "Ao pôr-do-sol", "Ao pôr do sol"),
                ("[Hidden quest unlocked]", "[ Missão Secreta desbloqueada]", "[Missão Secreta desbloqueada]"),
                ("The gate is about to close!", "O portal está quase para fechar!", "O portal está prestes a fechar!"), ("The art in this chapter is insane.", "A arte neste capítulo é louca.", "A arte neste capítulo é incrível."),
                ("I feel sick.", "Sinto-me doente.", "Me sinto doente."), ("I'm leaving.", "Vou-me embora.", "Vou-me embora."), ("I'll handle this alone.", "Eu trato disso sozinho.", "Eu cuido disso sozinho."), ("Your HP is full.", "O seu CV está cheio.", "O seu HP está cheio."), ("Please choose your class.", "Escolha sua turma, por favor.", "Escolha sua classe, por favor."),
                ("I ain't going nowhere.", "Não vou a lado nenhum.", "Não vou a lugar nenhum."), ("That isn't right.", "Isso não é correto.", "Isso não está certo."), ("It is not correct.", "Não é correto.", "Não é correto."),
                ("But I don't think our friend is telling us the truth.", "Mas acho que o nosso amigo nos diz a verdade.", "Mas não acho que o nosso amigo nos diz a verdade."), ("I don't think he's coming.", "Acho que ele não vem.", "Acho que ele não vem."),
                ("I don't think that's a good idea.", "Não acho que seja uma boa ideia.", "Não acho que seja uma boa ideia."), ("I don't think running is an option.", "Acho que não correr é uma opção.", "Acho que correr não é uma opção."),
                ("Why ice skates?", "Porquê patins de gelo?", "Por que patins de gelo?"), ("Why, what's wrong?", "Porquê, o que há de errado?", "Por quê, o que há de errado?"), ("I'm still stuck on the why.", "Ainda estou preso no porquê.", "Ainda estou preso no porquê."), ("I don't know why he left.", "Não sei porque é que ele foi embora.", "Não sei por que ele foi embora."),
                ("Nobody gets hurt.", "Ninguém se magoa.", "Ninguém se machuca."), ("You hurt my feelings.", "Você me magoou.", "Você me magoou."), ("Did you get hurt?", "Você se magoou?", "Você se machucou?"), ("He shrugged.", "Ele encolheu as mãos.", "Ele deu de ombros."),
                ("The Whispering Forest", "A Floresta Sussurrando", "A Floresta Sussurrante"),
                ("Whispering winds", "Ventos sussurrando", "Ventos sussurrantes"),
                ("She is whispering something.", "Ela está sussurrando algo.", "Ela está sussurrando algo."),
                ("Hold to climb", "Segura para subir", "Segure para subir"),
                ("There were so many red flags.", "Havia tantas bandeiras vermelhas.", "Havia tantos sinais de alerta."),
                ("He is waving a red flag.", "Ele está acenando uma bandeira vermelha.", "Ele está acenando uma bandeira vermelha."),
                ("The burning house collapsed.", "A casa queimada desabou.", "A casa em chamas desabou."),
                ("She deserves better.", "Ela merece melhor.", "Ela merece coisa melhor."),
                ("She leaned against the wall, arms crossed.", "Ela se inclinou contra a parede, braços cruzados.", "Ela se encostou na parede, braços cruzados."),
                ("The old man looked up from his newspaper.", "O velho olhou para cima do jornal.", "O velho levantou os olhos do jornal."),
                ("She nodded slowly.", "Ela acenava devagar.", "Ela assentiu devagar."),
                ("She waved at me.", "Ela acenou para mim.", "Ela acenou para mim."),
                ("She smirked.", "Ela sorriu.", "Ela sorriu de lado."),
                ("My stomach rumbled.", "Meu estômago murmurou.", "Meu estômago roncou."),
                ("Nothing would ever be the same again.", "Nada seria o mesmo de novo.", "Nada mais seria como antes."),
                ("He ran a hand through his hair.", "Ele correu uma mão pelo cabelo.", "Ele passou a mão pelo cabelo."),
                ("They kidnapped my sister.", "Eles raptaram a minha irmã.", "Eles sequestraram a minha irmã."), ("I was reincarnated as a slime.", "Fui reencarnado como um lodo.", "Fui reencarnado como um slime."), ("The pond is full of slime.", "A lagoa está cheia de lodo.", "A lagoa está cheia de lodo."),
                ("It costs a lot of money.", "Custo muito dinheiro.", "Custa muito dinheiro."), ("It cost a fortune.", "Custou uma fortuna.", "Custou uma fortuna."),
                ("Edited 2 hours ago", "Edição de 2 horas atrás", "Editado há 2 horas"), ("Take my upvote and leave.", "Pegue meu voto ascendente e vá embora.", "Pegue meu voto positivo e vá embora."), ("I've been looking all over for you.", "Procurei você por todo o lado.", "Procurei você em toda parte."),
                ("I've got cameras everywhere.", "Tenho câmaras em todo o lado.", "Tenho câmeras em toda parte."), ("I'm sorry that I hurt you.", "Sinto muito por ter magoado você.", "Sinto muito por ter magoado você."),
                ("Nobody ever forgot that night.", "Ninguém jamais esqueceu naquela noite.", "Ninguém jamais esqueceu aquela noite."), ("Nobody forgot him that night.", "Ninguém o esqueceu naquela noite.", "Ninguém o esqueceu naquela noite."), ("The wheel turned slowly.", "A roda virou lentamente.", "A roda girou lentamente."), ("The bridge collapsed.", "A ponte desmaiou.", "A ponte desabou."), ("She collapsed.", "Ela desmaiou.", "Ela desmaiou."), ("Stir until smooth.", "Mexa até ficar suave.", "Mexa até ficar homogêneo."), ("The light always answered him.", "A luz sempre o respondeu.", "A luz sempre lhe respondeu."), ("It has its own way of preparing it.", "Tem a sua maneira de o preparar.", "Tem a sua maneira de prepará-lo."), ("The best way to build them.", "A melhor maneira de os construir.", "A melhor maneira de construí-los."), ("Although the sea is calm.", "Apesar de o mar estar calmo.", "Apesar de o mar estar calmo."),
                ("Call me Jin.", "Chama-me Jin.", "Me chame de Jin."), ("Call me tomorrow.", "Me ligue amanhã.", "Me ligue amanhã."), ("They call me the Shadow King.", "Chamam-me Rei das Sombras.", "Me chamam de Rei das Sombras."), ("Call me Ishmael.", "Chama Ishmael.", "Me chame de Ishmael."),
                ("Someone's been following us.", "Alguém nos tem seguido.", "Alguém tem nos seguido."),
                ("The king is over there.", "O rei chegou.", "O rei está ali."), ("It's over there!", "Chegou lá!", "Está ali!"), ("The king has arrived over there.", "O rei chegou lá.", "O rei chegou lá."), ("Ten thousand eyes opened at once.", "Dez mil olhos se abriram imediatamente.", "Dez mil olhos se abriram de uma vez."), ("Come at once.", "Venha imediatamente.", "Venha imediatamente."),
                ("You get cookies.", "Você obtém biscoitos.", "Você consegue biscoitos."), ("I'll get them.", "Vou obtê-los.", "Vou consegui-los."), ("They would get nothing.", "Eles não obteriam nada.", "Eles não conseguiriam nada."), ("Obtain and get power", "Obtenha poder", "Obtenha poder"),
                ("...What did you say?", "... O que você disse?", "...O que você disse?"), ("... What?", "... O quê?", "... O quê?"),
                ("Best movie ever.", "Melhor filme de sempre.", "Melhor filme de todos os tempos."), ("Best decision ever.", "Melhor decisão de sempre.", "Melhor decisão da vida."), ("The usual place.", "O lugar de sempre.", "O lugar de sempre."),
                ("You both had an idea.", "Vocês os dois tiveram uma idéia.", "Vocês dois tiveram uma ideia."),
            }) Equal(to, Brazilian.Instance.Fix(from, english));
            foreach (var word in new[] { "comeste", "Carregas", "encontrarás", "achavas" }) Equal(Fault.Person, Brazilian.Instance.Judge(word, "não"), word);
            foreach (var word in new[] { "teste", "atrás", "aliás", "escravas", "travas", "palavras", "contas", "partes" }) Equal(Fault.None, Brazilian.Instance.Judge(word, "o"), word);
            Equal("Best day ever! No. Stop. Please.", English.Whole("Best. Day. Ever! No. Stop. Please."));
            foreach (var (read, whole) in new[] { ("Damn it..", "Damn it..."), (".I see.", "...I see."), ("..And that", "...And that"), ("...I see...", "...I see..."), (".NET 10", ".NET 10"), ("../pasta", "../pasta"), ("1..10", "1..10") }) Equal(whole, English.Whole(read));
            Equal("Salvar jogo?", Brazilian.Instance.Phrase("Save game?"));
            Equal(null, Brazilian.Instance.Phrase("Save the king"));
            foreach (var gauge in new[] { "HP: 120/500", "[LV. 45]", "ATK +12, DEF +5" }) Equal(gauge, Brazilian.Instance.Phrase(gauge));
            Equal(null, Brazilian.Instance.Phrase("120/500"));
            foreach (var (english, answer) in new[]
            {
                ("Max Rivera · 3.2M views · 2 days ago", "Max Rivera · 3,2 mi de visualizações · há 2 dias"), ("Lost Places 890K views 1 year ago", "Lost Places · 890 mil visualizações · há 1 ano"),
                ("Home Basics·45K views·3 weeks ago", "Home Basics · 45 mil visualizações · há 3 semanas"), ("1,204 comments", "1.204 comentários"), ("1 like", "1 curtida"), ("an hour ago", "há uma hora"), ("Ana · 3 months ago", "Ana · há 3 meses"), ("12K views • 5 hours ago", "12 mil visualizações • há 5 horas"),
            }) Equal(answer, Brazilian.Instance.Phrase(english));
            foreach (var sentence in new[] { "I have 3 comments", "I met him 2 days ago", "He left an hour ago", "Read 3 chapters", "Chapter 12", "2 days" }) Equal(null, Brazilian.Instance.Phrase(sentence), sentence);
            Assert(Accent.For("pt-BR") != null && Accent.For("es") == null, "so para quem le em portugues");
        });

        Test("tradutor local: o caminho entre as linguas passa pelo ingles, e toda lingua do programa tem o seu", () =>
        {
            string Path(string from, string to) => string.Join(" ", LanguagePack.Route(from, to)?.Select(p => p.Id) ?? ["?"]);
            Equal("en-pt", Path("en", "pt-BR"));
            Equal("ja-en en-pt", Path("ja", "pt-BR"));
            Equal("pt-en en-ja", Path("pt", "ja"));
            Equal("", Path("pt", "pt-BR"), "a mesma lingua");
            Equal("?", Path("ja", "xx"));
            foreach (var from in TelaTradutor.App.LangOption.Sources.Where(l => l.Code != "auto"))
                foreach (var to in TelaTradutor.App.LangOption.Targets)
                    Assert(LanguagePack.Route(from.Code, to.Code) != null, $"{from.Code} para {to.Code}");
            Assert(LanguagePack.All.All(p => p.Files.Count is 3 or 4 && p.Files.All(f => f.Sha256.Length == 64 && (p.Own ? f.Bytes == f.Packed : f.Bytes > f.Packed))), "toda soma e todo tamanho estao na lista");
        });

        Test("tradutor local: um idioma so entra em uso inteiro e conferido", () =>
        {
            var site = new Dictionary<string, byte[]>();
            var random = new Random(7);
            byte[] Random(int size) { var bytes = new byte[size]; random.NextBytes(bytes); bytes.AsSpan(0, size / 2).Clear(); return bytes; }
            var pack = new LanguagePack("xx", "en", "xx-en", [Publish(site, PackRole.Model, "modelo", Random(300_000)), Publish(site, PackRole.Vocabulary, "vocabulario", Random(5_000)), Publish(site, PackRole.Shortlist, "lista", Random(20_000))]);
            var folder = Folder();
            var net = new Files(site) { FailFirst = 1 };
            using var http = new HttpClient(net);
            var store = new LanguagePackStore(folder, http) { RetryWaits = [TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5)] };
            double most = 0;
            store.Changed += () => most = Math.Max(most, store.ProgressOf(pack)?.Share ?? 0);
            Assert(!store.Has(pack), "ainda nao");
            // Dois pedidos ao mesmo tempo: um download so. A primeira resposta falha e e pedida de novo.
            Task.WaitAll(store.EnsureAsync(pack), store.EnsureAsync(pack));
            Assert(store.Has(pack) && store.Downloading == null, "inteiro");
            Equal(4, net.Asked.Count, "tres arquivos e uma repeticao");
            Assert(most > 0.9, $"o andamento chegou a {most:P0}");
            Assert(Directory.GetFiles(folder, "*.parcial", SearchOption.AllDirectories).Length == 0, "nada pela metade");
            store.EnsureAsync(pack).Wait();
            Equal(4, net.Asked.Count, "ja esta aqui: nada e pedido");
            Assert(store.Remove(pack) && !store.Has(pack), "apagado");

            // Conteudo trocado no caminho, do mesmo tamanho ou maior: nao entra.
            foreach (var wrong in new[] { Zip(new byte[300_000]), Zip(new byte[3_000_000]), new byte[] { 1, 2, 3 } })
            {
                var good = site["modelo.gz"];
                site["modelo.gz"] = wrong;
                try { store.EnsureAsync(pack).Wait(); Assert(false, "aceitou um arquivo errado"); }
                catch (AggregateException ex) { Assert(ex.InnerException is TranslationException { Message: var m } && m.Contains("baixar o idioma"), ex.Message); }
                Assert(!store.Has(pack) && store.Downloading == null, "continua faltando");
                site["modelo.gz"] = good;
            }
            net.CutFirst = 1;
            store.EnsureAsync(pack).Wait();
            Assert(store.Has(pack), "e depois baixa certo, mesmo que a internet caia no meio uma vez");
            Assert(store.Remove(pack), "apagado de novo");
            net.CutFirst = 9;
            try { store.EnsureAsync(pack).Wait(); Assert(false, "baixou sem internet"); }
            catch (AggregateException ex) { Assert(ex.InnerException is TranslationException { JustThese: true, Message: var m } && m.Contains("internet"), "a culpa e da internet, e nao do disco: " + ex.InnerException?.Message); }
            net.CutFirst = 0;
            store.EnsureAsync(pack).Wait();

            // O que vem com o programa vale sem download e nao se apaga.
            var other = new LanguagePackStore(Folder(), http, () => folder);
            Assert(other.Has(pack) && other.IsBundled(pack) && !other.Remove(pack) && other.Has(pack), "o idioma do programa");
            Directory.Delete(folder, recursive: true);
        });

        Test("tradutor local: as contas de 8 bits dao o mesmo que a conta inteira", () => CheckMatrix());

        Test("traducao: a segunda opiniao troca a legenda depois, sem segurar a primeira", () =>
        {
            var first = new ScriptedProvider { Name = "A", Reply = t => "rapida " + t };
            var second = new ScriptedProvider { Name = "B", Reply = t => "melhor " + t, DelayMs = 150 };
            var service = new TranslationService(first, null, "pt-BR", new(100), second: second, improve: true);
            service.SetWanted(["hello there", "HP 10"]);
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("hello there", out var r) && r.Text == "rapida hello there", 3000), "a primeira aparece sozinha");
            int revision = service.Revision;
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("hello there", out var r) && r.Text == "melhor hello there", 3000), "e depois e trocada");
            Assert(service.Revision > revision, "quem esta na tela sabe que mudou");
            Assert(!second.Texts.Contains("HP 10"), "contador que muda sem parar nao vai a internet");
            // Pedir de novo mostra a que a pessoa nao viu, e depois volta.
            Equal("rapida hello there", service.RetranslateAsync("hello there").Result);
            Assert(service.TryGetCached("hello there", out var now) && now.Text == "rapida hello there", "a escolhida fica");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: um idioma que falta segura so os textos dele", () =>
        {
            // Sem internet: o frances falha, e o ingles que vem depois nao espera por isso.
            var provider = new Lacking();
            var service = new TranslationService(provider, null, "pt-BR", new(100));
            service.SetWanted(["fr a"]);
            Assert(SpinWait.SpinUntil(() => service.Health == ServiceHealth.Offline, 3000), "a falta aparece");
            var watch = Stopwatch.StartNew();
            service.SetWanted(["fr a", "en b"]);
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("en b", out _), 3000) && watch.ElapsedMilliseconds < 900, $"o outro texto em {watch.ElapsedMilliseconds} ms");
            Equal(1, provider.Asked("fr a"), "e o que falhou nao e pedido sem parar");
            service.DisposeAsync().AsTask().Wait();

            // Baixando: mesmo com todos os que traduzem a espera dele, o resto passa.
            provider = new Lacking { Coming = new TaskCompletionSource() };
            service = new TranslationService(provider, null, "pt-BR", new(100));
            foreach (var text in new[] { "fr a", "fr b", "fr c" })
            {
                service.SetWanted([text]);
                Assert(SpinWait.SpinUntil(() => provider.Asked(text) == 1, 3000), text + " foi pedido");
            }
            service.SetWanted(["fr a", "fr b", "fr c", "en d"]);
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("en d", out _), 3000), "o ingles nao espera o download");
            provider.Coming.SetResult();
            Assert(SpinWait.SpinUntil(() => service.TryGetCached("fr a", out _) && service.TryGetCached("fr c", out _), 3000), "e o frances aparece quando chega");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: a segunda opiniao fora do ar nao atrapalha a primeira", () =>
        {
            var second = new ScriptedProvider { Fail = true };
            var service = new TranslationService(new ScriptedProvider(), null, "pt-BR", new(100), second: second, improve: true);
            service.SetWanted(["hello"]);
            Assert(SpinWait.SpinUntil(() => second.Sent > 0, 3000), "perguntou");
            Thread.Sleep(50);
            Assert(service.TryGetCached("hello", out var r) && r.Text == "pt:hello", "a primeira vale");
            Equal(ServiceHealth.Online, service.Health, "e nada aparece como erro");
            service.DisposeAsync().AsTask().Wait();
        });

        Test("traducao: so com o tradutor local e a permissao existe a segunda opiniao; sem mandar nada, nao ha o que perguntar", () =>
        {
            using var http = new HttpClient();
            Assert(ProviderFactory.Second(new AppSettings(), http) == null, "sem permissao, ninguem");
            Assert(ProviderFactory.Second(new AppSettings { OnlineConsent = true }, http) != null, "com ela, o Google");
            Assert(ProviderFactory.Second(new AppSettings { OnlineConsent = true, Provider = ProviderKind.GoogleWeb }, http) == null, "os da internet tem a propria reserva");
            Assert(!new AppSettings().NeedsConsent && new AppSettings { OnlineRefine = true }.NeedsConsent && new AppSettings { Provider = ProviderKind.GoogleWeb }.NeedsConsent, "a pergunta so aparece se algo sai");
        });

        Test("tradutor local: o nosso modelo vem com o programa, inteiro, e nunca e pedido a internet", () =>
        {
            var own = LanguagePack.All.Single(p => p.Own);
            Equal("en-pt", own.Id);
            foreach (var file in own.Files)
                Equal(file.Sha256, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(RealLanguages(), own.Id, file.FileName)))), file.FileName);
            var site = new Files(new());
            using var http = new HttpClient(site);
            Assert(new LanguagePackStore(Folder(), http, RealLanguages).EnsureAsync(own).IsCompletedSuccessfully, "esta aqui");
            try { new LanguagePackStore(Folder(), http).EnsureAsync(own).Wait(); throw new Exception("sem os arquivos, devia avisar"); }
            catch (AggregateException ex) { Assert(ex.InnerException is TranslationException e && e.Message.Contains("40 MB"), ex.InnerException!.Message); }
            Equal(0, site.Asked.Count);
        });

        var languages = RealLanguages();
        Test("tradutor local: traduz de verdade, rapido e no portugues do Brasil", () =>
        {
            using var http = new HttpClient(new Files(new()));
            using var engine = new LocalEngine(new LanguagePackStore(Folder(), http, () => languages));
            string One(string text, string? source = null) => engine.TranslateAsync([text], source, "pt-BR").Result[0].Text;
            engine.WarmUpAsync("en", "pt-BR", default).Wait();
            Equal("Onde está o livro?", One("Where is the book?"));
            Equal("O REI MORREU.", One("THE KING IS DEAD."), "quadrinhos em maiusculas");
            Equal("INÍCIO", One("HOME", "en"), "e os botoes tambem");
            Equal("Novo jogo", One("New Game"));
            Equal("Já está em português.", One("Já está em português."), "o que ja esta na lingua fica como esta");
            Assert(One("I love you, but you never call me.").Contains("você"), "fala de voce: " + One("I love you, but you never call me."));
            Equal(2, One("First paragraph.\n\nSecond paragraph.").Split("\n\n").Length, "os paragrafos continuam separados");
            // Entradas estranhas nao travam nem derrubam.
            foreach (var odd in new[] { "", " ", "...", "🙂🙂", "\u0000", new string('x', 3000), "a\u0301\u0301\u0301" }) One(odd, "en");

            var page = Enumerable.Range(0, 10).Select(i => $"The old house stood at the end of the road, and nobody in the village remembered who had lived there {i} years before.").ToList();
            engine.TranslateAsync(page, "en", "pt-BR").Wait();
            var watch = Stopwatch.StartNew();
            var translated = engine.TranslateAsync(page, "en", "pt-BR").Result;
            Assert(translated.All(t => t.Text.Contains("casa")), translated[0].Text);
            // Com folga para uma maquina de testes lenta: aqui levou 0,1 s.
            Assert(watch.ElapsedMilliseconds < 3000, $"uma pagina em {watch.ElapsedMilliseconds} ms");
            Console.WriteLine($"       pagina de {page.Count} paragrafos: {watch.ElapsedMilliseconds} ms");

            var idle = engine.TranslateAsync(["Good morning, my friend."], null, "pt-BR");
            engine.Rest();
            Assert(idle.Result[0].Text.Length > 0, "descansar no meio de uma traducao nao a derruba");
            engine.Rest();
            Assert(One("Good night, my friend.").Length > 0, "e depois acorda");
        });

        Test("tradutor local: uma frase numa lingua que falta nao segura as outras", () =>
        {
            using var http = new HttpClient(new Files(new()));
            using var engine = new LocalEngine(new LanguagePackStore(Folder(), http, () => languages) { RetryWaits = [] });
            string[] page = ["She opened the letter and read it twice.", "Je ne sais pas ce que tu as fait, mon ami.", "Then she put it in the fire."];
            var results = engine.TranslateAsync(page, null, "pt-BR").Result;
            Assert(!results[0].Later && results[0].Text.Contains("carta") && !results[2].Later && results[2].Text.Contains("fogo"), "o ingles sai na hora: " + results[0].Text);
            Assert(results[1].Later && results[1].Text == page[1], "o frances fica como esta");
            try { _ = engine.TranslateAsync([page[1]], null, "pt-BR").Result; Assert(false, "traduziu sem o idioma"); }
            catch (AggregateException ex) { Assert(ex.InnerException is TranslationException { JustThese: true }, "sozinho, ele diz o que faltou"); }
        });

        Test("tradutor local: os nomes da pessoa ficam como ela escreveu", () =>
        {
            using var http = new HttpClient(new Files(new()));
            using var engine = new LocalEngine(new LanguagePackStore(Folder(), http, () => languages));
            var provider = new LocalProvider(engine, "en", "pt-BR");
            var terms = new TermSet([new Term("Cloud", "Cloud")], []);
            string text = "Cloud opened the door and called his friend.";
            var hits = terms.Find(text);
            Assert(hits != null, "o nome esta no texto");
            var result = provider.TranslateAsync([new TermedText(text, hits)], "en", "pt-BR", default).Result[0].Text;
            Assert(result.Contains("Cloud") && !result.Contains("Kevin", StringComparison.OrdinalIgnoreCase) && !result.Contains("[["), result);
        });
    }

    private static unsafe void CheckMatrix()
    {
        var random = new Random(3);
        const int inputs = 128, outputs = 40, rows = Int8Matrix.Group;
        const float inputScale = 24f, weightScale = 60f;
        var block = (byte*)NativeMemory.AlignedAlloc(1 << 20, 64);
        try
        {
            var weights = (sbyte*)block;
            var x = (float*)(block + (1 << 16));
            var bias = (float*)(block + (1 << 18));
            var y = (float*)(block + (1 << 18) + (1 << 16));
            var scratch = block + (1 << 19);
            // Uma linha da matriz por saida, com os pesos seguidos.
            for (int i = 0; i < inputs * outputs; i++) weights[i] = (sbyte)random.Next(-127, 128);
            for (int i = 0; i < inputs * rows; i++) x[i] = (float)(random.NextDouble() * 6 - 3);
            for (int i = 0; i < outputs; i++) bias[i] = (float)random.NextDouble();
            var matrix = new Int8Matrix(weights, inputs, outputs, inputScale, weightScale);
            matrix.Apply(x, rows, bias, y, scratch);
            for (int row = 0; row < rows; row++)
                for (int o = 0; o < outputs; o++)
                {
                    double sum = 0;
                    for (int i = 0; i < inputs; i++) sum += Math.Clamp(MathF.Round(x[row * inputs + i] * inputScale), -127, 127) * weights[o * inputs + i];
                    double expected = sum / (inputScale * weightScale) + bias[o];
                    Assert(Math.Abs(expected - y[row * outputs + o]) < 0.02, $"linha {row}, saida {o}: {y[row * outputs + o]} em vez de {expected}");
                }
        }
        finally { NativeMemory.AlignedFree(block); }
    }
}
