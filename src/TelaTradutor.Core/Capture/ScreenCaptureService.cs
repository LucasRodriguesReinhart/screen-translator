namespace TelaTradutor.Core.Capture;

/// <summary>O que uma espera pela tela encontrou.</summary>
public enum ScreenSignal
{
    /// <summary>Nada foi apresentado.</summary>
    Nothing,
    /// <summary>So o cursor, ou mudou onde ninguem le.</summary>
    Irrelevant,
    /// <summary>Ha quadro novo, guardado para a proxima captura.</summary>
    Frame,
}

/// <summary>
/// DXGI com recuperacao automatica e retorno para GDI. Falha do DXGI e passageira (tela
/// bloqueada, pedido de administrador, troca de resolucao): enquanto a sessao viver ele e
/// tentado de novo, com espera crescente.
/// </summary>
public sealed class ScreenCaptureService : IDisposable
{
    /// <summary>Quanto o primeiro quadro de uma captura nova pode demorar.</summary>
    private const int FirstFrameMs = 500;
    private static readonly int[] RetrySeconds = { 1, 2, 5, 15, 30 };
    /// <summary>Monitor girado ou formato de cor que o DXGI nao entrega: so muda se a pessoa mexer no monitor.</summary>
    private const int UnsupportedRetrySeconds = 60;

    private readonly Func<IMonitorCapturer> _dxgi, _gdi;
    private readonly Func<long> _clock;
    private readonly Action<string> _log;
    private readonly bool _forceGdi;
    private IMonitorCapturer? _capturer;
    private int _dxgiFailures;
    private long _retryDxgiAt;
    /// <summary>A captura acabou de ser aberta: o primeiro quadro pode demorar.</summary>
    private bool _opening;
    /// <summary>Ha um quadro guardado que ainda nao foi copiado.</summary>
    private bool _ready;
    /// <summary>Quem chama ja tem a imagem da tela; false = a proxima captura entrega a atual de qualquer jeito.</summary>
    private bool _delivered;
    /// <summary>Um quadro sem mudanca na area lida foi pulado: fora dela, o que quem chama tem ficou velho.</summary>
    private bool _behind;

    public string Backend => _capturer?.Name ?? "-";
    public int Failures { get; private set; }
    /// <summary>Houve falha ha menos de 30 s. Uma troca de tela cheia ou um pedido de administrador falha uma vez e passa.</summary>
    public bool FailedRecently => _failedAt is { } at && _clock() - at < RecentMs;
    private const int RecentMs = 30_000;
    private long? _failedAt;
    /// <summary>Idade do quadro que <see cref="Capture"/> acabou de entregar; null se nao veio do DXGI.</summary>
    public double? FrameAgeMs { get; private set; }

    /// <summary>
    /// Diz se uma mudanca nestes retangulos (pixels do monitor) interessa. Quadro que so mudou onde
    /// ninguem le nao e copiado nem acorda o ciclo. null = tudo interessa.
    /// </summary>
    public Func<IReadOnlyList<RectI>, bool>? Matters { get; set; }

    public ScreenCaptureService(MonitorInfo monitor, Action<string> log, bool forceGdi = false)
        : this(() => new DxgiCapturer(monitor.DeviceName), () => new GdiCapturer(monitor.Bounds), log, () => Environment.TickCount64, forceGdi) { }

    public ScreenCaptureService(Func<IMonitorCapturer> dxgi, Func<IMonitorCapturer> gdi, Action<string> log, Func<long> clock, bool forceGdi = false)
    {
        _dxgi = dxgi;
        _gdi = gdi;
        _log = log;
        _clock = clock;
        _forceGdi = forceGdi;
    }

    /// <summary>Quadro atual, ou null quando nada que interesse mudou desde o ultimo entregue.</summary>
    public PixelBuffer? Capture()
    {
        if (_capturer is not { CanWait: true } && !_forceGdi && _clock() >= _retryDxgiAt) OpenDxgi();
        _capturer ??= _gdi();
        try { return Deliver(); }
        catch (Exception ex)
        {
            Fail(ex);
            if (_capturer != null) throw;
            _capturer = _gdi();
            return Deliver();
        }
    }

    /// <summary>A captura em uso avisa quando a tela muda (o GDI nao avisa: so resta olhar de tempos em tempos).</summary>
    public bool CanWait => _capturer is { CanWait: true };

    /// <summary>Espera ate <paramref name="ms"/> por um quadro que interesse, sem gastar CPU.</summary>
    public ScreenSignal Wait(int ms)
    {
        try { return Look(ms); }
        catch (Exception ex)
        {
            Fail(ex);
            // Quem espera captura agora, ja pelo GDI: a tela pode ter mudado junto com a falha.
            return ScreenSignal.Frame;
        }
    }

    /// <summary>
    /// Quem chama jogou fora o que tinha da tela (area nova, pausa por privacidade): um quadro
    /// guardado de antes nao serve mais, e a proxima captura entrega a tela como ela estiver.
    /// </summary>
    public void Forget()
    {
        _behind |= _ready;
        _ready = false;
        if (_behind) _delivered = false;
    }

    private void OpenDxgi()
    {
        try
        {
            var dxgi = _dxgi();
            _capturer?.Dispose();
            _capturer = dxgi;
            _opening = true;
            _ready = _delivered = false;
        }
        catch (Exception ex)
        {
            _log("Captura DXGI indisponível: " + ex.Message);
            Postpone(ex);
        }
    }

    private void Postpone(Exception ex)
    {
        int seconds = ex is NotSupportedException ? UnsupportedRetrySeconds : RetrySeconds[Math.Min(_dxgiFailures, RetrySeconds.Length - 1)];
        _dxgiFailures++;
        _retryDxgiAt = _clock() + seconds * 1000L;
    }

    /// <summary>Anota a falha; se foi do DXGI, descarta-o (a duplicacao perdida nao volta) ate a proxima tentativa.</summary>
    private void Fail(Exception ex)
    {
        Failures++;
        _failedAt = _clock();
        _log($"Falha de captura ({Backend}): {ex.Message}");
        FrameAgeMs = null;
        _ready = false;
        if (_capturer is not { CanWait: true }) return;
        _capturer.Dispose();
        _capturer = null;
        Postpone(ex);
    }

    private ScreenSignal Look(int ms)
    {
        if (_ready) return ScreenSignal.Frame;
        if (_capturer!.Acquire(ms) is not { } news) return ScreenSignal.Nothing;
        if (!news.Image) return ScreenSignal.Irrelevant;
        if (_delivered && news.Changed != null && Matters?.Invoke(news.Changed) == false)
        {
            _behind = true;
            return ScreenSignal.Irrelevant;
        }
        _ready = true;
        return ScreenSignal.Frame;
    }

    private PixelBuffer? Deliver()
    {
        PixelBuffer? frame = null;
        FrameAgeMs = null;
        var signal = Look(_opening ? FirstFrameMs : 0);
        _opening = false;
        if (signal == ScreenSignal.Frame)
        {
            _ready = false;
            frame = _capturer!.Copy();
            FrameAgeMs = _capturer.FrameAgeMs;
            // Voltou a funcionar: a proxima falha recomeca da espera mais curta.
            if (_capturer.CanWait) _dxgiFailures = 0;
        }
        else if (!_delivered)
        {
            // Tela parada: o DXGI pode demorar a entregar o primeiro quadro.
            using var gdi = _gdi();
            frame = gdi.Copy();
        }
        if (frame != null) (_delivered, _behind) = (true, false);
        return frame;
    }

    public void Dispose()
    {
        _capturer?.Dispose();
        _capturer = null;
    }
}
