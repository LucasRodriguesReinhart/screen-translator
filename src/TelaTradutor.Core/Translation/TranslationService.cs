using System.Diagnostics;

namespace TelaTradutor.Core.Translation;

public enum ServiceHealth { Unknown, Online, RateLimited, Offline, BadCredentials }

/// <summary>
/// Fila de traducao: cache, sem pedidos repetidos, lotes, concorrencia limitada,
/// espera crescente apos falhas e descarte do que ja saiu da tela.
/// </summary>
public sealed class TranslationService : IAsyncDisposable
{
    private readonly ITranslationProvider _provider;
    private readonly string? _source;
    private readonly string _target;
    private readonly LruCache<string, TranslationResult> _cache;
    private readonly object _gate = new();
    private readonly LinkedList<string> _queue = new();
    private readonly HashSet<string> _inFlight = new(StringComparer.Ordinal);
    private readonly HashSet<string> _queued = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task[] _workers;
    private long _blockedUntil;
    private readonly Dictionary<string, int> _emptyReplies = new(StringComparer.Ordinal);
    private int _failures;

    public ServiceHealth Health { get; private set; } = ServiceHealth.Unknown;
    public string? LastError { get; private set; }
    public string ProviderName => _provider.Name;
    public int Completed { get; private set; }
    public int Pending { get { lock (_gate) return _queue.Count + _inFlight.Count; } }

    /// <summary>Chamado (em thread de fundo) quando chegam traducoes ou um erro.</summary>
    public event Action? Changed;
    public event Action<double, int>? BatchTimed;

    public TranslationService(ITranslationProvider provider, string? source, string target,
        LruCache<string, TranslationResult> cache, int concurrency = 2)
    {
        _provider = provider;
        _source = source;
        _target = target;
        _cache = cache;
        _workers = Enumerable.Range(0, concurrency).Select(_ => Task.Run(WorkAsync)).ToArray();
    }

    private string CacheKey(string text) => _provider.Name + "\u0001" + _source + "\u0001" + _target + "\u0001" + text;

    public bool TryGetCached(string text, out TranslationResult result) => _cache.TryGet(CacheKey(text), out result);

    /// <summary>True se o texto esta na fila ou sendo traduzido.</summary>
    public bool IsPending(string text)
    {
        lock (_gate) return _queued.Contains(text) || _inFlight.Contains(text);
    }

    /// <summary>
    /// Substitui a fila pelo que esta visivel agora, na ordem de prioridade. Textos
    /// que sairam da tela e ainda nao foram enviados sao cancelados.
    /// </summary>
    public void SetWanted(IReadOnlyList<string> texts)
    {
        int queued;
        lock (_gate)
        {
            _queue.Clear();
            _queued.Clear();
            foreach (var text in texts)
            {
                if (_inFlight.Contains(text) || _queued.Contains(text) || _cache.TryGet(CacheKey(text), out _)) continue;
                _queue.AddLast(text);
                _queued.Add(text);
            }
            queued = _queue.Count;
        }
        int wake = Math.Min(queued, _workers.Length) - _signal.CurrentCount;
        if (wake > 0) _signal.Release(wake);
    }

    private List<string> TakeBatch()
    {
        var batch = new List<string>();
        lock (_gate)
        {
            int chars = 0;
            while (_queue.First != null && batch.Count < _provider.MaxItems)
            {
                var text = _queue.First.Value;
                if (batch.Count > 0 && chars + text.Length > _provider.MaxChars) break;
                _queue.RemoveFirst();
                _queued.Remove(text);
                _inFlight.Add(text);
                batch.Add(text);
                chars += text.Length;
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
            _emptyReplies[text] = count;
            return count >= 3;
        }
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
                    await TranslateBatchAsync(batch, ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task TranslateBatchAsync(List<string> batch, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var results = await _provider.TranslateAsync(batch, _source, _target, ct).ConfigureAwait(false);
            bool retry = false;
            for (int i = 0; i < batch.Count; i++)
            {
                // O servico gratuito as vezes devolve vazio: nao guarda, pede de novo.
                if (string.IsNullOrWhiteSpace(results[i].Text) && !GiveUpOnEmpty(batch[i])) { retry = true; continue; }
                _cache.Add(CacheKey(batch[i]), results[i]);
                Completed++;
            }
            if (retry) Volatile.Write(ref _blockedUntil, Environment.TickCount64 + 1000);
            _failures = 0;
            Health = ServiceHealth.Online;
            LastError = null;
            BatchTimed?.Invoke(watch.Elapsed.TotalMilliseconds, batch.Count);
        }
        catch (TranslationException ex)
        {
            _failures++;
            LastError = ex.Message;
            Health = ex.BadCredentials ? ServiceHealth.BadCredentials : ex.RateLimited ? ServiceHealth.RateLimited : ServiceHealth.Offline;
            int seconds = ex.BadCredentials ? 60 : ex.RateLimited ? Math.Min(60, 5 << Math.Min(_failures, 4)) : Math.Min(30, 1 << Math.Min(_failures, 5));
            Volatile.Write(ref _blockedUntil, Environment.TickCount64 + seconds * 1000L);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _failures++;
            LastError = _provider.Name + ": " + ex.Message;
            Health = ServiceHealth.Offline;
            Volatile.Write(ref _blockedUntil, Environment.TickCount64 + 5000);
        }
        finally
        {
            lock (_gate) foreach (var text in batch) _inFlight.Remove(text);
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
