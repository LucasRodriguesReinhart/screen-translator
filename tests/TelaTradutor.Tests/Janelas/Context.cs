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
            Assert(!Seen(s.Get<UIElement>("SavedBlock")), "sem perfis guardados nao ha lista");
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
            Assert(!Seen(block), "desligada");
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
            Assert(!Seen(block) && !page.Lit, "desligada de novo");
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
            s.Ai.View = new(AiPhase.Off);
            Assert(!Seen(s.Block) && !s.Page.Lit, "desligada a placa some");
        }, set: a => a.UseContextAi(true)));

        Test("contexto: a placa da IA pede uma coisa por vez: instalar, trazer, cancelar, testar, remover", () => With(bench, s =>
        {
            string Asked() { var all = string.Join("|", s.Ai.Asked); s.Ai.Asked.Clear(); return all; }
            var (act, link, notice) = (s.InBlock<Button>("Act"), s.InBlock<Button>("Link"), s.InBlock<UIElement>("Notice"));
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
            Equal("UseContext Link Act Note quem NewSource NewTarget quem レン:texto quem レン:Remover 王都:texto quem 王都:Remover ユウタ:Clique para corrigir antes de guardar. ユウタ:Guardar ユウタ:Dispensar",
                string.Join(" ", order).Replace("Já vale nesta sessão. Clique para corrigir.", "Clique para corrigir antes de guardar.").Replace("ユウタ:TextBlock", "ユウタ:Clique para corrigir antes de guardar."));
        }, view: new AiView(AiPhase.Ready), set: a => a.UseContextAi(true), prepare: g => { Names(g, ("王都", "Capital Real"), ("レン", "Ren")); Suggest(g, "ユウタ", "Yuta", 5); }));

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
