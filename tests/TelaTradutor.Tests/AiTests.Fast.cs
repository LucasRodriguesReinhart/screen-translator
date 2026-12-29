using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Text;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Legenda rapida: a IA mostra um rascunho, e a legenda do tradutor pode troca-lo uma vez.</summary>
public static partial class AiTests
{
    /// <summary>Espera um pedido da IA sair (ou da o tempo de ele nao sair).</summary>
    private static void Asked(Scene scene, int count, string what)
    {
        if (count > 0) SpinWait.SpinUntil(() => scene.Ai.Asked >= count, 3000);
        Thread.Sleep(50);
        Equal(count, scene.Ai.Asked, what);
    }

    private static void FastCaption()
    {
        Test("legenda rapida: a regra da troca", () =>
        {
            Assert(CaptionChoice.TranslatorReplaces("A lanterna apagou.", "O farol apagou.", "灯台が消えた。", false, 900), "sem contexto, a do tradutor");
            Assert(!CaptionChoice.TranslatorReplaces("Ela já foi.", "Ele já foi.", "もう行ったよ。", true, 900), "com contexto, a da IA");
            Assert(!CaptionChoice.TranslatorReplaces("O farol apagou", "o Farol, apagou!", "灯台が消えた。", false, 900), "so pontuacao e caixa");
            Assert(CaptionChoice.TranslatorReplaces("a", "b", "c", false, CaptionChoice.LimitMs), "no fim do prazo");
            Assert(!CaptionChoice.TranslatorReplaces("a", "b", "c", false, CaptionChoice.LimitMs + 1), "depois do prazo");
            Assert(!CaptionChoice.SameLetters("É 1", "E 1") && CaptionChoice.SameLetters("ＨＰ 1", "hp1"), "letras");
        });

        Test("legenda rapida: fala sem ponto final nas quatro linguas, e menu nunca", () =>
        {
            static bool Spoken(string text) { var b = Scene.Speech(text); return SpokenLine.Is(b, [b]); }
            var speech = new[]
            {
                "もう時間がないから", "あいつなら先に行ったよ", "どこへ行くつもりなんだ", "ここは私に任せてくれ", "それは本当ですか", "橋がまた落ちたんだって", "今夜は冷えるね", "あの人は魔法使いだ",
                "先に行ったよ。", "「はい」", "あの…", "疲労困憊。", "行くのか？",
                "We should leave before dawn", "I never opened that door", "They crossed the frozen lake", "Where did she go last night", "Don't touch the old lantern", "Behind you!", "Where is Neina?",
                "TALK TO ROSE FIRST!", "The bridge has fallen again.",
                "我们得在天亮前离开", "他已经走了", "你到底在说什么", "快点离开这里吧", "桥又塌了。", "真的吗？",
                "우리는 새벽 전에 떠나야 해", "나도 같이 갈게", "다리가 또 무너졌어", "어디로 가는 거야", "여기서 기다려 주세요", "문을 열지 마", "다리가 무너졌다.",
            };
            var menu = new[]
            {
                "はじめから", "つづきから", "最初からはじめる", "ゲームを終了する", "装備を変更する", "アイテムを使う", "オプション", "画面の明るさ", "メッセージの速さ", "タイトルに戻る", "すべて表示", "古代のなぞ",
                "ちからのゆびわ", "あおいさかな", "セーブ中…", "読み込み中...", "体力：", "レベル 5 です", "難易度設定", "カメラの感度",
                "New Game", "Load Game", "Return to Title", "Return to the main menu", "Press E to open the door", "Quest: find the lost sword", "Equip the selected item", "Master Volume", "Check your items here",
                "Loading...", "Now Loading...", "Saved.", "GAME OVER!", "New Record!", "Level up!", "HP 120 / 300", "Restores health to all nearby allies", "How to play",
                "开始游戏", "继续游戏", "返回主菜单", "我的背包管理", "其他设置选项", "自我介绍页面", "加载中…", "保存当前进度", "音量：",
                "새 게임 시작하기", "이어서 하기", "메인 메뉴로 돌아가기", "음성 언어", "전체 메시지", "다음 페이지", "화면 테마", "필수 재료 필요", "아이템 가게", "배경 노래", "저장 중...", "게임 종료",
            };
            Equal("", string.Join(" | ", speech.Where(t => !Spoken(t))), "falas tomadas por menu");
            Equal("", string.Join(" | ", menu.Where(Spoken)), "menus tomados por fala");
        });

        Test("legenda rapida: quem fala e letra que apareceu uma a uma valem mais que o texto; item de lista, nao", () =>
        {
            TextBlock Block(string text, int y = 560, string? speaker = null, long growing = 0) { var b = Scene.Speech(text, speaker, y: y); b.GrowingSince = growing; return b; }
            var named = Block("ゲームを終了する", speaker: "ミカ");
            var typed = Block("ゲームを終了する", growing: 1);
            var dots = Block("Now Loading...", growing: 1);
            Equal("True|True|False", $"{SpokenLine.Is(named, [named])}|{SpokenLine.Is(typed, [typed])}|{SpokenLine.Is(dots, [dots])}");
            var list = new[] { Block("先に行くよと伝えるよ", 400), Block("ここで待つよと伝えるよ", 460), Block("何も言わずに帰るよ", 520) };
            Equal("", string.Join(" | ", list.Where(b => SpokenLine.Is(b, list)).Select(b => b.Text)), "opcoes de resposta em coluna");
            Assert(SpokenLine.Is(list[0], list[..2]), "duas linhas ainda sao fala");
            Assert(new[] { "I never saw it", "Where are you going?", "Don't stop" }.All(EnglishWords.IsEnglish), "ingles");
            Assert(!new[] { "Onde você está?", "No me toques", "Que faire", "Was ist das", "Dove vai", "Keep still" }.Any(EnglishWords.IsEnglish), "outra lingua, ou sem certeza");
        });

        Test("legenda rapida: pede a fala sem contexto; desligada, nao", () =>
        {
            void Asks(bool expected, string text, bool fast = true, string? speaker = null, string? caption = null)
            {
                var scene = new Scene(fast: fast);
                scene.Show(text, speaker, caption);
                Asked(scene, expected ? 1 : 0, $"'{text}' ligada {fast} legenda {caption}");
            }
            Asks(true, "灯台の明かりが消えた。");
            Asks(true, "灯台の明かりが消えたよ");
            Asks(false, "灯台の明かりが消えた。", fast: false);
            Asks(false, "灯台の明かりが消えたよ", fast: false);
            Asks(true, "灯台の明かりが消えたよ", speaker: "ミカ");
            Asks(false, "灯台の明かりが消えたよ", fast: false, speaker: "ミカ");
            Asks(false, "灯台の明かりが消えた。", caption: "O farol apagou.");
            Asks(false, "ゲームを終了する");
            Asks(false, "はい。");
            // Primeira fala da sessao em letras latinas: so sai na frente a que e ingles sem duvida.
            Asks(true, "Where did you put the lantern?");
            Asks(false, "Où est la lanterne ?");
            Asks(false, "Keep still, please.");
        });

        Test("legenda rapida: em letras latinas, depois da primeira legenda vale a lingua que o tradutor disse", () =>
        {
            foreach (var (language, count) in new[] { ("en", 2), ("fr", 1) })
            {
                var scene = new Scene(fast: true);
                var first = scene.Show("Where did you put the lantern?");
                scene.WaitAnswer();
                scene.Look();
                scene.Translate(first, "Onde você pôs a lanterna?", language);
                scene.Show("Keep still, please.", y: 100);
                Asked(scene, count, language);
            }
        });

        Test("legenda rapida: o rascunho e trocado uma vez pelo tradutor, no lugar, e a conversa guarda o que ficou", () =>
        {
            var scene = new Scene(fast: true);
            scene.Ai.Reply = _ => "A lanterna apagou.";
            var block = scene.Show("灯台の明かりが消えた。");
            Equal(null, block.Translation);
            scene.WaitAnswer();
            Equal(1, scene.Look());
            Equal("A lanterna apagou.|True", $"{block.Translation}|{block.Draft}");
            scene.Translate(block, "O farol apagou.");
            Equal("O farol apagou.|False", $"{block.Translation}|{block.Draft}");
            Equal("O farol apagou.", scene.Game.Dialogue.Recent.Single().Shown);
            for (int i = 0; i < 4; i++) Equal(0, scene.Look(), "trocou de novo");
            Equal("1 1 1 0", $"{scene.Ai.Asked} {scene[AiCount.Draft]} {scene[AiCount.Corrected]} {scene[AiCount.Swapped]}");
            Equal("IA: 1 pedido, 1 troca, 1 correção", scene.Diagnostics.Ai.Summary);
            Assert(scene.Diagnostics.Ai.Report()!.Contains("Legenda rápida: 1 rascunho, 1 corrigido pelo tradutor"), scene.Diagnostics.Ai.Report()!);
            // A fala sai e volta com a do tradutor pronta: e ela, sem passar pela da IA.
            Equal("O farol apagou.", scene.Show("灯台の明かりが消えた。", null, "O farol apagou.").Translation);
            Asked(scene, 1, "pedidos na volta");
        });

        Test("legenda rapida: com contexto, igual ou depois do prazo fica a da IA, e continua ela quando a fala volta", () =>
        {
            void Stays(string why, string translator, bool past = false, int wait = 0)
            {
                var scene = new Scene(fast: true);
                if (past) scene.Past("ネイナはどこだ。", "Cadê a Neina?");
                scene.Ai.Reply = _ => "Ela já foi embora.";
                var block = scene.Show("もう帰ったよ。");
                scene.WaitAnswer();
                scene.Look();
                Thread.Sleep(wait);
                scene.Translate(block, translator);
                Equal("Ela já foi embora.|False", $"{block.Translation}|{block.Draft}", why);
                Equal(0, scene[AiCount.Corrected], why);
                scene.Screen.Clear();
                scene.Look();
                // Na mesma passada: o ciclo ainda nao mostrou a do tradutor.
                Assert(CaptionChoice.SameLetters("Ela já foi embora.", scene.Show("もう帰ったよ。", null, translator).Translation!), why + ": mudou na volta");
                Asked(scene, 1, why);
            }
            Stays("com contexto", "Ele já foi embora.", past: true);
            Stays("mesmas letras", "Ela já foi embora!");
            Stays("fora do prazo", "Ele já foi embora.", wait: CaptionChoice.LimitMs + 100);
        });

        Test("legenda rapida: a fala que saiu antes da resposta do tradutor volta ja com a dele", () =>
        {
            var scene = new Scene(fast: true);
            scene.Show("灯台の明かりが消えた。");
            scene.WaitAnswer();
            Equal(1, scene.Look());
            Equal("IA:灯台の明かりが消えた。|True", scene.Show("灯台の明かりが消えた。") is var again ? $"{again.Translation}|{again.Draft}" : "");
            Equal("O farol apagou.", scene.Show("灯台の明かりが消えた。", null, "O farol apagou.").Translation);
            Asked(scene, 1, "pedidos");
        });

        Test("legenda rapida: o tradutor chega primeiro e o rascunho e cancelado; com contexto a IA ainda melhora", () =>
        {
            var scene = new Scene(fast: true);
            scene.Ai.DelayMs = 400;
            var block = scene.Show("灯台の明かりが消えた。");
            Asked(scene, 1, "rascunho");
            scene.Translate(block, "O farol apagou.");
            Assert(SpinWait.SpinUntil(() => scene.Ai.Canceled == 1, 3000), "o rascunho nao foi cancelado");
            for (int i = 0; i < 6; i++) { Equal(0, scene.Look()); Thread.Sleep(80); }
            Equal("O farol apagou.", block.Translation);
            Equal("O farol apagou.", scene.Show("灯台の明かりが消えた。", null, "O farol apagou.").Translation, "na volta");
            Equal(1, scene.Ai.Asked);

            var talk = new Scene(fast: true);
            talk.Past("ネイナはどこだ。", "Cadê a Neina?");
            talk.Ai.DelayMs = 200;
            block = talk.Show("もう帰ったよ。");
            Asked(talk, 1, "com contexto");
            talk.Translate(block, "Ele já foi.");
            talk.WaitAnswer();
            Equal(1, talk.Look());
            Equal("IA:もう帰ったよ。|False", $"{block.Translation}|{block.Draft}");
        });

        Test("legenda rapida: resposta do tradutor que nao serve deixa o rascunho, tambem quando a fala volta", () =>
        {
            var scene = new Scene(fast: true);
            var block = scene.Show("灯台の明かりが消えた。");
            scene.WaitAnswer();
            scene.Look();
            scene.Translate(block, null);
            Equal("IA:灯台の明かりが消えた。|Translated", $"{block.Translation}|{block.State}");
            scene.Screen.Clear();
            scene.Look();
            var again = Scene.Speech("灯台の明かりが消えた。");
            scene.Screen.Add(again);
            scene.Translate(again, null);
            Equal("IA:灯台の明かりが消えた。|Translated", $"{again.Translation}|{again.State}", "na volta");
            scene.Look();
            scene.Translate(again, null);
            Equal(BlockState.Translated, again.State, "conferida de novo");
            Asked(scene, 1, "pedidos");
            // Sem rascunho nenhum, a resposta que nao serve continua sendo so uma recusa.
            var other = scene.Show("静かな夜だった。", y: 100);
            scene.Refiner.Leave();
            scene.Translate(other, null);
            Equal(BlockState.Rejected, other.State);
        });

        Test("legenda rapida: a correcao da pessoa e o nome mudado valem mais que o rascunho", () =>
        {
            var scene = new Scene(fast: true);
            scene.Game.SaveTerm(new Term("ティファ", "Tifa"));
            scene.Ai.Reply = r => r.Terms[0].Target + " chegou.";
            var block = scene.Show("ティファが来たよ。");
            scene.WaitAnswer();
            scene.Look();
            Equal("Tifa chegou.", block.Translation);
            scene.Game.SaveTerm(new Term("ティファ", "Tina"));
            Equal(null, scene.Refiner.Kept(block, "Tina veio."), "o rascunho tem o nome antigo");
            scene.Look();
            scene.WaitAnswer(2);
            Equal(1, scene.Look());
            Equal("Tina chegou.|True", $"{block.Translation}|{block.Draft}");
            scene.Refiner.Drop("ティファが来たよ。");
            Equal(null, scene.Refiner.Kept(block, "Tina veio."), "traduzir de novo");
            Equal(null, scene.Refiner.Kept(block), "traduzir de novo");
        });

        Test("legenda rapida: muitas falas de uma vez: a mais nova primeiro, tres rascunhos em aberto, e sem tradutor todas", () =>
        {
            Scene Page(BlockState state)
            {
                var scene = new Scene(fast: true);
                for (int i = 0; i < 6; i++)
                {
                    // Longe uma da outra: nenhuma e contexto da vizinha.
                    var block = Scene.Speech($"{(char)('あ' + i)}の部屋は静かだった。", y: 40 + i * 300);
                    block.State = state;
                    scene.Screen.Add(block);
                }
                for (int i = 0; i < 40; i++) { scene.Look(); Thread.Sleep(10); }
                return scene;
            }
            var page = Page(BlockState.Translating);
            Equal(3, page.Ai.Asked, "rascunhos em aberto");
            Assert(page.Ai.Texts.StartsWith(page.Screen[^1].Text), "a mais nova primeiro: " + page.Ai.Texts);
            foreach (var block in page.Screen.ToList()) page.Translate(block, "pt:" + block.Text);
            Asked(page, 3, "depois da resposta do tradutor");
            Equal(3, page[AiCount.Corrected]);
            Equal(6, Page(BlockState.Failed).Ai.Asked, "tradutor fora do ar");
        });

        Test("legenda rapida: o rascunho da a vez a fala com contexto, e volta depois", () =>
        {
            var scene = new Scene(fast: true);
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 1500;
            scene.Screen.Add(Scene.Speech("灯台の明かりが消えた。", y: 40));
            scene.Look();
            Asked(scene, 1, "rascunho");
            scene.Ai.DelayMs = 30;
            var talk = Scene.Speech("もう帰ったよ。");
            scene.Screen.Add(talk);
            scene.Look();
            scene.WaitAnswer();
            Equal("灯台の明かりが消えた。|もう帰ったよ。", scene.Ai.Texts);
            Equal(1, scene.Ai.Canceled);
            Equal(1, scene.Look());
            scene.WaitAnswer(2);
            Equal("灯台の明かりが消えた。|もう帰ったよ。|灯台の明かりが消えた。", scene.Ai.Texts, "volta para a fila");
        });

        Test("legenda rapida: a fala que mudou na tela nao e pedida nem mostrada ate ser lida de novo", () =>
        {
            var scene = new Scene(fast: true);
            var block = Scene.Speech("灯台の明かりが消えた。");
            scene.Screen.Add(block);
            scene.Refiner.Hear(scene.Screen);
            Equal(0, scene.Refiner.Look(scene.Screen, _ => false).Count);
            Asked(scene, 0, "pediu um pedaco");
            scene.Look();
            scene.WaitAnswer();
            Equal(0, scene.Refiner.Look(scene.Screen, _ => false).Count, "mostrou um pedaco");
            Equal(1, scene.Refiner.Look(scene.Screen, _ => true).Count);
        });

        Test("legenda rapida: fala sem ponto final entra na conversa e da contexto a seguinte; desligada, nao", () =>
        {
            foreach (bool fast in new[] { true, false })
            {
                var scene = new Scene(fast: fast);
                var first = scene.Show("ネイナを探しているんだ", null);
                if (fast) { scene.WaitAnswer(); scene.Look(); }
                else { first.State = BlockState.Translated; scene.Game.Dialogue.Add(first, "Procuro a Neina", "jogo", Environment.TickCount64); }
                Equal(fast ? 1 : 0, scene.Game.Dialogue.Recent.Count, "ligada " + fast);
                scene.Show("先に帰ったよ。");
                if (!fast) { Asked(scene, 0, "desligada"); continue; }
                scene.WaitAnswer(2);
                Equal("ネイナを探しているんだ", scene.Ai.Requests[1].Previous.Single().Source);
            }
        });

        Test("legenda rapida: vem ligada nas preferencias, e so vale com a IA ligada", () =>
        {
            var settings = new AppSettings();
            Assert(settings.FastCaption, "padrao");
            settings.FastCaption = false;
            Assert(!settings.Clone().FastCaption, "gravada");
            using var run = new ControlRun(ContextAiMode.Off);
            Assert(!run.Ai.Refiner.Fast, "IA desligada");
            run.Change(s => s.ContextAi = ContextAiMode.Local);
            Assert(run.Ai.Refiner.Fast, "IA ligada");
            run.Change(s => s.FastCaption = false);
            Assert(!run.Ai.Refiner.Fast, "a chave desligada");
        });
    }
}
