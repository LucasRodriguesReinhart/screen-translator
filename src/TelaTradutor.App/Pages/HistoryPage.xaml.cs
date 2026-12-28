using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>Tudo o que foi traduzido nesta sessao, com busca e copia.</summary>
public partial class HistoryPage : UserControl, IShellPage
{
    private readonly HistoryLog _history;
    private readonly ListCollectionView _view;
    // A troca de pagina leva 0,28 s: o cursor so aparece com a busca parada e inteira a vista.
    private readonly DispatcherTimer _entrance = new() { Interval = TimeSpan.FromMilliseconds(280) };

    public HistoryPage(HistoryLog history)
    {
        InitializeComponent();
        _history = history;
        _view = new ListCollectionView(history.Entries);
        List.ItemsSource = _view;
        Widest.Limit(List);
        ((INotifyCollectionChanged)history.Entries).CollectionChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);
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

    /// <summary>A lista acompanha o historico sozinha; o estado da sessao nao muda nada aqui.</summary>
    public void Update(Snapshot snapshot) { }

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
        CountLabel.Text = total == 0 ? "A lista some quando você fecha o programa."
            : filtered ? $"{count} de {total}" : $"{total} {(total == 1 ? "texto" : "textos")} nesta sessão";
        // Limpar apaga tudo mesmo com a busca, e copiar leva so o que ela mostra: os rotulos dizem quantos.
        ClearAll.Content = filtered && total > 1 ? $"Limpar os {total}" : "Limpar";
        CopyAll.Content = !filtered || count == 0 ? "Copiar tudo" : count == 1 ? "Copiar 1 texto" : $"Copiar os {count}";
        CopyAll.IsEnabled = count > 0;
        ClearAll.IsEnabled = total > 0;
        Rows.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Pattern.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = total == 0 ? "NADA POR AQUI AINDA" : "NENHUM TEXTO ENCONTRADO";
        EmptyText.Text = total == 0 ? "Ligue a tradução e os textos da tela aparecem nesta lista." : "Tente outra palavra, no original ou na tradução.";
    }

    private void CopyRow(HistoryEntry entry) => Notice.Copy(entry.Original + Environment.NewLine + entry.Translation);

    private void OnCopyOne(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is HistoryEntry entry) CopyRow(entry);
    }

    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control || List.SelectedItem is not HistoryEntry entry) return;
        CopyRow(entry);
        e.Handled = true;
    }

    private void OnCopyAll(object sender, RoutedEventArgs e)
    {
        var entries = _view.Cast<HistoryEntry>().ToList();
        Notice.Copy(HistoryLog.AsText(entries), entries.Count == 1 ? "1 texto copiado." : $"{entries.Count} textos copiados.");
    }

    private void OnClear(object sender, RoutedEventArgs e) => _history.Clear();
}
