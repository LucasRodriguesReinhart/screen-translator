using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>Tudo o que foi traduzido nesta sessao, com busca e copia.</summary>
public partial class HistoryWindow : Window
{
    private readonly HistoryLog _history;
    private readonly ListCollectionView _view;
    private readonly DispatcherTimer _notice = new() { Interval = TimeSpan.FromSeconds(1.8) };

    public HistoryWindow(HistoryLog history)
    {
        InitializeComponent();
        _history = history;
        _view = new ListCollectionView(history.Entries);
        List.ItemsSource = _view;
        ((INotifyCollectionChanged)history.Entries).CollectionChanged += OnEntries;
        Closed += (_, _) =>
        {
            ((INotifyCollectionChanged)history.Entries).CollectionChanged -= OnEntries;
            _view.DetachFromSourceCollection();
            _notice.Stop();
        };
        _notice.Tick += (_, _) => { _notice.Stop(); Refresh(); };
        Activated += (_, _) => EmptyBuddy.Lively = true;
        Deactivated += (_, _) => EmptyBuddy.Lively = false;
        Loaded += (_, _) => Search.Focus();
        Refresh();
    }

    private void OnEntries(object? sender, NotifyCollectionChangedEventArgs e) => Dispatcher.BeginInvoke(Refresh);

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        var text = Search.Text.Trim();
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _view.Filter = text.Length == 0 ? null : item => item is HistoryEntry entry &&
            (entry.Original.Contains(text, StringComparison.CurrentCultureIgnoreCase) || entry.Translation.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        Refresh();
    }

    private void Refresh()
    {
        int count = _view.Count, total = _history.Entries.Count;
        if (!_notice.IsEnabled)
            CountLabel.Text = total == 0 ? "" : count == total ? $"{total} {(total == 1 ? "texto" : "textos")} nesta sessão" : $"{count} de {total}";
        CopyAll.IsEnabled = count > 0;
        ClearAll.IsEnabled = total > 0;
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = total == 0 ? "Nada por aqui ainda" : "Nenhum texto encontrado";
        EmptyText.Text = total == 0
            ? "Ligue a tradução e os textos da tela aparecem nesta lista. Ela some quando você fecha o programa."
            : "Tente outra palavra, no original ou na tradução.";
    }

    private void Copy(string text, string done)
    {
        try
        {
            Clipboard.SetText(text);
            CountLabel.Text = done;
        }
        catch (COMException) { CountLabel.Text = "Outro programa está usando a área de transferência. Tente de novo."; }
        _notice.Stop();
        _notice.Start();
    }

    private void OnCopyOne(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is HistoryEntry entry) Copy(entry.Original + Environment.NewLine + entry.Translation, "Copiado.");
    }

    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control || List.SelectedItem is not HistoryEntry entry) return;
        Copy(entry.Original + Environment.NewLine + entry.Translation, "Copiado.");
        e.Handled = true;
    }

    private void OnCopyAll(object sender, RoutedEventArgs e)
    {
        var entries = _view.Cast<HistoryEntry>().ToList();
        Copy(HistoryLog.AsText(entries), entries.Count == 1 ? "1 texto copiado." : $"{entries.Count} textos copiados.");
    }

    private void OnClear(object sender, RoutedEventArgs e) => _history.Clear();
}
