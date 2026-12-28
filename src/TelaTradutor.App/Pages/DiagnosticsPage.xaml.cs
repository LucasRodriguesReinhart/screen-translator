using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>O que o programa esta lendo e quanto gasta. So se atualiza enquanto esta visivel.</summary>
public partial class DiagnosticsPage : UserControl, IShellPage
{
    private sealed record StageRow(string Name, string Median, string P95, string Mean, string Samples, Pace Pace, bool Total);

    /// <summary>As etapas que a aba mostra; o que houver alem delas sai so no relatorio copiado.</summary>
    private static readonly Stage[] Steps = { Stage.Capture, Stage.Detect, Stage.Recognize, Stage.Translate, Stage.Layout, Stage.Total };
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private readonly DiagnosticsService _diagnostics;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Process _process = Process.GetCurrentProcess();
    // Uma colecao so, para a ordem escolhida num nome de coluna continuar valendo quando as linhas mudam.
    private readonly ObservableCollection<RegionReport> _rows = new();
    private Snapshot? _snapshot;
    private TimeSpan _lastCpu;
    private DateTime _lastAt = DateTime.UtcNow;
    private string _resources = "";
    private bool _entered, _logSeen;

    public DiagnosticsPage(DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _diagnostics = diagnostics;
        _lastCpu = _process.TotalProcessorTime;
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            _timer.IsEnabled = IsVisible;
            // De volta a vista (da barra compacta, da barra de tarefas), o proximo estado aparece na hora.
            if (IsVisible) Enter();
        };
        Tabs.Picked += OpenPage;
        Regions.ItemsSource = _rows;
        ShowTexts(Snapshot.Idle(EngineState.Off, ""));
        foreach (var list in new Control[] { Regions, TimingsScroll, Log }) Widest.Limit(list);
        // Com menos de 660 px para o conteudo, o Desempenho fica sem Media e Amostras.
        SizeChanged += (_, e) => Timings.Tag = MeanHead.Visibility = SamplesHead.Visibility = e.NewSize.Width < 728 ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Enter() => _entered = true;

    internal void OpenPage(int index)
    {
        Tabs.Selected = index;
        for (int i = 0; i < Panels.Children.Count; i++)
            Panels.Children[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        Freeze.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (index != 2 || _logSeen) return;
        // O que importa no registro e o fim; depois da primeira vez fica onde a pessoa deixou.
        _logSeen = true;
        Log.UpdateLayout();
        Log.ScrollToEnd();
    }

    public void Update(Snapshot snapshot)
    {
        _snapshot = snapshot;
        // Ao entrar, mostra na hora; depois o relogio de 1 s cuida.
        if (!_entered) return;
        _entered = false;
        Refresh();
    }

    internal void Refresh()
    {
        _process.Refresh();
        var now = DateTime.UtcNow;
        var cpu = _process.TotalProcessorTime;
        double percent = (cpu - _lastCpu).TotalMilliseconds / Math.Max(1, (now - _lastAt).TotalMilliseconds) / Environment.ProcessorCount * 100;
        double megabytes = _process.WorkingSet64 / 1048576.0;
        _lastCpu = cpu;
        _lastAt = now;
        _resources = $"CPU do programa: {percent:F1}%   Memória: {megabytes:F0} MB";
        Cpu.Text = $"{percent:F0}%";
        Memory.Text = megabytes >= 1000 ? (megabytes / 1024).ToString("F1", Portuguese) + " GB" : $"{megabytes:F0} MB";

        ShowTimings();
        // As linhas novas entram embaixo: quem estava no fim continua vendo as mais novas.
        var log = Shareable(string.Join(Environment.NewLine, _diagnostics.Recent()));
        if (Log.Text != log)
        {
            bool atEnd = Log.VerticalOffset >= Log.ExtentHeight - Log.ViewportHeight - 1;
            Log.Text = log;
            if (atEnd) Log.ScrollToEnd();
        }

        if (_snapshot is not { } s) return;
        Blocks.Text = s.Blocks.ToString();
        Translated.Text = s.Translated.ToString();
        Displayed.Text = s.Displayed.ToString();
        // O unico numero aceso, e so quando ha legenda na tela.
        Displayed.SetResourceReference(TextBlock.ForegroundProperty, s.Displayed > 0 ? "Luz" : "Tinta");
        // Tudo que foi reconhecido e nao esta na tela, por qualquer motivo.
        Hidden_.Text = Math.Max(0, s.Blocks - s.Displayed).ToString();

        bool off = s.State is EngineState.Off or EngineState.Error;
        string Stage(string value, string stopped) => off ? stopped : value.Length == 0 || value == "-" ? "Preparando" : value;
        CaptureText.Text = Stage(s.CaptureStatus, "Desligada");
        CaptureNote.Text = s.CaptureFailures switch { 0 => "", 1 => "1 falha", _ => $"{s.CaptureFailures} falhas" };
        ReadingText.Text = Stage(s.Device, "Desligada");
        TranslatorText.Text = Stage(s.TranslatorName, "Desligado");
        TranslatorNote.Text = string.Join(" · ", new[] { s.Pending > 0 ? $"{s.Pending} na fila" : null, s.Failed > 0 ? $"{s.Failed} com falha" : null, off ? null : _diagnostics.Ai.Summary }.Where(note => note != null));
        ErrorRow.Visibility = s.TranslatorError == null ? Visibility.Collapsed : Visibility.Visible;
        ErrorText.Text = "Erro do tradutor: " + s.TranslatorError?.ReplaceLineEndings(" ");

        if (Freeze.IsChecked != true) ShowTexts(s);
    }

    /// <summary>As linhas so sao trocadas quando mudam: as escolhidas e o lugar da rolagem ficam.</summary>
    private void ShowTexts(Snapshot s)
    {
        var rows = s.Regions.OrderBy(r => r.Bounds.Y).ThenBy(r => r.Bounds.X).ToList();
        if (!_rows.SequenceEqual(rows))
        {
            var chosen = Regions.SelectedItems.OfType<RegionReport>().Select(r => r.Id).ToHashSet();
            for (int i = 0; i < rows.Count; i++)
                if (i == _rows.Count) _rows.Add(rows[i]);
                else if (_rows[i] != rows[i]) _rows[i] = rows[i];
            while (_rows.Count > rows.Count) _rows.RemoveAt(_rows.Count - 1);
            foreach (var row in rows.Where(r => chosen.Contains(r.Id) && !Regions.SelectedItems.Contains(r))) Regions.SelectedItems.Add(row);
        }
        bool off = s.State is EngineState.Off or EngineState.Error;
        Freeze.IsEnabled = rows.Count > 0;
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = off ? "TRADUÇÃO DESLIGADA" : "NENHUM TEXTO LIDO";
        EmptyText.Text = off ? "Ligue a tradução para ver cada texto lido e o que aconteceu com ele." : "Quando aparecer texto na área lida, ele entra nesta lista.";
    }

    /// <summary>
    /// Os tempos por etapa. O eixo das barras vai de zero ate a marca seguinte ao maior p95, com um
    /// risco a cada 100 ms (ou mais, quando seriam riscos demais).
    /// </summary>
    private void ShowTimings()
    {
        var stats = Steps.Select(stage => (stage, stats: _diagnostics.Stats(stage))).Where(t => t.stats != null).ToList();
        double longest = stats.Count == 0 ? 0 : stats.Max(t => t.stats!.P95);
        double step = new[] { 100.0, 200, 500, 1000, 2000, 5000 }.FirstOrDefault(size => longest <= size * 8, 10000);
        double scale = Math.Max(1, Math.Ceiling(longest / step)) * step;
        var timings = stats.Select(t => new StageRow(DiagnosticsService.StageName(t.stage), t.stats!.P50.ToString("F0"), t.stats.P95.ToString("F0"),
            t.stats.Mean.ToString("F0"), t.stats.Count.ToString("N0", Portuguese), new Pace(t.stats.P50, t.stats.P95, scale, step), t.stage == Stage.Total)).ToList();
        if (Timings.ItemsSource is List<StageRow> shown && shown.SequenceEqual(timings)) return;
        Timings.ItemsSource = timings;
        NoTimings.Visibility = timings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AxisEnd.Text = timings.Count > 0 ? $"{scale:F0} ms" : "";
    }

    /// <summary>Ctrl+C numa linha leva tambem o motivo, que nao tem coluna.</summary>
    private void OnCopyRow(object? sender, DataGridRowClipboardEventArgs e)
    {
        if (e.Item is RegionReport { Reason.Length: > 0 } row) e.ClipboardRowContent.Add(new DataGridClipboardCellContent(row, Regions.Columns[^1], row.Reason));
    }

    /// <summary>O motivo nao tem coluna: ordenar pela situacao junta tambem os motivos iguais.</summary>
    private void OnSort(object sender, DataGridSortingEventArgs e)
    {
        if (e.Column != StatusColumn) return;
        e.Handled = true;
        var direction = e.Column.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        foreach (var column in Regions.Columns) column.SortDirection = column == e.Column ? direction : null;
        Regions.Items.SortDescriptions.Clear();
        Regions.Items.SortDescriptions.Add(new SortDescription(nameof(RegionReport.Status), direction));
        Regions.Items.SortDescriptions.Add(new SortDescription(nameof(RegionReport.Reason), direction));
    }

    private void OnTimingsKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control) return;
        Notice.Copy(TimingsText());
        e.Handled = true;
    }

    /// <summary>Os tempos com todas as colunas, tambem as que nao cabem na janela estreita, e o gasto do programa.</summary>
    internal string TimingsText() => _resources + Environment.NewLine + Environment.NewLine + _diagnostics.Report();

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder(MainWindow.Product + " - relatório de diagnóstico\n");
        if (_snapshot is { } s)
        {
            sb.AppendLine($"Linhas: {s.Lines}   Trechos: {s.Blocks}   Traduzidos: {s.Translated}   Exibidos: {s.Displayed}   " +
                          $"Sem espaço: {s.NotShown}   Rejeitados: {s.Rejected}   Aguardando: {s.Pending}   Falhas: {s.Failed}");
            sb.AppendLine($"Captura: {s.CaptureStatus}" + (s.CaptureFailures > 0 ? $" ({s.CaptureFailures} falhas)" : "") +
                          (s.Device.Length > 0 ? "  ·  Leitura: " + s.Device : "") +
                          (s.TranslatorName.Length > 0 ? "  ·  Tradutor: " + s.TranslatorName : "") +
                          (s.Pending > 0 ? $"  ·  {s.Pending} na fila" : "") + (s.Failed > 0 ? $"  ·  {s.Failed} com falha" : "") +
                          (_diagnostics.Ai.Summary is { } ai ? "  ·  " + ai : "") +
                          (s.TranslatorError != null ? "\nErro do tradutor: " + s.TranslatorError : ""));
            sb.AppendLine(_resources).AppendLine().AppendLine(_diagnostics.Report());
            // Sem os textos da tela: o relatorio pode ser compartilhado.
            foreach (var group in s.Regions.GroupBy(r => (r.Status, r.Reason)))
                sb.AppendLine($"{group.Count(),4}  {group.Key.Status}  {group.Key.Reason}");
        }
        sb.AppendLine().AppendLine(string.Join("\n", _diagnostics.Recent().TakeLast(40)));
        Notice.Copy(Shareable(sb.ToString()));
    }

    /// <summary>Os erros do Windows trazem caminhos inteiros, e com eles o nome da pessoa: no que se compartilha, a pasta dela vira %USERPROFILE%.</summary>
    internal static string Shareable(string text)
    {
        const string folder = "%USERPROFILE%";
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 0)
            foreach (var written in new[] { profile, profile.Replace('\\', '/') }) text = text.Replace(written, folder, StringComparison.OrdinalIgnoreCase);
        // O nome curto (C:\Users\FULANO~1) e as pastas de outras contas.
        return Regex.Replace(text, @"\b[A-Z]:[\\/]+Users[\\/]+[^\\/:*?""<>|\r\n]+(?=[\\/])", folder, RegexOptions.IgnoreCase);
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        var folder = Path.GetDirectoryName(_diagnostics.LogPath)!;
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
    }
}
