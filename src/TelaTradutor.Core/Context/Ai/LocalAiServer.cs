using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace TelaTradutor.Core.Context.Ai;

public enum AiServerState
{
    Stopped,
    /// <summary>Sem folga de memoria de video: nao ha servidor, e a folga e medida de novo sozinha.</summary>
    Waiting,
    Starting,
    Warming,
    /// <summary>So aqui LocalAiServer.Endpoint tem valor.</summary>
    Ready,
    /// <summary>Caiu ou nao subiu. Com NextTry ha nova tentativa marcada; sem NextTry so Start() tenta de novo.</summary>
    Failed,
}

public enum AiServerFailure
{
    None,
    /// <summary>O executavel ou o modelo nao esta no lugar: instalar de novo.</summary>
    MissingFiles,
    /// <summary>O Windows nao achou uma DLL do programa (exe incompleto ou sem o Visual C++).</summary>
    MissingLibrary,
    CouldNotStart,
    /// <summary>Encerrou antes de ficar pronto (placa sem Vulkan, memoria insuficiente, modelo estragado).</summary>
    ExitedEarly,
    StartTimeout,
    WarmupFailed,
    /// <summary>Encerrou depois de ficar pronto.</summary>
    Crashed,
}

public sealed record AiServerStatus(AiServerState State, AiServerFailure Failure = AiServerFailure.None, int? ExitCode = null, DateTimeOffset? NextTry = null);

public sealed record LocalAiServerOptions(string ServerExe, string ModelPath)
{
    /// <summary>Nome da placa para o llama.cpp. Processador nao e oferecido: com contexto a mediana medida foi 2,4 s por fala.</summary>
    public string Device { get; init; } = "Vulkan0";

    /// <summary>Arquivo de registro do servidor, sem texto de tela; null = nao registra.</summary>
    public string? LogPath { get; init; }

    /// <summary>Bytes livres de memoria de video, ou null quando nao se sabe (ai o servidor sobe assim mesmo). Chamada fora da thread da interface.</summary>
    public Func<long?>? FreeVideoMemory { get; init; }
    public long VideoMemoryToStart { get; init; } = 2_000_000_000;
    public long VideoMemoryToKeep { get; init; } = 500_000_000;
    public TimeSpan VideoMemoryInterval { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan WaitingInterval { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan StartLimit { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan WarmupLimit { get; init; } = TimeSpan.FromMinutes(1);
    public IReadOnlyList<TimeSpan> RetryWaits { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>Pronto por este tempo antes de cair = nao era defeito de partida: as tentativas voltam ao comeco da lista.</summary>
    public TimeSpan StableAfter { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Argumentos antes dos do servidor (os testes usam o proprio exe de testes como servidor).</summary>
    public IReadOnlyList<string> LeadingArguments { get; init; } = [];
}

/// <summary>
/// Vida do servidor de IA local: sobe escondido, so em 127.0.0.1, numa porta livre e com uma chave por partida; espera
/// ficar pronto, aquece, vigia, e tenta de novo com espera quando cai. Uma tarefa do pool cuida de tudo: nenhum metodo
/// bloqueia nem lanca (menos Dispose, que espera), e StatusChanged chega em ordem, numa thread do pool (a interface
/// usa Dispatcher.BeginInvoke).
/// </summary>
public sealed class LocalAiServer : IAsyncDisposable, IDisposable
{
    // Falas inventadas, uma com contexto e uma curta: a placa prepara programas diferentes para cada tamanho de pedido.
    private static readonly AiRequest WarmupLine = new("en", "pt-BR", "I told you, we cannot stay here any longer.", "Anna",
        [new("Guard", "The gate closes at sunset, traveler.", "O portão fecha ao pôr do sol, viajante."), new("Anna", "Then we still have an hour.", "Então ainda temos uma hora.")],
        [new("Anna", "Anna", AiGender.Feminine)], "a fantasy adventure");
    private static readonly AiRequest ShortWarmupLine = new("en", "pt-BR", "Not yet.", null, [], [], "a fantasy adventure");
    private const int WarmupRounds = 10;

    private const int DllNotFound = unchecked((int)0xC0000135), EntryPointNotFound = unchecked((int)0xC0000139);

    /// <summary>
    /// Cliente para falar com o servidor local: sem proxy, e sem guardar ligacao parada (o servidor fecha as dele
    /// depois de uns segundos, e o proximo pedido poderia pegar uma ja fechada).
    /// </summary>
    public static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        UseProxy = false, AllowAutoRedirect = false, UseCookies = false, PooledConnectionIdleTimeout = TimeSpan.FromSeconds(2),
    });

    private readonly LocalAiServerOptions _options;
    private readonly AiServerLog _log;
    private readonly object _gate = new();
    private CancellationTokenSource _stop = new();
    private Task _work = Task.CompletedTask;
    private volatile bool _disposed;
    private volatile AiServerStatus _status = new(AiServerState.Stopped);
    private volatile AiEndpoint? _endpoint;
    private volatile HiddenProcess? _child;

    public event Action<AiServerStatus>? StatusChanged;

    public AiServerStatus Status => _status;

    /// <summary>Endereco e chave desta partida; null sempre que o servidor nao esta pronto.</summary>
    public AiEndpoint? Endpoint => _endpoint;

    public int? ProcessId => _child?.Id;

    public LocalAiServer(LocalAiServerOptions options)
    {
        _options = options;
        _log = new AiServerLog(options.LogPath);
    }

    /// <summary>Liga (ou tenta de novo depois de uma falha final). Volta na hora; sem efeito se ja esta ligado.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || (!_work.IsCompleted && !_stop.IsCancellationRequested)) return;
            _stop = new CancellationTokenSource();
            var (before, stop) = (_work, _stop.Token);
            _work = Task.Run(async () =>
            {
                await before.ConfigureAwait(false);
                await SuperviseAsync(stop).ConfigureAwait(false);
            });
        }
    }

    /// <summary>Encerra o servidor e espera ele sair. O estado termina em Stopped.</summary>
    public Task StopAsync()
    {
        lock (_gate)
        {
            _stop.Cancel();
            if (_work.IsCompleted) _work = Task.Run(() => Set(new(AiServerState.Stopped)));
            return _work;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        await StopAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Para o fechamento do programa: encerra o processo e volta quando ele saiu. Daqui em diante StatusChanged nao
    /// toca mais; a espera tem limite para o caso de um ouvinte ja estar parado esperando a propria thread que chamou.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        StopAsync().Wait(TimeSpan.FromSeconds(5));
    }

    private void Set(AiServerStatus status)
    {
        if (_status == status) return;
        _status = status;
        _log.Write($"estado: {status.State} {status.Failure} {(status.ExitCode is { } code ? "saida 0x" + code.ToString("X8") : "")}".TrimEnd());
        if (_disposed) return;
        try { StatusChanged?.Invoke(status); }
        catch (Exception ex) { _log.Write("erro de quem ouve o estado: " + ex.GetType().Name); }
    }

    private async Task SuperviseAsync(CancellationToken ct)
    {
        try
        {
            for (int failures = 0; ;)
            {
                ct.ThrowIfCancellationRequested();
                if (!File.Exists(_options.ServerExe) || !File.Exists(_options.ModelPath))
                {
                    Set(new(AiServerState.Failed, AiServerFailure.MissingFiles));
                    return;
                }
                if (FreeVideoMemory() < _options.VideoMemoryToStart)
                {
                    Set(new(AiServerState.Waiting));
                    await Task.Delay(_options.WaitingInterval, ct).ConfigureAwait(false);
                    continue;
                }

                var (failure, exitCode, readyFor) = await RunOnceAsync(ct).ConfigureAwait(false);
                if (failure == AiServerFailure.None)
                {
                    // Saiu para devolver a memoria de video ao jogo.
                    Set(new(AiServerState.Waiting));
                    await Task.Delay(_options.WaitingInterval, ct).ConfigureAwait(false);
                    continue;
                }
                if (readyFor >= _options.StableAfter) failures = 0;
                if (failure == AiServerFailure.MissingLibrary || failures == _options.RetryWaits.Count)
                {
                    Set(new(AiServerState.Failed, failure, exitCode));
                    return;
                }
                var wait = _options.RetryWaits[failures++];
                Set(new(AiServerState.Failed, failure, exitCode, DateTimeOffset.Now + wait));
                await Task.Delay(wait, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { Set(new(AiServerState.Stopped)); }
        catch (Exception ex)
        {
            // Defeito nosso: a legenda do tempo 1 continua, e o estado diz que a IA parou.
            _log.Write($"defeito: {ex.GetType().Name}: {ex.Message}");
            Set(new(AiServerState.Failed, AiServerFailure.CouldNotStart));
        }
    }

    /// <summary>Uma partida inteira. None = descarregado por falta de memoria de video.</summary>
    private async Task<(AiServerFailure Failure, int? ExitCode, TimeSpan ReadyFor)> RunOnceAsync(CancellationToken ct)
    {
        Set(new(AiServerState.Starting));
        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        bool gameText = false;
        HiddenProcess child;
        int port;
        try
        {
            port = FreePort();
            _log.Write($"partida: {Path.GetFileName(_options.ModelPath)}, placa {_options.Device}, porta {port}");
            child = HiddenProcess.Start(_options.ServerExe, Arguments(port), environment =>
            {
                // Uma variavel LLAMA_ARG_* do computador mudaria o servidor. A chave vai por aqui, e nao na linha de
                // comando, que aparece em qualquer lista de processos.
                foreach (var name in environment.Keys.Where(k => k.StartsWith("LLAMA_", StringComparison.OrdinalIgnoreCase)).ToList()) environment.Remove(name);
                environment["LLAMA_API_KEY"] = key;
            }, line =>
            {
                if (!Volatile.Read(ref gameText) || AiServerLog.IsAboutTheDevice(line)) _log.Write(line);
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or SocketException)
        {
            _log.Write("nao iniciou: " + ex.Message);
            return (AiServerFailure.CouldNotStart, null, default);
        }

        using (child)
        {
            _child = child;
            try
            {
                var endpoint = new AiEndpoint($"http://127.0.0.1:{port}", ChatProtocols.For(Path.GetFileName(_options.ModelPath)), ApiKey: key);
                if (await WaitHealthyAsync(child, endpoint.BaseUrl, ct).ConfigureAwait(false) is var early && early != AiServerFailure.None)
                    return (early, child.ExitCode, default);

                Set(new(AiServerState.Warming));
                if (!await WarmUpAsync(endpoint, ct).ConfigureAwait(false)) return (AiServerFailure.WarmupFailed, child.ExitCode, default);
                Volatile.Write(ref gameText, true);
                long since = Environment.TickCount64;
                _endpoint = endpoint;
                Set(new(AiServerState.Ready));
                bool alive = await WatchAsync(child, ct).ConfigureAwait(false);
                return (alive ? AiServerFailure.None : AiServerFailure.Crashed, child.ExitCode, TimeSpan.FromMilliseconds(Environment.TickCount64 - since));
            }
            finally
            {
                _endpoint = null;
                _child = null;
            }
        }
    }

    /// <summary>
    /// Alterna as duas falas de aquecimento ate as duas sairem depressa. Na primeira vez numa pasta a placa ainda monta os programas
    /// dela pedido a pedido: sem isto, as primeiras falas do jogo estouravam todas o limite de 1 s.
    /// </summary>
    private async Task<bool> WarmUpAsync(AiEndpoint endpoint, CancellationToken ct)
    {
        var translator = new ChatCompletionsTranslator(Http, () => endpoint, _options.WarmupLimit);
        for (int round = 1, quick = 0; round <= WarmupRounds && quick < 2; round++)
        {
            var result = await translator.TranslateAsync(round % 2 == 1 ? WarmupLine : ShortWarmupLine, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (result.Rejection is AiRejection.Timeout or AiRejection.Unreachable or AiRejection.Http) return false;
            _log.Write($"aquecimento {round}: {result.Elapsed.TotalMilliseconds:F0} ms");
            quick = result.Elapsed < ChatCompletionsTranslator.LocalTimeout / 2 ? quick + 1 : 0;
        }
        return true;
    }

    // Os da bancada; cada um conferido no --help do b13741.
    private IEnumerable<string> Arguments(int port) =>
    [
        .. _options.LeadingArguments,
        "-m", _options.ModelPath, "--host", "127.0.0.1", "--port", port.ToString(), "-c", "2048", "-np", "1", "--no-ui", "--offline",
        "--cache-ram", "0", "-dev", _options.Device, "-ngl", "all", "-fit", "off",
    ];

    private async Task<AiServerFailure> WaitHealthyAsync(HiddenProcess child, string address, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_options.StartLimit);
        try
        {
            while (true)
            {
                if (child.Exited.IsCompleted) return child.ExitCode is DllNotFound or EntryPointNotFound ? AiServerFailure.MissingLibrary : AiServerFailure.ExitedEarly;
                try
                {
                    using var reply = await Http.GetAsync(address + "/health", limit.Token).ConfigureAwait(false);
                    if (reply.StatusCode == HttpStatusCode.OK && !child.Exited.IsCompleted) return AiServerFailure.None;
                }
                catch (HttpRequestException) { }
                await Task.WhenAny(child.Exited, Task.Delay(100, limit.Token)).ConfigureAwait(false);
                limit.Token.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return AiServerFailure.StartTimeout; }
    }

    /// <summary>Fica aqui enquanto o servidor esta pronto. false = caiu; true = a memoria de video acabou (duas medidas seguidas).</summary>
    private async Task<bool> WatchAsync(HiddenProcess child, CancellationToken ct)
    {
        var interval = _options.FreeVideoMemory == null ? Timeout.InfiniteTimeSpan : _options.VideoMemoryInterval;
        for (int low = 0; low < 2;)
        {
            using var turn = CancellationTokenSource.CreateLinkedTokenSource(ct);
            await Task.WhenAny(child.Exited, Task.Delay(interval, turn.Token)).ConfigureAwait(false);
            turn.Cancel();
            ct.ThrowIfCancellationRequested();
            if (child.Exited.IsCompleted) return false;
            low = FreeVideoMemory() < _options.VideoMemoryToKeep ? low + 1 : 0;
        }
        return true;
    }

    private long? FreeVideoMemory()
    {
        try { return _options.FreeVideoMemory?.Invoke(); }
        catch (Exception ex)
        {
            _log.Write("medida da memoria de video falhou: " + ex.GetType().Name);
            return null;
        }
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
