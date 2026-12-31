using System.Diagnostics;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Translation;

public enum ServiceHealth { Unknown, Online, RateLimited, Offline, BadCredentials }

/// <summary>
/// Fila de traducao: cache, sem pedidos repetidos, lotes, concorrencia limitada,
/// espera crescente apos falhas e descarte do que ja saiu da tela.
/// </summary>
public sealed class TranslationService : IAsyncDisposable
{
    /// <summary>O texto, o idioma de origem pedido (null = o servico detecta) e os termos do jogo que ele tem.</summary>
    private readonly record struct Request(string Text, string? Source, TermHits? Terms);

    private const int MaxTracked = 256;

    private readonly ITranslationProvider _provider;
    /// <summary>A segunda opiniao: responde a "traduzir de novo" e, com _improve, refaz o que o principal ja mostrou. null = nao ha.</summary>
    private readonly ITranslationProvider? _second;
    private readonly bool _improve;
    private readonly string? _source;
    private readonly string _target;
    private readonly LruCache<string, TranslationResult> _cache;
    private readonly SessionLanguage _ownSession = new();
    private readonly bool _useSession;
    private readonly GameContext? _game;
    private int _retranslated;
    private readonly object _gate = new();
    private readonly LinkedList<Request> _queue = new();
    private readonly HashSet<Request> _inFlight = new();
    private readonly HashSet<Request> _queued = new();
    /// <summary>Por molde de numeros, o pedido que vai ensina-lo; os outros valores do molde esperam por ele.</summary>
    private readonly Dictionary<string, Request> _teaching = new(StringComparer.Ordinal);
    /// <summary>Moldes que o tradutor nao devolveu com os numeros no lugar: cada valor e pedido a parte.</summary>
    private readonly HashSet<string> _noTemplate = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task[] _workers;
    private long _blockedUntil;
    /// <summary>Textos cujo idioma nao pode ser baixado agora, e ate quando esperar para tentar de novo.</summary>
    private readonly Dictionary<string, long> _held = new(StringComparer.Ordinal);
    private const int HoldMs = 15_000;
    private readonly Dictionary<string, int> _emptyReplies = new(StringComparer.Ordinal);
    private int _failures;
    private long _lastRequestAt = Environment.TickCount64;

    /// <summary>Tempo sem pedidos a partir do qual vale conferir a conexao.</summary>
    public int WarmUpAfterMs { get; init; } = 45_000;
    public ServiceHealth Health { get; private set; } = ServiceHealth.Unknown;
    public string? LastError { get; private set; }
    public string ProviderName => _provider.Name;
    public int Completed { get; private set; }
    public int Pending { get { lock (_gate) return _queue.Count + _inFlight.Count; } }

    /// <summary>Chamado (em thread de fundo) quando chegam traducoes ou um erro.</summary>
    public event Action? Changed;
    public event Action<double, int>? BatchTimed;

    public TranslationService(ITranslationProvider provider, string? source, string target,
        LruCache<string, TranslationResult> cache, int concurrency = 2, bool sessionLanguage = SessionLanguage.Enabled,
        GameContext? game = null, ITranslationProvider? second = null, bool improve = false)
    {
        _second = second;
        _improve = improve && second != null;
        _game = game;
        _provider = provider;
        _source = source;
        _target = target;
        _cache = cache;
        // Com o japones como destino nao ha o que fixar: pedido "de japones para japones", o texto
        // chines de um jogo que tambem mostra kana voltaria igual e ficaria sem traducao.
        bool toJapanese = target.Split('-')[0].Equals("ja", StringComparison.OrdinalIgnoreCase);
        _useSession = sessionLanguage && source == null && !toJapanese;
        _workers = Enumerable.Range(0, concurrency).Select(_ => Task.Run(WorkAsync)).Concat(_improve ? [Task.Run(ImproveAsync)] : []).ToArray();
        // A conexao abre enquanto o reconhecimento de texto carrega: a primeira fala ja a encontra pronta.
        _ = provider.WarmUpAsync(_cts.Token);
        if (_improve) _ = second!.WarmUpAsync(_cts.Token);
    }

    /// <summary>
    /// Ha uma fala se formando na tela: vai haver pedido dentro de instantes. Depois de um tempo sem
    /// pedidos, confere a conexao desde ja (sem texto, uma vez por periodo parado), e a fala nao
    /// espera uma conexao nova quando ficar completa.
    /// </summary>
    public void Expect()
    {
        long now = Environment.TickCount64, last = Volatile.Read(ref _lastRequestAt);
        if (now - last < WarmUpAfterMs || Interlocked.CompareExchange(ref _lastRequestAt, now, last) != last) return;
        _ = _provider.WarmUpAsync(_cts.Token);
    }

    /// <summary>O idioma do jogo em uso: cada jogo tem o seu. null = o idioma de origem ja esta decidido.</summary>
    private SessionLanguage? Session => !_useSession ? null : _game?.Language ?? _ownSession;

    /// <summary>Se o jogo se mostrou japones agora, o que ja esta na tela so em kanji precisa ser conferido.</summary>
    private void Observe(string text)
    {
        if (Session?.Observe(text) == true) Interlocked.Increment(ref _retranslated);
    }

    public bool UsingBackup => _provider.UsingBackup;
    /// <summary>O idioma que esta sendo baixado para traduzir, se ha um.</summary>
    public PackProgress? Downloading => _provider.Downloading;

    private Request Plain(string text) => new(text, _source ?? Session?.SourceFor(text), null);

    /// <summary>O idioma de origem que este texto tem no pedido: o escolhido pela pessoa ou o que a sessao mostrou; null = o servico detecta.</summary>
    public string? SourceOf(string text) => RequestFor(text).Source;

    /// <summary>
    /// A primeira legenda deste texto ja sai com os nomes do jogo escritos nele. A IA so entra depois disso: foi sobre
    /// uma legenda assim que ela foi medida. A reserva recebe so os textos: a legenda dela nao conta.
    /// </summary>
    public bool WritesNames(string text) => _game?.Find(text) == null ||
        _provider.AppliesTerms && !(Lookup(text, RequestFor(text), out var result) ? result.FromBackup : _provider.UsingBackup);

    private Request RequestFor(string text)
    {
        var plain = Plain(text);
        if (!_provider.AppliesTerms || _game?.Find(text) is not { } terms) return plain;
        // Com o termo ja em letras latinas, um texto curto foi dado como "ja em portugues" e ficava
        // sem legenda (2 de 8). Com o idioma de origem dito, isso some (12 de 12).
        return plain with { Source = plain.Source ?? SourceOf(text, terms), Terms = terms };
    }

    /// <summary>
    /// Texto so de ideogramas com um termo: chines se a escrita e a simplificada, japones se a lista do
    /// jogo tem kana; sem nenhuma das provas o servico decide, como faria sem o termo.
    /// </summary>
    private string? SourceOf(string text, TermHits terms) =>
        terms.Asian != "zh-CN" || SessionLanguage.IsChinese(text) ? terms.Asian : _game!.Active.ShowsJapanese ? "ja" : null;

    private string Key(string text, Request request) => CacheKey.Make(_provider.CacheId, request.Source, _target, text, request.Terms?.Fingerprint);

    /// <summary>Chave do molde de numeros deste pedido, ou null se o texto nao tem numeros.</summary>
    private string? TemplateKey(Request request) =>
        // "Unit 2" na lista: o numero faz parte do nome, e o molde o poria no lugar errado.
        request.Terms is { HaveDigits: true } ? null :
        NumberTemplate.Pattern(request.Text, _target) is { } pattern ? Key(pattern, request) : null;

    /// <summary>Muda quando a traducao de um texto ja respondido pode ser outra (termo, correcao, "traduzir de novo").</summary>
    public int Revision => Volatile.Read(ref _retranslated) + (_game?.Version ?? 0);

    /// <summary>
    /// A traducao deste texto, se ja existe: a correcao da pessoa ganha de tudo, depois o termo que e
    /// o texto inteiro, depois o que os servicos ja responderam.
    /// </summary>
    public bool TryGetCached(string text, out TranslationResult result)
    {
        // Texto ja guardado nunca entra na fila, mas tambem mostra em que idioma a sessao esta.
        Observe(text);
        return Lookup(text, RequestFor(text), out result);
    }

    private bool Lookup(string text, Request request, out TranslationResult result)
    {
        if (_game?.Active is not { } active) return TryGetCached(request, out result);
        if ((active.Corrected(text, _target) ?? active.NamesOnly(text)) is { } chosen)
        {
            result = new TranslationResult(chosen, null) { Pinned = true };
            return true;
        }
        var terms = request.Terms ?? _game.Find(text);
        if (terms == null) return TryGetCached(request, out result);
        if (!TryGetCached(request, out result) &&
            // Traduzido antes de o termo existir: se o nome ja saiu certo, nao ha o que pedir de novo.
            !(request.Terms != null && TryGetCached(Plain(text), out result) && terms.KeptIn(terms.Repair(result.Text), exact: true))) return false;
        result = result with { Text = terms.Repair(result.Text) };
        return true;
    }

    /// <summary>
    /// "Traduzir de novo": o mesmo servico daria a mesma resposta, entao pergunta ao outro da cadeia
    /// (e, na vez seguinte, volta ao primeiro). A resposta fica no lugar da anterior nesta sessao; o
    /// que esta na tela e trocado no proximo ciclo. Devolve a traducao, ou null se veio vazia; falha
    /// do servico sai como TranslationException, com a mensagem pronta para mostrar. Pedir outra vez
    /// antes de a resposta chegar espera a mesma resposta.
    /// </summary>
    public Task<string?> RetranslateAsync(string text, CancellationToken ct = default) => Once(text, () => AskAgainAsync(text, ct));

    /// <summary>
    /// "Traduzir de novo" com a legenda da IA na tela: a deste servico a pessoa ainda nao viu. Se ela esta guardada ou a
    /// caminho, e so mostra-la; se nao serve (serves), vale perguntar ao outro da cadeia.
    /// </summary>
    public Task<string?> RevealAsync(string text, Func<TranslationResult, bool> serves, CancellationToken ct = default) => Once(text, async () =>
    {
        long until = Environment.TickCount64 + 15_000;
        TranslationResult result;
        while (!TryGetCached(text, out result))
        {
            if (!IsPending(text) || Environment.TickCount64 > until) return await AskAgainAsync(text, ct, first: true).ConfigureAwait(false);
            await Task.Delay(50, ct).ConfigureAwait(false);
        }
        if (!serves(result)) return await AskAgainAsync(text, ct).ConfigureAwait(false);
        Interlocked.Increment(ref _retranslated);
        Changed?.Invoke();
        return result.Text;
    });

    private Task<string?> Once(string text, Func<Task<string?>> ask)
    {
        lock (_asking)
        {
            if (_asking.TryGetValue(text, out var running)) return running;
            var task = Task.Run(async () =>
            {
                try { return await ask().ConfigureAwait(false); }
                finally { lock (_asking) _asking.Remove(text); }
            });
            return _asking[text] = task;
        }
    }

    /// <summary>first: a este servico, e nao ao outro.</summary>
    private async Task<string?> AskAgainAsync(string text, CancellationToken ct, bool first = false)
    {
        if (Health == ServiceHealth.RateLimited && Environment.TickCount64 < Volatile.Read(ref _blockedUntil))
            throw new TranslationException(LastError ?? "Limite de uso atingido.", rateLimited: true);
        var request = RequestFor(text);
        var key = Key(text, request);
        bool other = !first && !(TryGetCached(request, out var current) && current.OtherEngine) && (_provider.HasAlternative || _second != null);
        // Com a da segunda opiniao ja na tela, a que a pessoa ainda nao viu e a do principal.
        var second = other && !_provider.HasAlternative && !_cache.TryGet(key + BetterMark, out _) ? _second : null;
        var source = request.Source ?? (TextFilters.GuessLanguage(text) is "ja" or "ko" ? TextFilters.GuessLanguage(text) : null);
        var asked = new[] { new TermedText(text, request.Terms) };
        var result = (second != null ? await second.AskAsync(asked, source, _target, ct).ConfigureAwait(false)
            : other && _provider.HasAlternative ? await _provider.AskAlternativeAsync(asked, source, _target, ct).ConfigureAwait(false)
            : await _provider.AskAsync(asked, source, _target, ct).ConfigureAwait(false))[0];
        if (string.IsNullOrWhiteSpace(result.Text)) return null;
        // A do outro servico fica ao lado da primeira, e nao no lugar: e a primeira que vai para o arquivo.
        if (!other) _cache.Remove(key + OtherMark);
        _cache.Add(other ? key + OtherMark : key, result with { OtherEngine = other, DetectedLanguage = result.DetectedLanguage ?? source });
        Interlocked.Increment(ref _retranslated);
        Changed?.Invoke();
        return request.Terms?.Repair(result.Text) ?? result.Text;
    }

    /// <summary>No fim da chave: a traducao que a pessoa pediu ao outro servico.</summary>
    private const string OtherMark = "\u0005";
    /// <summary>No fim da chave: a segunda opiniao que veio sozinha, no lugar da primeira.</summary>
    private const string BetterMark = "\u0006";
    private readonly Dictionary<string, Task<string?>> _asking = new(StringComparer.Ordinal);

    private bool TryGetCached(Request request, out TranslationResult result)
    {
        var exact = Key(request.Text, request);
        if (_cache.TryGet(exact + OtherMark, out result) || _cache.TryGet(exact + BetterMark, out result)) return true;
        if (!_cache.TryGet(exact, out result))
        {
            // O mesmo texto com outros numeros ("HP 119 / 300" depois de "HP 120 / 300"): o molde responde na hora.
            if (TemplateKey(request) is not { } key || !_cache.TryGet(key, out var template) ||
                NumberTemplate.Fill(template.Text, request.Text) is not { } filled) return false;
            result = template with { Text = filled };
        }
        // O que a reserva traduziu so vale enquanto ela responde: com o principal de volta, o texto e
        // pedido a ele, e a traducao da reserva nao fica no lugar da melhor pelo resto da sessao.
        return !result.FromBackup || _provider.UsingBackup;
    }

    /// <summary>True se o texto esta na fila, sendo traduzido ou esperando o molde de outro valor.</summary>
    public bool IsPending(string text)
    {
        var request = RequestFor(text);
        lock (_gate)
            return _queued.Contains(request) || _inFlight.Contains(request) ||
                   TemplateKey(request) is { } template && _teaching.ContainsKey(template);
    }

    /// <summary>
    /// Substitui a fila pelo que esta visivel agora, na ordem de prioridade. Textos
    /// que sairam da tela e ainda nao foram enviados sao cancelados.
    /// </summary>
    public void SetWanted(IReadOnlyList<string> texts)
    {
        // Todos antes de escolher o idioma de cada um: a ordem da lista nao pode mudar o pedido.
        foreach (var text in texts) Observe(text);
        int queued;
        lock (_gate)
        {
            _queue.Clear();
            _queued.Clear();
            if (_teaching.Count > 0)
                foreach (var waiting in _teaching.Where(t => !_inFlight.Contains(t.Value)).Select(t => t.Key).ToList())
                    _teaching.Remove(waiting);
            foreach (var text in texts)
            {
                var request = RequestFor(text);
                if (_inFlight.Contains(request) || _queued.Contains(request) || Lookup(text, request, out _)) continue;
                if (_held.TryGetValue(text, out long until) && until > Environment.TickCount64) continue;
                if (TemplateKey(request) is { } template && !_noTemplate.Contains(template))
                {
                    // Um valor so vai ao tradutor; os outros do mesmo molde esperam a resposta dele.
                    if (_teaching.ContainsKey(template)) continue;
                    if (NumberTemplate.CanTeach(text)) _teaching[template] = request;
                }
                _queue.AddLast(request);
                _queued.Add(request);
            }
            queued = _queue.Count;
        }
        int wake = Math.Min(queued, _workers.Length - (_improve ? 1 : 0)) - _signal.CurrentCount;
        if (wake > 0) _signal.Release(wake);
    }

    private List<Request> TakeBatch()
    {
        var batch = new List<Request>();
        lock (_gate)
        {
            int chars = 0;
            // Um lote tem um idioma de origem so: quem pede outro fica para o lote seguinte.
            for (var node = _queue.First; node != null && batch.Count < _provider.MaxItems;)
            {
                var (next, request) = (node.Next, node.Value);
                if (batch.Count == 0 || request.Source == batch[0].Source)
                {
                    if (batch.Count > 0 && chars + request.Text.Length > _provider.MaxChars) break;
                    _queue.Remove(node);
                    _queued.Remove(request);
                    _inFlight.Add(request);
                    batch.Add(request);
                    chars += request.Text.Length;
                }
                node = next;
            }
        }
        return batch;
    }

    /// <summary>Na terceira resposta vazia aceita o vazio, que passa a ser relatado.</summary>
    private bool GiveUpOnEmpty(string text)
    {
        lock (_gate)
        {
            int count = _emptyReplies.GetValueOrDefault(text) + 1;
            if (count >= 3)
            {
                _emptyReplies.Remove(text);
                return true;
            }
            // Texto que sai da tela antes da terceira resposta nunca seria tirado daqui.
            if (_emptyReplies.Count >= MaxTracked) _emptyReplies.Clear();
            _emptyReplies[text] = count;
            return false;
        }
    }

    private void Store(Request request, TranslationResult result)
    {
        // Pedido com o idioma da sessao: o servico nao devolve deteccao, e o idioma do trecho e o pedido.
        if (_source == null && request.Source != null && result.DetectedLanguage == null)
            result = result with { DetectedLanguage = request.Source };
        // O termo em letras latinas confunde a deteccao: texto com ideogramas nao "ja esta em portugues".
        if (request.Terms?.Asian != null && result.DetectedLanguage?.Split('-')[0] == _target.Split('-')[0]) result = result with { DetectedLanguage = null };
        if (TemplateKey(request) is { } key)
        {
            if (NumberTemplate.Learn(request.Text, result.Text) is { } template)
            {
                // O molde refaz esta mesma traducao: guardar tambem a frase inteira so ocuparia o cache.
                _cache.Add(key, result with { Text = template });
                return;
            }
            if (NumberTemplate.CanTeach(request.Text))
            {
                lock (_gate)
                {
                    if (_noTemplate.Count >= MaxTracked) _noTemplate.Clear();
                    _noTemplate.Add(key);
                }
            }
        }
        _cache.Add(Key(request.Text, request), result);
        if (_improve && !string.IsNullOrWhiteSpace(result.Text) && result.DetectedLanguage?.Split('-')[0] != _target.Split('-')[0]) Improve(request);
    }

    // ---- segunda opiniao ----

    private readonly LinkedList<Request> _toImprove = new();
    private readonly SemaphoreSlim _improving = new(0, 1);
    /// <summary>As falas que aparecem juntas vao num pedido so.</summary>
    private const int GatherMs = 200, MaxToImprove = 60;

    private void Improve(Request request)
    {
        lock (_gate)
        {
            _toImprove.AddLast(request);
            // Lista correndo: o que passou nao precisa mais.
            if (_toImprove.Count > MaxToImprove) _toImprove.RemoveFirst();
        }
        try { _improving.Release(); }
        catch (SemaphoreFullException) { }
    }

    /// <summary>A legenda ja apareceu com a traducao do principal; aqui, sem pressa, ela e trocada pela segunda opiniao. Falha nao aparece: a primeira continua valendo.</summary>
    private async Task ImproveAsync()
    {
        var ct = _cts.Token;
        try
        {
            while (true)
            {
                await _improving.WaitAsync(ct).ConfigureAwait(false);
                await Task.Delay(GatherMs, ct).ConfigureAwait(false);
                while (TakeToImprove() is { Count: > 0 } batch)
                {
                    IReadOnlyList<TranslationResult> results;
                    try { results = await _second!.AskAsync(batch.Select(r => new TermedText(r.Text, r.Terms)).ToList(), batch[0].Source, _target, ct).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is TranslationException or HttpRequestException)
                    {
                        lock (_gate) _toImprove.Clear();
                        await Task.Delay(30_000, ct).ConfigureAwait(false);
                        break;
                    }
                    bool changed = false;
                    for (int i = 0; i < batch.Count; i++)
                    {
                        var key = Key(batch[i].Text, batch[i]);
                        if (string.IsNullOrWhiteSpace(results[i].Text) || !_cache.TryGet(key, out var first)) continue;
                        _cache.Add(key + BetterMark, first with { Text = results[i].Text });
                        changed |= first.Text != results[i].Text;
                    }
                    if (!changed) continue;
                    Interlocked.Increment(ref _retranslated);
                    Changed?.Invoke();
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private List<Request> TakeToImprove()
    {
        var batch = new List<Request>();
        int chars = 0;
        lock (_gate)
            // As mais novas primeiro: sao as que a pessoa esta lendo.
            for (var node = _toImprove.Last; node != null && batch.Count < _second!.MaxItems;)
            {
                var (before, request) = (node.Previous, node.Value);
                if (batch.Count > 0 && chars + request.Text.Length > _second.MaxChars) break;
                if (batch.Count == 0 || request.Source == batch[0].Source)
                {
                    _toImprove.Remove(node);
                    if (!batch.Contains(request)) batch.Add(request);
                    chars += request.Text.Length;
                }
                node = before;
            }
        return batch;
    }

    private async Task WorkAsync()
    {
        var ct = _cts.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _signal.WaitAsync(ct).ConfigureAwait(false);
                while (true)
                {
                    long wait = Volatile.Read(ref _blockedUntil) - Environment.TickCount64;
                    if (wait > 0) await Task.Delay((int)Math.Min(wait, 60_000), ct).ConfigureAwait(false);
                    var batch = TakeBatch();
                    if (batch.Count == 0) break;
                    var work = TranslateBatchAsync(batch, ct);
                    // Um idioma que esta sendo baixado nao prende a fila: quem o espera fica de lado, e os outros textos passam.
                    while (!work.IsCompleted && _provider.Downloading == null) await Task.WhenAny(work, Task.Delay(100, ct)).ConfigureAwait(false);
                    if (work.IsCompleted) await work.ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task TranslateBatchAsync(List<Request> batch, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            Volatile.Write(ref _lastRequestAt, Environment.TickCount64);
            IReadOnlyList<TranslationResult> results;
            TranslationException? late = null;
            try { results = await _provider.AskAsync(batch.Select(r => new TermedText(r.Text, r.Terms)).ToList(), batch[0].Source, _target, ct).ConfigureAwait(false); }
            catch (TranslationException ex) when (ex.Partial != null) { (results, late) = (ex.Partial, ex); }
            bool retry = false;
            for (int i = 0; i < batch.Count; i++)
            {
                if (results[i].Later) continue;
                // O servico gratuito as vezes devolve vazio: nao guarda, pede de novo.
                if (string.IsNullOrWhiteSpace(results[i].Text) && !GiveUpOnEmpty(batch[i].Text)) { retry = true; continue; }
                Store(batch[i], results[i]);
                Completed++;
            }
            if (late != null) throw late;
            if (retry) Volatile.Write(ref _blockedUntil, Environment.TickCount64 + 1000);
            _failures = 0;
            Health = ServiceHealth.Online;
            LastError = null;
            BatchTimed?.Invoke(watch.Elapsed.TotalMilliseconds, batch.Count);
        }
        catch (TranslationException ex)
        {
            _failures++;
            // O estado antes do motivo: quem ve o motivo, de outra thread, ja encontra o estado certo.
            Health = ex.BadCredentials ? ServiceHealth.BadCredentials : ex.RateLimited ? ServiceHealth.RateLimited : ServiceHealth.Offline;
            LastError = ex.Message;
            if (ex.JustThese)
            {
                lock (_gate)
                {
                    if (_held.Count >= MaxTracked) _held.Clear();
                    foreach (var request in batch) _held[request.Text] = Environment.TickCount64 + HoldMs;
                }
            }
            else
            {
                int seconds = ex.BadCredentials ? 60 : ex.RateLimited ? Math.Min(60, 5 << Math.Min(_failures, 4)) : Math.Min(30, 1 << Math.Min(_failures, 5));
                Volatile.Write(ref _blockedUntil, Environment.TickCount64 + seconds * 1000L);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _failures++;
            Health = ServiceHealth.Offline;
            LastError = _provider.Name + ": " + ex.Message;
            Volatile.Write(ref _blockedUntil, Environment.TickCount64 + 5000);
        }
        finally
        {
            lock (_gate)
            {
                foreach (var request in batch)
                {
                    _inFlight.Remove(request);
                    if (TemplateKey(request) is { } template && _teaching.TryGetValue(template, out var teacher) && teacher == request)
                        _teaching.Remove(template);
                }
            }
        }
        if (!ct.IsCancellationRequested) Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { await Task.WhenAll(_workers).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); }
        catch (TimeoutException) { }
        catch (OperationCanceledException) { }
        _cts.Dispose();
    }
}
