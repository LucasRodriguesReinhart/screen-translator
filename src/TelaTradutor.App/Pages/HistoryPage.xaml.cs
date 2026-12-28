using System.Collections.Specialized;
using System.Runtime.InteropServices;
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
    private readonly DispatcherTimer _notice = new() { Interval = TimeSpan.FromSeconds(1.8) };

    public HistoryPage(HistoryLog history)
    {
        InitializeComponent();
        _history = history;
        _view = new ListCollectionView(history.Entries);
        List.ItemsSource = _view;
        ((INotifyCollectionChanged)history.Entries).CollectionChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);
        _notice.Tick += (_, _) => { _notice.Stop(); Refresh(); };
        Refresh();
    }

    public void Enter() => Search.Focus();

    /// <summary>A lista acompanha o historico sozinha; o estado da sessao nao muda nada aqui.</summary>
    public void Update(Snapshot snapshot) { }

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
            Say(total == 0 ? "A lista some quando você fecha o programa."
                : count == total ? $"{total} {(total == 1 ? "texto" : "textos")} nesta sessão" : $"{count} de {total}", notice: false);
        CopyAll.IsEnabled = count > 0;
        ClearAll.IsEnabled = total > 0;
        Rows.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = total == 0 ? "NADA POR AQUI AINDA" : "NENHUM TEXTO ENCONTRADO";
        EmptyText.Text = total == 0 ? "Ligue a tradução e os textos da tela aparecem nesta lista." : "Tente outra palavra, no original ou na tradução.";
    }

    /// <summary>O texto da barra: a contagem, apagada, ou um aviso que fica alguns instantes, na cor Tinta.</summary>
    private void Say(string text, bool notice)
    {
        CountLabel.Text = text;
        CountLabel.FontWeight = notice ? FontWeights.SemiBold : FontWeights.Normal;
        CountLabel.SetResourceReference(TextBlock.ForegroundProperty, notice ? "Tinta" : "Apagado");
    }

    private void Copy(string text, string done)
    {
        try
        {
            Clipboard.SetText(text);
            Say(done, notice: true);
        }
        catch (COMException) { Say("Outro programa está usando a área de transferência. Tente de novo.", notice: true); }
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
