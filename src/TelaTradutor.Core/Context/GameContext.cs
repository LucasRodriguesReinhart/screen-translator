using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Nomes e contexto do jogo: o perfil que a pessoa montou, os nomes aprendidos nesta sessao e as
/// ultimas falas. Existe um so no programa; ligar e desligar a traducao nao o recria.
///
/// PARA A INTERFACE (pagina "Nomes e contexto"):
///   Current            jogo em uso (null = nenhum jogo visto ainda: nao ha onde guardar termos)
///   SavedGames, Open   perfis guardados e a troca manual, para editar com a traducao desligada
///   Terms              "No jogo -> Na traducao"; SaveTerm inclui ou altera, RemoveTerm tira
///   Suggestions        nomes que apareceram; Accept guarda, Dismiss tira para sempre
///   Corrections        traducoes corrigidas pela pessoa; Correct guarda, RemoveCorrection tira
///   DefaultSpeaker     genero de quem fala quando a fala nao tem rotulo
///   Note               "Sobre o jogo", que so a IA le
///   Problem            o arquivo do jogo nao abriu, ou o que mudou nao foi para o disco: a frase a mostrar no topo da pagina
///   Changed            algo acima mudou: leia tudo de novo
/// Com a traducao ligada o jogo em foco troca sozinho. Por isso todo metodo que muda algo aceita game:
/// passe o Key do jogo que esta na tela da pagina (ou da linha do historico), e a mudanca vai para o
/// perfil dele, mesmo que outro jogo ja esteja em uso. Sem game, vale o jogo em uso.
/// As listas devolvidas sao copias prontas. Qualquer metodo pode ser chamado de qualquer thread;
/// Changed chega pelo SynchronizationContext dado no construtor (o da interface). Mudancas valem na
/// hora: a legenda que esta na tela e refeita sem piscar. Os metodos que recebem texto da pessoa
/// devolvem null quando deu certo, ou a frase a mostrar.
/// </summary>
public sealed class GameContext
{
    public const int MaxTerms = 1000, MaxCorrections = 2000, MaxNote = 300;
    private const int MaxSeen = 4000;

    private sealed class Game
    {
        public required GameInfo Info;
        public required GameProfile Profile;
        public string? Problem;
        /// <summary>O arquivo existe e estava preso por outro programa: nada e gravado enquanto nao for lido.</summary>
        public bool Busy;
        public long RetryAt;
        public readonly SessionLanguage Language = new();
        public required SpeakerLabels Labels;
        public readonly TypingCorners Corners = new();
        public readonly NameLearner Names = new();
        /// <summary>Textos ja contados: a mesma fala na tela por muitos ciclos e uma vez so.</summary>
        public readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    }

    private readonly ProfileStore? _store;
    private readonly SynchronizationContext? _ui;
    private readonly object _gate = new();
    private readonly Dictionary<string, Game> _games = new(StringComparer.Ordinal);
    private Game _game;
    /// <summary>Textos que na tela estao todos em maiusculas (chegam aqui em caixa de frase).</summary>
    private readonly HashSet<string> _capitals = new(StringComparer.Ordinal);
    private volatile TermSet _active = TermSet.Empty;
    private int _version;

    /// <summary>store null = nada vai para o disco. ui null = Changed e chamado na thread de quem mudou.</summary>
    public GameContext(ProfileStore? store = null, SynchronizationContext? ui = null)
    {
        _store = store;
        _ui = ui;
        _game = NewGame(new("", ""), new());
    }

    private Game NewGame(GameInfo info, GameProfile profile) => new() { Info = info, Profile = profile, Labels = new SpeakerLabels(IsName) };

    public event Action? Changed;

    /// <summary>As ultimas falas da cena (so na memoria).</summary>
    public DialogueMemory Dialogue { get; } = new();

    // ---------------------------------------------------------------- jogo

    public GameInfo? Current { get { lock (_gate) return _game.Info.Key.Length == 0 ? null : _game.Info; } }

    /// <summary>Por que a lista deste jogo nao abriu, ou por que o que mudou nela ainda nao foi para o disco (vale nesta sessao); null = nada a dizer.</summary>
    public string? Problem { get { lock (_gate) return _game.Problem; } }

    public IReadOnlyList<GameInfo> SavedGames() => _store?.List() ?? Array.Empty<GameInfo>();

    /// <summary>O jogo ja foi usado nesta sessao ou tem perfil guardado?</summary>
    public bool Knows(string process)
    {
        var key = ProfileStore.KeyFor(process);
        lock (_gate) return _games.ContainsKey(key) || _store != null && _store.Exists(key);
    }

    /// <summary>Passa a usar o perfil deste processo (o Key de um GameInfo tambem serve).</summary>
    public void Open(string process)
    {
        var key = ProfileStore.KeyFor(process);
        if (key.Length == 0) return;
        lock (_gate)
        {
            if (_game.Info.Key == key)
            {
                // O arquivo estava preso quando o jogo abriu: tenta de novo de tempos em tempos.
                if (!_game.Busy || Environment.TickCount64 < _game.RetryAt) return;
                Read(_game);
                if (_game.Busy) return;
                Refresh();
                Notify();
                return;
            }
            _game = Get(key, process);
            Refresh();
        }
        Dialogue.Clear();
        Notify();
    }

    private Game Get(string key, string process)
    {
        if (_games.TryGetValue(key, out var game)) return game;
        var name = process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process[..^4] : process;
        game = NewGame(new(key, name), new GameProfile { Game = name });
        Read(game);
        return _games[key] = game;
    }

    private void Read(Game game)
    {
        if (_store == null) return;
        game.Profile = _store.Load(game.Info.Key, game.Info.Name, out game.Problem, out game.Busy);
        game.Info = game.Info with { Name = game.Profile.Game };
        game.RetryAt = Environment.TickCount64 + 3000;
    }

    /// <summary>O jogo desta chave; sem chave, o que esta em uso.</summary>
    private Game Of(string? key) => key == null || key == _game.Info.Key ? _game : Get(ProfileStore.KeyFor(key), key);

    // ---------------------------------------------------------------- termos

    public IReadOnlyList<Term> Terms { get { lock (_gate) return _game.Profile.Terms.ToList(); } }

    /// <summary>
    /// Inclui o termo, ou altera o que tem o mesmo texto do jogo. replacing: o texto do jogo que o
    /// termo tinha antes, quando a pessoa editou essa coluna.
    /// </summary>
    public string? SaveTerm(Term term, string? replacing = null, string? game = null)
    {
        var source = Clean(term.Source);
        var target = term.Target.Trim();
        if (source.Length == 0) return "Escreva o nome como aparece no jogo.";
        if (target.Length == 0) return "Escreva como o nome deve ficar na tradução.";
        if (source.Length > 60 || target.Length > 60) return "Use até 60 letras.";
        int letters = source.Count(char.IsLetter);
        if (letters == 0) return "O nome precisa ter letras.";
        // Uma letra solta apareceria dentro de quase toda frase. Um kanji sozinho pode ser nome (光).
        if (letters == 1 && !source.Any(c => c is >= '一' and <= '鿿' or >= '가' and <= '힣')) return "Uma letra só não serve de nome: ela aparece dentro de outras palavras.";
        return Change(profile =>
        {
            var terms = profile.Terms;
            var saved = term with { Source = source, Target = target };
            int at = replacing == null ? -1 : terms.FindIndex(t => SameText(t.Source, Clean(replacing)));
            int same = terms.FindIndex(t => SameText(t.Source, source));
            if (at >= 0 && same >= 0 && at != same) return $"“{terms[same].Source}” já está na lista.";
            if (at < 0) at = same;
            if (at >= 0) terms[at] = saved;
            else if (terms.Count >= MaxTerms) return $"A lista chegou ao limite de {MaxTerms} nomes.";
            else terms.Add(saved);
            profile.Dismissed.RemoveAll(d => SameText(d, source));
            return null;
        }, game);
    }

    public string? RemoveTerm(string source, string? game = null) => Change(profile =>
    {
        profile.Terms.RemoveAll(t => SameText(t.Source, Clean(source)));
        return null;
    }, game);

    // ---------------------------------------------------------------- sugestoes

    /// <summary>Do que mais apareceu para o que menos apareceu, sem o que ja esta em Terms nem o dispensado.</summary>
    public IReadOnlyList<Suggestion> Suggestions
    {
        get { lock (_gate) return _game.Names.Suggestions().Where(s => !IsSettled(s.Source)).ToList(); }
    }

    /// <summary>Guarda a sugestao como termo, com a proposta ou com a grafia que a pessoa escreveu.</summary>
    public string? Accept(string source, string? target = null, Gender gender = Gender.None, string? game = null)
    {
        if (string.IsNullOrWhiteSpace(target))
            lock (_gate) target = Of(game).Names.Suggestions().FirstOrDefault(s => s.Source == source)?.Proposal;
        return target == null ? "Esta sugestão não está mais na lista." : SaveTerm(new Term(source, target, gender), game: game);
    }

    /// <summary>Tira a sugestao: ela nao volta, nem nas proximas sessoes, e a grafia aprendida deixa de valer.</summary>
    public string? Dismiss(string source, string? game = null) => Change(profile =>
    {
        if (!profile.Dismissed.Contains(source)) profile.Dismissed.Add(source);
        return null;
    }, game);

    // ---------------------------------------------------------------- correcoes

    public IReadOnlyList<Correction> Corrections { get { lock (_gate) return _game.Profile.Corrections.ToList(); } }

    /// <summary>A traducao deste texto do historico, neste jogo e neste idioma, e a que a pessoa escreveu?</summary>
    public bool IsCorrected(string original, string target, string? game = null)
    {
        var text = TextFilters.ForTranslation(original);
        lock (_gate) return Of(game).Profile.Corrections.Any(c => Same(c, text, target));
    }

    /// <summary>
    /// Daqui em diante este texto, neste jogo e neste idioma, tem esta traducao. original e o texto
    /// do historico (RegionReport.Original); target, o idioma de destino (Snapshot.Target). O original vai
    /// para o arquivo do perfil junto com a correcao: sem ele nao ha como saber a que fala ela se refere.
    /// </summary>
    public string? Correct(string original, string translation, string target, string? game = null)
    {
        var text = TextFilters.ForTranslation(original);
        translation = translation.Trim();
        if (text.Length == 0) return "Não há texto original para corrigir.";
        if (translation.Length == 0) return "Escreva a tradução.";
        if (translation.Length > 2000) return "A tradução ficou longa demais.";
        return Change(profile =>
        {
            var list = profile.Corrections;
            int at = list.FindIndex(c => Same(c, text, target));
            if (at >= 0) list[at] = new(text, translation, target);
            else if (list.Count >= MaxCorrections) return $"As correções deste jogo chegaram ao limite de {MaxCorrections}.";
            else list.Add(new(text, translation, target));
            return null;
        }, game);
    }

    public string? RemoveCorrection(string original, string target, string? game = null) => Change(profile =>
    {
        profile.Corrections.RemoveAll(c => Same(c, TextFilters.ForTranslation(original), target));
        return null;
    }, game);

    private static bool Same(Correction c, string text, string target) => c.Target == target && Corrected.Key(c.Original) == Corrected.Key(text);

    // ---------------------------------------------------------------- quem fala

    public Gender DefaultSpeaker { get { lock (_gate) return _game.Profile.DefaultSpeaker; } }

    public string? SetDefaultSpeaker(Gender gender, string? game = null) => Change(profile =>
    {
        profile.DefaultSpeaker = gender;
        return null;
    }, game);

    // ---------------------------------------------------------------- sobre o jogo

    public string? Note { get { lock (_gate) return _game.Profile.Note; } }

    public string? SetNote(string? text, string? game = null)
    {
        // Entra no pedido da IA como uma linha so.
        text = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > MaxNote) return $"Use até {MaxNote} letras.";
        return Change(profile =>
        {
            profile.Note = text.Length == 0 ? null : text;
            return null;
        }, game);
    }

    /// <summary>
    /// "Esquecer": some o que foi aprendido da tela (nomes, sugestoes, conversa). O que a pessoa
    /// escreveu, aceitou ou dispensou fica, ate ela mesma tirar.
    /// </summary>
    public void Forget()
    {
        lock (_gate)
        {
            foreach (var key in _games.Keys.Where(k => k != _game.Info.Key).ToList()) _games.Remove(key);
            var (problem, busy) = (_game.Problem, _game.Busy);
            _game = NewGame(_game.Info, _game.Profile);
            (_game.Problem, _game.Busy) = (problem, busy);
            if (_game.Info.Key.Length > 0) _games[_game.Info.Key] = _game;
            _capitals.Clear();
            Refresh();
        }
        Dialogue.Clear();
        Notify();
    }

    // ---------------------------------------------------------------- para o ciclo e o tradutor

    /// <summary>Os termos e as correcoes que valem agora, inclusive os nomes aprendidos.</summary>
    public TermSet Active => _active;

    // O que se aprendeu olhando a tela vale para o jogo em que foi visto: trocar de jogo ou "esquecer"
    // troca estes tres de uma vez.
    public SessionLanguage Language { get { lock (_gate) return _game.Language; } }
    /// <summary>So a thread do ciclo usa.</summary>
    public SpeakerLabels Labels { get { lock (_gate) return _game.Labels; } }
    /// <summary>So a thread do ciclo usa.</summary>
    public TypingCorners Corners { get { lock (_gate) return _game.Corners; } }

    /// <summary>Os termos que aparecem no texto (ja limpo por TextFilters.ForTranslation).</summary>
    public TermHits? Find(string text) => _active.Find(text, WasCapitals(text));

    /// <summary>Os termos que aparecem em algum destes textos, na ordem da lista da pessoa.</summary>
    public IReadOnlyList<Term> TermsIn(IEnumerable<string> texts) => _active.In(texts, WasCapitals);

    private bool WasCapitals(string text) { lock (_gate) return _capitals.Contains(text); }

    /// <summary>Este texto esta todo em maiusculas na tela: "Talk to rose" veio de "TALK TO ROSE", e ali Rose e o nome.</summary>
    public void NoteCapitals(string text)
    {
        lock (_gate)
        {
            if (_capitals.Count >= MaxSeen) _capitals.Clear();
            _capitals.Add(text);
        }
    }
    /// <summary>Muda a cada troca de Active ou do genero de quem fala: o que ja esta na tela precisa ser conferido.</summary>
    public int Version => Volatile.Read(ref _version);

    /// <summary>Um texto completo na tela, ja limpo por TextFilters.ForTranslation. speaker = e o rotulo de quem fala.</summary>
    public void Observe(string text, bool speaker)
    {
        lock (_gate)
        {
            if (_game.Seen.Count >= MaxSeen) _game.Seen.Clear();
            if (!_game.Seen.Add(speaker ? "\u0001" + text : text) || !_game.Names.Observe(speaker ? SpeakerLabels.NameIn(text) : text, speaker)) return;
        }
        Notify();
    }

    /// <summary>Palavras que valem uma traducao sozinhas, para saber se sao nome.</summary>
    public IReadOnlyList<string> Unanswered() { lock (_gate) return _game.Names.Unanswered(IsSettled); }

    public void Answer(string word, string translation)
    {
        lock (_gate)
        {
            if (!_game.Names.Answer(word, translation)) return;
            Refresh();
        }
        Notify();
    }

    public bool IsName(string text) { lock (_gate) return _game.Profile.Terms.Any(t => SameText(t.Source, text)) || _game.Names.InUse().Any(t => t.Source == text) && !IsSettled(text); }

    /// <summary>Genero de quem fala: o do nome no perfil; sem rotulo, o padrao do jogo.</summary>
    public Gender GenderOf(string? speaker)
    {
        lock (_gate)
        {
            if (speaker == null) return _game.Profile.DefaultSpeaker;
            var name = TextFilters.CleanForTranslation(speaker);
            return _game.Profile.Terms.FirstOrDefault(t => SameText(t.Source, name))?.Gender ?? Gender.None;
        }
    }

    // ----------------------------------------------------------------

    private const string NoGame = "Ligue a tradução com o jogo aberto: os nomes ficam guardados no perfil dele.";
    /// <summary>Diferente de Problem de proposito: com ele a mudanca vale nesta sessao; aqui ela nem entrou.</summary>
    private const string Stuck = "A mudança não entrou: a lista deste jogo ainda não abriu. Tente de novo em instantes.";

    private static string Clean(string source) => TextFilters.CleanForTranslation(source ?? "").Trim();
    private static bool SameText(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>A pessoa ja decidiu sobre esta palavra (esta na lista ou foi dispensada).</summary>
    private bool IsSettled(string source) =>
        _game.Profile.Dismissed.Contains(source) || _game.Profile.Terms.Any(t => SameText(t.Source, source));

    private void Refresh()
    {
        _active = new TermSet(_game.Profile.Terms.Concat(_game.Names.InUse().Where(t => !IsSettled(t.Source))), _game.Profile.Corrections);
        Interlocked.Increment(ref _version);
    }

    /// <summary>Muda o perfil, poe em uso e grava, tudo no mesmo jogo mesmo que ele troque no meio.</summary>
    private string? Change(Func<GameProfile, string?> edit, string? key)
    {
        string? problem;
        lock (_gate)
        {
            var game = Of(key);
            if (game.Info.Key.Length == 0) return NoGame;
            // Gravar agora trocaria a lista inteira da pessoa por esta mudanca so.
            if (game.Busy) Read(game);
            if (game.Busy) return Stuck;
            if (edit(game.Profile) is { } refused) return refused;
            if (game == _game) Refresh();
            game.Problem = problem = _store?.Save(game.Info.Key, game.Profile);
        }
        Notify();
        return problem;
    }

    private void Notify()
    {
        if (Changed is not { } handler) return;
        if (_ui != null) _ui.Post(_ => handler(), null);
        else handler();
    }
}
