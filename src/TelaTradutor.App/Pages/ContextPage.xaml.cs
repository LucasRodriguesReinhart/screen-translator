using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using CaptureMode = TelaTradutor.Core.CaptureMode;
using TextBlock = System.Windows.Controls.TextBlock;

namespace TelaTradutor.App;

/// <summary>
/// Nomes e contexto: a IA que rele as falas, o que a pessoa conta sobre o jogo, os nomes que devem sair
/// iguais e as sugestoes. Tudo vale e e guardado na hora, no perfil do jogo atual; nao ha botao Salvar.
/// </summary>
public partial class ContextPage : UserControl, IShellPage
{
    private const string What = "A legenda aparece na hora, como sempre. Depois a IA relê a fala com as duas anteriores e pode corrigir quem fala, ele ou ela, você ou vocês. Em falas comuns quase não muda; às vezes erra.";
    private const string Cost = "Usa cerca de 1,5 GB da placa de vídeo e pode reduzir os quadros por segundo.";
    private const string OwnServerCost = "As falas vão para o servidor próprio que você indicou em Ajustes > Tradução.";
    /// <summary>Quanto alem do que esta a vista as linhas ja ficam desenhadas: a roda do mouse e o Tab nao chegam a uma linha vazia.</summary>
    private const double Ahead = 400;

    private sealed record Choice(string Key, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly GameContext _game;
    private readonly IAiControl _ai;
    private ObservableCollection<TermRow> _terms = new();
    private List<SuggestionRow> _suggestions = new();
    private IReadOnlyList<GameInfo> _saved = Array.Empty<GameInfo>();
    private string? _key;
    private string _followed = "";
    private bool _filling;
    private TermRow? _undoFocus;

    /// <summary>A pessoa ligou ou desligou o contexto da conversa (ja gravado).</summary>
    public event Action? ContextSwitched;
    public event Action<ShellPage>? NavigateRequested;
    /// <summary>A pagina passou a ter, ou deixou de ter, algo aceso.</summary>
    public event Action? LitChanged;

    /// <summary>Por quanto tempo "Desfazer" fica no lugar do nome removido.</summary>
    internal TimeSpan UndoTime { get; set; } = TimeSpan.FromSeconds(5);
    internal bool Lit => Ai.Lit;

    public ContextPage(SettingsService settings, SessionController session)
    {
        InitializeComponent();
        (_settings, _session, _game, _ai) = (settings, session, session.Game, session.Ai);
        Terms.ItemsSource = _terms;
        Nameless.Picked += who => { if (_game.SetDefaultSpeaker((Gender)who) is { } problem) Say(NoteProblem, NoteProblemText, problem); };
        _game.Changed += Refresh;
        _ai.Changed += () => { ShowContext(); ShowNote(); };
        Ai.LitChanged += () => LitChanged?.Invoke();
        SizeChanged += (_, _) => Arrange();
        ShowContext();
        Refresh();
    }

    private AppSettings Current => _settings.Current;

    public void Enter()
    {
        // Desligado, o jogo e o da janela escolhida em Traduzir; ligado, o que esta em primeiro plano. Uma
        // troca manual aqui fica valendo ate a pessoa escolher outra janela.
        if (!_session.IsOn && Current.CaptureMode == CaptureMode.Window && Current.WindowProcess.Length > 0 && Current.WindowProcess != _followed)
            _game.Open(_followed = Current.WindowProcess);
        _saved = _game.SavedGames();
        ShowContext();
        Refresh();
    }

    public void Update(Snapshot snapshot) { }

    // ---- a chave e a IA ----

    private void OnUseContext(object sender, RoutedEventArgs e)
    {
        Current.UseContextAi(UseContext.IsChecked == true);
        _settings.Save();
        ContextSwitched?.Invoke();
        ShowContext();
    }

    private void ShowContext()
    {
        bool on = Current.ContextAi != ContextAiMode.Off;
        UseContext.IsChecked = on;
        AboutText.Text = What;
        AboutCost.Text = Current.ContextAiBaseUrl.Length > 0 ? OwnServerCost : Cost;
        // Instalada e ligada, a explicacao ja foi lida: vira a dica da chave.
        bool explain = !on || _ai.View.Phase is AiPhase.Off or AiPhase.NotInstalled or AiPhase.Downloading or AiPhase.Verifying or AiPhase.Damaged;
        About.Visibility = explain ? Visibility.Visible : Visibility.Collapsed;
        UseContext.ToolTip = explain ? null : What + "\n\n" + AboutCost.Text;
        System.Windows.Automation.AutomationProperties.SetHelpText(UseContext, What + " " + AboutCost.Text);
        Ai.Show(_ai, on);
    }

    // ---- o jogo ----

    private void Refresh()
    {
        var current = _game.Current;
        bool any = current != null;
        GameBlock.Visibility = Names.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        NoGame.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ListGame.Text = current?.Name ?? "";
        ShowGames(current);
        if (current?.Key != _key)
        {
            // Outro jogo: nada do que estava na pagina serve para ele.
            _key = current?.Key;
            _terms = new ObservableCollection<TermRow>(_game.Terms.Reverse().Select(NewRow));
            Terms.ItemsSource = _terms;
            _suggestions = new();
            NoteProblem.Visibility = Visibility.Collapsed;
            (NewSource.Text, NewTarget.Text, NewWho.Selected) = ("", "", 0);
            Note.Text = _ai.GameNote ?? "";
        }
        Nameless.Selected = (int)_game.DefaultSpeaker;
        ShowNote();
        SyncTerms();
        SyncSuggestions();
        CheckNew();
    }

    private void ShowGames(GameInfo? current)
    {
        var games = _saved.Select(g => new Choice(g.Key, g.Name)).ToList();
        if (current != null && games.All(g => g.Key != current.Key)) games.Insert(0, new(current.Key, current.Name));
        bool list = current != null && games.Count > 1;
        NoteGame.Text = list ? "" : current?.Name ?? "";
        Games.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
        NoteLabel.VerticalAlignment = list ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        SavedBlock.Visibility = current == null && games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _filling = true;
        foreach (var box in new[] { Games, Saved })
        {
            if (box.ItemsSource is not List<Choice> old || !old.SequenceEqual(games)) box.ItemsSource = games;
            box.SelectedItem = games.FirstOrDefault(g => g.Key == current?.Key);
        }
        _filling = false;
    }

    private void OnGame(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && ((ComboBox)sender).SelectedItem is Choice game) _game.Open(game.Key);
    }

    private void OnGoTranslate(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(ShellPage.Translate);

    /// <summary>O texto guardado, menos enquanto a pessoa escreve no campo.</summary>
    private void ShowNote()
    {
        if (!Note.IsKeyboardFocused && NoteProblem.Visibility != Visibility.Visible) Note.Text = _ai.GameNote ?? "";
    }

    private void OnNoteLeft(object sender, KeyboardFocusChangedEventArgs e) => SaveNote();

    private void OnNoteKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SaveNote();
        else if (e.Key == Key.Escape)
        {
            Note.Text = _ai.GameNote ?? "";
            NoteProblem.Visibility = Visibility.Collapsed;
        }
        else return;
        e.Handled = true;
    }

    private void SaveNote()
    {
        NoteProblem.Visibility = Visibility.Collapsed;
        var text = Note.Text.Trim();
        if (text != (_ai.GameNote ?? "") && _ai.SetGameNote(text.Length == 0 ? null : text) is { } problem) Say(NoteProblem, NoteProblemText, problem);
    }

    private static void Say(FrameworkElement line, TextBlock block, string text)
    {
        line.Visibility = Visibility.Visible;
        Aloud.Say(block, text);
    }

    // ---- adicionar um nome ----

    private void OnNewText(object sender, TextChangedEventArgs e) => CheckNew();

    /// <summary>O botao so liga com os dois textos e um nome que ainda nao esta na lista.</summary>
    private void CheckNew()
    {
        var source = TextFilters.CleanForTranslation(NewSource.Text).Trim();
        bool repeated = source.Length > 0 && _terms.Any(row => row.State != RowState.Removed && SameName(row.Source, source));
        Add.IsEnabled = !repeated && source.Length > 0 && NewTarget.Text.Trim().Length > 0;
        if (repeated) NewSource.SetResourceReference(BorderBrushProperty, "Problema");
        else NewSource.ClearValue(BorderBrushProperty);
        const string Repeated = "Este nome já está na lista.";
        if (!repeated) NewProblem.Visibility = Visibility.Collapsed;
        else if (NewProblem.Visibility != Visibility.Visible || NewProblemText.Text != Repeated) Say(NewProblem, NewProblemText, Repeated);
    }

    private void OnNewKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.OriginalSource is not TextBox || !Add.IsEnabled) return;
        AddNew();
        e.Handled = true;
    }

    private void OnAdd(object sender, RoutedEventArgs e) => AddNew();

    private void AddNew()
    {
        if (_game.SaveTerm(new Term(NewSource.Text, NewTarget.Text, (Gender)NewWho.Selected)) is { } problem)
        {
            Say(NewProblem, NewProblemText, problem);
            return;
        }
        (NewSource.Text, NewTarget.Text, NewWho.Selected) = ("", "", 0);
        SyncTerms();
        NewSource.Focus();
    }

    // ---- a lista de nomes ----

    private static bool SameName(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private TermRow NewRow(Term term) => new(term, SaveWho);

    private void SaveWho(TermRow row, Gender who)
    {
        row.Problem = _game.SaveTerm(row.Term with { Gender = who }, row.Source);
        SyncTerms();
    }

    /// <summary>Leva a lista ao que esta guardado sem refazer as linhas que continuam: a edicao aberta e a ordem ficam.</summary>
    private void SyncTerms()
    {
        var left = new Dictionary<string, Term>(StringComparer.OrdinalIgnoreCase);
        foreach (var term in _game.Terms) left.TryAdd(term.Source, term);
        for (int i = _terms.Count - 1; i >= 0; i--)
        {
            var row = _terms[i];
            if (left.Remove(row.Source, out var term))
            {
                row.Term = term;
                if (row.State == RowState.Removed) row.State = RowState.Shown;
            }
            else if (row.State != RowState.Removed) _terms.RemoveAt(i);
        }
        // O nome novo entra em cima, junto da linha de adicionar: a pessoa o ve chegar.
        foreach (var term in _game.Terms) if (left.Remove(term.Source)) _terms.Insert(0, NewRow(term));
        TermsBlock.Visibility = _terms.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReachSoon();
    }

    private void OnEditTerm(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        if (button.DataContext is TermRow row) row.Edit(source: button.Tag as string == "source");
    }

    private void OnTermField(object sender, RoutedEventArgs e)
    {
        var field = (TextBox)sender;
        if (field.DataContext is not TermRow row || row.FromSource != (field.Tag as string == "source")) return;
        field.Focus();
        field.CaretIndex = field.Text.Length;
    }

    private void OnTermKey(object sender, KeyEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TermRow row) return;
        if (e.Key == Key.Enter && e.OriginalSource is TextBox or CheckBox) { if (!Store(row)) return; }
        else if (e.Key != Key.Escape) return;
        e.Handled = true;
        row.Problem = null;
        row.State = RowState.Shown;
        FocusRow(Terms, _terms.IndexOf(row));
    }

    /// <summary>O foco saiu da linha em edicao: guarda. O que nao pode ser guardado continua aberto, com o motivo.</summary>
    private void OnTermFocus(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true || ((FrameworkElement)sender).DataContext is not TermRow { State: RowState.Editing } row || !Store(row)) return;
        AfterClick(() => { if (row.State == RowState.Editing && !((FrameworkElement)sender).IsKeyboardFocusWithin) row.State = RowState.Shown; });
    }

    private bool Store(TermRow row)
    {
        var term = row.Term with { Source = row.NewSource.Trim(), Target = row.NewTarget.Trim(), CommonWord = row.Common };
        if (term == row.Term) { row.Problem = null; return true; }
        int at = _game.Terms.ToList().FindIndex(t => SameName(t.Source, row.Source));
        row.Problem = _game.SaveTerm(term, row.Source);
        // O nome guardado pode sair um pouco diferente do escrito (espacos, sinais): vale o guardado.
        if (at >= 0 && _game.Terms is var now && at < now.Count) row.Term = now[at];
        return row.Problem == null;
    }

    private void OnRemoveTerm(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TermRow row) return;
        _undoFocus = InputManager.Current.MostRecentInputDevice is KeyboardDevice ? row : null;
        row.State = RowState.Removed;
        row.Problem = null;
        if (_game.RemoveTerm(row.Source) is { } problem) Say(NewProblem, NewProblemText, problem);
        After(UndoTime, () => Expire(row));
    }

    private void Expire(TermRow row)
    {
        if (row.State != RowState.Removed || _terms.IndexOf(row) is not (>= 0 and var at)) return;
        bool focused = Terms.ItemContainerGenerator.ContainerFromIndex(at) is UIElement { IsKeyboardFocusWithin: true };
        _terms.RemoveAt(at);
        TermsBlock.Visibility = _terms.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReachSoon();
        if (!focused) return;
        if (_terms.Count > 0) FocusRow(Terms, Math.Min(at, _terms.Count - 1));
        else NewSource.Focus();
    }

    /// <summary>Quem removeu pelo teclado cai no "Desfazer"; o mouse nao leva o foco.</summary>
    private void OnUndoLoaded(object sender, RoutedEventArgs e)
    {
        if (_undoFocus == null || ((Button)sender).DataContext != _undoFocus) return;
        _undoFocus = null;
        ((Button)sender).Focus();
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TermRow row) return;
        if (_game.SaveTerm(row.Term) is { } problem) Say(NewProblem, NewProblemText, problem);
        SyncTerms();
        FocusRow(Terms, _terms.IndexOf(row));
    }

    // ---- sugestoes ----

    private void SyncSuggestions()
    {
        // A lista muda sozinha enquanto o jogo fala: espera a pessoa terminar a correcao aberta.
        if (_suggestions.Any(row => row.State == RowState.Editing)) return;
        var rows = _game.Suggestions.Select(s =>
        {
            var row = _suggestions.FirstOrDefault(r => r.Source == s.Source) ?? new SuggestionRow(s);
            row.Suggestion = s;
            return row;
        }).ToList();
        if (Suggestions.ItemsSource == null || !rows.SequenceEqual(_suggestions)) Suggestions.ItemsSource = _suggestions = rows;
        SuggestionsBlock.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReachSoon();
    }

    private void OnEditSuggestion(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SuggestionRow row) row.State = RowState.Editing;
    }

    private void OnSuggestionField(object sender, RoutedEventArgs e)
    {
        ((TextBox)sender).Focus();
        ((TextBox)sender).SelectAll();
    }

    private void OnSuggestionKey(object sender, KeyEventArgs e)
    {
        var field = (TextBox)sender;
        if (field.DataContext is not SuggestionRow row || e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true;
        int at = _suggestions.IndexOf(row);
        if (e.Key == Key.Enter)
        {
            row.Text = field.Text;
            Keep(row);
        }
        else
        {
            row.State = RowState.Shown;
            FocusRow(Suggestions, at);
        }
    }

    /// <summary>Saiu sem guardar: a grafia escrita fica na linha, a espera de "Guardar".</summary>
    private void OnSuggestionLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        var field = (TextBox)sender;
        if (field.DataContext is not SuggestionRow { State: RowState.Editing } row) return;
        row.Text = field.Text;
        AfterClick(() =>
        {
            if (row.State != RowState.Editing || field.IsKeyboardFocused) return;
            row.State = RowState.Shown;
            SyncSuggestions();
        });
    }

    private void OnKeep(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SuggestionRow row) Keep(row);
    }

    private void Keep(SuggestionRow row) => Settle(row, () => _game.Accept(row.Source, row.Text));

    private void OnDismiss(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SuggestionRow row) Settle(row, () => _game.Dismiss(row.Source));
    }

    /// <summary>A pessoa decidiu: a linha some e o foco passa para a seguinte.</summary>
    private void Settle(SuggestionRow row, Func<string?> decide)
    {
        int at = _suggestions.IndexOf(row);
        bool focused = Suggestions.IsKeyboardFocusWithin;
        row.State = RowState.Shown;
        row.Problem = decide();
        SyncTerms();
        SyncSuggestions();
        if (!focused) return;
        if (_suggestions.Count > 0) FocusRow(Suggestions, Math.Min(at, _suggestions.Count - 1));
        else NewSource.Focus();
    }

    // ---- desenho das linhas ----

    private void OnScroll(object sender, ScrollChangedEventArgs e) => Reach();

    private void ReachSoon() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Reach());

    /// <summary>Desenha as linhas que estao a vista ou perto disso.</summary>
    private void Reach()
    {
        Reach(Terms, _terms);
        Reach(Suggestions, _suggestions);
    }

    private void Reach(ItemsControl list, IReadOnlyList<ContextRow> rows)
    {
        if (rows.Count == 0 || !Scroller.IsAncestorOf(list)) return;
        double top = list.TranslatePoint(default, Scroller).Y, from = -Ahead - top, to = Scroller.ViewportHeight + Ahead - top;
        // As linhas estao em ordem: acha a primeira por busca binaria.
        int low = 0, high = rows.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Bottom(list, middle) < from) low = middle + 1; else high = middle;
        }
        for (int i = low; i < rows.Count && (i == low || Bottom(list, i - 1) < to); i++) rows[i].ComeNear();
    }

    private static double Bottom(ItemsControl list, int index) =>
        list.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement row ? VisualTreeHelper.GetOffset(row).Y + row.ActualHeight : 0;

    /// <summary>Poe o foco no primeiro controle da linha, depois que ela se redesenhar.</summary>
    private void FocusRow(ItemsControl list, int index) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (index < 0 || index >= list.Items.Count) return;
        ((ContextRow)list.Items[index]).ComeNear();
        list.UpdateLayout();
        (list.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    });

    /// <summary>Faz depois, no relogio da interface.</summary>
    private static void After(TimeSpan time, Action action)
    {
        var timer = new DispatcherTimer { Interval = time };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    /// <summary>
    /// Fechar uma linha em edicao puxa as de baixo para cima: se foi um clique que tirou o foco dela, espera
    /// o botao do mouse subir, para o clique acertar o que a pessoa mirou.
    /// </summary>
    private static void AfterClick(Action action)
    {
        if (Mouse.LeftButton == MouseButtonState.Pressed) After(TimeSpan.FromMilliseconds(20), () => AfterClick(action));
        else action();
    }

    private void Arrange()
    {
        bool narrow = ActualWidth < MainWindow.NarrowWidth - 212;
        if ((GridLength)Resources["NameColumn"] == new GridLength(narrow ? 142 : 182)) return;
        Resources["NameColumn"] = new GridLength(narrow ? 142 : 182);
        Resources["NewNameColumn"] = new GridLength(narrow ? 130 : 170);
        Resources["TimesColumn"] = new GridLength(narrow ? 64 : 72);
        Resources["KeepColumn"] = new GridLength(narrow ? 80 : 88);
    }
}
