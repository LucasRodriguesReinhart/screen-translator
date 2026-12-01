using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

public partial class DiagnosticsWindow : Window
{
    private readonly DiagnosticsService _diagnostics;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Process _process = Process.GetCurrentProcess();
    private Snapshot? _snapshot;
    private TimeSpan _lastCpu;
    private DateTime _lastAt = DateTime.UtcNow;
    private string _resources = "";

    public DiagnosticsWindow(DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _diagnostics = diagnostics;
        _lastCpu = _process.TotalProcessorTime;
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Closed += (_, _) => { _timer.Stop(); _process.Dispose(); };
    }

    public void Update(Snapshot snapshot) => _snapshot = snapshot;

    private void Refresh()
    {
        _process.Refresh();
        var now = DateTime.UtcNow;
        var cpu = _process.TotalProcessorTime;
        double percent = (cpu - _lastCpu).TotalMilliseconds / Math.Max(1, (now - _lastAt).TotalMilliseconds) / Environment.ProcessorCount * 100;
        _lastCpu = cpu;
        _lastAt = now;
        _resources = $"CPU do programa: {percent:F1}%   Memória: {_process.WorkingSet64 / 1048576.0:F0} MB";

        if (_snapshot is not { } s) return;
        Summary.Text =
            $"Linhas detectadas: {s.Lines}   Trechos: {s.Blocks}   Traduzidos: {s.Translated}   Exibidos: {s.Displayed}   " +
            $"Sem espaço: {s.NotShown}   Rejeitados: {s.Rejected}   Aguardando: {s.Pending}   Falhas: {s.Failed}\n" +
            $"Captura: {s.CaptureStatus} ({s.CaptureFailures} falhas)   {s.Device}   {_resources}" +
            (s.TranslatorError != null ? "\nTradutor: " + s.TranslatorError : "");

        if (Freeze.IsChecked != true)
        {
            var rows = s.Regions.OrderBy(r => r.Bounds.Y).ThenBy(r => r.Bounds.X).ToList();
            if (Regions.ItemsSource is not List<RegionReport> old || !old.SequenceEqual(rows)) Regions.ItemsSource = rows;
        }
        Performance.Text = _diagnostics.Report() + Environment.NewLine + _resources;
        var log = string.Join(Environment.NewLine, _diagnostics.Recent());
        if (Log.Text != log) Log.Text = log;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder("TelaTradutor 6 - relatório de diagnóstico\n");
        sb.AppendLine(Summary.Text).AppendLine().AppendLine(_diagnostics.Report());
        // Sem os textos da tela: o relatorio pode ser compartilhado.
        if (_snapshot is { } s)
            foreach (var group in s.Regions.GroupBy(r => (r.Status, r.Reason)))
                sb.AppendLine($"{group.Count(),4}  {group.Key.Status}  {group.Key.Reason}");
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
