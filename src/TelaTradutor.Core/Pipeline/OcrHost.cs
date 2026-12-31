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

    /// <summary>Espera antes de cada nova tentativa na placa depois de uma queda: driver que reiniciou volta na hora, falta de memoria demora.</summary>
    private static readonly int[] RetryMinutes = { 0, 1, 5, 15 };
    /// <summary>Tempo sem cair que faz a proxima queda contar como a primeira.</summary>
    private const int SteadyMinutes = 10;
    private readonly Func<long> _clock;
    private readonly Func<SessionFactory, SessionFactory>? _sessions;
    /// <summary>O motor de agora comecou na placa de video, e desde quando.</summary>
    private bool _onGpu;
    private long _gpuSince;
    private int _falls;
    /// <summary>A placa ja serviu e caiu: hora de tentar de novo. Null = nada a recuperar.</summary>
    private long? _retryAt;

    /// <summary>
    /// De quanto em quanto tempo se olha se a traducao esta desligada, quanto tempo desligada basta para devolver a
    /// memoria do que so serve para ler depressa, e quanto basta para fechar os modelos. Abri-los de novo leva poucos
    /// segundos, e comeca assim que a janela volta para a frente.
    /// </summary>
    public const int WatchMs = 5000, RestAfterMs = 60_000, CloseAfterMs = 10 * 60_000;
    private readonly Timer _watch;
    private readonly Func<long>? _freeMb;
    /// <summary>A ultima vez em que o motor estava em uso (ou foi pedido).</summary>
    private long _usedAt;
    private bool _rested;

    /// <summary>Apenas uma sessao usa o motor por vez.</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public OcrHost(string modelsDir, DiagnosticsService diagnostics) : this(() => modelsDir, diagnostics) { }

    /// <summary>A pasta so e resolvida no primeiro uso, ja na thread de trabalho.</summary>
    /// <param name="sessions">Troca as sessoes de verdade, nos testes.</param>
    /// <param name="freeMb">Troca a folga de memoria de video medida, nos testes.</param>
    public OcrHost(Func<string> modelsDir, DiagnosticsService diagnostics, Func<SessionFactory, SessionFactory>? sessions = null, Func<long>? clock = null,
        Func<long>? freeMb = null)
    {
        _sessions = sessions;
        _freeMb = freeMb;
        _watch = new Timer(_ => Watch());
        _clock = clock ?? (() => Environment.TickCount64);
        _modelsDir = new Lazy<string>(modelsDir, LazyThreadSafetyMode.PublicationOnly);
        _diagnostics = diagnostics;
    }

    /// <summary>O motor comecou na placa de video e uma falha dela o passou para o processador no meio de uma leitura.</summary>
    private bool Fell => _onGpu && _engine is { UsingGpu: false };

    /// <summary>A leitura esta no processador, mais lenta, porque a placa de video falhou; ela e tentada de novo sozinha.</summary>
    public bool Degraded => Fell || _retryAt != null;

    /// <summary>Os modelos estao na memoria: ligar comeca a ler na hora.</summary>
    public bool Loaded => Volatile.Read(ref _engine) != null;

    private OcrEngine Get(PerformanceProfile profile, ComputeDevice device)
    {
        // Ligar de novo tenta a placa que tinha falhado, sem esperar a hora.
        if (_engine != null && _key == (profile, device) && !Degraded) return _engine;
        _engine?.Dispose();
        _engine = null;
        _warm = default;

        var wanted = profile switch
        {
            PerformanceProfile.Performance => OcrProfile.Fast,
            PerformanceProfile.Precision => OcrProfile.Accurate,
            _ => OcrProfile.Balanced,
        };
        var engine = new OcrEngine(_modelsDir.Value, wanted, device, sessions: _sessions, freeMb: _freeMb);
        if (!engine.UsingGpu)
        {
            if (engine.GpuFailure != null) _diagnostics.Log("GPU indisponível para OCR: " + engine.GpuFailure);
            // Sem GPU, o modelo grande e lento demais para acompanhar a tela.
            if (profile == PerformanceProfile.Automatic)
            {
                engine.Dispose();
                engine = OnCpu();
            }
        }
        _key = (profile, device);
        _onGpu = engine.UsingGpu;
        _gpuSince = _clock();
        if (device == ComputeDevice.Cpu) _retryAt = null;
        _watch.Change(WatchMs, WatchMs);
        return _engine = engine;
    }

    private OcrEngine OnCpu() => new(_modelsDir.Value, OcrProfile.Fast, ComputeDevice.Cpu);

    /// <summary>Motor e opcoes prontos para este monitor (carrega e aquece se preciso). Chamar com o Gate.</summary>
    public (OcrEngine Engine, OcrOptions Options) Ready(AppSettings settings, MonitorInfo monitor, CancellationToken ct)
    {
        // Uma traducao curta cabe inteira entre duas olhadas do relogio.
        _usedAt = _clock();
        bool recovering = Degraded;
        if (Fell) NoteFall();
        Get(settings.Profile, settings.Device);
        var options = LiveTranslator.BuildOptions(settings, monitor);
        if (_onGpu) Warmup(monitor.Bounds.W, monitor.Bounds.H, options, ct);
        if (Fell)
        {
            NoteFall();
            StayOnCpu(settings.Profile);
        }
        else if (_onGpu)
        {
            if (recovering) _diagnostics.Log("A leitura voltou para a placa de vídeo.");
            _retryAt = null;
        }
        // A placa nem abriu: marca a proxima, se ela ja serviu nesta execucao.
        else if (_retryAt != null) Postpone();
        // Sem GPU a deteccao extra dobraria o tempo de leitura.
        if (!_engine!.UsingGpu) options = options with { DenoiseDetect = false };
        return (_engine, options);
    }

    /// <summary>
    /// Le uma imagem aberta pela pessoa. Com a traducao da tela ligada o motor esta ocupado por ela: ai a imagem vai para um
    /// motor pequeno, so no processador, que fecha em seguida.
    /// </summary>
    public List<OcrLine> ReadImage(PixelBuffer image, AppSettings settings, MonitorInfo monitor, bool busy, CancellationToken ct)
    {
        var options = LiveTranslator.BuildOptions(settings, monitor) with { ThrottleExtras = false };
        if (busy)
        {
            using var own = OnCpu();
            return own.Read(image, options with { DenoiseDetect = false }, ct: ct);
        }
        Gate.Wait(ct);
        try
        {
            var (engine, ready) = Ready(settings, monitor, ct);
            return engine.Read(image, options with { DenoiseDetect = ready.DenoiseDetect }, ct: ct);
        }
        finally { Gate.Release(); }
    }

    /// <summary>
    /// Chamado pelo ciclo a cada passo, com o Gate: depois de uma falha da placa de video devolve o motor que vale dali
    /// em diante; null = continua o mesmo. Primeiro tenta a placa na hora; se ela cair de novo, le no processador
    /// (com o modelo rapido, no perfil automatico) e tenta outra vez de tempos em tempos,
    /// so com a tela calma: carregar os modelos para a leitura por uns segundos.
    /// </summary>
    public (OcrEngine Engine, OcrOptions Options)? Recover(AppSettings settings, MonitorInfo monitor, bool calm, CancellationToken ct)
    {
        // A troca anterior parou no meio (os modelos nem abriram): sem motor nao ha o que ler.
        if (_engine == null) return Ready(settings, monitor, ct);
        if (Fell)
        {
            NoteFall();
            if (_clock() < _retryAt)
            {
                StayOnCpu(settings.Profile);
                return (_engine, LiveTranslator.BuildOptions(settings, monitor) with { DenoiseDetect = false });
            }
        }
        else if (!calm || _retryAt == null || _clock() < _retryAt) return null;
        return Ready(settings, monitor, ct);
    }

    /// <summary>Chamado pelo ciclo a cada passo, com o Gate, mesmo pausado ou com a tela mudando: um jogo pode pedir a memoria de video a qualquer hora.</summary>
    public void Shrink() => _engine?.Shrink();

    /// <summary>
    /// Com a traducao desligada nao ha ciclo para cuidar disso: a memoria que falta aos outros e devolvida
    /// ja, depois de um tempo tambem o que so serve para ler depressa, e por fim os modelos. Chamado pelo relogio.
    /// </summary>
    public void Watch()
    {
        // Gate ocupado: traducao ligada (ou carregando), e o ciclo cuida.
        if (!Gate.Wait(0))
        {
            Volatile.Write(ref _usedAt, _clock());
            return;
        }
        try
        {
            long idle = _clock() - Volatile.Read(ref _usedAt);
            if (idle >= CloseAfterMs) Close();
            else if (idle >= RestAfterMs)
            {
                _engine?.Rest();
                if (!_rested) ProcessMemory.GiveBack();
                _rested = true;
            }
            else
            {
                _rested = false;
                _engine?.Shrink();
            }
        }
        finally { Gate.Release(); }
    }

    private void Close()
    {
        _watch.Change(Timeout.Infinite, Timeout.Infinite);
        if (_engine == null) return;
        _engine.Dispose();
        _engine = null;
        (_key, _warm) = (default, default);
        ProcessMemory.GiveBack();
        _diagnostics.Log("Tradução desligada há um tempo: o reconhecimento saiu da memória.");
    }

    private void NoteFall()
    {
        _diagnostics.Log("A placa de vídeo falhou durante a leitura: " + _engine!.GpuFailure);
        _onGpu = false;
        if (_clock() - _gpuSince > SteadyMinutes * 60_000L) _falls = 0;
        Postpone();
    }

    private void Postpone()
    {
        _retryAt = _clock() + RetryMinutes[Math.Min(_falls, RetryMinutes.Length - 1)] * 60_000L;
        _falls++;
    }

    /// <summary>O modelo grande, no processador, nao acompanha a tela: no perfil automatico entra o rapido. Nos outros fica o que a pessoa escolheu.</summary>
    private void StayOnCpu(PerformanceProfile profile)
    {
        if (profile != PerformanceProfile.Automatic || _engine!.Profile == OcrProfile.Fast) return;
        _engine.Dispose();
        _engine = OnCpu();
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

    private void Warmup(int width, int height, OcrOptions options, CancellationToken ct)
    {
        var key = (width, height, options.ForcedScript is { } forced ? (int)forced : -1);
        if (_engine == null || !_engine.UsingGpu || _warm == key) return;
        _engine.Warmup(width, height, options, ct);
        _warm = key;
    }

    public void Dispose()
    {
        _watch.Dispose();
        _engine?.Dispose();
        _engine = null;
    }
}
