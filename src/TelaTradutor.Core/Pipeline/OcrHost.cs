using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Ocr;

namespace TelaTradutor.Core.Pipeline;

/// <summary>Mantem os modelos carregados entre desligar e ligar.</summary>
public sealed class OcrHost : IDisposable
{
    private readonly Lazy<string> _modelsDir;
    private readonly DiagnosticsService _diagnostics;
    private OcrEngine? _engine;
    private (PerformanceProfile, ComputeDevice) _key;
    private (int, int, int) _warm;

    /// <summary>Apenas uma sessao usa o motor por vez.</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public OcrHost(string modelsDir, DiagnosticsService diagnostics) : this(() => modelsDir, diagnostics) { }

    /// <summary>A pasta so e resolvida no primeiro uso, ja na thread de trabalho.</summary>
    public OcrHost(Func<string> modelsDir, DiagnosticsService diagnostics)
    {
        _modelsDir = new Lazy<string>(modelsDir, LazyThreadSafetyMode.PublicationOnly);
        _diagnostics = diagnostics;
    }

    public OcrEngine Get(PerformanceProfile profile, ComputeDevice device)
    {
        if (_engine != null && _key == (profile, device)) return _engine;
        _engine?.Dispose();
        _engine = null;
        _warm = default;

        var wanted = profile == PerformanceProfile.Performance ? OcrProfile.Fast : OcrProfile.Accurate;
        var engine = new OcrEngine(_modelsDir.Value, wanted, device);
        if (!engine.UsingGpu)
        {
            if (engine.GpuFailure != null) _diagnostics.Log("GPU indisponível para OCR: " + engine.GpuFailure);
            // Sem GPU, o modelo grande e lento demais para acompanhar a tela.
            if (profile == PerformanceProfile.Automatic)
            {
                engine.Dispose();
                engine = new OcrEngine(_modelsDir.Value, OcrProfile.Fast, ComputeDevice.Cpu);
            }
        }
        _key = (profile, device);
        return _engine = engine;
    }

    /// <summary>Motor e opcoes prontos para este monitor (carrega e aquece se preciso). Chamar com o Gate.</summary>
    public (OcrEngine Engine, OcrOptions Options) Ready(AppSettings settings, MonitorInfo monitor, CancellationToken ct)
    {
        var engine = Get(settings.Profile, settings.Device);
        var options = LiveTranslator.BuildOptions(settings, monitor);
        // Sem GPU a deteccao extra dobraria o tempo de leitura.
        if (!engine.UsingGpu) options = options with { DenoiseDetect = false };
        Warmup(monitor.Bounds.W, monitor.Bounds.H, options, ct);
        return (engine, options);
    }

    /// <summary>
    /// Carrega e aquece em segundo plano ao abrir o programa: ao ligar, o reconhecimento
    /// ja esta pronto. Se o usuario ligar antes, a sessao espera esta carga terminar.
    /// </summary>
    public void Preload(AppSettings settings, MonitorInfo monitor, CancellationToken ct)
    {
        Gate.Wait(ct);
        try { Ready(settings, monitor, ct); }
        finally { Gate.Release(); }
    }

    public void Warmup(int width, int height, OcrOptions options, CancellationToken ct)
    {
        var key = (width, height, options.ForcedScript is { } forced ? (int)forced : -1);
        if (_engine == null || !_engine.UsingGpu || _warm == key) return;
        _engine.Warmup(width, height, options, ct);
        _warm = key;
    }

    public void Dispose()
    {
        _engine?.Dispose();
        _engine = null;
    }
}
