using TelaTradutor.Core.Context.Ai;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Testes da traducao com contexto pela IA local. Nada aqui usa a internet nem o servidor de verdade.</summary>
public static partial class AiTests
{
    private static AiRequest Ask(string text, string source = "ja", string? speaker = null, AiTurn[]? previous = null, AiTerm[]? terms = null, string? game = null) =>
        new(source, "pt-BR", text, speaker, previous ?? [], terms ?? [], game);

    public static void Run()
    {
        Protocols();
        Checks();
        Client();
        Installer();
        Server();
    }

    private static void Protocols()
    {
        Test("ia: pedidos congelados reproduzidos byte a byte", () =>
        {
            foreach (var (id, item, i1, i0, h1, h0) in AiFrozen.Cases)
            {
                var alone = item with { Speaker = null, Previous = [], Terms = [], Game = null };
                Equal(i1, ChatProtocols.IndexTranslate.Build(item), "I1 " + id);
                Equal(i0, ChatProtocols.IndexTranslate.Build(alone), "I0 " + id);
                Equal(h1, ChatProtocols.HyMt.Build(item), "H1 " + id);
                Equal(h0, ChatProtocols.HyMt.Build(alone), "H0 " + id);
            }
        });

        Test("ia: a forma de pedido sai do nome do modelo", () =>
        {
            Equal(ChatProtocols.IndexTranslate, ChatProtocols.For("Index-Translate-2B.Q4_K_M.gguf"));
            Equal(ChatProtocols.HyMt, ChatProtocols.For("C:/ia/modelos/Hy-MT3-1.8B-Q4_K_M.gguf"));
            Equal(ChatProtocols.General, ChatProtocols.For("qwen3-8b"));
            Equal(ChatProtocols.General, ChatProtocols.For(null));
        });

        Test("ia: janela de 2 falas, quebra de linha vira espaco e so entra o termo que aparece", () =>
        {
            var request = Ask("行こう。\n早く！", speaker: "レン",
                previous: [new("ミナ", "一つ目", "primeira"), new(null, "二つ目", "segunda"), new("ミナ", "三つ目", "terceira")],
                terms: [new("レン", "Ren", AiGender.Masculine), new("一つ目", "Um"), new("村", "Vila")]);
            string body = ChatProtocols.HyMt.Build(request)!;
            Assert(!body.Contains("primeira") && !body.Contains("Um") && !body.Contains("Vila"), "entrou coisa de fora da janela: " + body);
            Assert(body.Contains(@"二つ目\nミナ：三つ目\nレン：行こう。 早く！"), "falas: " + body);
            Assert(body.Contains(@"レン translates to Ren (masculine)\n\n"), "termo com genero: " + body);
            Assert(body.Contains(@"""content"": ""segunda\nミナ: terceira\nRen: """), "preenchimento: " + body);
        });

        Test("ia: fora do que foi medido o modelo local nao e usado", () =>
        {
            foreach (var protocol in new[] { ChatProtocols.HyMt, ChatProtocols.IndexTranslate })
            {
                Equal(null, protocol.Build(Ask("Bonjour à tous.", "fr")), protocol.Name + " origem");
                Equal(null, protocol.Build(Ask("こんにちは。") with { TargetLanguage = "es" }), protocol.Name + " destino");
                Equal(null, protocol.Build(Ask("Hello there.", "auto")), protocol.Name + " origem desconhecida");
                Equal(null, protocol.Build(Ask("……")), protocol.Name + " sem letra");
                Assert(protocol.Build(Ask("こんにちは。", "auto")) != null, protocol.Name + " origem pela escrita");
                Assert(protocol.Build(Ask("你好。", "zh-CN")) != null, protocol.Name + " chines com variante");
                Equal(AiRejection.Unsupported, protocol.Parse("Olá.", "stop", Ask("Hola.", "es")).Rejection);
            }
            Assert(ChatProtocols.General.Build(Ask("Bonjour à tous.", "fr")) != null, "servidor proprio atende as linguas da tabela");
            Equal(null, ChatProtocols.General.Build(Ask("Hello.", "en") with { TargetLanguage = "tlh" }), "destino fora da tabela");
        });

        Test("ia: leitura da resposta com e sem o preenchimento na frente", () =>
        {
            var item = AiFrozen.Cases[0].Item;
            const string hyPrefill = "村長: Você viu a Mina?\nRen: A Mina saiu da vila ontem.\nRen: ";
            Equal("Ela ainda não voltou.", ChatProtocols.HyMt.Parse(hyPrefill + "Ela ainda não voltou.", "stop", item).Text);
            Equal("Ela ainda não voltou.", ChatProtocols.HyMt.Parse("ela ainda não voltou.\n", "stop", item).Text);
            const string indexPrefill = """{"1": "Você viu a Mina?", "2": "A Mina saiu da vila ontem.", "3": " """;
            Equal("Ela ainda não voltou.", ChatProtocols.IndexTranslate.Parse(indexPrefill.TrimEnd() + "Ela ainda não voltou.", "stop", item).Text);
            Equal("Ela disse \"não\".", ChatProtocols.IndexTranslate.Parse("""Ela disse \"não\"."}""", "stop", item).Text);
            Equal(AiRejection.Malformed, ChatProtocols.IndexTranslate.Parse("Ela voltou.\", \"4\": \"E agora?\"}", "stop", item).Rejection);
        });

        Test("ia: resposta cortada, vazia ou sem fim normal e recusada", () =>
        {
            var item = AiFrozen.Cases[1].Item;
            foreach (var protocol in new[] { ChatProtocols.HyMt, ChatProtocols.IndexTranslate, ChatProtocols.General })
            {
                Equal(AiRejection.Truncated, protocol.Parse("Só estou um pouco", "length", item).Rejection);
                Equal(AiRejection.Empty, protocol.Parse("", "stop", item).Rejection);
                Equal(AiRejection.Malformed, protocol.Parse(null, "stop", item).Rejection);
                Equal(AiRejection.Malformed, protocol.Parse("Só estou um pouco cansada.", null, item).Rejection);
            }
        });

        Test("ia: pedido geral leva contexto e nome do modelo, e recusa resposta com comentario", () =>
        {
            var item = AiFrozen.Cases[1].Item;
            string body = ChatProtocols.General.Build(item, "qwen3-8b")!;
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            Equal("qwen3-8b", doc.RootElement.GetProperty("model").GetString());
            string user = doc.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
            Assert(user.Contains("ユキ = Yuki (feminine)") && user.Contains("店主: 顔色が悪いぞ。 => Você está com uma cara ruim."), user);
            Assert(user.EndsWith("Translate:\n少し疲れただけです。"), user);
            Equal("Só estou um pouco cansada.", ChatProtocols.General.Parse("<think>hmm</think>\n\nSó estou um pouco cansada.", "stop", item).Text);
            Equal(AiRejection.Malformed, ChatProtocols.General.Parse("Só estou um pouco cansada.\n\nNota: usei o feminino.", "stop", item).Rejection);
        });

        Test("ia: 'X nara' lido como hipotese pelo Index-Translate e recusado", () =>
        {
            var item = Ask("嵐なら、夜明け前に去ったよ。", speaker: "兵士", terms: [new("嵐", "Arashi")]);
            Equal(AiRejection.Misread, ChatProtocols.IndexTranslate.Parse("Se fosse o Arashi, ele já teria saído.\"}", "stop", item).Rejection);
            Equal("O Arashi já foi embora.", ChatProtocols.IndexTranslate.Parse("O Arashi já foi embora.\"}", "stop", item).Text);
        });
    }

    private static void Checks()
    {
        static AiRejection Why(string reply, AiRequest request) => OutputChecks.Validate(reply, request).Rejection;
        static string? Read(string reply, AiRequest request) => OutputChecks.Validate(reply, request).Text;

        Test("ia trava: vazia e bloco de raciocinio", () =>
        {
            Equal(AiRejection.Empty, Why("  \n", Ask("はい。")));
            Equal(AiRejection.Empty, Why("...", Ask("はい。")));
            Equal("Sim.", OutputChecks.StripThinking("<think>\nQuem fala?\n</think>Sim."));
            Equal("", OutputChecks.StripThinking("<think>\nainda pensando"));
            Equal(AiRejection.None, Why("Sim.", Ask("はい。")));
        });

        Test("ia trava: eco da origem", () =>
        {
            Equal(AiRejection.Echo, Why("follow the crane and you will find the shrine!", Ask("Follow the crane and you will find the shrine.", "en")));
            Equal(AiRejection.Echo, Why("Follow the crane and you wi11 find the shrine.", Ask("Follow the crane and you will find the shrine.", "en")));
            Equal(AiRejection.None, Why("Siga o grou e você vai achar o santuário.", Ask("Follow the crane and you will find the shrine.", "en")));
            Equal(AiRejection.None, Why("Não!", Ask("No!", "en")));
        });

        Test("ia trava: escrita errada, menos a do glossario", () =>
        {
            Equal(AiRejection.WrongScript, Why("リュゼ ainda está dormindo.", Ask("リュゼはまだ眠っているよ。")));
            Equal(AiRejection.WrongScript, Why("ㅋ, o Haneul ficou bem legal mesmo.", Ask("응, 하늘이 진짜 멋있더라.", "ko")));
            Equal(AiRejection.None, Why("A técnica 居合 é rápida.", Ask("居合の技は速い。", terms: [new("居合", "居合")])));
            Equal(AiRejection.None, Why("Ela ainda está dormindo.", Ask("まだ眠っているよ。")));
        });

        Test("ia trava: tamanho descontrolado", () =>
        {
            Equal(AiRejection.Runaway, Why(string.Concat(Enumerable.Repeat("sim, ", 40)), Ask("はい。")));
            Equal(AiRejection.None, Why("Sim, claro, pode deixar comigo.", Ask("はい。")));
        });

        Test("ia trava: numero perdido ou trocado", () =>
        {
            var hp = Ask("HP が 30 回復した！");
            Equal(AiRejection.LostNumber, Why("Recuperou 50 HP!", hp));
            Equal(AiRejection.LostNumber, Why("Recuperou HP!", hp));
            Equal(AiRejection.None, Why("Recuperou 30 HP!", hp));
            Equal(AiRejection.None, Why("Recuperou trinta de HP!", hp));
            Equal(AiRejection.None, Why("Custa 1.000 moedas.", Ask("It costs 1,000 coins.", "en")));
            Equal(AiRejection.None, Why("Tenho cem mil moedas.", Ask("10万枚ある。")));
        });

        Test("ia trava: marcador perdido", () =>
        {
            var gain = Ask("{0} obtained %s in <b>today</b>.", "en");
            Equal(AiRejection.LostPlaceholder, Why("Você obteve %s <b>hoje</b>.", gain));
            Equal(AiRejection.LostPlaceholder, Why("{0} obteve o item <b>hoje</b>.", gain));
            Equal(AiRejection.LostPlaceholder, Why("{0} obteve %s hoje.", gain));
            Equal(AiRejection.None, Why("{0} obteve %s <b>hoje</b>.", gain));
        });

        Test("ia trava: termo do glossario perdido, menos quando e palavra comum", () =>
        {
            AiTerm[] stone = [new("月影石", "Pedra do Luar"), new("セレネ", "Selene")];
            Equal(AiRejection.LostTerm, Why("Entregue a Pedra Sombra para Selene.", Ask("月影石をセレネに渡してくれ。", terms: stone)));
            Equal(AiRejection.None, Why("Entregue a Pedra do Luar para Selene.", Ask("月影石をセレネに渡してくれ。", terms: stone)));
            Equal(AiRejection.LostTerm, Why("Se a esperança se foi, acabou.", Ask("If Hope is gone, we are finished.", "en", terms: [new("Hope", "Hope")])));
            Equal(AiRejection.None, Why("O céu está bonito hoje.", Ask("오늘 하늘이 예쁘다.", "ko", terms: [new("하늘", "Haneul")])));
        });

        Test("ia trava: artigo do genero errado no nome", () =>
        {
            AiTerm[] names = [new("心", "Kokoro", AiGender.Feminine), new("テツ", "Tetsu", AiGender.Masculine), new("光", "Hikari")];
            Equal(AiRejection.WrongGender, Why("Sim, o Kokoro disse isso.", Ask("うん、心がそう言ってた。", terms: names)));
            Equal(AiRejection.WrongGender, Why("Isto é do Kokoro.", Ask("これは心のだ。", terms: names)));
            Equal(AiRejection.WrongGender, Why("A Tetsu já foi.", Ask("テツはもう行った。", terms: names)));
            Equal(AiRejection.None, Why("Sim, a Kokoro disse isso.", Ask("うん、心がそう言ってた。", terms: names)));
            Equal(AiRejection.None, Why("Pergunte a Tetsu.", Ask("テツに聞け。", terms: names)));
            Equal(AiRejection.None, Why("O Hikari sumiu.", Ask("光が消えた。", terms: names)));
        });

        Test("ia trava: rotulo, aspas, chaves e pontuacao oriental saem da legenda", () =>
        {
            var line = Ask("少し疲れただけです。", speaker: "ユキ", terms: [new("ユキ", "Yuki")]);
            Equal("Só estou cansada.", Read("Yuki: Só estou cansada.", line));
            Equal("Só estou cansada.", Read("ユキ：Só estou cansada.", line));
            Equal("Só estou cansada.", Read("\"Só estou cansada.\"", line));
            Equal("Só estou cansada.", Read("Só estou cansada.\"}", line));
            Equal("Só estou cansada, tá?", Read("Só estou cansada、tá？", line));
            Equal("“O portão fecha.”", Read("「O portão fecha。」", Ask("「門は閉まる。」")));
            Equal(AiRejection.Malformed, Why("{\"1\": \"Só estou cansada.\"}", line));
        });

        Test("ia trava: inicial maiuscula e deslizes conhecidos do modelo", () =>
        {
            Equal("Daqui até o castelo são 3 quilômetros.", Read("Do aqui até o castelo são 3 quilômetros.", Ask("ここから城まで3キロだ。")));
            Equal("Amanhã cedo, vamos.", Read("Àmanhã cedo, vamos.", Ask("明早走。", "zh")));
            Equal("Ué, o nevoeiro sumiu.", Read("ue, o nevoeiro sumiu.", Ask("あれ、霧が消えた。")));
            Equal("Foram levadas.", Read("foram levadas.", Ask("連れて行かれた。", previous: [new(null, "子供たちは？", "E as crianças?")])));
            Equal("foram levadas.", Read("foram levadas.", Ask("連れて行かれた。", previous: [new(null, "村の子供たちは…", "As crianças da vila...")])));
        });
    }
}
