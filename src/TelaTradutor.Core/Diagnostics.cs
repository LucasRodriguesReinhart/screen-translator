using System.Text;
using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.Core;

public enum Stage { Capture, Detect, Recognize, Translate, Context, Layout, Total }

public sealed record StageStats(int Count, double Mean, double P50, double P95, double Last);

/// <summary>
/// Registro de erros e medicoes. Por privacidade, o arquivo nunca recebe imagens
/// nem os textos lidos ou traduzidos.
/// </summary>
public sealed class DiagnosticsService
{
    private const int Window = 400;
    private readonly Dictionary<Stage, Queue<double>> _samples = new();
    private readonly Dictionary<Stage, int> _counted = new();
    private readonly Queue<string> _recent = new();
    private readonly object _gate = new();
    private readonly string _logPath;
    private string _lastMessage = "";
    private int _repeats;

    public string LogPath => _logPath;

    /// <summary>O que a IA fez nesta execucao. Os tempos dela estao em Stage.Context.</summary>
    public AiNumbers Ai { get; } = new();

    public DiagnosticsService(string? directory = null)
    {
        directory ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaTradutor", "logs");
        _logPath = Path.Combine(directory, "telatradutor.log");
        try
        {
            Directory.CreateDirectory(directory);
            if (File.Exists(_logPath) && new FileInfo(_logPath).Length > 2_000_000)
                File.Move(_logPath, _logPath + ".1", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Log(string message)
    {
        lock (_gate)
        {
            // Evita encher o arquivo com a mesma falha repetida.
            if (message == _lastMessage && ++_repeats % 100 != 0) return;
            if (message != _lastMessage) _repeats = 0;
            _lastMessage = message;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}";
            _recent.Enqueue(line);
            while (_recent.Count > 200) _recent.Dequeue();
            try { File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Log(string context, Exception ex) => Log($"{context}: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");

    public void Record(Stage stage, double milliseconds)
    {
        lock (_gate)
        {
            if (!_samples.TryGetValue(stage, out var q)) _samples[stage] = q = new Queue<double>();
            q.Enqueue(milliseconds);
            _counted[stage] = _counted.GetValueOrDefault(stage) + 1;
            while (q.Count > Window) q.Dequeue();
        }
    }

    /// <summary>Quantas vezes a etapa rodou desde o inicio (as amostras guardadas sao limitadas).</summary>
    public int Counted(Stage stage)
    {
        lock (_gate) return _counted.GetValueOrDefault(stage);
    }

    public StageStats? Stats(Stage stage)
    {
        lock (_gate)
        {
            if (!_samples.TryGetValue(stage, out var q) || q.Count == 0) return null;
            var sorted = q.OrderBy(v => v).ToArray();
            return new StageStats(q.Count, q.Average(), Percentile(sorted, 0.5), Percentile(sorted, 0.95), q.Last());
        }
    }

    public static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        int index = (int)Math.Ceiling(p * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }

    public string[] Recent()
    {
        lock (_gate) return _recent.ToArray();
    }

    public static string StageName(Stage s) => s switch
    {
        Stage.Capture => "Captura",
        Stage.Detect => "Detecção",
        Stage.Recognize => "Reconhecimento",
        Stage.Translate => "Tradução (por lote)",
        Stage.Context => "IA (por fala)",
        Stage.Layout => "Posicionamento",
        _ => "Da mudança até exibir",
    };

    public string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Etapa                    amostras  média   p50    p95  (ms)");
        foreach (var stage in Enum.GetValues<Stage>())
        {
            var s = Stats(stage);
            if (s != null) sb.AppendLine($"{StageName(stage),-24} {s.Count,7} {s.Mean,7:F0} {s.P50,6:F0} {s.P95,6:F0}");
        }
        if (Ai.Report() is { } ai) sb.AppendLine().AppendLine(ai);
        return sb.ToString();
    }
}
