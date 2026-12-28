using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>O que o programa esta lendo e quanto gasta. So se atualiza enquanto esta visivel.</summary>
public partial class DiagnosticsPage : UserControl, IShellPage
{
    private sealed record StageRow(string Name, int Count, double Mean, double P50, double P95);

    private readonly DiagnosticsService _diagnostics;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Process _process = Process.GetCurrentProcess();
    private Snapshot? _snapshot;
    private TimeSpan _lastCpu;
    private DateTime _lastAt = DateTime.UtcNow;
    private bool _entered;

    public DiagnosticsPage(DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _diagnostics = diagnostics;
        _lastCpu = _process.TotalProcessorTime;
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) => _timer.IsEnabled = IsVisible;
        Tabs.Picked += OpenPage;
    }

    public void Enter() => _entered = true;

    internal void OpenPage(int index)
    {
        Tabs.Selected = index;
        for (int i = 0; i < Panels.Children.Count; i++)
            Panels.Children[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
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
        Resources_.Text = $"CPU do programa: {percent:F1}%   Memória: {megabytes:F0} MB";
        Cpu.Text = $"{percent:F0}%";
        Memory.Text = megabytes >= 1024 ? $"{megabytes / 1024:F1} GB" : $"{megabytes:F0} MB";

        var timings = Enum.GetValues<Stage>().Select(stage => (stage, stats: _diagnostics.Stats(stage))).Where(t => t.stats != null)
            .Select(t => new StageRow(DiagnosticsService.StageName(t.stage), t.stats!.Count, t.stats.Mean, t.stats.P50, t.stats.P95)).ToList();
        if (Timings.ItemsSource is not List<StageRow> shown || !shown.SequenceEqual(timings)) Timings.ItemsSource = timings;
        var log = string.Join(Environment.NewLine, _diagnostics.Recent());
        if (Log.Text != log) Log.Text = log;

        if (_snapshot is not { } s) return;
        Blocks.Text = s.Blocks.ToString();
        Translated.Text = s.Translated.ToString();
        Displayed.Text = s.Displayed.ToString();
        // Tudo que foi reconhecido e nao esta na tela, por qualquer motivo.
        Hidden_.Text = Math.Max(0, s.Blocks - s.Displayed).ToString();
        Details.Text =
            $"Captura: {s.CaptureStatus}" + (s.CaptureFailures > 0 ? $" ({s.CaptureFailures} falhas)" : "") +
            (s.Device.Length > 0 ? "  ·  Leitura: " + s.Device : "") +
            (s.TranslatorName.Length > 0 ? "  ·  Tradutor: " + s.TranslatorName : "") +
            (s.Pending > 0 ? $"  ·  {s.Pending} na fila" : "") + (s.Failed > 0 ? $"  ·  {s.Failed} com falha" : "") +
            (s.TranslatorError != null ? "\nErro do tradutor: " + s.TranslatorError : "");

        if (Freeze.IsChecked != true)
        {
            var rows = s.Regions.OrderBy(r => r.Bounds.Y).ThenBy(r => r.Bounds.X).ToList();
            if (Regions.ItemsSource is not List<RegionReport> old || !old.SequenceEqual(rows)) Regions.ItemsSource = rows;
        }
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder("TelaTradutor - relatório de diagnóstico\n");
        if (_snapshot is { } s)
        {
            sb.AppendLine($"Linhas: {s.Lines}   Trechos: {s.Blocks}   Traduzidos: {s.Translated}   Exibidos: {s.Displayed}   " +
                          $"Sem espaço: {s.NotShown}   Rejeitados: {s.Rejected}   Aguardando: {s.Pending}   Falhas: {s.Failed}");
            sb.AppendLine(Details.Text).AppendLine(Resources_.Text).AppendLine().AppendLine(_diagnostics.Report());
            // Sem os textos da tela: o relatorio pode ser compartilhado.
            foreach (var group in s.Regions.GroupBy(r => (r.Status, r.Reason)))
                sb.AppendLine($"{group.Count(),4}  {group.Key.Status}  {group.Key.Reason}");
        }
        sb.AppendLine().AppendLine(string.Join("\n", _diagnostics.Recent().TakeLast(40)));
        try { Clipboard.SetText(sb.ToString()); }
        catch (System.Runtime.InteropServices.COMException ex) { _diagnostics.Log("Área de transferência ocupada", ex); }
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        var folder = Path.GetDirectoryName(_diagnostics.LogPath)!;
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
    }
}
