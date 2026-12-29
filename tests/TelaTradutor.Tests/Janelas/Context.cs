using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Context.Ai;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>Nomes e contexto: a lista de nomes, as sugestoes, o jogo atual e a placa da IA, com uma IA de mentira.</summary>
internal static class ContextScenarios
{
    private sealed class Stage(Window window, ContextPage page, GameContext game, SettingsService settings, FakeAi ai)
    {
        public Window Window => window;
        public ContextPage Page => page;
        public GameContext Game => game;
        public SettingsService Settings => settings;
        public FakeAi Ai => ai;
        public T Get<T>(string name) => (T)page.FindName(name);
        public AiBlock Block => Get<AiBlock>("Ai");
        public T InBlock<T>(string name) => (T)Block.FindName(name);
        public IReadOnlyList<TermRow> Rows => Get<ItemsControl>("Terms").Items.Cast<TermRow>().ToList();
        public string Names => string.Join("|", Rows.Select(row => row.Source));
        public TermRow Row(string source) => Rows.Single(row => row.Source == source);
        /// <summary>O controle da linha com este nome de acessibilidade ou texto.</summary>
        public T In<T>(ContextRow row, Func<T, bool>? which = null) where T : FrameworkElement => Find<T>(page).First(e => ReferenceEquals(e.DataContext, row) && e.IsVisible && which?.Invoke(e) != false);
    }

    private static void With(Bench bench, Action<Stage> body, string? game = "Jogo de teste", AiView? view = null, Action<GameContext>? prepare = null, Action<AppSettings>? set = null)
    {
        var folder = Path.Combine(bench.Temp, "contexto-" + Guid.NewGuid());
        var settings = new SettingsService(Path.Combine(folder, "settings.json"));
        set?.Invoke(settings.Current);
        var ai = new FakeAi { View = view ?? new AiView(AiPhase.Off) };
        var session = new SessionController(Dispatcher.CurrentDispatcher, settings, bench.Diagnostics, (_, _) => throw new InvalidOperationException("nada liga aqui"), ai);
        if (game != null) session.Game.Open(game);
        prepare?.Invoke(session.Game);
        var page = new ContextPage(settings, session);
        var window = Host(page);
        window.Show();
        page.Enter();
        Pump(120);
        try { body(new Stage(window, page, session.Game, settings, ai)); }
        finally
        {
            window.Close();
            _ = session.DisposeAsync();
        }
        bench.NoErrors();
    }

    private static void Names(GameContext game, params (string Source, string Target)[] names)
    {
        foreach (var (source, target) in names) game.SaveTerm(new Term(source, target));
    }

    private static void Suggest(GameContext game, string word, string answer, int times)
    {
        for (int i = 0; i < times; i++) game.Observe($"{word}さん、{i}番の部屋へ行ってください。", speaker: false);
        game.Answer(word, answer);
    }

    private static bool Seen(UIElement element) => element.Visibility == Visibility.Visible;

    public static void Run(Bench bench)
    {
        Test("contexto: adicionar um nome, o repetido avisa e o novo aparece em cima", () => With(bench, s =>
        {
            var (source, target, add) = (s.Get<TextBox>("NewSource"), s.Get<TextBox>("NewTarget"), s.Get<Button>("Add"));
            Assert(!Seen(s.Get<UIElement>("TermsBlock")), "sem nomes a tabela nao aparece");
            source.Text = "アリア";
            Assert(!add.IsEnabled, "falta a traducao");
            target.Text = "Ária";
            Assert(add.IsEnabled, "com os dois textos da para adicionar");
            s.Get<Segmented>("NewWho").Selected = 2;
            Press(target, Key.Enter);
            Pump(60);
            Equal(new Term("アリア", "Ária", Gender.Feminine), s.Game.Terms.Single(), "Enter guarda no perfil do jogo");
            Equal("||0", $"{source.Text}|{target.Text}|{s.Get<Segmented>("NewWho").Selected}", "a linha de adicionar fica limpa");
            (source.Text, target.Text) = ("ハルキ", "Haruki");
            Click(add);
            Pump(60);
            Equal("ハルキ|アリア", s.Names, "o mais novo em cima");
            source.Text = " アリア ";
            target.Text = "Aria";
            Assert(!add.IsEnabled && Seen(s.Get<UIElement>("NewProblem")), "repetido: avisa e nao adiciona");
            Equal("Este nome já está na lista.", s.Get<TextBlock>("NewProblemText").Text);
            Press(target, Key.Enter);
            Equal("Ária", s.Game.Terms.Single(t => t.Source == "アリア").Target, "o Enter tambem nao passa por cima do que existe");
            source.Text = "シオン";
            Assert(add.IsEnabled && !Seen(s.Get<UIElement>("NewProblem")), "outro nome: o aviso some");
        }));

        Test("contexto: editar na linha, desistir, guardar ao sair, e o que nao pode ser guardado diz por que", () => With(bench, s =>
        {
            var row = s.Row("ヒカリ");
            Click(s.In<Button>(row, b => b.Tag as string == "source"));
            Pump(60);
            Equal(RowState.Editing, row.State);
            var fields = Find<TextBox>(s.Page).Where(f => ReferenceEquals(f.DataContext, row)).ToList();
            Equal(2, fields.Count, "os dois textos viram campos");
            fields[1].Text = "Luz";
            Press(fields[1], Key.Escape);
            Pump(60);
            Equal("Shown Hikari", $"{row.State} {s.Row("ヒカリ").Target}", "Esc desiste");

            Click(s.In<Button>(row, b => b.Tag as string == "source"));
            Pump(60);
            fields = Find<TextBox>(s.Page).Where(f => ReferenceEquals(f.DataContext, row)).ToList();
            fields[1].Text = "Hikari-chan";
            s.In<CheckBox>(row).IsChecked = true;
            s.Get<TextBox>("NewSource").Focus();
            Pump(80);
            Equal(RowState.Shown, row.State, "sair da linha fecha");
            Equal(new Term("ヒカリ", "Hikari-chan") { CommonWord = true }, s.Game.Terms.Single(t => t.Source == "ヒカリ"), "sair guarda, com a palavra comum");

            Click(s.In<Button>(row, b => b.Tag as string == "source"));
            Pump(60);
            fields = Find<TextBox>(s.Page).Where(f => ReferenceEquals(f.DataContext, row)).ToList();
            fields[1].Text = "";
            Press(fields[1], Key.Enter);
            Pump(60);
            Equal(RowState.Editing, row.State, "sem traducao a linha continua aberta");
            Assert(row.Problem is { Length: > 0 }, "e diz por que");
            Equal("Hikari-chan", s.Game.Terms.Single(t => t.Source == "ヒカリ").Target, "o guardado nao mudou");
            // Escolher ele ou ela vale na hora, mesmo fora da edicao.
            Press(fields[1], Key.Escape);
            Pump(60);
            Find<RadioButton>(s.In<Segmented>(row)).ElementAt(2).IsChecked = true;
            Pump(40);
            Equal(Gender.Feminine, s.Game.Terms.Single(t => t.Source == "ヒカリ").Gender, "quem e");
        }, prepare: g => Names(g, ("王都", "Capital Real"), ("ヒカリ", "Hikari"))));

        Test("contexto: remover da para desfazer por um tempo e depois some", () => With(bench, s =>
        {
            s.Page.UndoTime = TimeSpan.FromMilliseconds(400);
            var row = s.Row("王都");
            Click(s.In<Button>(row, b => b.ToolTip as string == "Remover"));
            Pump(60);
            Equal("レン", string.Join("|", s.Game.Terms.Select(t => t.Source)), "sai do perfil na hora");
            Equal("レン|王都", s.Names, "a linha continua no lugar");
            Click(s.In<Button>(row, b => b.Content as string == "Desfazer"));
            Pump(60);
            Equal(RowState.Shown, row.State);
            Assert(s.Game.Terms.Any(t => t is { Source: "王都", Target: "Capital Real" }), "desfeito");
            Pump(500);
            Equal("レン|王都", s.Names, "o prazo do primeiro clique nao leva o nome de volta");
            Click(s.In<Button>(row, b => b.ToolTip as string == "Remover"));
            Pump(600);
            Equal("レン", s.Names, "passou o tempo, a linha some");
        }, prepare: g => Names(g, ("王都", "Capital Real"), ("レン", "Ren"))));

        Test("contexto: sugestoes: guardar, corrigir antes de guardar e dispensar", () => With(bench, s =>
        {
            List<SuggestionRow> All() => s.Get<ItemsControl>("Suggestions").Items.Cast<SuggestionRow>().ToList();
            SuggestionRow Of(string source) => All().Single(r => r.Source == source);
            Assert(Seen(s.Get<UIElement>("SuggestionsBlock")), "com sugestoes o grupo aparece");
            Equal(3, All().Count);
            var row = Of("ユウタ");
            Equal("Yuta 7", $"{row.Text} {row.Times}");
            Click(s.In<Button>(row, b => b.Content as string == "Guardar"));
            Pump(60);
            Equal("ユウタ Yuta", $"{s.Game.Terms.Single().Source} {s.Game.Terms.Single().Target}", "guardada como nome");
            Equal("ユウタ", s.Names, "aparece na tabela de cima");

            row = Of("ミレラ");
            Click(s.In<Button>(row, b => b.Cursor == Cursors.IBeam));
            Pump(60);
            var field = s.In<TextBox>(row);
            // A lista muda sozinha enquanto o jogo fala: a correcao aberta nao se perde.
            field.Text = "Mirela";
            Suggest(s.Game, "ミレラ", "Mirella", 1);
            Pump(60);
            Equal(RowState.Editing, row.State);
            Press(field, Key.Enter);
            Pump(60);
            Equal("Mirela", s.Game.Terms.Single(t => t.Source == "ミレラ").Target, "corrigida antes de guardar");

            Click(s.In<Button>(Of("サクラバ"), b => b.ToolTip as string == "Dispensar"));
            Pump(60);
            Equal(0, s.Game.Suggestions.Count);
            Assert(!Seen(s.Get<UIElement>("SuggestionsBlock")), "sem sugestoes o grupo some");
            Equal(2, s.Game.Terms.Count, "dispensar nao guarda");
        }, prepare: g => { Suggest(g, "ユウタ", "Yuta", 7); Suggest(g, "ミレラ", "Mirella", 5); Suggest(g, "サクラバ", "Sakuraba", 4); }));

        Test("contexto: sobre o jogo e quem fala sem nome ficam no perfil; trocar de jogo troca a pagina inteira", () => With(bench, s =>
        {
            var note = s.Get<TextBox>("Note");
            note.Text = "  RPG de fantasia ";
            Leave(note);
            Equal("RPG de fantasia", s.Ai.GameNote, "sair do campo guarda");
            s.Ai.Problem = "Use até 300 letras.";
            note.Text = "outra";
            Press(note, Key.Enter);
            Assert(Seen(s.Get<UIElement>("NoteProblem")), "o motivo de nao guardar aparece");
            Equal("outra", note.Text, "e o que a pessoa escreveu fica");
            Press(note, Key.Escape);
            Equal("RPG de fantasia", note.Text, "Esc volta ao guardado");
            Assert(!Seen(s.Get<UIElement>("NoteProblem")), "o motivo some");

            Find<RadioButton>(s.Get<Segmented>("Nameless")).ElementAt(2).IsChecked = true;
            Equal(Gender.Feminine, s.Game.DefaultSpeaker, "quem fala sem nome");

            s.Get<TextBox>("NewSource").Text = "meio escrito";
            s.Game.Open("Outro jogo");
            s.Game.SaveTerm(new Term("竜", "Dragão"));
            s.Page.Enter();
            Pump(60);
            Equal("竜", s.Names, "os nomes sao os do outro jogo");
            Equal("", s.Get<TextBox>("NewSource").Text, "nada do jogo anterior sobra");
            Equal(0, s.Get<Segmented>("Nameless").Selected);
            var games = s.Get<ComboBox>("Games");
            Assert(Seen(games), "com dois perfis o nome do jogo vira a lista");
            games.SelectedItem = games.Items.Cast<object>().Single(g => g.ToString() == "Jogo de teste");
            Pump(60);
            Equal("Jogo de teste", s.Game.Current?.Name, "a troca manual abre o outro perfil");
            Equal("王都", s.Names);
            Equal(2, s.Get<Segmented>("Nameless").Selected, "quem fala sem nome volta com o perfil");
        }, prepare: g => Names(g, ("王都", "Capital Real"))));

        Test("contexto: sem jogo, explica e leva a Traduzir; com a janela escolhida la, o perfil dela abre", () => With(bench, s =>
        {
            Assert(Seen(s.Get<UIElement>("NoGame")) && !Seen(s.Get<UIElement>("Names")) && !Seen(s.Get<UIElement>("GameBlock")), "sem jogo so a explicacao");
            Assert(!Seen(s.Get<UIElement>("Saved")), "sem perfis guardados nao ha lista");
            ShellPage? asked = null;
            s.Page.NavigateRequested += p => asked = p;
            Click(Find<Button>(s.Page).Single(b => b.Content as string == "Ir para Traduzir"));
            Equal(ShellPage.Translate, asked);
            (s.Settings.Current.CaptureMode, s.Settings.Current.WindowProcess) = (TelaTradutor.Core.CaptureMode.Window, "jogo");
            s.Page.Enter();
            Pump(60);
            Assert(s.Game.Current != null && Seen(s.Get<UIElement>("Names")), "a janela escolhida em Traduzir abre o perfil");
            s.Game.Open("Outro jogo");
            s.Page.Enter();
            Pump(40);
            Equal("Outro jogo", s.Game.Current?.Name, "voltar a pagina nao desfaz a troca manual");
        }, game: null));

        Test("contexto: a chave grava na hora e a explicacao some quando a IA esta pronta", () => With(bench, s =>
        {
            var (key, about) = (s.Get<CheckBox>("UseContext"), s.Get<UIElement>("About"));
            int saved = 0;
            s.Settings.Saved += () => saved++;
            Assert(key.IsChecked == false && Seen(about) && !Seen(s.Block), "desligada: so a explicacao");
            key.IsChecked = true;
            Click(key);
            Equal("Local 1", $"{s.Settings.Current.ContextAi} {saved}", "ligar grava");
            s.Ai.View = new AiView(AiPhase.NotInstalled);
            Assert(Seen(about) && Seen(s.Block) && s.Page.Lit, "falta instalar: a placa acende");
            s.Ai.View = new AiView(AiPhase.Ready);
            Assert(!Seen(about) && key.ToolTip is string && !s.Page.Lit, "pronta: a explicacao vira a dica");
            s.Settings.Current.ContextAiBaseUrl = "http://127.0.0.1:8080";
            key.IsChecked = false;
            Click(key);
            Equal(ContextAiMode.Off, s.Settings.Current.ContextAi);
            key.IsChecked = true;
            Click(key);
            Equal(ContextAiMode.Custom, s.Settings.Current.ContextAi, "com endereco guardado, liga o servidor proprio");
        }));

        Test("contexto: com a IA de verdade, ligar a chave mostra que falta instalar, numa pasta que nao e a da pessoa", () =>
        {
            var folder = Path.Combine(bench.Temp, "contexto-real");
            var settings = new SettingsService(Path.Combine(folder, "settings.json"));
            Equal(folder, settings.LocalFolder, "os arquivos da IA ficam ao lado das preferencias de teste");
            var session = new SessionController(Dispatcher.CurrentDispatcher, settings, bench.Diagnostics, (_, _) => throw new InvalidOperationException("nada liga aqui"));
            session.Game.Open("Jogo de teste");
            var page = new ContextPage(settings, session);
            var window = Host(page);
            window.Show();
            Pump(80);
            var (key, block, note) = ((CheckBox)page.FindName("UseContext"), (AiBlock)page.FindName("Ai"), (TextBox)page.FindName("Note"));
            Assert(Seen(block) && !page.Lit, "desligada: o convite de instalar, apagado");
            key.IsChecked = true;
            Click(key);
            Pump(80);
            Equal(AiPhase.NotInstalled, session.Ai.View.Phase);
            Assert(Seen(block) && page.Lit, "falta instalar");
            note.Text = "RPG de fantasia";
            Leave(note);
            Equal("RPG de fantasia", session.Game.Note, "sobre o jogo fica no perfil");
            key.IsChecked = false;
            Click(key);
            Pump(80);
            Assert(Seen(block) && !page.Lit, "desligada de novo");
            window.Close();
            _ = session.DisposeAsync();
            bench.NoErrors();
        });

        Test("contexto: a placa da IA em cada estado: o que diz, o que oferece e quando acende", () => With(bench, s =>
        {
            const long total = 1_379_632_072;
            var (act, link, main) = (s.InBlock<Button>("Act"), s.InBlock<Button>("Link"), s.InBlock<TextBlock>("Main"));
            string Now(AiView view)
            {
                s.Ai.View = view;
                return $"{main.Text} [{(Seen(act) ? act.Content : "")}] [{(Seen(link) ? link.Content : "")}] {(s.Page.Lit ? "aceso" : "apagado")}";
            }
            Equal("Precisa da IA de tradução: 1,4 GB, gratuita, roda no seu computador. [Baixar e instalar] [Já tenho os arquivos] aceso", Now(new(AiPhase.NotInstalled)));
            Equal("412 MB de 1,38 GB [Cancelar] [] aceso", Now(new(AiPhase.Downloading, null, 412_000_000, total)));
            Equal("Conferindo os arquivos… [] [] aceso", Now(new(AiPhase.Verifying)));
            Equal("O arquivo veio diferente do original e foi apagado. [Baixar de novo] [] aceso", Now(new(AiPhase.Damaged)));
            Equal("IA pronta [Testar] [Remover] apagado", Now(new(AiPhase.Idle)));
            Equal("Carregando a IA… [] [] aceso", Now(new(AiPhase.Loading)));
            Equal("IA pronta [Testar] [Remover] apagado", Now(new(AiPhase.Ready, TypicalMs: 412)));
            Equal("placa de vídeo · 0,4 s por fala", s.InBlock<TextBlock>("Beside").Text);
            Equal("Sem memória de vídeo livre agora. As legendas continuam normais. [] [Remover] apagado", Now(new(AiPhase.WaitingMemory)));
            Equal("A placa de vídeo está ocupada agora. As legendas continuam normais. [] [Remover] apagado", Now(new(AiPhase.Busy)));
            Equal("Esta função ainda não vale para este par de idiomas. [] [Remover] apagado", Now(new(AiPhase.PairUnsupported)));
            Equal("A IA parou de responder. As legendas continuam normais. [Tentar de novo] [Remover] aceso", Now(new(AiPhase.Failed)));
            Equal("Falta o Visual C++. [Tentar de novo] [Remover] aceso", Now(new(AiPhase.Failed, "Falta o Visual C++.")), "o motivo do miolo vale mais que a frase geral");
            Equal("IA pronta [Testar] [] apagado", Now(new(AiPhase.Ready, Custom: true)), "do servidor proprio nao ha o que apagar");
            Equal("Esta função ainda não vale para este par de idiomas. [] [] apagado", Now(new(AiPhase.PairUnsupported, DoneBytes: 0, TotalBytes: total)), "nada instalado: nada a remover");
            Equal("IA instalada [] [Remover] apagado", Now(new(AiPhase.Off, DoneBytes: total, TotalBytes: total)), "desligada e instalada: da para tirar do disco");

            string Notice() => Seen(s.InBlock<UIElement>("Fault")) ? s.InBlock<TextBlock>("FaultText").Text : "";
            Equal("Precisa da IA de tradução: 1,4 GB, gratuita, roda no seu computador. [Baixar e instalar] [Já tenho os arquivos] aceso", Now(new(AiPhase.NotInstalled, "A ligação caiu.")));
            Equal("A ligação caiu.", Notice(), "por que a instalacao parou");
            Equal("O teste não deu certo [Testar] [Remover] apagado", Now(new(AiPhase.Idle, "A IA não conseguiu usar a placa de vídeo.")));
            Equal("A IA não conseguiu usar a placa de vídeo.|Problem", $"{Notice()}|{s.InBlock<StateMark>("Mark").Kind}", "um teste que falhou nunca parece pronto");
            Equal("IA pronta [Testar] [Remover] apagado", Now(new(AiPhase.Idle, AiControl.Resting)));
            Equal($"{AiControl.Resting}|", $"{s.InBlock<TextBlock>("Beside").Text}|{Notice()}", "descansar nao e problema");
            s.Ai.View = new(AiPhase.Off);
            Assert(!Seen(s.Block) && !s.Page.Lit, "desligada a placa some");
        }, set: a => a.UseContextAi(true)));

        Test("contexto: a legenda rapida aparece so com a IA ligada, vem ligada e grava na hora", () => With(bench, s =>
        {
            var (key, fast, block) = (s.Get<CheckBox>("UseContext"), s.Get<CheckBox>("Fast"), s.Get<UIElement>("FastBlock"));
            Assert(!Seen(block), "com a IA desligada");
            key.IsChecked = true;
            Click(key);
            Assert(Seen(block) && fast.IsChecked == true, "com a IA ligada");
            fast.IsChecked = false;
            Click(fast);
            Assert(s.Settings.Current.FastCaption == false && new SettingsService(Path.Combine(s.Settings.Folder, "settings.json")).Current.FastCaption == false, "gravada");
            s.Ai.View = new AiView(AiPhase.Ready);
            Assert(fast.IsChecked == false, "continua desligada");
            // Religada, volta a ser a de quem nao mexeu: um servidor proprio indicado depois nao recebe falas a mais.
            fast.IsChecked = true;
            Click(fast);
            Assert(s.Settings.Current.FastCaption == null && fast.IsChecked == true, "religada");
            var hint = s.Get<TextBlock>("FastText");
            Assert(hint.Text.Contains("placa de vídeo"), "IA local: " + hint.Text);
            s.Settings.Current.ContextAiBaseUrl = "https://exemplo.test/v1";
            s.Ai.View = new AiView(AiPhase.Ready);
            Assert(hint.Text.Contains("seu servidor"), "servidor proprio: " + hint.Text);
            // Sem a pessoa ter escolhido, o servidor proprio nao recebe falas a mais.
            (s.Settings.Current.FastCaption, s.Settings.Current.ContextAi) = (null, ContextAiMode.Custom);
            s.Ai.View = new AiView(AiPhase.Ready);
            Assert(fast.IsChecked == false, "servidor proprio comeca desligada");
        }));

        Test("contexto: a placa da IA pede uma coisa por vez: instalar, trazer, cancelar, testar, remover", () => With(bench, s =>
        {
            string Asked() { var all = string.Join("|", s.Ai.Asked); s.Ai.Asked.Clear(); return all; }
            var (act, link, notice) = (s.InBlock<Button>("Act"), s.InBlock<Button>("Link"), s.InBlock<UIElement>("Fault"));
            s.Block.SettleTime = TimeSpan.Zero;
            s.Block.PickFolder = () => null;
            Click(link);
            Equal("", Asked(), "desistir da pasta nao pede nada");
            s.Block.PickFolder = () => "D:/ia";
            s.Ai.Problem = "Não achei o modelo nessa pasta.";
            Click(link);
            Pump(40);
            Equal("importar D:/ia", Asked());
            Assert(Seen(notice), "o motivo aparece embaixo");
            var download = new TaskCompletionSource();
            s.Ai.Install = download.Task;
            Click(act);
            Assert(!Seen(notice), "tentar outra coisa tira o aviso");
            Click(act);
            Equal("instalar", Asked(), "um pedido por vez");
            s.Ai.View = new AiView(AiPhase.Downloading);
            Assert(act.IsEnabled, "o Cancelar vale durante o download");
            Click(act);
            Equal("cancelar", Asked());
            download.SetResult();
            Pump(60);

            s.Ai.View = new AiView(AiPhase.Ready);
            s.Ai.Sample = new AiSample("アリア", "疲れた。", "Estou cansado.", "Estou cansada.", 400);
            Click(act);
            Pump(40);
            Equal("testar", Asked());
            Assert(Seen(s.InBlock<UIElement>("Proof")), "antes e depois");
            Equal("アリア", s.InBlock<TextBlock>("ProofWho").Text, "quem fala");
            Equal("Antes: Estou cansado. Depois: Estou cansada.|Polite", $"{AutomationProperties.GetName(s.InBlock<TextBlock>("ProofAfter"))}|{AutomationProperties.GetLiveSetting(s.InBlock<TextBlock>("ProofAfter"))}", "o leitor de tela ouve os dois");
            Equal("Estou cansado.|Estou cansada.", s.InBlock<TextBlock>("ProofBefore").Text + "|" + s.InBlock<TextBlock>("ProofAfter").Text);
            s.Ai.Sample = null;
            Click(act);
            Pump(40);
            Assert(!Seen(s.InBlock<UIElement>("Proof")) && Seen(notice), "sem resposta: diz, e a prova antiga sai");
            Asked();

            Click(link);
            Equal("", Asked(), "remover pergunta antes");
            Assert(Seen(s.InBlock<UIElement>("Confirm")), "a pergunta");
            Press(s.InBlock<Button>("Keep"), Key.Escape);
            Assert(!Seen(s.InBlock<UIElement>("Confirm")), "Esc mantem");
            Click(link);
            Click(s.InBlock<Button>("Keep"));
            Equal("", Asked(), "manter nao pede nada");
            s.Ai.Problem = null;
            Click(link);
            Click(Find<Button>(s.Block).Single(b => b.Content as string == "Apagar"));
            Equal("remover", Asked());
        }, view: new AiView(AiPhase.NotInstalled), set: a => a.UseContextAi(true)));

        Test("contexto: clique duplo na placa da IA nao desfaz o que comecou nem apaga sem perguntar", () => With(bench, s =>
        {
            string Asked() { var all = string.Join("|", s.Ai.Asked); s.Ai.Asked.Clear(); return all; }
            var (act, link, erase) = (s.InBlock<Button>("Act"), s.InBlock<Button>("Link"), Find<Button>(s.Block).Single(b => b.Content as string == "Apagar"));
            s.Ai.Install = new TaskCompletionSource().Task;
            Click(act);
            s.Ai.View = new AiView(AiPhase.Downloading);
            Equal("Cancelar", act.Content);
            Click(act);
            Equal("instalar", Asked(), "o segundo clique era do botao anterior");
            s.Block.SettleTime = TimeSpan.Zero;
            Click(act);
            Equal("cancelar", Asked(), "passado o instante, cancela");

            // Com muita coisa ja baixada, pergunta.
            s.Ai.View = new AiView(AiPhase.Downloading, DoneBytes: 900_000_000, TotalBytes: 1_379_632_072);
            Click(act);
            Equal("|Cancelar e apagar o que já veio (900 MB)?", $"{Asked()}|{s.InBlock<TextBlock>("Main").Text}");
            s.Ai.View = new AiView(AiPhase.Downloading, DoneBytes: 950_000_000, TotalBytes: 1_379_632_072);
            Assert(Seen(s.InBlock<UIElement>("Confirm")), "o andamento nao leva a pergunta embora");
            Click(s.InBlock<Button>("Keep"));
            Equal("|950 MB de 1,38 GB", $"{Asked()}|{s.InBlock<TextBlock>("Main").Text}", "continuar");
            Click(act);
            Click(erase);
            Equal("cancelar", Asked());
            s.Ai.View = new AiView(AiPhase.Downloading, "Copiando os arquivos.", 900_000_000, 1_379_632_072);
            Click(act);
            Equal("cancelar", Asked(), "copiando de uma pasta nada se perde: nao pergunta");
        }, view: new AiView(AiPhase.NotInstalled), set: a => a.UseContextAi(true)));

        Test("contexto: clique duplo em Remover nao cai em Apagar, e o foco do teclado volta para a placa", () => With(bench, s =>
        {
            var (act, link) = (s.InBlock<Button>("Act"), s.InBlock<Button>("Link"));
            var erase = Find<Button>(s.Block).Single(b => b.Content as string == "Apagar");
            Click(link);
            Click(erase);
            Equal(0, s.Ai.Asked.Count, "Remover duas vezes so pergunta");
            s.Block.SettleTime = TimeSpan.Zero;
            Click(s.InBlock<Button>("Keep"));

            var working = new TaskCompletionSource();
            (s.Ai.Working, s.Ai.Sample) = (working.Task, new AiSample("アリア", "疲れた。", "Estou cansado.", "Estou cansada.", 400));
            act.Focus();
            Click(act);
            Pump(60);
            Assert(!act.IsEnabled && !s.Block.IsKeyboardFocusWithin, "durante o teste o botao se apaga");
            working.SetResult();
            Pump(60);
            Equal(act, Keyboard.FocusedElement, "depois do teste");

            // Quem foi para outro lugar no meio fica la.
            s.Ai.Working = (working = new()).Task;
            Click(act);
            Pump(40);
            s.Get<TextBox>("NewSource").Focus();
            working.SetResult();
            Pump(60);
            Equal(s.Get<TextBox>("NewSource"), Keyboard.FocusedElement, "o foco de quem saiu nao volta");

            s.Ai.Working = (working = new()).Task;
            link.Focus();
            Click(link);
            Equal(s.InBlock<Button>("Keep"), Keyboard.FocusedElement, "a pergunta comeca no que nao apaga");
            erase.Focus();
            Click(erase);
            Pump(60);
            s.Ai.View = new AiView(AiPhase.NotInstalled);
            working.SetResult();
            Pump(60);
            Equal("Baixar e instalar", (Keyboard.FocusedElement as Button)?.Content, "depois de apagar");
        }, view: new AiView(AiPhase.Ready), set: a => a.UseContextAi(true)));

        Test("contexto: servidor proprio com algo faltando leva a Ajustes; recusado, tenta de novo", () => With(bench, s =>
        {
            ShellPage? asked = null;
            s.Page.NavigateRequested += p => asked = p;
            var (act, link) = (s.InBlock<Button>("Act"), s.InBlock<Button>("Link"));
            Equal("Ir para Ajustes", act.Content);
            Assert(!Seen(link) && s.Page.Lit, "um botao so");
            Click(act);
            Equal(ShellPage.Settings, asked);
            (s.Settings.Current.ContextAiModelName, s.Settings.Current.OnlineConsent) = ("modelo", true);
            s.Ai.View = new AiView(AiPhase.Failed, "O servidor não aceitou a chave.", Custom: true);
            Equal("Tentar de novo|Ir para Ajustes", $"{act.Content}|{link.Content}", "configurado e recusado");
        }, view: new AiView(AiPhase.Failed, AiAddress.NoModel, Custom: true), set: a => { a.ContextAiBaseUrl = "http://127.0.0.1:8080"; a.UseContextAi(true); }));

        Test("contexto: perfil que nao grava: a mudanca vale, os campos seguem e o aviso fica no topo ate gravar", () => With(bench, s =>
        {
            var (line, repeated) = (s.Get<FrameworkElement>("DiskProblem"), s.Get<UIElement>("NewProblem"));
            var folder = Path.Combine(s.Settings.Folder, "perfis");
            void Block() { if (Directory.Exists(folder)) Directory.Delete(folder, true); File.WriteAllText(folder, ""); }
            void Free() => File.Delete(folder);
            string Told(string what)
            {
                Pump(80);
                Assert(Seen(line) && s.Get<TextBlock>("DiskProblemText").Text.StartsWith("Não foi possível guardar"), what + ": sem aviso");
                Assert(!Seen(repeated), what + ": outro aviso no lugar: " + s.Get<TextBlock>("NewProblemText").Text);
                return s.Names;
            }
            Assert(!Seen(line), "ainda nada");
            Block();
            (s.Get<TextBox>("NewSource").Text, s.Get<TextBox>("NewTarget").Text) = ("アリア", "Ária");
            Click(s.Get<Button>("Add"));
            Equal("アリア|王都", Told("adicionar"));
            Equal("", s.Get<TextBox>("NewSource").Text, "o nome entrou: o campo fica livre");
            var row = s.Row("王都");
            Click(s.In<Button>(row, b => b.ToolTip as string == "Remover"));
            Told("remover");
            Click(s.In<Button>(row, b => b.Content as string == "Desfazer"));
            Told("desfazer");
            Assert(row is { State: RowState.Shown, Problem: null }, "a linha esta inteira");
            SuggestionRow Of(string source) => s.Get<ItemsControl>("Suggestions").Items.Cast<SuggestionRow>().Single(r => r.Source == source);
            Click(s.In<Button>(Of("ユウタ"), b => b.Content as string == "Guardar"));
            Told("guardar a sugestao");
            Click(s.In<Button>(Of("ミレラ"), b => b.ToolTip as string == "Dispensar"));
            Told("dispensar");
            Free();
            Find<RadioButton>(s.Get<Segmented>("Nameless")).ElementAt(1).IsChecked = true;
            Pump(80);
            Assert(!Seen(line), "gravou: o aviso some");
            Equal("王都|アリア|ユウタ", string.Join("|", new ProfileStore(folder).Load("jogo de teste", "", out _, out _).Terms.Select(t => t.Source).OrderBy(t => t is "王都" ? 0 : t is "アリア" ? 1 : 2)), "e leva tudo o que faltava");
        }, prepare: g => { Names(g, ("王都", "Capital Real")); Suggest(g, "ユウタ", "Yuta", 7); Suggest(g, "ミレラ", "Mirella", 5); }));

        Test("contexto: perfil preso por outro programa: o topo diz, nada entra e o que foi escrito fica ate a lista abrir", () => With(bench, s =>
        {
            var folder = Path.Combine(s.Settings.Folder, "perfis");
            var before = new GameContext(new ProfileStore(folder));
            before.Open("preso");
            Names(before, ("王都", "Capital Real"));
            var (top, told, source) = (s.Get<UIElement>("DiskProblem"), s.Get<UIElement>("NewProblem"), s.Get<TextBox>("NewSource"));
            using (File.Open(Path.Combine(folder, "preso.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                s.Game.Open("preso");
                Pump(80);
                var why = s.Get<TextBlock>("DiskProblemText").Text;
                Assert(Seen(top) && why.StartsWith("Não foi possível abrir") && !why.Contains(folder), why);
                (source.Text, s.Get<TextBox>("NewTarget").Text) = ("アリア", "Ária");
                Click(s.Get<Button>("Add"));
                Pump(80);
                Assert(Seen(told) && source.Text == "アリア", "recusado: diz ali mesmo e nao apaga o que a pessoa escreveu");
            }
            Click(s.Get<Button>("Add"));
            Pump(80);
            Assert(!Seen(top) && !Seen(told) && source.Text == "", "a lista abriu");
            Equal("アリア|王都", s.Names, "com o que ja havia nela");
        }));

        Test("sessao: apagar as traducoes guardadas mexe so na pasta das preferencias", () =>
        {
            var folder = Path.Combine(bench.Temp, "guardadas-" + Guid.NewGuid());
            var session = new SessionController(Dispatcher.CurrentDispatcher, new SettingsService(Path.Combine(folder, "settings.json")), bench.Diagnostics, (_, _) => throw new InvalidOperationException("nada liga aqui"));
            var file = Path.Combine(folder, TranslationMemory.FileName);
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, "");
            session.Forget();
            Assert(!File.Exists(file), "a pasta usada nao e a das preferencias");
            _ = session.DisposeAsync();
        });

        Test("contexto: o motivo de um nome recusado fica ate a pessoa mexer no texto, e o leitor de tela o ouve", () => With(bench, s =>
        {
            var (source, line) = (s.Get<TextBox>("NewSource"), s.Get<UIElement>("NewProblem"));
            (source.Text, s.Get<TextBox>("NewTarget").Text) = ("あ", "A");
            Click(s.Get<Button>("Add"));
            Assert(Seen(line), "uma letra so");
            Suggest(s.Game, "ユウタ", "Yuta", 5);
            Pump(80);
            Assert(Seen(line), "o jogo falando nao leva o aviso");
            source.Text = "あい";
            Assert(!Seen(line), "mexeu: some");

            var row = s.Row("王都");
            Click(s.In<Button>(row, b => b.Tag as string == "source"));
            Pump(60);
            var field = Find<TextBox>(s.Page).Last(f => ReferenceEquals(f.DataContext, row));
            field.Text = "";
            Press(field, Key.Enter);
            Pump(40);
            var told = Find<TextBlock>(s.Page).Single(t => t.IsVisible && t.Text == "Escreva como o nome deve ficar na tradução.");
            Equal($"Polite|{told.Text}", $"{AutomationProperties.GetLiveSetting(told)}|{AutomationProperties.GetHelpText(field)}", "dito, e na ajuda do campo");
        }, prepare: g => Names(g, ("王都", "Capital Real"))));

        Test("contexto: remover, desfazer e remover de novo da o prazo inteiro outra vez", () => With(bench, s =>
        {
            s.Page.UndoTime = TimeSpan.FromMilliseconds(1000);
            var row = s.Row("王都");
            Click(s.In<Button>(row, b => b.ToolTip as string == "Remover"));
            Pump(300);
            Click(s.In<Button>(row, b => b.Content as string == "Desfazer"));
            Pump(300);
            Click(s.In<Button>(row, b => b.ToolTip as string == "Remover"));
            var clock = Stopwatch.StartNew();
            while (s.Names == "王都" && clock.ElapsedMilliseconds < 5000) Pump(20);
            Assert(clock.ElapsedMilliseconds >= 950, $"sumiu em {clock.ElapsedMilliseconds} ms");
        }, prepare: g => Names(g, ("王都", "Capital Real"))));

        Test("contexto: com o foco nas sugestoes nada muda de lugar; ao sair, a ordem se acerta", () => With(bench, s =>
        {
            string Order() => string.Join("|", s.Get<ItemsControl>("Suggestions").Items.Cast<SuggestionRow>().Select(r => r.Source + r.Times));
            Equal("ユウタ7|ミレラ5", Order());
            var keep = s.In<Button>(s.Get<ItemsControl>("Suggestions").Items.Cast<SuggestionRow>().First(), b => b.Content as string == "Guardar");
            keep.Focus();
            for (int i = 0; i < 10; i++) s.Game.Observe($"ミレラさん、{i}番の船に乗ってください。", speaker: false);
            Suggest(s.Game, "サクラバ", "Sakuraba", 9);
            Pump(80);
            Equal("ユウタ7|ミレラ15|サクラバ9", Order(), "conta sobe, nova no fim");
            Equal(keep, Keyboard.FocusedElement, "o foco fica no botao");
            s.Get<TextBox>("NewSource").Focus();
            Pump(80);
            Equal("ミレラ15|サクラバ9|ユウタ7", Order(), "saiu da lista");
        }, prepare: g => { Suggest(g, "ユウタ", "Yuta", 7); Suggest(g, "ミレラ", "Mirella", 5); }));

        Test("contexto: corrigir uma sugestao: vazio nao guarda, e Esc traz o que chegou no meio", () => With(bench, s =>
        {
            var list = s.Get<ItemsControl>("Suggestions");
            var row = (SuggestionRow)list.Items[0];
            Click(s.In<Button>(row, b => b.Cursor == Cursors.IBeam));
            Pump(60);
            var field = s.In<TextBox>(row);
            field.Text = " ";
            Press(field, Key.Enter);
            Pump(60);
            Equal("Editing 0", $"{row.State} {s.Game.Terms.Count}", "continua aberta");
            Equal("Escreva como o nome deve ficar na tradução.", row.Problem);
            Click(s.In<Button>(row, b => b.Content as string == "Guardar"));
            Pump(60);
            Equal("Editing 0", $"{row.State} {s.Game.Terms.Count}", "o botao tambem nao guarda");
            Suggest(s.Game, "ミレラ", "Mirella", 5);
            Pump(60);
            Equal(1, list.Items.Count, "a lista espera a correcao");
            Press(field, Key.Escape);
            Pump(60);
            Equal("Yuta  2", $"{row.Text} {row.Problem} {list.Items.Count}", "Esc volta a proposta e a lista se atualiza");
        }, prepare: g => Suggest(g, "ユウタ", "Yuta", 7)));

        Test("contexto: trocar de jogo pela lista sempre deixa voltar", () => With(bench, s =>
        {
            var games = s.Get<ComboBox>("Games");
            string All() => $"{Seen(games)} {string.Join("|", games.Items.Cast<object>())}";
            void Pick(string name) { games.SelectedItem = games.Items.Cast<object>().Single(g => g.ToString() == name); Pump(80); }
            new ProfileStore(Path.Combine(s.Settings.Folder, "perfis")).Save("outro jogo", new GameProfile { Game = "Outro jogo", Terms = [new Term("竜", "Dragão")] });
            s.Page.Enter();
            Pump(60);
            Equal("True Jogo de teste|Outro jogo", All());
            Pick("Outro jogo");
            Equal("True Jogo de teste|Outro jogo", All(), "o jogo sem nada guardado continua na lista");
            Pick("Jogo de teste");
            s.Game.SaveTerm(new Term("アリア", "Ária"));
            Pick("Outro jogo");
            s.Page.Enter();
            Pump(60);
            Equal("True Jogo de teste|Outro jogo", All());
            Pick("Jogo de teste");
            Equal("アリア", s.Names);
        }));

        Test("contexto: tudo o que se usa tem nome para o leitor de tela, e o Tab passa por cada coisa uma vez", () => With(bench, s =>
        {
            foreach (var control in Find<Control>(s.Page).Where(c => c is ButtonBase or TextBox or ComboBox && c.IsVisible && c.TemplatedParent is not ScrollBar && c.TemplatedParent is not ComboBox))
            {
                if (control is ToggleButton { TemplatedParent: not null }) continue;
                var name = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(control)?.GetName();
                Assert(!string.IsNullOrWhiteSpace(name), $"sem nome: {control.GetType().Name} {control.Name} {control.ToolTip}");
            }
            s.Page.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            var stops = new List<Control>();
            while (Keyboard.FocusedElement is Control now && !stops.Contains(now) && stops.Count < 60)
            {
                stops.Add(now);
                now.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }
            var order = stops.Select(c => c.Name.Length > 0 ? c.Name : c is RadioButton ? "quem" : c.DataContext is ContextRow row ? $"{(row is TermRow t ? t.Source : ((SuggestionRow)row).Source)}:{(c as Button)?.Content as string ?? c.ToolTip as string ?? "texto"}" : c.GetType().Name).ToList();
            Equal("UseContext Link Act Fast Note quem NewSource NewTarget quem レン:texto quem レン:Remover 王都:texto quem 王都:Remover ユウタ:Clique para corrigir antes de guardar. ユウタ:Guardar ユウタ:Dispensar",
                string.Join(" ", order).Replace("Já vale nesta sessão. Clique para corrigir.", "Clique para corrigir antes de guardar.").Replace("ユウタ:TextBlock", "ユウタ:Clique para corrigir antes de guardar."));
        }, view: new AiView(AiPhase.Ready), set: a => a.UseContextAi(true), prepare: g => { Names(g, ("王都", "Capital Real"), ("レン", "Ren")); Suggest(g, "ユウタ", "Yuta", 5); }));

        Test("contexto: cada nome sai na letra do idioma dele", () => With(bench, s =>
        {
            Names(s.Game, ("さくら", "Sakura"), ("민수", "Minsu"), ("李明", "Li Ming"), ("Anna", "Ana"));
            Pump(80);
            string Letter(string name) => s.In<TextBlock>(s.Row(name), t => t.Text == name).FontFamily.Source;
            Assert(Letter("さくら").Contains("Yu Gothic UI") && Letter("민수").Contains("Malgun Gothic"), "a escrita diz o idioma");
            Assert(Letter("李明").Contains("YaHei"), "so ideogramas: o idioma escolhido em Traduzir");
            Equal(((FontFamily)s.Page.FindResource("LetraTexto")).Source, Letter("Anna"), "o resto fica na letra do programa");
            Equal(null, Letters.LanguageOf("李明", "auto"), "sem saber, a letra do tema");
        }, set: settings => settings.SourceLanguage = "zh-CN"));

        Test("contexto: com 200 e com 1000 nomes a pagina abre e rola sem travar", () =>
        {
            foreach (int count in new[] { 200, 1000 })
                With(bench, s =>
                {
                    var clock = Stopwatch.StartNew();
                    // A mesma lista numa pagina nova: o que a pessoa espera ao abrir.
                    var session = new SessionController(Dispatcher.CurrentDispatcher, s.Settings, bench.Diagnostics, null, s.Ai);
                    session.Game.Open("Jogo de teste");
                    clock.Restart();
                    var page = new ContextPage(s.Settings, session);
                    var window = Host(page);
                    window.Show();
                    page.Enter();
                    window.UpdateLayout();
                    s.Page.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    double open = clock.Elapsed.TotalMilliseconds;
                    var scroller = (ScrollViewer)page.FindName("Scroller");
                    var rows = ((ItemsControl)page.FindName("Terms")).Items.Cast<TermRow>().ToList();
                    Equal(count, rows.Count);
                    int drawn = rows.Count(row => row.Body != null);
                    Assert(drawn is > 0 and < 60, $"so o que esta perto nasce desenhado: {drawn}");
                    var steps = new List<double>();
                    for (double at = 0; at < scroller.ScrollableHeight; at += 144)
                    {
                        clock.Restart();
                        scroller.ScrollToVerticalOffset(at);
                        page.UpdateLayout();
                        page.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        steps.Add(clock.Elapsed.TotalMilliseconds);
                        // Nenhuma linha a vista fica vazia.
                        foreach (var row in Visible(page, scroller)) Assert(row.Body != null, "linha vazia a vista: " + row.Source);
                    }
                    steps.Sort();
                    double usual = steps[steps.Count / 2], worst = steps[^1];
                    clock.Restart();
                    session.Game.SaveTerm(new Term("新しい", "Novo"), "名0001");
                    page.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    page.UpdateLayout();
                    double change = clock.Elapsed.TotalMilliseconds;
                    window.Close();
                    _ = session.DisposeAsync();
                    Console.WriteLine($"       {count} nomes: abrir {open:F0} ms, passo da rolagem {usual:F1} ms (pior {worst:F0}), mudar um nome {change:F0} ms, {drawn} linhas desenhadas ao abrir");
                    // Folga larga: o computador de quem testa pode estar ocupado.
                    Assert(open < 3000 && worst < 700 && change < 1000, $"devagar: {open:F0} {worst:F0} {change:F0}");
                }, prepare: g => { for (int i = 0; i < count; i++) g.SaveTerm(new Term($"名{i:D4}", $"Nome {i}")); });
        });
    }

    private static IEnumerable<TermRow> Visible(ContextPage page, ScrollViewer scroller)
    {
        var list = (ItemsControl)page.FindName("Terms");
        for (int i = 0; i < list.Items.Count; i++)
        {
            var row = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(i);
            double top = row.TranslatePoint(default, scroller).Y;
            if (top + row.ActualHeight > 0 && top < scroller.ViewportHeight) yield return (TermRow)list.Items[i];
        }
    }
}
