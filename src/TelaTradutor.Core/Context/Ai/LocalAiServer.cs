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
    /// <summary>Subiu, mas nem depois de aquecido respondeu uma fala curta dentro do limite: placa lenta, ou ocupada demais agora.</summary>
    TooSlow,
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
    /// <summary>Perguntado a cada linha: a pessoa pediu o registro? Null = sempre.</summary>
    public Func<bool>? LogOn { get; init; }

    /// <summary>Bytes livres de memoria de video, ou null quando nao se sabe (ai o servidor sobe assim mesmo). Chamada fora da thread da interface.</summary>
    public Func<long?>? FreeVideoMemory { get; init; }

    /// <summary>
    /// Folga para subir: o modelo maior (1,58 GB medidos) + a folga que tem de sobrar (0,5 GB) + margem. Com os 2,0 GB
    /// da decisao, o modelo carregado deixaria 0,42 GB e o servidor subiria e desceria sem parar.
    /// </summary>
    public long VideoMemoryToStart { get; init; } = 2_400_000_000;
    public long VideoMemoryToKeep { get; init; } = 500_000_000;
    public TimeSpan VideoMemoryInterval { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan WaitingInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Espera depois de descarregar por falta de memoria; cresce a cada vez seguida, para nao recarregar o modelo a toda hora no meio do jogo.</summary>
    public IReadOnlyList<TimeSpan> UnloadWaits { get; init; } = [TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];

    public TimeSpan StartLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Limite do aquecimento inteiro.</summary>
    public TimeSpan WarmupLimit { get; init; } = TimeSpan.FromSeconds(90);
    public IReadOnlyList<TimeSpan> RetryWaits { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>
    /// Depois delas, para o que pode passar sozinho (placa ocupada por um jogo carregando): a ultima se repete. Crescem
    /// porque numa placa que nunca da conta cada tentativa carrega o modelo a toa.
    /// </summary>
    public IReadOnlyList<TimeSpan> LongWaits { get; init; } = [TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1)];

    /// <summary>Pronto por este tempo antes de cair ou descarregar = a partida deu certo: as esperas voltam ao comeco da lista.</summary>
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
    private bool _gaveUp;
    /// <summary>Completada, a proxima tentativa sai ja, sem esperar a hora marcada.</summary>
    private TaskCompletionSource _hurry = new();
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
        _log = new AiServerLog(options.LogPath, options.LogOn);
    }

    /// <summary>Liga (ou tenta de novo ja, depois de uma falha, ate de dentro do aviso dela). Volta na hora; sem efeito se ja esta ligado.</summary>
    public void Start()
    {
        lock (_gate)
        {
            _hurry.TrySetResult();
            if (_disposed || (!_work.IsCompleted && !_stop.IsCancellationRequested && !_gaveUp)) return;
            _gaveUp = false;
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
            // CancelAsync, e nao Cancel: nada do que espera o cancelamento pode rodar aqui, com a trava na mao.
            _ = _stop.CancelAsync();
            if (_work.IsCompleted || _gaveUp)
            {
                var before = _work;
                _gaveUp = false;
                _work = Task.Run(async () =>
                {
                    await before.ConfigureAwait(false);
                    Set(new(AiServerState.Stopped));
                });
            }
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

    /// <summary>Falha final. Marcada antes do aviso: um ouvinte (ou quem ele acordar) ja pode chamar Start ou StopAsync.</summary>
    private void GiveUp(AiServerFailure failure, int? exitCode = null)
    {
        lock (_gate) _gaveUp = true;
        Set(new(AiServerState.Failed, failure, exitCode));
    }

    private async Task SuperviseAsync(CancellationToken ct)
    {
        try
        {
            for (int failures = 0, unloads = 0; ;)
            {
                ct.ThrowIfCancellationRequested();
                if (!File.Exists(_options.ServerExe) || !File.Exists(_options.ModelPath))
                {
                    GiveUp(AiServerFailure.MissingFiles);
                    return;
                }
                if (FreeVideoMemory() < _options.VideoMemoryToStart)
                {
                    Set(new(AiServerState.Waiting));
                    await Task.Delay(_options.WaitingInterval, ct).ConfigureAwait(false);
                    continue;
                }

                var (failure, exitCode, readyFor) = await RunOnceAsync(ct).ConfigureAwait(false);
                if (readyFor >= _options.StableAfter) failures = unloads = 0;
                if (failure == AiServerFailure.None)
                {
                    // Saiu para devolver a memoria de video ao jogo.
                    Set(new(AiServerState.Waiting));
                    await Task.Delay(_options.UnloadWaits[Math.Min(unloads++, _options.UnloadWaits.Count - 1)], ct).ConfigureAwait(false);
                    continue;
                }
                int late = failures - _options.RetryWaits.Count;
                if (failure == AiServerFailure.MissingLibrary || late >= 0 && (failure == AiServerFailure.CouldNotStart || _options.LongWaits.Count == 0))
                {
                    GiveUp(failure, exitCode);
                    return;
                }
                var wait = late < 0 ? _options.RetryWaits[failures] : _options.LongWaits[Math.Min(late, _options.LongWaits.Count - 1)];
                failures++;
                Task hurry;
                lock (_gate) hurry = (_hurry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
                Set(new(AiServerState.Failed, failure, exitCode, DateTimeOffset.Now + wait));
                using var sleep = CancellationTokenSource.CreateLinkedTokenSource(ct);
                await Task.WhenAny(hurry, Task.Delay(wait, sleep.Token)).ConfigureAwait(false);
                await sleep.CancelAsync().ConfigureAwait(false);
                // A pessoa pediu: as esperas voltam ao comeco.
                if (hurry.IsCompleted) failures = 0;
            }
        }
        catch (OperationCanceledException) { Set(new(AiServerState.Stopped)); }
        catch (Exception ex)
        {
            // Defeito nosso: a legenda do tempo 1 continua, e o estado diz que a IA parou.
            _log.Write($"defeito: {ex.GetType().Name}: {ex.Message}");
            GiveUp(AiServerFailure.CouldNotStart);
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
            long since = 0;
            TimeSpan ReadyFor() => since == 0 ? default : TimeSpan.FromMilliseconds(Environment.TickCount64 - since);
            // A memoria e vigiada desde a partida: um jogo pode abrir enquanto o modelo ainda carrega.
            using var life = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var memory = WaitMemoryRunsOutAsync(life);
            try
            {
                var endpoint = new AiEndpoint($"http://127.0.0.1:{port}", ChatProtocols.For(Path.GetFileName(_options.ModelPath)), ApiKey: key);
                var early = await WaitHealthyAsync(child, endpoint.BaseUrl, life.Token).ConfigureAwait(false);
                if (early == AiServerFailure.None)
                {
                    Set(new(AiServerState.Warming));
                    early = await WarmUpAsync(endpoint, life.Token).ConfigureAwait(false);
                }
                if (early != AiServerFailure.None) return (early, child.ExitCode, default);

                Volatile.Write(ref gameText, true);
                since = Environment.TickCount64;
                _endpoint = endpoint;
                Set(new(AiServerState.Ready));
                await child.Exited.WaitAsync(life.Token).ConfigureAwait(false);
                return (AiServerFailure.Crashed, child.ExitCode, ReadyFor());
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return (AiServerFailure.None, null, ReadyFor());
            }
            finally
            {
                _endpoint = null;
                _child = null;
                await life.CancelAsync().ConfigureAwait(false);
                await memory.ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Alterna as duas falas de aquecimento ate as duas sairem depressa. Na primeira vez numa pasta a placa ainda monta os programas
    /// dela pedido a pedido: sem isto, as primeiras falas do jogo estouravam todas o limite de 1 s. Se no fim nem a
    /// fala longa nem a curta cabem no limite, o servidor so ocuparia a placa. Uma das duas basta: com a placa ocupada por
    /// um jogo a longa passou de 1 s e a curta nao (medido), e as falas curtas ainda ganham com a IA.
    /// </summary>
    private async Task<AiServerFailure> WarmUpAsync(AiEndpoint endpoint, CancellationToken ct)
    {
        long end = Environment.TickCount64 + (long)_options.WarmupLimit.TotalMilliseconds;
        int quick = 0;
        TimeSpan last = TimeSpan.MaxValue, before;
        bool inTime = false;
        for (int round = 1; round <= WarmupRounds && quick < 2; round++)
        {
            var left = TimeSpan.FromMilliseconds(end - Environment.TickCount64);
            if (left <= TimeSpan.Zero) break;
            var translator = new ChatCompletionsTranslator(Http, () => endpoint, left);
            var result = await translator.TranslateAsync(round % 2 == 1 ? WarmupLine : ShortWarmupLine, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (result.Rejection is AiRejection.Unreachable or AiRejection.Http) return AiServerFailure.WarmupFailed;
            _log.Write($"aquecimento {round}: {result.Elapsed.TotalMilliseconds:F0} ms");
            (before, last) = (last, result.Rejection == AiRejection.Timeout ? TimeSpan.MaxValue : result.Elapsed);
            inTime = last < ChatCompletionsTranslator.LocalTimeout || before < ChatCompletionsTranslator.LocalTimeout;
            quick = last < ChatCompletionsTranslator.LocalTimeout / 2 ? quick + 1 : 0;
        }
        return inTime ? AiServerFailure.None : AiServerFailure.TooSlow;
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

    /// <summary>Cancela 'life' quando a folga de memoria de video acaba (duas medidas seguidas); termina quando 'life' termina.</summary>
    private async Task WaitMemoryRunsOutAsync(CancellationTokenSource life)
    {
        if (_options.FreeVideoMemory == null) return;
        try
        {
            for (int low = 0; low < 2;)
            {
                await Task.Delay(_options.VideoMemoryInterval, life.Token).ConfigureAwait(false);
                low = FreeVideoMemory() < _options.VideoMemoryToKeep ? low + 1 : 0;
            }
            _log.Write("sem folga de memoria de video: descarrega");
            await life.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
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

    /// <summary>
    /// Sorteada abaixo da faixa que o Windows distribui a quem pede "qualquer porta" (49152 em diante): entre conferir e
    /// o servidor abrir, outro programa podia levar uma daquelas.
    /// </summary>
    private static int FreePort()
    {
        for (int attempt = 1; ; attempt++)
        {
            using var probe = new TcpListener(IPAddress.Loopback, attempt <= 20 ? Random.Shared.Next(20_000, 48_000) : 0);
            try { probe.Start(); }
            catch (SocketException) when (attempt <= 20) { continue; }
            return ((IPEndPoint)probe.LocalEndpoint).Port;
        }
    }
}
