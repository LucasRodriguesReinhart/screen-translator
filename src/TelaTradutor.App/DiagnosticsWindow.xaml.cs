using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using TelaTradutor.Core;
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
        Tabs.Picked += i =>
        {
            for (int n = 0; n < Pages.Children.Count; n++)
                Pages.Children[n].Visibility = n == i ? Visibility.Visible : Visibility.Collapsed;
            Motion.Cascade(new[] { (FrameworkElement)Pages.Children[i] }, rise: 8);
        };
    }

    public void Update(Snapshot snapshot)
    {
        bool first = _snapshot == null;
        _snapshot = snapshot;
        if (first) Refresh();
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
        Memory.Text = megabytes >= 1024 ? $"{megabytes / 1024:F1} GB" : $"{megabytes:F0} MB";

        if (_snapshot is not { } s) return;
        Blocks.Text = s.Blocks.ToString();
        Translated.Text = s.Translated.ToString();
        Displayed.Text = s.Displayed.ToString();
        // Tudo que foi reconhecido e nao esta na tela, por qualquer motivo.
        Hidden_.Text = Math.Max(0, s.Blocks - s.Displayed).ToString();
        Details.Text =
            $"Captura: {s.CaptureStatus}" + (s.CaptureFailures > 0 ? $" ({s.CaptureFailures} falhas)" : "") +
            (s.Device.Length > 0 ? "   |   Leitura: " + s.Device : "") +
            (s.TranslatorName.Length > 0 ? "   |   Tradutor: " + s.TranslatorName : "") +
            (s.Pending > 0 ? $"   |   {s.Pending} na fila" : "") + (s.Failed > 0 ? $"   |   {s.Failed} com falha" : "") +
            (s.TranslatorError != null ? "\nErro do tradutor: " + s.TranslatorError : "");

        if (Freeze.IsChecked != true)
        {
            var rows = s.Regions.OrderBy(r => r.Bounds.Y).ThenBy(r => r.Bounds.X).ToList();
            if (Regions.ItemsSource is not List<RegionReport> old || !old.SequenceEqual(rows)) Regions.ItemsSource = rows;
        }
        var report = _diagnostics.Report() + Environment.NewLine + _resources;
        if (Performance.Text != report) Performance.Text = report;
        var log = string.Join(Environment.NewLine, _diagnostics.Recent());
        if (Log.Text != log) Log.Text = log;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder("TelaTradutor - relatório de diagnóstico\n");
        if (_snapshot is { } s)
        {
            sb.AppendLine($"Linhas: {s.Lines}   Trechos: {s.Blocks}   Traduzidos: {s.Translated}   Exibidos: {s.Displayed}   " +
                          $"Sem espaço: {s.NotShown}   Rejeitados: {s.Rejected}   Aguardando: {s.Pending}   Falhas: {s.Failed}");
            sb.AppendLine(Details.Text).AppendLine(_resources).AppendLine().AppendLine(_diagnostics.Report());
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
