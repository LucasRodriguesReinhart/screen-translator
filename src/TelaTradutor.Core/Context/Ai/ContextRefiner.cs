using System.Text;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context.Ai;

public sealed record RefinerLimits
{
    /// <summary>Contado da primeira legenda, com a fila dentro: depois disso a pessoa ja leu, e trocar atrapalha.</summary>
    public TimeSpan Total { get; init; } = TimeSpan.FromSeconds(1.5);
    /// <summary>O prazo de um pedido so foi medido em falas curtas.</summary>
    public int LongestText { get; init; } = 150;
    /// <summary>Estouros seguidos que pedem uma pausa.</summary>
    public int Strikes { get; init; } = 3;
    /// <summary>A pausa de cada vez; acabou a lista, o servidor e religado (o que nao da para religar repete a ultima).</summary>
    public IReadOnlyList<TimeSpan> Pauses { get; init; } = [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];
    /// <summary>Mediana dos ultimos pedidos acima disto = placa ocupada.</summary>
    public double SlowMs { get; init; } = 800;
    public int Window { get; init; } = 20;
    /// <summary>
    /// Falas sem contexto em aberto ao mesmo tempo (pedidas, ou com a legenda da IA a espera da resposta do tradutor). Tres
    /// cabem antes de ele responder; mais do que isso aparecendo juntas e uma pagina de texto, e ali ele chega primeiro.
    /// </summary>
    public int Alone { get; init; } = 3;
    /// <summary>Uma resposta normal do tradutor ja teria chegado: a fala que ainda espera por ele deixa de contar em Alone.</summary>
    public TimeSpan TranslatorLate { get; init; } = TimeSpan.FromSeconds(3);
    /// <summary>Legenda rapida: o mesmo texto que some e volta neste tempo e a mesma fala (o registro rolou, um menu passou por cima).</summary>
    public TimeSpan Return { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>HttpStatus: o codigo da ultima recusa do servidor, 0 se a ultima resposta veio.</summary>
public sealed record RefinerState(bool Paused = false, bool Slow = false, double? TypicalMs = null, int HttpStatus = 0);

/// <summary>
/// Segunda etapa da traducao: refaz com a IA as falas que dependem do que veio antes. O ciclo mostra a cada passo as
/// falas que estao na tela (Look) e recebe de volta as que ganharam legenda. Nada aqui espera, bloqueia ou lanca: sem
/// IA, com ela lenta ou caida, Look devolve vazio e a legenda do tradutor fica como esta.
/// Com a legenda rapida (Fast), ela tambem e perguntada pelas falas sem contexto. O tradutor continua sendo perguntado, mas
/// a legenda que nasceu da IA fica (CaptionChoice).
/// Um pedido por vez: primeiro as falas com contexto, e entre iguais a mais nova; o que sai da tela e cancelado.
/// Enter, Hear, Look, Kept e Leave sao da thread do ciclo; Changed e StateChanged tocam numa thread do pool.
/// </summary>
public sealed class ContextRefiner
{
    private enum Step { Waiting, Asking, Answered, Done }

    private sealed class Line
    {
        public required long Id;
        public required string Text;
        public long LeftAt;
        /// <summary>Acabou de voltar noutro trecho, que ainda nao tem a legenda dela.</summary>
        public bool Moved;
        /// <summary>Quem fala, da ultima vez em que a leitura achou o nome: ele escapa numa passada e volta na outra.</summary>
        public required string? Speaker;
        public required long Order;
        public Step Step;
        /// <summary>Pedido sem fala anterior nem genero de quem fala: so serve se chegar antes do tradutor.</summary>
        public bool Alone;
        /// <summary>A legenda da IA esta na tela e o tradutor ainda nao respondeu; e o tradutor esta fora do ar.</summary>
        public bool Open, Failed;
        public long Pass, CaptionAt;
        public AiRequest? Request;
        /// <summary>Chave da resposta no cache, e quem ia responder.</summary>
        public string Key = "", Model = "";
        /// <summary>O que foi no pedido e a pessoa pode mudar com a fala na tela, e a versao do jogo em que isso foi conferido.</summary>
        public IReadOnlyList<Term> Terms = [];
        public Gender Gender;
        public int Version;
        public string? Answer, Shown;
        public CancellationTokenSource? Cancel;
    }

    private readonly GameContext _game;
    private readonly IContextTranslator _ai;
    private readonly Func<string?> _model;
    private readonly DiagnosticsService _diagnostics;
    private readonly RefinerLimits _limits;
    private readonly Func<bool> _restart, _fast;

    private readonly object _gate = new();
    private readonly Dictionary<long, Line> _lines = new();
    /// <summary>Resposta por contexto; vazia = a IA respondeu e nao serviu (a resposta seria a mesma de novo).</summary>
    private readonly LruCache<string, string> _answers = new(2000);
    /// <summary>No lugar da resposta: o tradutor chegou antes, e a da IA nao serve mais enquanto a dele servir.</summary>
    private const string TranslatorFirst = "\u0001";
    /// <summary>Legendas da IA para falas em que a resposta do tradutor nao serve: sem isto, a fala que volta ficaria sem legenda.</summary>
    private readonly LruCache<string, (string Caption, IReadOnlyList<Term> Terms)> _onlyOurs = new(200);
    /// <summary>Texto por texto, a legenda da IA que esta (ou ficou por ultimo) na tela.</summary>
    private readonly LruCache<string, string> _ours = new(2000);
    /// <summary>Falas com a legenda da IA que sairam da tela ha pouco. Ver RefinerLimits.Return.</summary>
    private readonly List<Line> _left = new();
    /// <summary>Textos que a pessoa mandou traduzir de novo: a escolha dela fica.</summary>
    private readonly HashSet<string> _chosen = new(StringComparer.Ordinal);
    private readonly Queue<double> _times = new();
    private string _target = "";
    private Func<string, string?> _sourceOf = _ => null;
    private Func<string, bool> _writesNames = _ => false;
    /// <summary>Lingua detectada na ultima legenda de fala: em letras latinas so o tradutor sabe dizer qual e.</summary>
    private string? _detected;
    private long _pass, _order, _pausedUntil, _lastSpeechAt = Environment.TickCount64;
    private int _strikes, _pauses;
    private bool _asking;
    private volatile RefinerState _state = new();

    /// <summary>
    /// model diz quem atende agora (entra na chave do cache), ou null = ninguem: so faz ler um valor. restart religa o
    /// servidor travado e devolve false se nao ha o que religar. fast diz se a legenda rapida esta ligada agora.
    /// </summary>
    public ContextRefiner(GameContext game, IContextTranslator ai, Func<string?> model, DiagnosticsService diagnostics,
        RefinerLimits? limits = null, Func<bool>? restart = null, Func<bool>? fast = null)
    {
        _game = game;
        _ai = ai;
        _model = model;
        _diagnostics = diagnostics;
        _limits = limits ?? new RefinerLimits();
        _restart = restart ?? (() => false);
        _fast = fast ?? (() => false);
    }

    /// <summary>Chegou resposta: vale passar pelo ciclo.</summary>
    public event Action? Changed;
    public event Action? StateChanged;
    /// <summary>Apareceu uma fala nova na tela (na thread do ciclo): acorda o servidor que dormiu.</summary>
    public event Action? SpeechSeen;

    public RefinerState State => _state;

    /// <summary>A legenda rapida esta ligada. Desligada, nada aqui muda de como era antes dela.</summary>
    public bool Fast => _fast();

    /// <summary>Quando apareceu a ultima fala nova (Environment.TickCount64).</summary>
    public long LastSpeechAt => Volatile.Read(ref _lastSpeechAt);

    // ---------------------------------------------------------------- ciclo

    /// <summary>
    /// Comeca uma sessao. sourceOf: o idioma de origem ja sabido de um texto (null = o tradutor detecta). writesNames: a
    /// primeira legenda dele ja leva os nomes do jogo.
    /// </summary>
    public void Enter(string target, Func<string, string?> sourceOf, Func<string, bool> writesNames)
    {
        lock (_gate)
        {
            if (target != _target)
            {
                // Estas duas so tem o texto original por chave: a legenda guardada esta na lingua antiga.
                _onlyOurs.Clear();
                _ours.Clear();
            }
            (_target, _sourceOf, _writesNames, _detected) = (target, sourceOf, writesNames, null);
            _left.Clear();
            Volatile.Write(ref _lastSpeechAt, Environment.TickCount64);
        }
    }

    public void Leave() => Look(Array.Empty<TextBlock>());

    /// <summary>
    /// Legenda rapida: reconhece a fala que so mudou de lugar e marca o que e fala entre os textos ainda sem legenda. Antes
    /// de a primeira legenda sair, porque a memoria da conversa tambem se guia por isso.
    /// </summary>
    public void Hear(IReadOnlyList<TextBlock> screen)
    {
        if (!Fast) return;
        Follow(screen);
        foreach (var block in screen)
            if (!block.Spoken && block.State is not (BlockState.Translated or BlockState.Rejected)) block.Spoken = SpokenLine.Is(block, screen);
    }

    /// <summary>
    /// A fala que rolou ou sumiu por um instante volta como um trecho novo, mas e a mesma: continua com a legenda (ou com o
    /// pedido) que tinha. Perguntada de novo, ela piscaria e podia voltar com outras palavras.
    /// </summary>
    private void Follow(IReadOnlyList<TextBlock> screen)
    {
        lock (_gate)
        {
            long now = Environment.TickCount64;
            _left.RemoveAll(l => now - l.LeftAt > _limits.Return.TotalMilliseconds);
            if (_lines.Count + _left.Count == 0) return;
            HashSet<long>? here = null;
            foreach (var block in screen)
            {
                if (block.IsLabel || block.State == BlockState.Rejected || _lines.ContainsKey(block.Id)) continue;
                here ??= screen.Select(b => b.Id).ToHashSet();
                // Os trechos vem de cima para baixo: de duas falas de texto igual, a de cima e a mais antiga.
                Line? Same(IEnumerable<Line> lines) => lines
                    .Where(l => l.Text == block.Text && (l.Speaker == null || block.Speaker == null || l.Speaker == block.Speaker)).MinBy(l => l.Order);
                var line = Same(_lines.Values.Where(l => !here.Contains(l.Id) && (l.Shown != null || l.Step is Step.Asking or Step.Answered))) ?? Same(_left);
                if (line == null) continue;
                if (!_left.Remove(line)) _lines.Remove(line.Id);
                _game.Dialogue.Moved(line.Id, block);
                (line.Id, line.Moved) = (block.Id, line.Shown != null);
                _lines[block.Id] = line;
            }
        }
    }

    /// <summary>
    /// As falas que estao na tela, completas, de cima para baixo. Devolve as que ganham agora a legenda da IA: uma vez so
    /// por fala, no lugar da que estava, ou antes dela se a IA respondeu primeiro. ready diz se a fala continua na tela como
    /// foi lida; a que mudou nao e pedida nem mostrada, e espera a proxima passada (null = todas continuam).
    /// </summary>
    public IReadOnlyList<(TextBlock Block, string Text)> Look(IReadOnlyList<TextBlock> blocks, Func<TextBlock, bool>? ready = null)
    {
        List<(TextBlock, string)>? swaps = null;
        bool speech = false, fast = Fast;
        long now = Environment.TickCount64;
        lock (_gate)
        {
            _pass++;
            foreach (var block in blocks)
            {
                bool known = _lines.TryGetValue(block.Id, out var line);
                if (block.IsLabel || !known && !(IsSpeech(block) || fast && block.Spoken)) continue;
                // O nome que so apareceu depois da legenda da IA nao a troca outra vez, nem o que foi lido com outra letra.
                if (known && line!.Shown != null && (line.Speaker == null || fast && block.Speaker != null && _game.GenderOf(block.Speaker) is var gender &&
                    (gender == Gender.None || gender == line.Gender))) line.Speaker = block.Speaker;
                if (!known || block.Speaker != null && line!.Speaker != block.Speaker)
                {
                    if (line != null) Remove(block.Id, line);
                    _lines[block.Id] = line = new Line { Id = block.Id, Text = block.Text, Speaker = block.Speaker, Order = ++_order };
                    Volatile.Write(ref _lastSpeechAt, now);
                    speech = true;
                }
                line!.Pass = _pass;
                (line.Open, line.Failed) = (block.AwaitsTranslator, block.State == BlockState.Failed);
                if (line.Request != null && IsOutdated(line, block))
                {
                    // A pessoa acabou de mudar um nome: ela espera ver a troca, e o prazo conta dai.
                    Withdraw(line);
                    line.CaptionAt = 0;
                }
                else if (line.Step is Step.Asking or Step.Answered && !IsWelcome(line, block)) Withdraw(line);
                else if (line.Step is Step.Asking or Step.Answered && !CaptionChoice.AiEnters(HasTranslator(block), !line.Alone))
                {
                    // O tradutor chegou primeiro: a resposta nao serve mais, nem quando a fala voltar.
                    _answers.Add(line.Key, TranslatorFirst);
                    Withdraw(line);
                    line.Step = Step.Done;
                }
                if (block.State == BlockState.Translated)
                {
                    if (line.CaptionAt == 0) line.CaptionAt = now;
                    if (TextFilters.GuessLanguage(block.Text) == null) _detected = block.SourceLanguage ?? _detected;
                }
                if ((line.Moved || line.Step is Step.Waiting or Step.Answered) && ready?.Invoke(block) == false) continue;
                if (line.Step == Step.Waiting) Prepare(line, block, blocks, swaps, now, fast);
                var text = line.Moved ? Again(line, block) : line.Step == Step.Answered ? Settle(line, block, now, fast) : null;
                line.Moved = false;
                if (text == null) continue;
                (swaps ??= new()).Add((block, text));
                // Ja na conversa: a fala de baixo, nesta mesma passada, tem esta como contexto.
                _game.Dialogue.Add(block, text, _game.Current?.Key, now);
            }
            foreach (var (id, line) in _lines.Where(l => l.Value.Pass != _pass).ToList())
            {
                if (fast && line.Shown != null)
                {
                    line.LeftAt = now;
                    _left.Add(line);
                    _lines.Remove(id);
                }
                else Remove(id, line);
            }
            var next = Next();
            if (!_asking && next != null)
            {
                _asking = true;
                _ = Task.Run(AskAsync);
            }
            // A fala sem contexto nunca atrasa a que depende da conversa: ela da a vez e volta para a fila.
            else if (next is { Alone: false } && _lines.Values.FirstOrDefault(l => l.Alone && l.Step == Step.Asking) is { } alone) Withdraw(alone);
        }
        if (speech) SpeechSeen?.Invoke();
        return swaps ?? (IReadOnlyList<(TextBlock, string)>)Array.Empty<(TextBlock, string)>();
    }

    /// <summary>
    /// A legenda da IA que esta fala ja tem, quando o ciclo confere de novo o que esta na tela; null se ela nao tem, ou se
    /// a pessoa mudou o que pede outra (nomes, genero, "Sobre o jogo"): ai vale a do tradutor, e a IA e perguntada de novo.
    /// useless: a resposta do tradutor nao serve de legenda (vazia, igual ao original, "ja esta em portugues"). A da IA fica
    /// tambem ai, e quando a fala volta: legenda que some parece defeito.
    /// </summary>
    public string? Kept(TextBlock block, bool useless = false)
    {
        lock (_gate)
        {
            var original = TextFilters.ForTranslation(block.Text);
            if (_chosen.Contains(original)) return null;
            if (!_lines.TryGetValue(block.Id, out var line) || line.Shown == null || IsOutdated(line, block))
                return Fast && useless && _onlyOurs.TryGet(original, out var ours) && ours.Terms.SequenceEqual(_game.TermsIn([original])) ? ours.Caption : null;
            if (Fast && useless) _onlyOurs.Add(original, (line.Shown, _game.TermsIn([original])));
            return line.Shown;
        }
    }

    /// <summary>A legenda que esta na tela veio do tradutor.</summary>
    private static bool HasTranslator(TextBlock block) => block.State == BlockState.Translated && !block.AwaitsTranslator;

    /// <summary>
    /// A pessoa mudou algo que foi no pedido desta fala. Nome que o programa aprendeu sozinho depois nao conta: a legenda
    /// trocaria sem ninguem ter mexido em nada.
    /// </summary>
    private bool IsOutdated(Line line, TextBlock block)
    {
        int version = _game.Version;
        if (line.Version == version) return false;
        var terms = TermsFor(line.Request!);
        if (line.Gender != _game.GenderOf(line.Request!.Speaker) || line.Request!.Game != _game.Note || line.Terms.Except(terms).Any() ||
            terms.Except(line.Terms).Intersect(_game.Terms).Any()) return true;
        line.Version = version;
        return false;
    }

    /// <summary>A resposta que esta a caminho (ou acabou de chegar) ainda pode ir para a tela.</summary>
    private bool IsWelcome(Line line, TextBlock block)
    {
        var text = TextFilters.ForTranslation(block.Text);
        return line.Model == _model() && !IsDecided(text) && (block.State != BlockState.Translated || _writesNames(text));
    }

    /// <summary>A legenda deste texto ja foi escolhida pela pessoa, ou sai dos nomes que ela escreveu.</summary>
    private bool IsDecided(string text) =>
        _chosen.Contains(text) || _game.Active.Corrected(text, _target) != null || _game.Active.NamesOnly(text) != null;

    /// <summary>Desiste do pedido e da resposta; a fala volta a ser olhada do zero.</summary>
    private static void Withdraw(Line line)
    {
        // CancelAsync: Cancel seguiria com a fila aqui mesmo, na thread do ciclo e com a trava na mao.
        _ = line.Cancel?.CancelAsync();
        (line.Step, line.Request, line.Cancel, line.Answer, line.Shown) = (Step.Waiting, null, null, null, null);
    }

    private void Remove(long id, Line line)
    {
        Withdraw(line);
        _lines.Remove(id);
    }

    /// <summary>Quem atende mudou, ou ninguem mais atende: o que foi pedido ao anterior e cancelado ja, sem esperar o ciclo.</summary>
    public void ModelChanged()
    {
        lock (_gate)
            foreach (var line in _lines.Values.Where(l => l.Step is Step.Asking or Step.Answered && l.Model != _model())) Withdraw(line);
    }

    /// <summary>
    /// A legenda do tradutor foi para a tela neste texto (ja limpo para ele): "Traduzir de novo" nao tem mais o que revelar.
    /// Vale tambem para o que Look nao acompanha, com a opcao ou a IA desligadas no meio da sessao.
    /// </summary>
    public void TranslatorShown(string text) => _ours.Remove(text);

    /// <summary>
    /// A pessoa pediu outra traducao deste texto: a IA nao mexe mais nele. Devolve a legenda da IA que ela esta vendo, ou
    /// null se a legenda e do tradutor.
    /// </summary>
    public string? Drop(string text)
    {
        lock (_gate)
        {
            text = TextFilters.ForTranslation(text);
            _chosen.Add(text);
            var seen = _ours.TryGet(text, out var ours) ? ours : null;
            _ours.Remove(text);
            return seen;
        }
    }

    /// <summary>"Esquecer": some tudo o que veio da tela.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            _answers.Clear();
            _onlyOurs.Clear();
            _ours.Clear();
            _left.Clear();
            _chosen.Clear();
        }
    }

    /// <summary>"Tentar de novo": a pausa acaba agora.</summary>
    public void Resume()
    {
        lock (_gate)
        {
            _pausedUntil = 0;
            _strikes = _pauses = 0;
            _times.Clear();
            _state = new RefinerState();
        }
        StateChanged?.Invoke();
    }

    // ---------------------------------------------------------------- quando pedir

    /// <summary>Tem quem fale, ou termina como frase. Rotulo de menu, letra solta e botao ficam de fora.</summary>
    private static bool IsSpeech(TextBlock block) =>
        !block.IsLabel && !block.ReadingOnly && (block.Speaker != null || block.Text.TrimEnd() is { Length: > 0 } t && "。！？!?.…」".Contains(t[^1]));

    private void Prepare(Line line, TextBlock block, IReadOnlyList<TextBlock> blocks, List<(TextBlock Block, string)>? given, long now, bool fast)
    {
        if (line.CaptionAt != 0 && now - line.CaptionAt > _limits.Total.TotalMilliseconds)
        {
            if (line.Request != null) _diagnostics.Ai.Add(AiCount.Late);
            line.Step = Step.Done;
            return;
        }
        if (_model() is not { } model) return;
        // A fala de cima ainda nao tem legenda: vale esperar por ela, que e o contexto desta. A que ganhou a dela nesta mesma
        // passada (given) ja esta na conversa.
        bool waits = blocks.Any(b => b != block && b.State is BlockState.Recognized or BlockState.Translating && b.Bounds.Y < block.Bounds.Y &&
                            block.Bounds.Y - b.Bounds.Y <= block.LineHeight * 5 && DialogueMemory.IsDialogue(b) && !(fast && given?.Any(g => g.Block == b) == true));
        if (waits && !fast) return;

        // Lida antes dos nomes: se um mudar no meio, a proxima passada confere de novo.
        int version = _game.Version;
        var text = TextFilters.ForTranslation(block.Text);
        var previous = _game.Dialogue.Before(block, _game.Current?.Key, now);
        var language = Language(block, text, previous, fast);
        if (language == null)
        {
            if (line.CaptionAt != 0 && !waits) line.Step = Step.Done;
            return;
        }
        int letters = text.Count(char.IsLetter);
        bool alone = previous.Count == 0 && (line.Speaker == null || _game.GenderOf(line.Speaker) == Gender.None);
        if (!AiLanguages.IsMeasured(AiLanguages.Source(language), AiLanguages.Target(_target)) ||
            letters < (language == "en" ? 5 : 3) || text.Length > _limits.LongestText ||
            alone && !(fast && block.Spoken) ||
            IsDecided(text) || !_writesNames(text))
        {
            if (!waits) line.Step = Step.Done;
            return;
        }

        var request = new AiRequest(language, _target, AsShown(block.Text), Named(line.Speaker),
            previous.TakeLast(2).Select(p => new AiTurn(Named(p.Speaker), AsShown(p.Original), p.Shown)).ToList(), [], _game.Note,
            block.State == BlockState.Translated ? block.Plain ?? block.Translation : null);
        var terms = TermsFor(request);
        line.Request = request with { Terms = terms.Select(t => new AiTerm(t.Source, t.Target, (AiGender)(int)t.Gender)).ToList() };
        (line.Model, line.Terms, line.Gender, line.Version, line.Alone) = (model, terms, _game.GenderOf(line.Speaker), version, alone);
        // As legendas das falas anteriores ficam fora da chave: com elas, a caixa que some e volta era pedida de novo e
        // trocava de legenda outra vez, so porque a de cima tinha ganhado a dela no meio.
        line.Key = string.Join('\u0001', new[] { model, language, _target, request.Text, request.Speaker, line.Gender.ToString(), request.Game }
            .Concat(terms.Select(t => $"{t.Source}\u0002{t.Target}\u0002{t.Gender}")).Append("\u0003")
            .Concat(request.Previous.SelectMany(p => new[] { p.Speaker, p.Source })));
        bool remembered = _answers.TryGet(line.Key, out var known);
        if (waits && !(remembered && known.Length > 0 && known != TranslatorFirst))
        {
            line.Request = null;
            return;
        }
        // A dele nao serve mais (era da reserva, por exemplo) e ainda nao ha outra: a IA volta a valer.
        if (remembered && known == TranslatorFirst && !HasTranslator(block))
        {
            _answers.Remove(line.Key);
            remembered = false;
        }
        if (!remembered)
        {
            // A do tradutor ja esta na tela: nem se pergunta. A que a fala ja teve da IA volta com ela, por isso so aqui.
            if (!CaptionChoice.AiEnters(HasTranslator(block), !alone)) line.Step = Step.Done;
            return;
        }
        _diagnostics.Ai.Add(AiCount.Remembered);
        if (known.Length == 0 || known == TranslatorFirst) line.Step = Step.Done;
        else (line.Step, line.Answer) = (Step.Answered, known);
    }

    private static string? Named(string? speaker) => string.IsNullOrWhiteSpace(speaker) ? null : speaker.Trim();

    /// <summary>
    /// O texto do jeito do jogo: com ？ e … largos, como nos pedidos medidos. A limpeza que o tradutor recebe troca essa
    /// pontuacao; aqui so vale quando ela consertou outra coisa (aspa solta, tudo em maiusculas).
    /// </summary>
    private static string AsShown(string text)
    {
        var cleaned = TextFilters.ForTranslation(text);
        return text.Normalize(NormalizationForm.FormKC).Trim() == cleaned ? text.Trim() : cleaned;
    }

    private string? Language(TextBlock block, string text, IReadOnlyList<DialogueLine> previous, bool fast)
    {
        if (_sourceOf(text) is { } known) return AiLanguages.BaseCode(known);
        var guess = TextFilters.GuessLanguage(text);
        // So ideogramas, no meio de falas com kana: e japones.
        if (guess == "zh" && previous.Any(p => TextFilters.GuessLanguage(p.Original) == "ja")) return "ja";
        if (guess != null) return guess;
        // Letras latinas. A primeira fala da sessao nao tem de quem herdar a lingua: so sai na frente a que e ingles sem duvida.
        if (fast && !HasTranslator(block))
            return EnglishWords.IsEnglish(text) ? "en" : _detected == null || !EnglishWords.MayBeEnglish(text) ? null : AiLanguages.BaseCode(_detected);
        var detected = block.State == BlockState.Translated ? block.SourceLanguage : previous.Count > 0 ? _detected : null;
        return detected == null ? null : AiLanguages.BaseCode(detected);
    }

    private IReadOnlyList<Term> TermsFor(AiRequest r) => _game.TermsIn(
        r.Previous.Select(p => p.Source).Append(r.Text).Concat(r.Previous.Select(p => p.Speaker).Append(r.Speaker).OfType<string>()));

    // ---------------------------------------------------------------- quando trocar

    /// <summary>A legenda que a fala ja tinha, para o trecho em que ela voltou; null se nao ha o que mudar.</summary>
    private string? Again(Line line, TextBlock block)
    {
        if (line.Shown == null || block.State == BlockState.Translated && block.Plain == line.Shown || IsDecided(TextFilters.ForTranslation(block.Text))) return null;
        if (block.State != BlockState.Translated) line.Open = block.AwaitsTranslator = true;
        return line.Shown;
    }

    /// <summary>A resposta chegou: devolve a legenda nova, ou null se fica a que esta.</summary>
    private string? Settle(Line line, TextBlock block, long now, bool fast)
    {
        line.Step = Step.Done;
        var caption = block.State == BlockState.Translated ? block.Plain ?? block.Translation : null;
        if (caption != null && now - line.CaptionAt > _limits.Total.TotalMilliseconds)
        {
            _diagnostics.Ai.Add(AiCount.Late);
            return null;
        }
        var text = OutputChecks.FixLeadingCase(line.Answer!, line.Request!.Text, caption, line.Request.Previous.LastOrDefault(), line.Request.Speaker);
        if (AiLanguages.BaseCode(_target) == "pt" && _game.GenderOf(line.Speaker) == Gender.Feminine) text = SpeakerGender.Feminine(text);
        if (caption != null && CaptionChoice.SameLetters(text, caption))
        {
            _diagnostics.Ai.Add(AiCount.Same);
            // Refeita (a pessoa mexeu num nome) e igual: continua sendo da IA, e a do tradutor ainda vai chegar.
            if (block.AwaitsTranslator) line.Shown = caption;
            return null;
        }
        _diagnostics.Ai.Add(caption == null ? AiCount.First : AiCount.Swapped);
        if (caption == null)
        {
            line.CaptionAt = now;
            if (fast) line.Open = block.AwaitsTranslator = true;
        }
        _ours.Add(TextFilters.ForTranslation(block.Text), text);
        return line.Shown = text;
    }

    // ---------------------------------------------------------------- fila

    private Line? Next()
    {
        if (Environment.TickCount64 < _pausedUntil || _model() == null) return null;
        // Com o tradutor fora do ar a da IA e a unica legenda que ha: sem limite, um por vez.
        // O tradutor que passou da hora de responder tambem nao segura as outras.
        long late = Environment.TickCount64 - (long)_limits.TranslatorLate.TotalMilliseconds;
        bool full = _lines.Values.Count(l => l.Alone && (l.Open && l.CaptionAt > late || l.Step is Step.Asking or Step.Answered)) >= _limits.Alone;
        return _lines.Values.Where(l => l.Step == Step.Waiting && l.Request != null && l.Model == _model() && !(l.Alone && full && !l.Failed))
            .MaxBy(l => (!l.Alone, l.Order));
    }

    private async Task AskAsync()
    {
        while (true)
        {
            Line line;
            AiRequest request;
            string key;
            CancellationTokenSource cancel;
            lock (_gate)
            {
                if (Next() is not { } next)
                {
                    _asking = false;
                    return;
                }
                (line, request, key) = (next, next.Request!, next.Key);
                line.Step = Step.Asking;
                line.Cancel = cancel = new CancellationTokenSource();
            }
            AiResult result;
            try { result = await _ai.TranslateAsync(request, cancel.Token).ConfigureAwait(false); }
            catch (Exception ex)
            {
                // Defeito nosso, nunca da fala: o tipo basta no registro.
                _diagnostics.Log("Falha no pedido da IA: " + ex.GetType().Name);
                result = new AiResult(null, AiRejection.Unreachable, default);
            }
            bool restart, state;
            lock (_gate)
            {
                (state, restart) = Count(result);
                // Se ja ha uma, o tradutor chegou primeiro e esta terminou no instante em que era cancelada: fica a que esta.
                if ((result.Accepted || result.Rejection is >= AiRejection.Truncated and <= AiRejection.Misread) && !_answers.TryGet(key, out _))
                    _answers.Add(key, result.Accepted ? result.Text! : "");
                // Outro (ou nenhum) quando se desistiu deste pedido: a fala ja esta noutra.
                if (line.Cancel == cancel)
                    (line.Cancel, line.Step, line.Answer) = (null, result.Accepted ? Step.Answered : Step.Done, result.Accepted ? result.Text : null);
                // O mesmo pedido noutro lugar da tela: a mesma resposta, na mesma hora.
                if (result.Accepted)
                    foreach (var same in _lines.Values.Where(l => l.Step == Step.Waiting && l.Request != null && l.Key == key))
                        (same.Step, same.Answer) = (Step.Answered, result.Text);
            }
            if (restart && !_restart())
            {
                Pause(_limits.Pauses[^1]);
                state = true;
            }
            if (result.Accepted) Changed?.Invoke();
            if (state) StateChanged?.Invoke();
        }
    }

    /// <summary>Poe o resultado nas contas e decide a pausa.</summary>
    private (bool StateChanged, bool Restart) Count(AiResult result)
    {
        if (result.Rejection == AiRejection.Canceled)
        {
            _diagnostics.Ai.Add(AiCount.Asked);
            _diagnostics.Ai.Add(AiCount.Gone);
            return default;
        }
        if (!result.Accepted) _diagnostics.Ai.Add(result.Rejection);
        if (result.Rejection == AiRejection.Unsupported) return default;
        _diagnostics.Ai.Add(AiCount.Asked);
        if (result.Rejection is not (AiRejection.Unreachable or AiRejection.Http))
        {
            _diagnostics.Record(Stage.Context, result.Elapsed.TotalMilliseconds);
            _times.Enqueue(result.Elapsed.TotalMilliseconds);
            while (_times.Count > _limits.Window) _times.Dequeue();
        }

        bool restart = false;
        // Antes da pausa, que tambem mexe no estado: sem isso ninguem era avisado de que ela comecou.
        var before = _state;
        if (result.Rejection is AiRejection.Timeout or AiRejection.Unreachable or AiRejection.Http)
        {
            if (result.HttpStatus == 429) Pause(result.RetryAfter ?? _limits.Pauses[0]);
            else if (++_strikes >= _limits.Strikes)
            {
                _strikes = 0;
                if (_pauses < _limits.Pauses.Count) Pause(_limits.Pauses[_pauses++]);
                else (restart, _pauses) = (true, 0);
            }
        }
        else _strikes = _pauses = 0;

        var sorted = _times.Order().ToArray();
        double? typical = sorted.Length == 0 ? null : DiagnosticsService.Percentile(sorted, 0.5);
        _state = new RefinerState(Environment.TickCount64 < _pausedUntil, sorted.Length == _limits.Window && typical > _limits.SlowMs, typical, result.HttpStatus);
        return (before != _state, restart);
    }

    private void Pause(TimeSpan time)
    {
        lock (_gate)
        {
            if (time > TimeSpan.FromMinutes(10)) time = TimeSpan.FromMinutes(10);
            _pausedUntil = Environment.TickCount64 + (long)time.TotalMilliseconds;
            _state = _state with { Paused = true };
        }
        _diagnostics.Log($"IA em pausa por {time.TotalSeconds:F0} s.");
        _ = EndPauseAsync(time);
    }

    private async Task EndPauseAsync(TimeSpan time)
    {
        await Task.Delay(time + TimeSpan.FromMilliseconds(20)).ConfigureAwait(false);
        lock (_gate)
        {
            if (!_state.Paused || Environment.TickCount64 < _pausedUntil) return;
            _state = _state with { Paused = false };
        }
        StateChanged?.Invoke();
        Changed?.Invoke();
    }
}
