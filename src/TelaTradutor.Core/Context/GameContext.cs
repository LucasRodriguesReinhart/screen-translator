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
///   Changed            algo acima mudou: leia tudo de novo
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
        public readonly NameLearner Names = new();
        /// <summary>Textos ja contados: a mesma fala na tela por muitos ciclos e uma vez so.</summary>
        public readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    }

    private readonly ProfileStore? _store;
    private readonly SynchronizationContext? _ui;
    private readonly object _gate = new();
    private readonly Dictionary<string, Game> _games = new(StringComparer.Ordinal);
    private Game _game = new() { Info = new("", ""), Profile = new() };
    private volatile TermSet _active = TermSet.Empty;
    private int _version;

    /// <summary>store null = nada vai para o disco. ui null = Changed e chamado na thread de quem mudou.</summary>
    public GameContext(ProfileStore? store = null, SynchronizationContext? ui = null)
    {
        _store = store;
        _ui = ui;
    }

    public event Action? Changed;

    /// <summary>As ultimas falas da cena (so na memoria).</summary>
    public DialogueMemory Dialogue { get; } = new();

    // ---------------------------------------------------------------- jogo

    public GameInfo? Current { get { lock (_gate) return _game.Info.Key.Length == 0 ? null : _game.Info; } }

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
            if (_game.Info.Key == key) return;
            if (!_games.TryGetValue(key, out var game))
            {
                var name = process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process[..^4] : process;
                var profile = _store?.Load(key, name) ?? new GameProfile { Game = name };
                _games[key] = game = new Game { Info = new(key, profile.Game), Profile = profile };
            }
            _game = game;
            Refresh();
        }
        Dialogue.Clear();
        Notify();
    }

    // ---------------------------------------------------------------- termos

    public IReadOnlyList<Term> Terms { get { lock (_gate) return _game.Profile.Terms.ToList(); } }

    /// <summary>
    /// Inclui o termo, ou altera o que tem o mesmo texto do jogo. replacing: o texto do jogo que o
    /// termo tinha antes, quando a pessoa editou essa coluna.
    /// </summary>
    public string? SaveTerm(Term term, string? replacing = null)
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
        });
    }

    public string? RemoveTerm(string source) => Change(profile =>
    {
        profile.Terms.RemoveAll(t => SameText(t.Source, Clean(source)));
        return null;
    });

    // ---------------------------------------------------------------- sugestoes

    /// <summary>Do que mais apareceu para o que menos apareceu, sem o que ja esta em Terms nem o dispensado.</summary>
    public IReadOnlyList<Suggestion> Suggestions
    {
        get { lock (_gate) return _game.Names.Suggestions().Where(s => !IsSettled(s.Source)).ToList(); }
    }

    /// <summary>Guarda a sugestao como termo, com a proposta ou com a grafia que a pessoa escreveu.</summary>
    public string? Accept(string source, string? target = null, Gender gender = Gender.None)
    {
        if (string.IsNullOrWhiteSpace(target)) target = Suggestions.FirstOrDefault(s => s.Source == source)?.Proposal;
        return target == null ? "Esta sugestão não está mais na lista." : SaveTerm(new Term(source, target, gender));
    }

    /// <summary>Tira a sugestao: ela nao volta, nem nas proximas sessoes, e a grafia aprendida deixa de valer.</summary>
    public string? Dismiss(string source) => Change(profile =>
    {
        if (!profile.Dismissed.Contains(source)) profile.Dismissed.Add(source);
        return null;
    });

    // ---------------------------------------------------------------- correcoes

    public IReadOnlyList<Correction> Corrections { get { lock (_gate) return _game.Profile.Corrections.ToList(); } }

    /// <summary>
    /// Daqui em diante este texto, neste jogo e neste idioma, tem esta traducao. original e o texto
    /// do historico (RegionReport.Original); target, o idioma de destino (Snapshot.Target).
    /// </summary>
    public string? Correct(string original, string translation, string target)
    {
        var text = TextFilters.ForTranslation(original);
        translation = translation.Trim();
        if (text.Length == 0) return "Não há texto original para corrigir.";
        if (translation.Length == 0) return "Escreva a tradução.";
        if (translation.Length > 2000) return "A tradução ficou longa demais.";
        return Change(profile =>
        {
            var list = profile.Corrections;
            int at = list.FindIndex(c => c.Original == text && c.Target == target);
            if (at >= 0) list[at] = new(text, translation, target);
            else if (list.Count >= MaxCorrections) return $"As correções deste jogo chegaram ao limite de {MaxCorrections}.";
            else list.Add(new(text, translation, target));
            return null;
        });
    }

    public string? RemoveCorrection(string original, string target) => Change(profile =>
    {
        profile.Corrections.RemoveAll(c => c.Original == TextFilters.ForTranslation(original) && c.Target == target);
        return null;
    });

    // ---------------------------------------------------------------- quem fala

    public Gender DefaultSpeaker { get { lock (_gate) return _game.Profile.DefaultSpeaker; } }

    public string? SetDefaultSpeaker(Gender gender) => Change(profile =>
    {
        profile.DefaultSpeaker = gender;
        return null;
    });

    // ---------------------------------------------------------------- sobre o jogo

    public string? Note { get { lock (_gate) return _game.Profile.Note; } }

    public string? SetNote(string? text)
    {
        // Entra no pedido da IA como uma linha so.
        text = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > MaxNote) return $"Use até {MaxNote} letras.";
        return Change(profile =>
        {
            profile.Note = text.Length == 0 ? null : text;
            return null;
        });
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
            _game = new Game { Info = _game.Info, Profile = _game.Profile };
            if (_game.Info.Key.Length > 0) _games[_game.Info.Key] = _game;
            Refresh();
        }
        Dialogue.Clear();
        Notify();
    }

    // ---------------------------------------------------------------- para o ciclo e o tradutor

    /// <summary>Os termos e as correcoes que valem agora, inclusive os nomes aprendidos.</summary>
    public TermSet Active => _active;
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
    private string? Change(Func<GameProfile, string?> edit)
    {
        string? problem;
        lock (_gate)
        {
            if (_game.Info.Key.Length == 0) return NoGame;
            if (edit(_game.Profile) is { } refused) return refused;
            Refresh();
            problem = _store?.Save(_game.Info.Key, _game.Profile);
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
