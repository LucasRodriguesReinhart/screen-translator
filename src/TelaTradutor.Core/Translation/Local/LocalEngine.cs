namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// O tradutor deste computador: descobre a lingua, junta os modelos do caminho e traduz varios textos ao mesmo tempo. Um
/// so para o programa inteiro; os modelos abrem quando sao precisos e fecham com Rest.
/// </summary>
public sealed class LocalEngine : IDisposable
{
    private readonly LanguageGuess _guess = new();
    private readonly object _gate = new();
    private readonly Dictionary<string, MarianTranslator> _models = new(StringComparer.Ordinal);
    private int _busy;
    private bool _closing;

    public LanguagePackStore Packs { get; }

    /// <summary>Metade dos nucleos, no maximo 4: o jogo ou o leitor aberto continua com folga.</summary>
    private static readonly int Hands = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    public LocalEngine(LanguagePackStore packs) => Packs = packs;

    /// <summary>A lingua em que o texto esta; as que nao mudam na traducao tambem saem daqui.</summary>
    public string LanguageOf(string text, string target) => _guess.Of(text, target, Ready(target));

    private Func<string, bool> Ready(string target) => from => Packs.Missing(from, target) is { Count: 0 };

    /// <summary>
    /// Traduz cada texto. source null = descobrir. Idioma que falta e baixado antes; falha vira TranslationException. Se so
    /// alguns textos precisam dele (uma frase em frances num livro em ingles), os outros nao esperam: eles voltam com Later.
    /// </summary>
    public async Task<IReadOnlyList<TranslationResult>> TranslateAsync(IReadOnlyList<string> texts, string? source, string target, CancellationToken ct = default)
    {
        if (source == null) _guess.Page(texts, target, Ready(target));
        var languages = texts.Select(t => source ?? LanguageOf(t, target)).ToArray();
        var routes = new Dictionary<string, IReadOnlyList<LanguagePack>>(StringComparer.Ordinal);
        foreach (var language in languages.Distinct())
            routes[language] = LanguagePack.Route(language, target)
                ?? throw new TranslationException("Este par de idiomas ainda não funciona sem internet. Em Ajustes, escolha o Google Tradutor.");
        var absent = routes.Where(r => r.Value.Any(p => !Packs.Has(p))).Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        bool split = absent.Count > 0 && absent.Count < routes.Count;
        foreach (var pack in absent.SelectMany(language => routes[language]).Distinct())
        {
            var coming = Packs.EnsureAsync(pack, ct);
            if (!split) await coming.ConfigureAwait(false);
            // Quem perguntar de novo por esses textos fica sabendo da falha.
            else _ = coming.ContinueWith(t => t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
        return await Task.Run(() =>
        {
            Enter();
            try
            {
                var results = new TranslationResult[texts.Count];
                var hands = new ParallelOptions { MaxDegreeOfParallelism = Hands, CancellationToken = ct };
                // Muitos textos: um em cada nucleo. Um paragrafo longo sozinho: as frases dele e que se dividem.
                bool many = texts.Count >= Hands;
                void One(int i)
                {
                    if (split && absent.Contains(languages[i])) { results[i] = new TranslationResult(texts[i], languages[i]) { Later = true }; return; }
                    var models = routes[languages[i]].Select(Model).ToList();
                    var text = models.Count == 0 ? texts[i] : LocalText.Translate(texts[i], models, target, many ? null : hands, ct);
                    results[i] = new TranslationResult(text, languages[i]);
                }
                if (many && texts.Count > 1) Parallel.For(0, texts.Count, hands, One);
                else for (int i = 0; i < texts.Count; i++) One(i);
                return (IReadOnlyList<TranslationResult>)results;
            }
            catch (AggregateException ex) when (ex.InnerException is { } inner) { throw Explain(inner); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { throw Explain(ex); }
            finally { Leave(); }
        }, ct).ConfigureAwait(false);
    }

    private static Exception Explain(Exception ex) => ex is OperationCanceledException or TranslationException ? ex
        : new TranslationException("O idioma guardado neste computador não abriu. Em Ajustes, apague-o e baixe de novo.", inner: ex);

    /// <summary>Abre os modelos antes do primeiro texto, para ele nao esperar por isso. So os que ja estao no computador.</summary>
    public Task WarmUpAsync(string? source, string target, CancellationToken ct) => Task.Run(() =>
    {
        try
        {
            var route = LanguagePack.Route(source ?? "en", target);
            if (route == null || route.Any(p => !Packs.Has(p))) return;
            Enter();
            try { foreach (var pack in route) Model(pack).Translate("Hello, how are you?", ct); }
            finally { Leave(); }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException) { }
    }, ct);

    private MarianTranslator Model(LanguagePack pack)
    {
        lock (_gate)
        {
            if (_models.TryGetValue(pack.Id, out var model)) return model;
            var folder = Packs.FolderOf(pack) ?? throw new FileNotFoundException("Idioma apagado.");
            string Of(PackRole role) => Path.Combine(folder, pack.Files.First(f => f.Role == role).FileName);
            return _models[pack.Id] = new MarianTranslator(Of(PackRole.Model), Of(PackRole.Vocabulary),
                pack.Files.Any(f => f.Role == PackRole.TargetVocabulary) ? Of(PackRole.TargetVocabulary) : null, Of(PackRole.Shortlist), Accent.For(pack.Target), pack.Source == "en");
        }
    }

    private void Enter()
    {
        lock (_gate)
        {
            if (_closing) throw new OperationCanceledException();
            _busy++;
        }
    }

    private void Leave()
    {
        lock (_gate)
        {
            _busy--;
            if (_busy == 0) Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Fecha os modelos quando ninguem esta usando: com a traducao desligada o programa volta a ocupar pouco.</summary>
    public void Rest()
    {
        lock (_gate)
        {
            if (_busy > 0) return;
            foreach (var model in _models.Values) model.Dispose();
            _models.Clear();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _closing = true;
            long until = Environment.TickCount64 + 3000;
            while (_busy > 0 && Environment.TickCount64 < until) Monitor.Wait(_gate, 200);
        }
        // Uma traducao que nao parou ainda le os pesos: eles saem junto com o programa.
        Rest();
    }
}
