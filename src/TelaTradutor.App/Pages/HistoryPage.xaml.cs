using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using TextBlock = System.Windows.Controls.TextBlock;

namespace TelaTradutor.App;

/// <summary>
/// Tudo o que foi traduzido nesta sessao, com busca e copia. Na linha escolhida da para corrigir a traducao
/// (vale para a mesma obra daqui em diante), pedir outra ou tirar a correcao.
/// </summary>
public partial class HistoryPage : UserControl, IShellPage, INotifyPropertyChanged
{
    private readonly HistoryLog _history;
    private readonly ListCollectionView _view;
    // A troca de pagina leva 0,28 s ate parar: o cursor so aparece com a busca parada e inteira a vista.
    private readonly DispatcherTimer _entrance = new() { Interval = TimeSpan.FromMilliseconds(280) };

    private readonly GameContext? _game;
    private readonly Func<string, Task<string?>>? _translate;
    private HistoryEntry? _chosen;
    private bool _on, _editing, _corrected, _working;
    private string _draft = "";

    /// <summary>Sem "game" a lista so se le: e assim que ela funciona fora de um jogo de verdade (testes).</summary>
    public HistoryPage(HistoryLog history, GameContext? game = null, Func<string, Task<string?>>? translate = null)
    {
        InitializeComponent();
        (_history, _game, _translate) = (history, game, translate);
        _view = new ListCollectionView(history.Entries);
        List.ItemsSource = _view;
        ((INotifyCollectionChanged)history.Entries).CollectionChanged += (_, e) => { Follow(e); Dispatcher.BeginInvoke(Refresh); };
        if (game != null) game.Changed += ShowChosen;
        _entrance.Tick += (_, _) =>
        {
            _entrance.Stop();
            if (IsVisible && !IsKeyboardFocusWithin) FocusSearch();
        };
        Refresh();
    }

    public void Enter()
    {
        _entrance.Stop();
        if (Motion.Enabled) _entrance.Start();
        else FocusSearch();
    }

    /// <summary>Quem poe o foco aqui e o programa: a busca fica sem o anel, que e so do Tab.</summary>
    private void FocusSearch()
    {
        Search.Focus();
        Field.SetRinged(Search, false);
    }

    /// <summary>A lista acompanha o historico sozinha; do estado da sessao so importa se da para traduzir de novo.</summary>
    public void Update(Snapshot snapshot)
    {
        bool on = snapshot.State != EngineState.Off;
        if (on == _on) return;
        _on = on;
        ShowChosen();
    }

    // ---- a linha escolhida ----

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool CanCorrect => _game != null;
    public bool Editing => _editing;
    public bool CanTranslateAgain => _on && !_working && !Alone;
    /// <summary>So ha o tradutor deste computador, que da sempre a mesma resposta.</summary>
    private bool Alone => Reserve != null && Reserve() == null;
    public string? AgainTip => Alone ? "Pede a tradução ao Google. Para usar, permita o envio dos textos em Ajustes > Privacidade."
        : !_on ? "Ligue a tradução para traduzir de novo." : Reserve == null ? null : $"Pode enviar o texto ao {Reserve()}.";
    /// <summary>O nome do outro servico, que "Traduzir de novo" tambem procura.</summary>
    internal Func<string?>? Reserve { get; init; }
    /// <summary>Uma correcao foi guardada (o texto certo) ou desfeita (null).</summary>
    internal Action<HistoryEntry, string?>? Learned { get; init; }
    public Visibility AgainVisibility => _corrected ? Visibility.Collapsed : Visibility.Visible;
    public Visibility UncorrectVisibility => _corrected ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>A correcao em andamento. Fica aqui, e nao no campo: a linha pode ser redesenhada enquanto a pessoa escreve.</summary>
    public string Draft { get => _draft; set { _draft = value; Tell(nameof(Draft)); } }

    private void Tell(string? property) => PropertyChanged?.Invoke(this, new(property));

    private void ShowChosen()
    {
        _corrected = _chosen is { } entry && _game?.IsCorrected(entry.Original, entry.Target, entry.Game) == true;
        Tell(null);
    }

    private void OnChoose(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedItem is HistoryEntry entry)
        {
            if (_editing && !entry.Same(_chosen!)) Store(leaving: true);
            _chosen = entry;
        }
        // Uma linha refeita tambem perde a escolha: Follow a devolve. Fora isso foi a pessoa (ou a busca).
        else if (_chosen != null && _history.Entries.Any(one => ReferenceEquals(one, _chosen)))
        {
            if (_editing) Store(leaving: true);
            _chosen = null;
        }
        ShowChosen();
    }

    /// <summary>A linha escolhida continua escolhida quando a traducao dela muda ou o texto volta para o topo.</summary>
    private void Follow(NotifyCollectionChangedEventArgs e)
    {
        if (_chosen == null || List.SelectedItem != null) return;
        if (e.NewItems?[0] is HistoryEntry entry && entry.Same(_chosen)) List.SelectedItem = entry;
        else if (e.Action == NotifyCollectionChangedAction.Reset) (_chosen, _editing) = (null, false);
        ShowChosen();
    }

    private void OnMenu(object sender, RoutedEventArgs e)
    {
        bool any = _chosen != null && List.SelectedItem != null;
        foreach (var item in ((ContextMenu)sender).Items.OfType<MenuItem>()) item.IsEnabled = any;
        MenuCorrect.Visibility = CanCorrect ? Visibility.Visible : Visibility.Collapsed;
        MenuAgain.Visibility = CanCorrect ? AgainVisibility : Visibility.Collapsed;
        MenuUncorrect.Visibility = CanCorrect ? UncorrectVisibility : Visibility.Collapsed;
        MenuAgain.IsEnabled = any && CanTranslateAgain;
    }

    private void OnCorrect(object sender, RoutedEventArgs e) => Correct();

    private void Correct()
    {
        if (_game == null || _chosen == null || _editing) return;
        Draft = _chosen.Translation;
        _editing = true;
        ShowChosen();
    }

    private void OnField(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        var field = (TextBox)sender;
        // O campo so aceita o foco depois de desenhado.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            field.Focus();
            field.CaretIndex = field.Text.Length;
        });
    }

    private void OnFieldKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Store(leaving: false);
        else if (e.Key == Key.Escape) StopEditing();
        else return;
        e.Handled = true;
        if (!_editing) FocusChosen();
    }

    private void OnFieldLeft(object sender, KeyboardFocusChangedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        // A linha redesenhada devolve o foco ao campo dela: so conta quando ele foi mesmo para outro lugar.
        if (_editing && Keyboard.FocusedElement is not TextBox { DataContext: HistoryEntry } && Keyboard.FocusedElement != null) Store(leaving: true);
    });

    private void StopEditing()
    {
        _editing = false;
        ShowChosen();
    }

    /// <summary>Guarda a correcao no perfil do jogo em que a fala apareceu. Se nao der, a linha continua aberta com o motivo embaixo; quem saiu do campo sem texto desistiu.</summary>
    private void Store(bool leaving)
    {
        var (entry, text) = (_chosen!, Draft.Trim());
        if (text == entry.Translation || leaving && text.Length == 0)
        {
            StopEditing();
            return;
        }
        if (_game!.Correct(entry.Original, text, entry.Target, entry.Game) is { } problem)
        {
            Notice.Say(problem, problem: true);
            if (leaving) StopEditing();
            return;
        }
        _editing = false;
        Learned?.Invoke(entry, text);
        _history.Rewrite(entry, text, entry.Before ?? entry.Translation);
        ShowChosen();
        Notice.Say("Correção guardada.");
    }

    private void OnUncorrect(object sender, RoutedEventArgs e)
    {
        if (_chosen is not { } entry) return;
        if (_game!.RemoveCorrection(entry.Original, entry.Target, entry.Game) is { } problem)
        {
            Notice.Say(problem, problem: true);
            return;
        }
        Learned?.Invoke(entry, null);
        if (entry.Before is { } before) _history.Rewrite(entry, before, null);
        ShowChosen();
        // De uma sessao anterior nao se sabe a traducao que havia: pede outra, se der.
        if (entry.Before == null && _on) Again(entry);
        else Notice.Say(entry.Before == null ? "Correção removida. Vale na próxima vez que o texto aparecer." : "Correção removida.");
        FocusChosen();
    }

    private void OnAgain(object sender, RoutedEventArgs e)
    {
        if (_chosen is { } entry) Again(entry);
    }

    private async void Again(HistoryEntry entry)
    {
        if (_working || _translate == null) return;
        _working = true;
        ShowChosen();
        Notice.Say("Traduzindo de novo…", stay: true);
        string done;
        bool problem = true;
        try
        {
            string? translation = await _translate(entry.Original);
            if (translation != null) _history.Rewrite(entry, translation, null);
            problem = translation == null;
            // Sem resposta e porque a traducao foi desligada no meio ou porque ela veio vazia.
            done = translation == null ? (_on ? "O tradutor não devolveu uma tradução. Tente de novo." : "Ligue a tradução para traduzir de novo.") : translation == entry.Translation ? "O tradutor deu a mesma tradução." : "Traduzido de novo.";
        }
        catch (TranslationException ex) { done = ex.Message; }
        catch (OperationCanceledException) { done = "A tradução foi desligada antes da resposta."; }
        _working = false;
        ShowChosen();
        Notice.Say(done, problem);
    }

    /// <summary>O foco volta para a linha escolhida depois que ela se redesenha.</summary>
    private void FocusChosen() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        (List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) as UIElement)?.Focus());

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        var text = Search.Text.Trim();
        _view.Filter = text.Length == 0 ? null : item => item is HistoryEntry entry &&
            (entry.Original.Contains(text, StringComparison.CurrentCultureIgnoreCase) || entry.Translation.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        Refresh();
    }

    private void Refresh()
    {
        int count = _view.Count, total = _history.Entries.Count;
        bool filtered = _view.Filter != null;
        CountLabel.Text = total == 0 ? ""
            : filtered ? $"{count} de {total}" : $"{total} {(total == 1 ? "texto" : "textos")} · a lista some ao fechar o programa";
        // Limpar apaga tudo mesmo com a busca, e copiar leva so o que ela mostra: os rotulos dizem quantos.
        ClearAll.Content = filtered && total > 1 ? $"Limpar os {total}" : "Limpar";
        CopyAll.Content = !filtered || count == 0 ? "Copiar tudo" : count == 1 ? "Copiar 1 texto" : $"Copiar os {count}";
        CopyAll.IsEnabled = count > 0;
        ClearAll.IsEnabled = total > 0;
        Rows.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyIcon.Kind = total == 0 ? "tempo" : "buscar";
        EmptyTitle.Text = total == 0 ? "Nada por aqui ainda" : "Nenhum texto encontrado";
        EmptyText.Text = total == 0 ? "O que você traduzir aparece nesta lista, para reler, copiar ou corrigir." : "Tente outra palavra, no original ou na tradução.";
    }

    private void CopyRow(HistoryEntry entry) => Notice.Copy(entry.Original + Environment.NewLine + entry.Translation);

    private void OnCopyOne(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is HistoryEntry entry) CopyRow(entry);
    }

    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2 && !_editing) Correct();
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && List.SelectedItem != null) CopyChosen();
        else return;
        e.Handled = true;
    }

    private void OnCopyChosen(object sender, RoutedEventArgs e) => CopyChosen();

    private void CopyChosen()
    {
        if (List.SelectedItem is HistoryEntry entry) CopyRow(entry);
    }

    private void OnCopyAll(object sender, RoutedEventArgs e)
    {
        var entries = _view.Cast<HistoryEntry>().ToList();
        Notice.Copy(HistoryLog.AsText(entries), entries.Count == 1 ? "1 texto copiado." : $"{entries.Count} textos copiados.");
    }

    private void OnClear(object sender, RoutedEventArgs e) => _history.Clear();
}
