using System.Text;
using System.Text.RegularExpressions;
using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.Core;

public enum Stage
{
    Capture, FrameAge,
    Detect, DetectPrepare, DetectRun, DetectDecode,
    Recognize, RecognizePrepare, RecognizeRun, RecognizeDecode,
    Translate, TranslateAfterPause, TranslationShown, Context, Layout, Total,
}

public enum Counter { LinesRead, CacheHits, DetectRuns, DetectSlowRuns, RecognizeRuns, RecognizeSlowRuns }

public sealed record StageStats(int Count, double Mean, double P50, double P95, double Last);

/// <summary>
/// Registro de erros e medicoes. Fica na memoria e some ao fechar; so vai para um arquivo quando a pessoa pede
/// (ToDisk). O arquivo nunca recebe imagens nem os textos lidos ou traduzidos.
/// </summary>
public sealed class DiagnosticsService
{
    private const int Window = 400;
    private readonly Dictionary<Stage, Queue<double>> _samples = new();
    private readonly Dictionary<Stage, int> _counted = new();
    private readonly Dictionary<Counter, long> _totals = new();
    private readonly SortedDictionary<string, string> _notes = new();
    private readonly Queue<string> _recent = new();
    private readonly object _gate = new();
    private readonly string _logPath;
    private readonly int _collections = GC.CollectionCount(2);
    private readonly TimeSpan _paused = GC.GetTotalPauseDuration();
    private string _lastMessage = "";
    private int _repeats;

    public string LogPath => _logPath;

    /// <summary>Gravar no arquivo, alem da memoria. Desligado ate a pessoa ligar em Ajustes; segue as preferencias.</summary>
    public bool ToDisk { get => _toDisk; set => _toDisk = value; }
    private volatile bool _toDisk;

    /// <summary>O que a IA fez nesta execucao. Os tempos dela estao em Stage.Context.</summary>
    public AiNumbers Ai { get; } = new();

    public DiagnosticsService(string? directory = null)
    {
        directory ??= Path.Combine(UserFolders.Local, "logs");
        _logPath = Path.Combine(directory, "telatradutor.log");
    }

    private static readonly string UserFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // O nome curto (C:\Users\FULANO~1) e as pastas de outras contas.
    private static readonly Regex AnyUserFolder = new(@"\b[A-Z]:[\\/]+Users[\\/]+[^\\/:*?""<>|\r\n]+(?=[\\/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>O registro e o relatorio podem ser compartilhados, e a pasta do usuario leva o nome da pessoa.</summary>
    public static string WithoutUserFolder(string text)
    {
        const string folder = "%USERPROFILE%";
        if (UserFolder.Length > 0)
            foreach (var written in new[] { UserFolder, UserFolder.Replace('\\', '/') }) text = text.Replace(written, folder, StringComparison.OrdinalIgnoreCase);
        return AnyUserFolder.Replace(text, folder);
    }

    public void Log(string message)
    {
        message = WithoutUserFolder(message);
        lock (_gate)
        {
            // Evita encher o arquivo com a mesma falha repetida.
            if (message == _lastMessage && ++_repeats % 100 != 0) return;
            if (message != _lastMessage) _repeats = 0;
            _lastMessage = message;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}";
            _recent.Enqueue(line);
            while (_recent.Count > 200) _recent.Dequeue();
            if (!_toDisk) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length > 2_000_000) File.Move(_logPath, _logPath + ".1", overwrite: true);
                File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
            }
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

    public void Count(Counter counter, int amount)
    {
        lock (_gate) _totals[counter] = _totals.GetValueOrDefault(counter) + amount;
    }

    public long Counted(Counter counter)
    {
        lock (_gate) return _totals.GetValueOrDefault(counter);
    }

    /// <summary>Uma linha de estado no relatorio (ex.: quais sessoes o motor mantem). Nunca texto lido da tela.</summary>
    public void Note(string name, string text)
    {
        lock (_gate) _notes[name] = text;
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
        Stage.FrameAge => "Idade do quadro capturado",
        Stage.Detect => "Detecção",
        Stage.Recognize => "Reconhecimento",
        Stage.DetectPrepare or Stage.RecognizePrepare => "  preparar a entrada",
        Stage.DetectRun or Stage.RecognizeRun => "  rodar o modelo",
        Stage.DetectDecode or Stage.RecognizeDecode => "  ler a saída",
        Stage.Translate => "Tradução (por lote)",
        Stage.TranslateAfterPause => "  após 60 s sem pedidos",
        Stage.TranslationShown => "  da chegada até exibir",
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
        lock (_gate)
        {
            long lines = _totals.GetValueOrDefault(Counter.LinesRead), hits = _totals.GetValueOrDefault(Counter.CacheHits);
            if (lines + hits > 0) sb.AppendLine($"Linhas: {lines} lidas pelo modelo, {hits} reaproveitadas ({100.0 * hits / (lines + hits):F0}%)");
            foreach (var (name, all, slow) in new[] { ("Detector", Counter.DetectRuns, Counter.DetectSlowRuns), ("Reconhecedor", Counter.RecognizeRuns, Counter.RecognizeSlowRuns) })
            {
                long runs = _totals.GetValueOrDefault(all), off = _totals.GetValueOrDefault(slow);
                if (runs > 0) sb.AppendLine($"{name}: {runs} execuções, {off} fora dos formatos prontos ({100.0 * off / runs:F0}%)");
            }
            foreach (var (name, text) in _notes) sb.AppendLine($"{name}: {text}");
        }
        sb.AppendLine($"Coletas de memória de geração 2: {GC.CollectionCount(2) - _collections}; pausas somadas: {(GC.GetTotalPauseDuration() - _paused).TotalMilliseconds:F0} ms");
        if (Ai.Report() is { } ai) sb.AppendLine().AppendLine(ai);
        return sb.ToString();
    }
}
