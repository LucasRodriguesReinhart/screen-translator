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
    /// <summary>O idioma de verdade, se esta por perto: o que vai com o programa ou o que tools\baixar-modelos.ps1 -SoIdioma baixou.</summary>
    private static string? RealLanguages()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "models", "idiomas", "en-pt"))) return Path.Combine(folder.FullName, "models", "idiomas");
        return Environment.GetEnvironmentVariable("TELATRADUTOR_IDIOMAS");
    }

    /// <summary>Entrega os arquivos pedidos (o fim do endereco) e pode falhar nas primeiras vezes. Nada sai para a internet.</summary>
    private sealed class Files(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        public int FailFirst;
        public readonly List<string> Asked = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string name = request.RequestUri!.Segments[^1];
            lock (Asked) Asked.Add(name);
            if (Interlocked.Decrement(ref FailFirst) >= 0) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
            return Task.FromResult(files.TryGetValue(name, out var body) ? new HttpResponseMessage { Content = new ByteArrayContent(body) } : new HttpResponseMessage(HttpStatusCode.NotFound));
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
            // Uma lingua que falta baixar precisa de mais provas que duas palavras parecidas.
            var careful = new LanguageGuess();
            Equal("en", careful.Of("la casa de", "pt-BR", l => l == "en"), "uma frase que pode ser de duas linguas nao vale um download");
            Equal("en", careful.Of("el rey está", "pt-BR", l => l == "en"), "nem uma frase curta");
            Equal("es", careful.Of("el castillo es", "pt-BR", l => l == "en"), "a segunda na mesma lingua confirma");
            Equal("es", new LanguageGuess().Of("la casa de el rey no es muy grande", "pt-BR", l => l == "en"), "uma frase inteira basta");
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
            }) Equal(to, Brazilian.Instance.Fix(from, english));
            Equal(Fault.Person, Brazilian.Instance.Judge("comeste", "não"));
            Equal(Fault.None, Brazilian.Instance.Judge("teste", "o"));
            Equal("Salvar jogo?", Brazilian.Instance.Phrase("Save game?"));
            Equal(null, Brazilian.Instance.Phrase("Save the king"));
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
            Assert(LanguagePack.All.All(p => p.Files.Count is 3 or 4 && p.Files.All(f => f.Sha256.Length == 64 && f.Bytes > f.Packed)), "toda soma e todo tamanho estao na lista");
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
            store.EnsureAsync(pack).Wait();
            Assert(store.Has(pack), "e depois baixa certo");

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

        if (RealLanguages() is not { } languages)
        {
            Console.WriteLine("       (o idioma de verdade nao esta aqui: tools\\baixar-modelos.ps1 -SoIdioma)");
            return;
        }

        Test("tradutor local: traduz de verdade, rapido e no portugues do Brasil", () =>
        {
            using var http = new HttpClient(new Files(new()));
            using var engine = new LocalEngine(new LanguagePackStore(Folder(), http, () => languages));
            string One(string text, string? source = null) => engine.TranslateAsync([text], source, "pt-BR").Result[0].Text;
            engine.WarmUpAsync("en", "pt-BR", default).Wait();
            Equal("Onde está o livro?", One("Where is the book?"));
            Equal("O REI ESTÁ MORTO.", One("THE KING IS DEAD."), "quadrinhos em maiusculas");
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
