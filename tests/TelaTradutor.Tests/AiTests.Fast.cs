using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Text;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Legenda rapida: a IA e perguntada por toda fala, e a legenda que nasce dela fica quando a do tradutor chega.</summary>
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
        Test("legenda rapida: a regra: quem mostra primeiro fica; depois do tradutor, a IA so entra com contexto", () =>
        {
            Equal("True True False True", string.Join(' ', new[] { (false, false), (false, true), (true, false), (true, true) }.Select(c => CaptionChoice.AiEnters(c.Item1, c.Item2))));
            Assert(!CaptionChoice.SameLetters("É 1", "E 1") && CaptionChoice.SameLetters("ＨＰ 1", "hp1"), "letras");
        });

        Test("legenda rapida: pares da prova, certos e errados: o que fica na tela em cada ordem de chegada", () =>
        {
            // Falas inventadas, com o que cada um respondeu na prova de 28/12 e se a legenda servia (nenhum dos dois juizes disse
            // "errado"). As quatro em que so a do tradutor servia sao o preco da regra: ela fica com a da IA tambem ali.
            var pairs = new (string Language, string Text, string? Before, string Ai, bool AiServes, string Translator, bool TranslatorServes)[]
            {
                ("ko", "잃어버린 양 네 마리를 찾아 목장으로 데려가세요.", null, "Encontre as quatro ovelhas perdidas e leve-as para o rebanho.", false, "Encontre as quatro ovelhas perdidas e leve-as para o pasto.", true),
                ("zh", "周叔，这把旧伞能修吗？伞骨断了一根。", null, "Tio Zhou, é possível consertar essa guarda-chuva velha? Uma das estruturas da guarda está quebrada.", true, "Tio Zhou, esse guarda-chuva velho pode ser consertado? Uma de suas costelas está quebrada.", false),
                ("ja", "誰か、ヴォルムを呼んできてくれ。", null, "Alguém, traga o Wolm.", true, "Alguém, por favor, ligue para Wolm.", false),
                ("ja", "忙しくて、猫の手も借りたいくらいだよ。", null, "Estou muito ocupado, quase preciso pedir ajuda de gato.", false, "Estou tão ocupado que gostaria de pedir ajuda ao gato.", true),
                ("ja", "もう寝たよ。", "子どもたちは？", "Já dormiram.", true, "Já estou dormindo.", false),
                ("ja", "あめは すきかい？", "おかしを あげよう。", "Você gosta de chuva?", false, "Você gosta de doces?", true),
                ("zh", "好呀！那我去隔壁买点花生来", "坐下喝杯茶吧。", "Que bom! Então eu vou comprar alguns amendoins no outro cômodo.", false, "OK! Então irei até a casa ao lado comprar alguns amendoins.", true),
                ("ko", "시장에 가셨어요.", "어머니는 어디 계시니?", "Ela foi ao mercado.", true, "Você foi ao mercado.", false),
                ("en", "Give me the red one.", "Which potion do you want?", "Me dê a vermelha.", true, "Dê-me o vermelho.", false),
            };
            string Stays(int i, bool translatorFirst)
            {
                var p = pairs[i];
                var scene = new Scene(source: p.Language, fast: true);
                if (p.Before != null) scene.Past(p.Before, "Fala anterior.");
                scene.Ai.Reply = _ => p.Ai;
                scene.Ai.DelayMs = translatorFirst ? 150 : 0;
                var block = scene.Show(p.Text);
                Asked(scene, 1, p.Text);
                if (translatorFirst) scene.Translate(block, p.Translator);
                Thread.Sleep(translatorFirst ? 250 : 0);
                if (!translatorFirst) scene.WaitAnswer();
                scene.Look();
                if (!translatorFirst) scene.Translate(block, p.Translator);
                scene.Look();
                return block.Translation!;
            }
            int first = 0, second = 0;
            for (int i = 0; i < pairs.Length; i++)
            {
                var p = pairs[i];
                Equal(p.Ai, Stays(i, false), "a da IA primeiro: " + p.Text);
                first += p.AiServes ? 1 : 0;
                bool ai = p.Before != null;
                Equal(ai ? p.Ai : p.Translator, Stays(i, true), "a do tradutor primeiro: " + p.Text);
                second += (ai ? p.AiServes : p.TranslatorServes) ? 1 : 0;
            }
            Equal("5 5 4", $"{first} {second} {pairs.Count(p => p.TranslatorServes)}", "quantas servem: IA primeiro, tradutor primeiro, so o tradutor");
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
            TextBlock Block(string text, int y = 560, string? speaker = null, bool typed = false) { var b = Scene.Speech(text, speaker, y: y); (b.Typed, b.GrowingSince) = (typed, 1); return b; }
            var named = Block("ゲームを終了する", speaker: "ミカ");
            var typed = Block("ゲームを終了する", typed: true);
            var dots = Block("Now Loading...", typed: true);
            // Esperou por estar num canto onde se digitam falas (GrowingSince), mas nada mostrou que ele cresceu.
            var waited = Block("ゲームを終了する");
            Equal("True|True|False|False", string.Join('|', new[] { named, typed, dots, waited }.Select(b => SpokenLine.Is(b, [b]))));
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

        Test("legenda rapida: a da IA fica quando a do tradutor chega, com ou sem contexto, e quando a fala volta", () =>
        {
            void Stays(string why, bool past = false, int wait = 0)
            {
                var scene = new Scene(fast: true);
                if (past) scene.Past("ネイナはどこだ。", "Cadê a Neina?");
                scene.Ai.Reply = _ => "Ela já foi embora.";
                var block = scene.Show("もう帰ったよ。");
                Equal(null, block.Translation);
                scene.WaitAnswer();
                Equal(1, scene.Look(), why);
                Equal("Ela já foi embora.|True", $"{block.Translation}|{block.AwaitsTranslator}", why);
                Thread.Sleep(wait);
                scene.Translate(block, "Ele já foi embora.", "ja");
                Equal("Ela já foi embora.|False|ja", $"{block.Translation}|{block.AwaitsTranslator}|{block.SourceLanguage}", why);
                Equal("Ela já foi embora.", scene.Game.Dialogue.Recent[^1].Shown, why);
                for (int i = 0; i < 4; i++) Equal(0, scene.Look(), why + ": trocou de novo");
                Equal("IA: 1 pedido, 1 legenda primeiro, 0 trocas", scene.Diagnostics.Ai.Summary);
                scene.Screen.Clear();
                scene.Look();
                // Na mesma passada: o ciclo ainda nao mostrou a do tradutor.
                Equal("Ela já foi embora.", scene.Show("もう帰ったよ。", null, "Ele já foi embora.").Translation, why + ": mudou na volta");
                Asked(scene, 1, why);
            }
            Stays("sem contexto");
            Stays("com contexto", past: true);
            Stays("tradutor muito atrasado", wait: 1700);
        });

        Test("legenda rapida: a fala que saiu antes da resposta do tradutor volta com a mesma legenda", () =>
        {
            var scene = new Scene(fast: true);
            scene.Show("灯台の明かりが消えた。");
            scene.WaitAnswer();
            Equal(1, scene.Look());
            foreach (var translator in new[] { null, "O farol apagou." })
                Equal("IA:灯台の明かりが消えた。", scene.Show("灯台の明かりが消えた。", null, translator).Translation, "tradutor: " + translator);
            Asked(scene, 1, "pedidos");
        });

        Test("legenda rapida: o tradutor chega primeiro e o pedido sem contexto e cancelado; com contexto a IA ainda melhora", () =>
        {
            var scene = new Scene(fast: true);
            scene.Ai.DelayMs = 400;
            var block = scene.Show("灯台の明かりが消えた。");
            Asked(scene, 1, "sem contexto");
            scene.Translate(block, "O farol apagou.");
            Assert(SpinWait.SpinUntil(() => scene.Ai.Canceled == 1, 3000), "o pedido nao foi cancelado");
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
            Equal("IA:もう帰ったよ。|False", $"{block.Translation}|{block.AwaitsTranslator}");

            // A resposta que terminou no instante do cancelamento tambem nao aparece depois.
            var late = new Scene(fast: true);
            late.Ai.Reply = _ => { Thread.Sleep(200); return "A lanterna apagou."; };
            block = late.Show("灯台の明かりが消えた。");
            Asked(late, 1, "pedido");
            late.Translate(block, "O farol apagou.");
            late.WaitAnswer();
            Equal("O farol apagou.", late.Show("灯台の明かりが消えた。", null, "O farol apagou.").Translation, "resposta atrasada, na volta");
        });

        Test("legenda rapida: resposta do tradutor que nao serve deixa a da IA, tambem quando a fala volta", () =>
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
            // Sem legenda da IA, a resposta que nao serve continua sendo so uma recusa.
            var other = scene.Show("静かな夜だった。", y: 100);
            scene.Refiner.Leave();
            scene.Translate(other, null);
            Equal(BlockState.Rejected, other.State);
        });

        Test("legenda rapida: a correcao da pessoa e o nome mudado valem mais que a da IA", () =>
        {
            var scene = new Scene(fast: true);
            scene.Game.SaveTerm(new Term("ティファ", "Tifa"));
            scene.Ai.Reply = r => r.Terms[0].Target + " chegou.";
            var block = scene.Show("ティファが来たよ。");
            scene.WaitAnswer();
            scene.Look();
            Equal("Tifa chegou.", block.Translation);
            scene.Game.SaveTerm(new Term("ティファ", "Tina"));
            Equal(null, scene.Refiner.Kept(block), "a legenda tem o nome antigo");
            scene.Look();
            scene.WaitAnswer(2);
            Equal(1, scene.Look());
            Equal("Tina chegou.|True", $"{block.Translation}|{block.AwaitsTranslator}");
            scene.Refiner.Drop("ティファが来たよ。");
            Equal(null, scene.Refiner.Kept(block), "traduzir de novo");
            Equal(null, scene.Refiner.Kept(block, useless: true), "traduzir de novo");
        });

        Test("legenda rapida: muitas falas de uma vez: a mais nova primeiro, tres em aberto, e sem tradutor todas", () =>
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
            Equal(3, page.Ai.Asked, "em aberto");
            Assert(page.Ai.Texts.StartsWith(page.Screen[^1].Text), "a mais nova primeiro: " + page.Ai.Texts);
            foreach (var block in page.Screen.ToList()) page.Translate(block, "pt:" + block.Text);
            Asked(page, 3, "depois da resposta do tradutor");
            Equal("pt pt pt IA IA IA", string.Join(' ', page.Screen.Select(b => b.Translation![..2])), "quem respondeu primeiro fica");
            Equal(6, Page(BlockState.Failed).Ai.Asked, "tradutor fora do ar");
        });

        Test("legenda rapida: a fala sem contexto da a vez a que tem, e volta depois", () =>
        {
            var scene = new Scene(fast: true);
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            scene.Ai.DelayMs = 1500;
            scene.Screen.Add(Scene.Speech("灯台の明かりが消えた。", y: 40));
            scene.Look();
            Asked(scene, 1, "sem contexto");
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

        Test("legenda rapida: confirmacao, aviso e efeito de item nas quatro linguas nao sao fala; dito por alguem, sao", () =>
        {
            static bool Spoken(string text) { var b = Scene.Speech(text); return SpokenLine.Is(b, [b]); }
            var notices = new[]
            {
                "上書きしてもよろしいですか？", "ゲームを終了しますか？", "セーブしますか？", "データを削除してもよろしいですか？", "設定を保存しました", "接続に失敗しました。", "アイテムを入手しました！", "この操作は取り消せません。",
                "レベルが上がりました！", "アイテムがいっぱいです", "装備できません。", "音量を調整します", "画面の明るさを変更します。", "味方全員の体力を回復する。", "5枚のコインを獲得しました。", "HPが50回復。",
                "是否退出游戏？", "确定要覆盖存档吗？", "已保存设置。", "连接失败。", "恢复少量生命值。",
                "게임을 종료하시겠습니까?", "저장되었습니다", "아이템을 획득했습니다.", "체력을 회복합니다.",
                "Are you sure you want to quit?", "Do you want to overwrite this save?", "Your progress will be lost.", "Restores a small amount of health.", "Increases attack power for allies.",
                "Connection to the server was lost.", "Your inventory is full!", "Press any button to continue.", "Your settings have been saved.", "You have obtained 3 coins.", "Level up!", "Game saved!", "Wave 3 begins!",
                "저장하시겠습니까?", "덮어쓰시겠습니까?", "타이틀로 돌아가시겠습니까?", "Are you sure?", "Are you sure you want to abandon this quest?", "Would you like to save your progress?", "Do you wish to continue?", "Hold the A button to charge.",
            };
            var speech = new[]
            {
                "どうしますか？", "一緒に戻りますか？", "失礼しました。", "私が案内しました。", "はい、承知しました。", "お願いします。", "俺が敵を攻撃する。", "全員集まったな。今夜の作戦を説明する。", "聞こえますか？", "3日後に出発するぞ！", "あと2人いるはずだ。",
                "已经走了。", "3天后我们出发。", "我已经保存好了。", "문을 닫아도 될까요?",
                "Do you know the way?", "I have 3 keys.", "Look out!", "Hurry up!", "Where is he?", "The bridge has fallen again.",
                "お茶にしますか？", "저와 같이 가시겠습니까?", "조금만 도와주시겠습니까?", "어떻게 하시겠습니까?",
                "Do you want to come with me?", "Do you want to hear a story?", "Are you sure this is the right way?", "Hold the door! I'm right behind you.", "Hold on, I hear something.",
            };
            Equal("", string.Join(" | ", notices.Where(Spoken)), "avisos tomados por fala");
            Equal("", string.Join(" | ", speech.Where(t => !Spoken(t))), "falas tomadas por aviso");
            var said = Scene.Speech("上書きしてもよろしいですか？", "ミカ");
            Assert(SpokenLine.Is(said, [said]), "com quem fala");
        });

        Test("legenda rapida: texto que ja esta em portugues nao vai a IA como se fosse ingles", () =>
        {
            Assert(new[] { "Keep still, please.", "Look out!", "Run for it!" }.All(EnglishWords.MayBeEnglish), "ingles");
            Assert(!new[] { "Onde é que você está agora?", "Aperte para continuar jogando", "A gente se encontra na praia amanha", "Donde esta el barco", "Où est la lanterne" }.Any(EnglishWords.MayBeEnglish), "outra lingua");
            var scene = new Scene(fast: true);
            var first = scene.Show("Where did you put the lantern?");
            scene.WaitAnswer();
            scene.Look();
            scene.Translate(first, "Onde você pôs a lanterna?", "en");
            scene.Show("Onde é que você está agora?", y: 100);
            Asked(scene, 1, "portugues");
        });

        Test("legenda rapida: a fala que muda de lugar leva a legenda e o pedido, com linha nova em cima ou em baixo", () =>
        {
            foreach (bool above in new[] { true, false })
            {
                var scene = new Scene(fast: true);
                var a = scene.Show("灯台の明かりが消えた。", y: 300);
                scene.WaitAnswer();
                scene.Look();
                scene.Screen.Clear();
                var b = Scene.Speech("船はもう出てしまった。", y: above ? 300 : 390);
                var moved = Scene.Speech(a.Text, y: above ? 390 : 300 - 90);
                scene.Screen.AddRange(above ? [b, moved] : [moved, b]);
                scene.Look();
                Equal("IA:灯台の明かりが消えた。|True", $"{moved.Translation}|{moved.AwaitsTranslator}", "na mesma passada");
                scene.WaitAnswer(2);
                scene.Look();
                Equal("IA:船はもう出てしまった。", b.Translation);
                scene.Translate(moved, "O farol apagou.");
                Equal("IA:灯台の明かりが消えた。", moved.Translation, "o tradutor chegou");
                Asked(scene, 2, "linha nova em cima: " + above);
                Equal("灯台の明かりが消えた。|船はもう出てしまった。", string.Join('|', scene.Game.Dialogue.Recent.Select(l => l.Original)), "conversa");
                // Some por um instante, e o tradutor ja respondeu: volta com a que tinha.
                scene.Screen.Clear();
                scene.Look();
                Equal("IA:灯台の明かりが消えた。", scene.Show(a.Text, null, "O farol apagou.", y: 480).Translation, "na volta");
            }
            // O pedido em andamento nao recomeca.
            var asking = new Scene(fast: true);
            asking.Ai.DelayMs = 200;
            asking.Show("灯台の明かりが消えた。", y: 300);
            Asked(asking, 1, "pedido");
            asking.Screen.Clear();
            var there = Scene.Speech("灯台の明かりが消えた。", y: 210);
            asking.Screen.Add(there);
            asking.Look();
            asking.WaitAnswer();
            asking.Look();
            Equal("IA:灯台の明かりが消えた。|1|0", $"{there.Translation}|{asking.Ai.Asked}|{asking.Ai.Canceled}");
        });

        Test("legenda rapida: depois do instante, a mesma frase e outra fala, com o contexto dela", () =>
        {
            var scene = new Scene(new RefinerLimits { Return = TimeSpan.FromMilliseconds(100) }, fast: true);
            scene.Ai.Reply = r => r.Previous.Count == 0 ? "Já foi." : "Ela já foi.";
            scene.Show("もう帰ったよ。");
            scene.WaitAnswer();
            scene.Look();
            scene.Screen.Clear();
            scene.Look();
            Thread.Sleep(150);
            scene.Game.Dialogue.Clear();
            scene.Past("ネイナはどこだ。", "Cadê a Neina?");
            var again = scene.Show("もう帰ったよ。");
            scene.WaitAnswer(2);
            scene.Look();
            Equal("Ela já foi.", again.Translation);
        });

        Test("legenda rapida: duas falas da mesma caixa voltam juntas, na mesma passada", () =>
        {
            var scene = new Scene(new RefinerLimits { Return = TimeSpan.Zero }, fast: true);
            TextBlock[] Box() => [Scene.Speech("灯台の明かりが消えた。", y: 300), Scene.Speech("船はもう出てしまった。", y: 390)];
            scene.Screen.AddRange(Box());
            for (int i = 1; i <= 2; i++) { scene.Look(); scene.WaitAnswer(i); }
            scene.Look();
            scene.Screen.Clear();
            scene.Look();
            Thread.Sleep(30);
            scene.Screen.AddRange(Box());
            Equal(2, scene.Look(), "a de baixo esperou outra passada");
            Asked(scene, 2, "pedidos");
        });

        Test("legenda rapida: o nome de quem fala lido com outra letra nao solta a legenda da IA", () =>
        {
            var scene = new Scene(fast: true);
            foreach (var name in new[] { "ミカ", "ミサ" }) scene.Game.SaveTerm(new Term(name, name == "ミカ" ? "Mika" : "Misa"));
            var block = scene.Show("灯台の明かりが消えた。", "ミカ");
            scene.WaitAnswer();
            scene.Look();
            scene.Translate(block, "O farol apagou.");
            foreach (var name in new[] { "ミサ", "ミカ", "ミサ" })
            {
                block.Speaker = name;
                Equal(0, scene.Look(), name);
                scene.Game.SaveTerm(new Term("ロア" + name, "Roa"));
                Equal("IA:灯台の明かりが消えた。", scene.Refiner.Kept(block), "um nome novo na lista, com " + name);
            }
            Asked(scene, 1, "pedidos");
            // Quem fala e uma mulher, e so agora se sabe: ai vale perguntar de novo.
            scene.Game.SaveTerm(new Term("リナ", "Rina", Gender.Feminine));
            block.Speaker = "リナ";
            scene.Look();
            Asked(scene, 2, "outro genero");
        });

        Test("legenda rapida: o mesmo texto em dois lugares: um pedido so e a mesma legenda", () =>
        {
            var scene = new Scene(fast: true);
            int n = 0;
            scene.Ai.Reply = r => $"IA{++n}";
            var twins = new[] { Scene.Speech("灯台の明かりが消えた。", y: 40), Scene.Speech("灯台の明かりが消えた。", y: 640) };
            scene.Screen.AddRange(twins);
            scene.Look();
            scene.WaitAnswer();
            Equal(2, scene.Look());
            foreach (var twin in twins) scene.Translate(twin, "O farol apagou.");
            Equal("IA1|IA1|1", $"{twins[0].Translation}|{twins[1].Translation}|{scene.Ai.Asked}");
        });

        Test("legenda rapida: o tradutor chegou primeiro mas a dele nao vale mais (era da reserva): a IA volta a ser perguntada", () =>
        {
            var scene = new Scene(fast: true);
            scene.Ai.DelayMs = 300;
            var block = scene.Show("灯台の明かりが消えた。");
            Asked(scene, 1, "pedido");
            scene.Translate(block, "Da reserva.");
            Assert(SpinWait.SpinUntil(() => scene.Ai.Canceled == 1, 3000), "cancelado");
            Equal("Da reserva.", scene.Show("灯台の明かりが消えた。", null, "Da reserva.").Translation, "enquanto vale");
            Asked(scene, 1, "enquanto vale");
            var again = scene.Show("灯台の明かりが消えた。");
            scene.WaitAnswer();
            scene.Look();
            Equal("IA:灯台の明かりが消えた。", again.Translation);
        });

        Test("legenda rapida: tradutor preso sem falhar: passado o tempo normal dele, as outras falas tambem saem", () =>
        {
            var scene = new Scene(new RefinerLimits { TranslatorLate = TimeSpan.FromMilliseconds(400) }, fast: true);
            for (int i = 0; i < 6; i++) scene.Screen.Add(Scene.Speech($"{(char)('あ' + i)}の部屋は静かだった。", y: 40 + i * 300));
            for (int i = 0; i < 15; i++) { scene.Look(); Thread.Sleep(10); }
            Equal(3, scene.Ai.Asked, "antes");
            for (int i = 0; i < 80 && scene.Ai.Asked < 6; i++) { scene.Look(); Thread.Sleep(20); }
            Equal(6, scene.Ai.Asked, "depois");
        });

        Test("legenda rapida: Traduzir de novo diz qual era a da IA, uma vez so", () =>
        {
            var scene = new Scene(fast: true);
            var block = scene.Show("灯台の明かりが消えた。");
            Equal(null, scene.Refiner.Drop("船はもう出てしまった。"), "legenda do tradutor");
            scene.WaitAnswer();
            scene.Look();
            scene.Screen.Clear();
            scene.Look();
            Equal("IA:灯台の明かりが消えた。|", scene.Refiner.Drop(block.Text) + "|" + scene.Refiner.Drop(block.Text), "do Historico, ja fora da tela");
            Equal(null, scene.Refiner.Kept(block));
        });

        Test("legenda rapida: a conversa nao recomeca quando uma legenda e posta de novo", () =>
        {
            var talk = new DialogueMemory();
            var shout = Scene.Speech("だれか助けてくれ。", y: 40);
            talk.Add(shout, "Socorro!", "jogo", 0);
            talk.Add(shout, "Socorro!", "jogo", 10);
            Equal(1, talk.Recent.Count);
            var moved = Scene.Speech(shout.Text, y: 640);
            talk.Moved(shout.Id, moved);
            talk.Add(moved, "Socorro!", "jogo", 20);
            Equal(1, talk.Recent.Count, "mudou de lugar");
        });

        Test("legenda rapida: a IA e o tradutor respondem juntos: aparece a do tradutor, e ela fica quando a fala muda de lugar ou volta", () =>
        {
            var scene = new Scene(fast: true);
            var block = scene.Show("灯台の明かりが消えた。", y: 300);
            scene.WaitAnswer();
            scene.Translate(block, "O farol apagou.");
            Equal("O farol apagou.", block.Translation);
            Equal("O farol apagou.", scene.Show(block.Text, null, "O farol apagou.", y: 210).Translation, "o registro rolou");
            scene.Screen.Clear();
            scene.Look();
            Equal("O farol apagou.", scene.Show(block.Text, null, "O farol apagou.", y: 210).Translation, "na volta");
            Equal(1, scene.Ai.Asked);
        });

        Test("legenda rapida: duas falas de texto igual nao trocam de legenda entre si quando o registro rola", () =>
        {
            string[] log = ["タロウはどこだ。", "もう帰ったよ。", "ネイナはどこだ。", "もう帰ったよ。", "今夜は星がきれいだね。"];
            var scene = new Scene(fast: true);
            scene.Ai.Reply = r => r.Text != log[1] ? "IA:" + r.Text : r.Previous[^1].Source == log[2] ? "Ela já foi." : "Ele já foi.";
            void Turn(int count, string why)
            {
                var page = log[..count].Select((t, i) => Scene.Speech(t, y: 500 + (i - count) * 60)).ToArray();
                scene.Screen.Clear();
                scene.Screen.AddRange(page);
                SpinWait.SpinUntil(() => { scene.Look(); Thread.Sleep(5); return page.All(b => b.Translation != null); }, 3000);
                if (count >= 4) Equal("Ele já foi.|Ela já foi.", $"{page[1].Translation}|{page[3].Translation}", why);
            }
            for (int count = 1; count <= 4; count++) Turn(count, "linha " + count);
            // Um menu por cima, e a pagina volta inteira.
            scene.Screen.Clear();
            scene.Look();
            Turn(4, "voltou");
            Turn(5, "rolou");
            Equal(5, scene.Ai.Asked, "pedidos");
        });

        Test("legenda rapida: o registro rola uma pagina e a fala seguinte, perto do lugar novo, ainda tem o contexto", () =>
        {
            var scene = new Scene(fast: true);
            scene.Show("ネイナはどこだ。", y: 600);
            scene.WaitAnswer();
            scene.Look();
            scene.Screen.Clear();
            scene.Screen.AddRange([Scene.Speech("ネイナはどこだ。", y: 300), Scene.Speech("もう帰ったよ。", y: 390)]);
            scene.Look();
            scene.WaitAnswer(2);
            Equal("ネイナはどこだ。", string.Join('|', scene.Ai.Requests[^1].Previous.Select(p => p.Source)));
        });

        Test("legenda rapida: com outra lingua de destino, a legenda da IA na lingua antiga nao volta", () =>
        {
            foreach (var target in new[] { "pt-BR", "es" })
            {
                var scene = new Scene(fast: true);
                var block = scene.Show("灯台の明かりが消えた。");
                scene.WaitAnswer();
                scene.Look();
                scene.Translate(block, null);
                scene.Refiner.Leave();
                scene.Refiner.Enter(target, _ => null, _ => true);
                bool same = target == "pt-BR";
                Equal(same ? "IA:灯台の明かりが消えた。" : null, scene.Refiner.Kept(Scene.Speech(block.Text), useless: true), target);
                Equal(same ? "IA:灯台の明かりが消えた。" : null, scene.Refiner.Drop(block.Text), "Traduzir de novo, " + target);
            }
        });

        Test("legenda rapida: quantos pedidos vao a IA em 20 falas seguidas e em 8 textos de menu", () =>
        {
            var bare = new[]
            {
                "もう時間がないから", "あいつなら先に行ったよ", "どこへ行くつもりなんだ", "ここは私に任せてくれ", "それは本当ですか", "橋がまた落ちたんだって", "今夜は冷えるね", "だれも鍵を持っていないよ", "船が出てしまったんだ", "明日の朝まで待とうと思って",
                "雨が降りそうだね", "窓を閉めてください", "誰かが来たみたいですよ", "声を出さないで", "灯りを消してくれ", "静かになったね", "行ってみようよ", "怖くなんかないよ", "手を離さないで", "着いたみたいだね",
            };
            var menu = new[] { "ゲームを終了しますか？", "味方全員の体力を回復する。", "毒を治す薬草。", "敵の動きを遅くする。", "音量を調整します", "設定を保存しました", "データを削除してもよろしいですか？", "攻撃力を上げる果実。" };
            int Asks(IEnumerable<string> texts, bool fast, int move = 0)
            {
                var scene = new Scene(fast: fast);
                int i = 0;
                foreach (var text in texts)
                {
                    var block = scene.Show(text, y: 40 + i++ % 2 * move);
                    Thread.Sleep(40);
                    scene.Look();
                    scene.Translate(block, "Legenda " + i, "ja");
                    Thread.Sleep(40);
                    scene.Look();
                }
                return scene.Ai.Asked;
            }
            string Both(IEnumerable<string> texts, int move = 0) => $"{Asks(texts, false, move)} e {Asks(texts, true, move)}";
            // Desligada e ligada. As tres descricoes que sobram no menu sao frases que nada distingue de uma fala.
            Equal("19 e 20 | 0 e 20 | 0 e 3", $"{Both(bare.Select(b => b + "。"))} | {Both(bare)} | {Both(menu, 500)}");
        });

        Test("legenda rapida: vem ligada com a IA deste computador e desligada com servidor proprio", () =>
        {
            var settings = new AppSettings();
            string Uses(ContextAiMode mode, bool? chosen) { (settings.ContextAi, settings.FastCaption) = (mode, chosen); return settings.Clone().UsesFastCaption ? "sim" : "nao"; }
            Equal("nao sim nao", string.Join(' ', new[] { ContextAiMode.Off, ContextAiMode.Local, ContextAiMode.Custom }.Select(m => Uses(m, null))), "sem a pessoa mexer");
            Equal("nao sim sim", string.Join(' ', new[] { ContextAiMode.Off, ContextAiMode.Local, ContextAiMode.Custom }.Select(m => Uses(m, true))), "ligada por ela");
            Equal("nao nao nao", string.Join(' ', new[] { ContextAiMode.Off, ContextAiMode.Local, ContextAiMode.Custom }.Select(m => Uses(m, false))), "desligada por ela");
            string Chosen(ContextAiMode mode, params bool[] clicks)
            {
                (settings.ContextAi, settings.FastCaption) = (mode, null);
                foreach (bool on in clicks) settings.UsesFastCaption = on;
                return string.Join(' ', new[] { ContextAiMode.Local, ContextAiMode.Custom }.Select(m => { settings.ContextAi = m; return settings.UsesFastCaption ? "sim" : "nao"; }));
            }
            Equal("nao nao", Chosen(ContextAiMode.Local, false), "desligada com a IA local");
            Equal("sim nao", Chosen(ContextAiMode.Local, false, true), "desligada e religada com a IA local, e depois um servidor proprio");
            Equal("sim sim", Chosen(ContextAiMode.Custom, true), "ligada com o servidor proprio");
            Equal("sim nao", Chosen(ContextAiMode.Custom, true, false), "ligada e desligada com o servidor proprio");
            using var run = new ControlRun(ContextAiMode.Off);
            Assert(!run.Ai.Refiner.Fast, "IA desligada");
            run.Change(s => s.ContextAi = ContextAiMode.Local);
            Assert(run.Ai.Refiner.Fast, "IA ligada");
            run.Change(s => s.FastCaption = false);
            Assert(!run.Ai.Refiner.Fast, "a chave desligada");
        });
    }
}
