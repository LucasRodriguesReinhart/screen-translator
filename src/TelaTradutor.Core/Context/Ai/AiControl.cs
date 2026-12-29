using System.Net;
using System.Net.Http;

namespace TelaTradutor.Core.Context.Ai;

public sealed record AiControlOptions(string Root)
{
    public LocalAiCatalog Catalog { get; init; } = LocalAiCatalog.Official;
    /// <summary>Registro do servidor local, sem texto de tela; null = nao registra.</summary>
    public string? LogPath { get; init; }
    /// <summary>Perguntado a cada linha: a pessoa pediu o registro? Null = sempre.</summary>
    public Func<bool>? LogOn { get; init; }
    /// <summary>Onde Changed toca (a thread da interface); null = na de quem mudou.</summary>
    public SynchronizationContext? Ui { get; init; }
    public Func<long?>? FreeVideoMemory { get; init; } = VideoMemory.Free;
    /// <summary>Sem fala nova por este tempo, o servidor devolve a memoria da placa; a proxima fala o acorda.</summary>
    public TimeSpan SleepAfter { get; init; } = TimeSpan.FromMinutes(10);
    public TimeSpan Tick { get; init; } = TimeSpan.FromSeconds(15);
    public RefinerLimits Limits { get; init; } = new();
    /// <summary>Ajustes de teste: o servidor e o instalador de mentira.</summary>
    public Func<LocalAiServerOptions, LocalAiServerOptions> Server { get; init; } = o => o;
    public Func<LocalAiCatalog, HttpClient, LocalAiInstaller> Installer { get; init; } = (catalog, http) => new LocalAiInstaller(catalog, http);
}

/// <summary>
/// A IA para o resto do programa: instala, sobe e desce o servidor conforme as preferencias e a traducao, e diz a
/// pagina o que esta acontecendo. Existe uma so, do abrir ao fechar. O servidor local vive enquanto a traducao esta
/// ligada com a IA local escolhida, e so ai (ou durante um teste).
/// </summary>
public sealed class AiControl : IAiControl, IContextTranslator, IAsyncDisposable
{
    /// <summary>As preferencias que mudam a IA, lidas de uma vez: as threads de fundo nunca olham as do usuario pela metade.</summary>
    private sealed record Choice(ContextAiMode Mode, LocalAiModel Model, string Target, string Source, AiEndpoint? Custom, string? Problem)
    {
        public string? CustomId => Custom == null ? null : $"{Custom.BaseUrl}|{Custom.Model}";
    }

    private readonly SettingsService _settings;
    private readonly GameContext _game;
    private readonly DiagnosticsService _diagnostics;
    private readonly AiControlOptions _options;
    private readonly LocalAiInstaller _installer;
    private readonly HttpClient _customHttp = new(new SocketsHttpHandler { Proxy = AiAddress.Proxy, AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(4) });
    private readonly ChatCompletionsTranslator _local, _custom;
    private readonly Timer _timer;

    private readonly object _gate = new();
    private volatile Choice _choice;
    private volatile LocalAiServer? _server;
    private LocalAiModel? _serverModel;
    /// <summary>O servidor deve estar no ar. Muda so em Follow, e e a mudanca que o liga ou desliga.</summary>
    private bool _wanted;
    private bool _on, _testing, _removing, _disposed;
    private volatile bool _asleep;
    /// <summary>Quando alguem pediu a IA por ultimo (ligar, testar, instalar...): a espera por falas conta dai.</summary>
    private long _wokenAt;
    private AiInstallation? _installed;
    private CancellationTokenSource? _installing;
    private AiView? _progress, _installProblem;
    private string? _note;
    private volatile AiView _view = new(AiPhase.Off);

    public AiControl(SettingsService settings, GameContext game, DiagnosticsService diagnostics, AiControlOptions options)
    {
        (_settings, _game, _diagnostics, _options) = (settings, game, diagnostics, options);
        // Download: sem limite para o arquivo inteiro (1,3 GB); o instalador ja cuida de ligacao parada.
        var downloads = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15), AutomaticDecompression = DecompressionMethods.None }) { Timeout = Timeout.InfiniteTimeSpan };
        _installer = options.Installer(options.Catalog, downloads);
        _local = new ChatCompletionsTranslator(LocalAiServer.Http, () => _server?.Endpoint);
        _custom = new ChatCompletionsTranslator(_customHttp, () => _choice?.Custom);
        _choice = Read();
        Refiner = new ContextRefiner(game, this, Model, diagnostics, options.Limits, RestartServer,
            () => settings.Current is { FastCaption: true, ContextAi: not ContextAiMode.Off });
        Refiner.StateChanged += Publish;
        Refiner.SpeechSeen += Wake;
        _timer = new Timer(_ => FallAsleep(), null, Timeout.Infinite, Timeout.Infinite);
        _settings.Saved += OnSaved;
        Publish();
    }

    /// <summary>A segunda etapa, para dar ao LiveTranslator.</summary>
    public ContextRefiner Refiner { get; }

    public AiView View => _view;
    public event Action? Changed;

    public string? GameNote => _game.Note;
    public string? SetGameNote(string? text, string? game = null) => _game.SetNote(text, game);

    // ---------------------------------------------------------------- vida

    /// <summary>A traducao ligou: com a IA local, o servidor sobe em segundo plano.</summary>
    public void TranslationOn()
    {
        lock (_gate)
        {
            // O motivo de um teste antigo nao vale para esta vez.
            (_on, _note) = (true, null);
            KeepAwake();
        }
        _timer.Change(_options.Tick, _options.Tick);
        Follow();
    }

    /// <summary>A traducao desligou: o servidor encerra em segundo plano.</summary>
    public void TranslationOff()
    {
        lock (_gate) (_on, _asleep) = (false, false);
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        Follow();
    }

    /// <summary>Com a trava na mao.</summary>
    private void KeepAwake() => (_asleep, _wokenAt) = (false, Environment.TickCount64);

    private void OnSaved()
    {
        var choice = Read();
        lock (_gate)
        {
            if (choice == _choice) return;
            if (choice.Mode != _choice.Mode || choice.Model != _choice.Model) _installProblem = null;
            (_choice, _note) = (choice, null);
            KeepAwake();
        }
        Refiner.ModelChanged();
        Refiner.Resume();
        Follow();
    }

    private Choice Read()
    {
        var s = _settings.Current;
        var model = _options.Catalog.Models.FirstOrDefault(m => m.Id == s.ContextAiModel) ?? _options.Catalog.Default;
        AiEndpoint? custom = null;
        string? problem = null;
        if (s.ContextAi == ContextAiMode.Custom)
        {
            problem = AiAddress.Missing(s);
            if (problem == null) custom = AiEndpoint.Custom(s.ContextAiBaseUrl.Trim(), s.ContextAiModelName.Trim(), s.ContextAiKey);
        }
        return new Choice(s.ContextAi, model, s.TargetLanguage, s.SourceLanguage, custom, problem);
    }

    /// <summary>Quem atende agora, para o ciclo. So le: nunca espera uma trava que outra thread segure.</summary>
    private string? Model()
    {
        var choice = _choice;
        return choice.Mode switch
        {
            ContextAiMode.Local when _server?.Endpoint != null => choice.Model.Id,
            ContextAiMode.Custom => choice.CustomId,
            _ => null,
        };
    }

    async Task<AiResult> IContextTranslator.TranslateAsync(AiRequest request, CancellationToken ct)
    {
        var result = await (_choice.Mode == ContextAiMode.Custom ? _custom : _local).TranslateAsync(request, ct).ConfigureAwait(false);
        if (result.Accepted)
        {
            // Respondeu: o motivo do ultimo teste que falhou ja passou.
            lock (_gate) _note = null;
            Publish();
        }
        return result;
    }

    /// <summary>So nos pares medidos, tambem com o servidor da pessoa.</summary>
    private static bool PairFits(Choice c) => AiLanguages.IsMeasured(AiLanguages.Source(c.Source == "auto" ? "ja" : c.Source), AiLanguages.Target(c.Target));

    private AiInstallation Installed => _installed ??= _installer.Probe(_options.Root);

    /// <summary>Liga ou desliga o servidor conforme o que se quer agora. Nada aqui espera.</summary>
    private void Follow()
    {
        lock (_gate)
        {
            var choice = _choice;
            bool want = !_disposed && !_removing && choice.Mode == ContextAiMode.Local && (_on || _testing) && !_asleep &&
                        _installing == null && PairFits(choice) && Installed.Ready(choice.Model);
            if (want && _serverModel != choice.Model)
            {
                var old = _server;
                if (old != null) old.StatusChanged -= OnServer;
                var fresh = new LocalAiServer(_options.Server(new LocalAiServerOptions(LocalAiInstaller.ServerExe(_options.Root), LocalAiInstaller.ModelPath(_options.Root, choice.Model))
                {
                    LogPath = _options.LogPath, LogOn = _options.LogOn, FreeVideoMemory = _options.FreeVideoMemory,
                }));
                fresh.StatusChanged += OnServer;
                (_server, _serverModel, _wanted) = (fresh, choice.Model, true);
                // Um modelo por vez na placa: o novo so sobe depois que o antigo saiu.
                _ = Task.Run(async () =>
                {
                    if (old != null) await old.DisposeAsync().ConfigureAwait(false);
                    lock (_gate) if (_wanted && _server == fresh) fresh.Start();
                });
            }
            else if (want != _wanted)
            {
                _wanted = want;
                if (want) _server!.Start();
                else _ = _server!.StopAsync();
            }
        }
        Publish();
    }

    private void OnServer(AiServerStatus status)
    {
        if (status.State == AiServerState.Failed) _diagnostics.Log($"IA local: {status.Failure}{(status.ExitCode is { } code ? $", saída 0x{code:X8}" : "")}.");
        if (status.Failure == AiServerFailure.MissingFiles) lock (_gate) _installed = null;
        if (status.State == AiServerState.Ready) lock (_gate) _note = null;
        Publish();
    }

    /// <summary>O servidor responde fora do tempo mesmo depois das pausas: comeca de novo.</summary>
    private bool RestartServer()
    {
        lock (_gate)
        {
            if (!_wanted || _choice.Mode != ContextAiMode.Local || _server is not { } server) return false;
            _diagnostics.Log("IA local: sem resposta a tempo depois das pausas; o servidor vai ser religado.");
            _ = server.StopAsync();
            server.Start();
            return true;
        }
    }

    private void FallAsleep()
    {
        lock (_gate)
        {
            if (!_on || _asleep || _testing || _installing != null ||
                Environment.TickCount64 - Math.Max(Refiner.LastSpeechAt, _wokenAt) < _options.SleepAfter.TotalMilliseconds) return;
            _asleep = true;
        }
        Follow();
    }

    private void Wake()
    {
        if (!_asleep) return;
        // Chega na thread do ciclo: ligar o servidor pode olhar o disco.
        _ = Task.Run(() =>
        {
            lock (_gate) _asleep = false;
            Follow();
        });
    }

    // ---------------------------------------------------------------- instalar, trazer, remover

    public async Task InstallAsync() => await InstallAsync(null).ConfigureAwait(false);

    public Task<string?> ImportAsync(string folder) => InstallAsync(folder);

    private async Task<string?> InstallAsync(string? folder)
    {
        CancellationTokenSource cancel;
        LocalAiModel model;
        lock (_gate)
        {
            if (_installing != null || _removing || _disposed) return "Já há uma instalação em andamento.";
            _installing = cancel = new CancellationTokenSource();
            model = _choice.Model;
            (_installProblem, _note) = (null, null);
            _progress = new AiView(AiPhase.Downloading, folder == null ? null : Copying, 0, MissingBytes(model));
        }
        // O modelo pode estar em uso (reinstalar o servidor por baixo dele falharia).
        Follow();
        if (_server is { } server) await server.StopAsync().ConfigureAwait(false);
        var progress = new Progress(p => Show(p, folder != null));
        var result = folder == null
            ? await _installer.InstallAsync(_options.Root, model, progress, cancel.Token).ConfigureAwait(false)
            : await _installer.ImportAsync(folder, _options.Root, model, progress, cancel.Token).ConfigureAwait(false);
        var message = result.Ok ? null : Explain(result, folder != null);
        if (!result.Ok && result.Error != AiInstallError.Canceled) _diagnostics.Log($"IA local, instalação: {result.Error} {result.File} {result.Detail}".TrimEnd());
        lock (_gate)
        {
            (_installing, _progress, _installed) = (null, null, null);
            KeepAwake();
            // O arquivo errado pede outro download; o resto continua "falta instalar", com o motivo.
            if (result.Error is AiInstallError.WrongFile or AiInstallError.BadArchive) _installProblem = new AiView(AiPhase.Damaged, message);
            else if (result.Error != AiInstallError.Canceled) _note = message;
        }
        Follow();
        return message;
    }

    private const string Copying = "Copiando os arquivos.";

    private long MissingBytes(LocalAiModel model) =>
        (Installed.Server ? 0 : _options.Catalog.ServerPackage.Bytes) + (Installed.Models.Contains(model) ? 0 : model.File.Bytes);

    /// <summary>O andamento vem de uma thread do pool, em ordem; o Progress do .NET o entregaria fora dela.</summary>
    private sealed class Progress(Action<AiInstallProgress> show) : IProgress<AiInstallProgress>
    {
        public void Report(AiInstallProgress value) => show(value);
    }

    private void Show(AiInstallProgress p, bool importing)
    {
        lock (_gate)
        {
            if (_installing == null) return;
            _progress = new AiView(p.Phase is AiInstallPhase.Downloading or AiInstallPhase.Copying ? AiPhase.Downloading : AiPhase.Verifying,
                p.Phase switch { AiInstallPhase.Copying => Copying, AiInstallPhase.Extracting => "Preparando o servidor.", _ => null }, p.Done, p.Total);
        }
        Publish();
    }

    public void CancelInstall()
    {
        lock (_gate) _ = _installing?.CancelAsync();
    }

    public async Task<string?> RemoveAsync()
    {
        lock (_gate)
        {
            if (_installing != null) return "Cancele a instalação antes de remover.";
            if (_removing || _disposed) return "A remoção já está em andamento.";
            _removing = true;
        }
        Follow();
        if (_server is { } server) await server.StopAsync().ConfigureAwait(false);
        var result = await _installer.UninstallAsync(_options.Root).ConfigureAwait(false);
        if (!result.Ok) _diagnostics.Log($"IA local, remoção: {result.Error} {result.Detail}".TrimEnd());
        lock (_gate) (_removing, _installed, _installProblem, _note) = (false, null, null, null);
        Follow();
        return result.Ok ? null : "Não foi possível apagar todos os arquivos da IA. Feche outros programas que possam estar usando a pasta e tente de novo.";
    }

    private static string Explain(AiInstallResult result, bool importing) => result.Error switch
    {
        AiInstallError.Canceled => "Instalação cancelada.",
        AiInstallError.Network => "A conexão caiu. O que já veio ficou guardado: tente de novo para continuar.",
        AiInstallError.Http => "O site dos arquivos recusou o pedido. Tente mais tarde.",
        AiInstallError.WrongFile when importing => "O arquivo dessa pasta é diferente do original e não foi usado.",
        AiInstallError.WrongFile or AiInstallError.BadArchive => "O arquivo veio diferente do original e foi apagado. Baixe de novo.",
        AiInstallError.DiskFull => $"Falta espaço no disco: são precisos {result.NeededBytes / 1e9:0.0} GB livres.",
        AiInstallError.InUse => "Os arquivos da IA estão em uso por outro programa. Feche-o e tente de novo.",
        AiInstallError.NotFound => $"Não achei {result.File} nessa pasta.",
        AiInstallError.FolderTaken => "A pasta da IA tem arquivos de outro programa. Nada foi mexido.",
        _ => "O Windows não deixou gravar na pasta da IA.",
    };

    // ---------------------------------------------------------------- testar

    // Fala inventada da prova. A primeira legenda e a que o Google deu a ela, sem contexto, em 28/12/2026.
    private static readonly AiRequest Sample = new("ja", "pt-BR", "空いてるよ。一人で来たのかい？", "宿屋の主人",
        [new("ミオリ", "こんばんは。部屋は空いてますか？", "Boa noite. Tem quarto vago?")], [new("ミオリ", "Miori", AiGender.Feminine)], null);
    private const string SampleSpeaker = "Dono da pousada, falando com a Miori", SampleBefore = "Está vazio. Você veio sozinho?";

    public async Task<AiSample?> TestAsync()
    {
        lock (_gate)
        {
            if (_testing || _disposed || _installing != null || _removing || _choice.Mode == ContextAiMode.Off || !PairFits(_choice)) return null;
            (_testing, _note) = (true, null);
            KeepAwake();
        }
        Follow();
        try
        {
            if (_choice.Mode == ContextAiMode.Local && !await WaitReadyAsync().ConfigureAwait(false)) return null;
            AiResult result = null!;
            // Duas chances: a primeira pode dividir a vez com uma fala do jogo.
            for (int attempt = 0; attempt < 2 && result is not { Accepted: true }; attempt++)
                result = await ((IContextTranslator)this).TranslateAsync(Sample with { TargetLanguage = _choice.Target }, default).ConfigureAwait(false);
            if (result.Accepted) return new AiSample(SampleSpeaker, Sample.Text, SampleBefore, result.Text!, result.Elapsed.TotalMilliseconds);
            lock (_gate)
                _note = result.Rejection switch
                {
                    AiRejection.Timeout => "A IA não respondeu a tempo: a placa pode estar ocupada.",
                    AiRejection.Unreachable => "O servidor da IA não respondeu.",
                    AiRejection.Http => HttpProblem(result.HttpStatus),
                    _ => "A resposta da IA não serviu para uma legenda.",
                };
            return null;
        }
        finally
        {
            lock (_gate)
            {
                _testing = false;
                KeepAwake();
            }
            Follow();
        }
    }

    /// <summary>Pronto, ou nao vai ficar (falhou, sem memoria, faltam arquivos): o motivo ja esta em View.</summary>
    private async Task<bool> WaitReadyAsync()
    {
        // A partida e o aquecimento ja tem limites proprios (2 min e 90 s).
        for (long end = Environment.TickCount64 + 240_000; Environment.TickCount64 < end; await Task.Delay(100).ConfigureAwait(false))
        {
            if (_server?.Endpoint != null) return true;
            bool wanted;
            lock (_gate) wanted = _wanted;
            if (!wanted) return false;
            var status = _server?.Status;
            if (status?.State is AiServerState.Failed or AiServerState.Waiting)
            {
                // Desligar o servidor do teste apaga o estado dele: o motivo fica escrito.
                lock (_gate) _note = status.State == AiServerState.Waiting ? "Falta memória de vídeo livre para a IA agora." : Explain(status.Failure);
                return false;
            }
        }
        lock (_gate) _note = "A IA demorou demais para ficar pronta.";
        return false;
    }

    public void Retry()
    {
        lock (_gate)
        {
            (_note, _installProblem, _installed) = (null, null, null);
            KeepAwake();
            if (_wanted) _server?.Start();
        }
        Refiner.Resume();
        Follow();
    }

    // ---------------------------------------------------------------- o que a pagina mostra

    private void Publish()
    {
        lock (_gate)
        {
            var view = Compose();
            if (view == _view) return;
            _view = view;
            // Na ordem das mudancas: o Post so enfileira.
            if (_options.Ui is { } ui)
            {
                if (!_disposed) ui.Post(_ => Changed?.Invoke(), null);
                return;
            }
        }
        Changed?.Invoke();
    }

    /// <summary>A mensagem de Idle quando o servidor desceu por falta de falas. Outra mensagem ali e o motivo de um teste que nao deu certo.</summary>
    public const string Resting = "Descansando: volta quando aparecer uma fala.";

    /// <summary>
    /// Off e PairUnsupported levam o que ja esta instalado (DoneBytes) do que a IA ocupa (TotalBytes): a pagina so
    /// oferece apagar o que existe. NotInstalled e Off trazem em Message por que a ultima instalacao nao terminou.
    /// </summary>
    private AiView Compose()
    {
        if (_progress is { } progress) return progress;
        var choice = _choice;
        AiView Sized(AiView view)
        {
            long total = _options.Catalog.ServerPackage.Bytes + choice.Model.File.Bytes;
            return view with { DoneBytes = total - MissingBytes(choice.Model), TotalBytes = total };
        }
        if (choice.Mode == ContextAiMode.Off) return Sized(new AiView(AiPhase.Off, _installProblem?.Message ?? _note));
        bool custom = choice.Mode == ContextAiMode.Custom;
        AiView As(AiPhase phase, string? message = null) => new(phase, message ?? _note, Custom: custom);
        if (custom && choice.Problem != null) return As(AiPhase.Failed, choice.Problem);
        if (!PairFits(choice)) return custom ? As(AiPhase.PairUnsupported) : Sized(As(AiPhase.PairUnsupported));
        if (!custom)
        {
            if (_installProblem != null) return _installProblem;
            if (!Installed.Ready(choice.Model)) return new AiView(AiPhase.NotInstalled, _note, Installed.PartialBytes, MissingBytes(choice.Model));
        }
        if (_asleep) return As(AiPhase.Idle, Resting);
        if (!custom)
        {
            var status = _server?.Status;
            if (!_wanted) return As(AiPhase.Idle);
            if (status?.State == AiServerState.Waiting) return As(AiPhase.WaitingMemory);
            if (status?.State == AiServerState.Failed) return As(AiPhase.Failed, Explain(status.Failure) + NextTry(status.NextTry));
            if (status?.State != AiServerState.Ready) return As(AiPhase.Loading);
        }
        else if (!_on) return As(AiPhase.Idle);

        var state = Refiner.State;
        // Arredondado: a pagina nao precisa piscar por 3 ms.
        double? typical = state.TypicalMs is { } ms ? Math.Round(ms / 10) * 10 : null;
        if (custom && state.HttpStatus is not (0 or 429)) return As(AiPhase.Failed, HttpProblem(state.HttpStatus));
        return (state.Paused || state.Slow ? As(AiPhase.Busy) : As(AiPhase.Ready)) with { TypicalMs = typical };
    }

    /// <summary>As esperas longas dizem a hora: "sozinho" parece "ja", e podem faltar 60 minutos.</summary>
    public static string NextTry(DateTimeOffset? at) => at is not { } time ? ""
        : time - DateTimeOffset.Now < TimeSpan.FromMinutes(3) ? " Vou tentar de novo sozinho." : $" Vou tentar de novo sozinho às {time.LocalDateTime:HH:mm}.";

    private static string HttpProblem(int status) => status switch
    {
        401 or 403 => "O servidor não aceitou a chave.",
        404 => "O servidor não conhece esse endereço ou esse modelo.",
        429 => "O servidor pediu para esperar: o limite de uso acabou por agora.",
        _ => $"O servidor recusou o pedido (código {status}).",
    };

    private static string Explain(AiServerFailure failure) => failure switch
    {
        AiServerFailure.MissingFiles => "Faltam arquivos da IA. Instale de novo.",
        AiServerFailure.MissingLibrary => "O Windows não achou uma parte que a IA usa (o Visual C++ da Microsoft).",
        AiServerFailure.TooSlow => "A placa de vídeo não responde rápido o bastante para as legendas.",
        AiServerFailure.ExitedEarly => "A IA não conseguiu usar a placa de vídeo.",
        AiServerFailure.StartTimeout => "A IA demorou demais para carregar.",
        AiServerFailure.Crashed => "A IA parou de repente.",
        _ => "A IA não conseguiu começar.",
    };

    /// <summary>
    /// Fechamento do programa: o servidor encerra antes de voltar. Um download em andamento NAO e cancelado (cancelar
    /// apaga o que veio): ele morre com o programa, e da proxima vez continua dali.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        LocalAiServer? server;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _wanted = false;
            server = _server;
        }
        _settings.Saved -= OnSaved;
        await _timer.DisposeAsync().ConfigureAwait(false);
        if (server != null)
        {
            try { await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
        _customHttp.Dispose();
    }
}
