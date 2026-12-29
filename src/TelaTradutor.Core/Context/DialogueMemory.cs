using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>Uma fala que ja passou: o original, a legenda que foi MOSTRADA e quem falou.</summary>
public sealed record DialogueLine(string Original, string Shown, string? Speaker);

/// <summary>
/// As ultimas falas da cena, para a IA que refaz a fala com contexto (ContextRefiner). Vive so
/// na memoria: nunca vai para arquivo nem para o diagnostico. Recebe apenas trechos que ganharam
/// legenda, ou seja, que ja passaram pelas regras de privacidade. Pode ser lida de qualquer thread.
/// </summary>
public sealed class DialogueMemory
{
    /// <summary>Sem fala nova por este tempo, a cena e outra.</summary>
    public const int PauseMs = 90_000;
    private const int Capacity = 12;

    private readonly object _gate = new();
    private readonly List<(DialogueLine Line, long BlockId, int Y)> _lines = new();
    /// <summary>Onde comecou a ultima fala, e para onde ela foi depois (Moved). A seguinte pode aparecer perto de um ou do outro.</summary>
    private RectI _place;
    private RectI? _moved;
    private int _lineHeight;
    private string? _language, _game;
    private long _lastAt;

    /// <summary>As falas da cena, da mais antiga para a mais nova.</summary>
    public IReadOnlyList<DialogueLine> Recent { get { lock (_gate) return _lines.Select(l => l.Line).ToList(); } }

    public void Clear() { lock (_gate) _lines.Clear(); }

    /// <summary>
    /// Fala, e nao menu nem placar: tem quem fale, foi digitada na tela, ou a pontuacao do fim e de fala (ponto, aspas de
    /// fala, reticencias, ou a virgula de uma frase dividida em duas caixas).
    /// </summary>
    public static bool IsDialogue(TextBlock block) =>
        !block.IsLabel && !block.ReadingOnly && block.Text.Count(char.IsLetter) >= 2 &&
        (block.Speaker != null || block.GrowingSince != 0 || block.Spoken || EndsLikeSpeech(block.Text) && !block.Text.Any(char.IsDigit));

    private static bool EndsLikeSpeech(string text) => TextGrouper.EndsSentence(text) || text.TrimEnd() is { Length: > 0 } t && "…」』、，,".Contains(t[^1]);

    /// <summary>A fala de block ganhou a legenda shown. A mesma fala com legenda nova so troca a legenda.</summary>
    public void Add(TextBlock block, string shown, string? game, long nowMs)
    {
        if (!IsDialogue(block)) return;
        lock (_gate)
        {
            // Mostrada de novo como ja estava: nada mudou na conversa, nem a cena.
            if (_lines.Any(l => l.BlockId == block.Id && l.Line.Original == block.Text && l.Line.Shown == shown && l.Line.Speaker == block.Speaker))
            {
                _lastAt = nowMs;
                return;
            }
            if (!SameScene(block, game, nowMs)) _lines.Clear();
            int known = IndexOf(block);
            (_lastAt, _language, _game, _place, _moved, _lineHeight) = (nowMs, TextFilters.GuessLanguage(block.Text), game, block.Bounds, null, block.LineHeight);

            var line = new DialogueLine(block.Text, shown, block.Speaker);
            if (known >= 0) _lines[known] = (line, block.Id, block.Bounds.Y);
            else _lines.Add((line, block.Id, block.Bounds.Y));
            if (_lines.Count > Capacity) _lines.RemoveAt(0);
        }
    }

    /// <summary>A fala que estava no trecho from agora esta em block: o registro rolou, ou a caixa sumiu por um instante.</summary>
    public void Moved(long from, TextBlock block)
    {
        lock (_gate)
        {
            int known = _lines.FindIndex(l => l.BlockId == from);
            if (known < 0) return;
            _lines[known] = (_lines[known].Line, block.Id, block.Bounds.Y);
            if (known == _lines.Count - 1) _moved = block.Bounds;
        }
    }

    /// <summary>As falas que vem antes desta na cena, ainda que ela mesma nao tenha legenda; vazio se ela comeca outra cena.</summary>
    public IReadOnlyList<DialogueLine> Before(TextBlock block, string? game, long nowMs)
    {
        lock (_gate)
        {
            if (_lines.Count == 0 || !SameScene(block, game, nowMs)) return Array.Empty<DialogueLine>();
            int known = IndexOf(block);
            return _lines.Take(known < 0 ? _lines.Count : known).Select(l => l.Line).ToList();
        }
    }

    private bool SameScene(TextBlock block, string? game, long nowMs)
    {
        var language = TextFilters.GuessLanguage(block.Text);
        // Kanji puro e "zh" para o palpite local: dentro de uma cena japonesa continua sendo ela.
        bool otherLanguage = language != _language && !(language is "zh" or "ja" && _language is "zh" or "ja");
        return nowMs - _lastAt <= PauseMs && !otherLanguage && game == _game && (SamePlace(block, _place) || _moved is { } moved && SamePlace(block, moved));
    }

    private int IndexOf(TextBlock block)
    {
        int known = _lines.FindIndex(l => l.BlockId == block.Id);
        if (known >= 0 || _lines.Count == 0) return known;
        // Fala que saiu pela metade (o jogo parou no meio dela) da lugar a completa. A que ja fechava a frase so era metade
        // se esta aqui vinha crescendo desde antes da legenda dela: "うん。" e depois "うん。行こう。" sao duas falas.
        var last = _lines[^1].Line;
        if (IsSameSpeaker(last, block) && block.Text.StartsWith(last.Original, StringComparison.Ordinal) &&
            (!TextGrouper.EndsSentence(last.Original) || block.GrowingSince != 0 && block.GrowingSince < _lastAt)) return _lines.Count - 1;
        // A caixa sumiu e voltou (um menu por cima) ou a leitura trocou uma letra: e a mesma fala. So vale se depois dela
        // vieram falas mais abaixo, que estavam na tela junto; dita de novo mais tarde, e outra fala.
        for (int i = _lines.Count - 1; i >= 0; i--)
        {
            if (IsSameLine(_lines[i].Line, block)) return i;
            if (_lines[i].Y <= block.Bounds.Y + block.LineHeight / 2) break;
        }
        return -1;
    }

    /// <summary>O mesmo texto, ou quase: uma letra lida diferente a cada doze, so em fala que nao seja curta. Pergunta nunca e a mesma fala que uma afirmacao.</summary>
    private static bool IsSameLine(DialogueLine line, TextBlock block)
    {
        string a = line.Original, b = block.Text;
        if (!IsSameSpeaker(line, block)) return false;
        if (a == b) return true;
        int length = Math.Min(a.Length, b.Length);
        return length >= 7 && (a[^1] is '?' or '？') == (b[^1] is '?' or '？') && NameSound.Distance(a, b) <= Math.Max(1, length / 12);
    }

    /// <summary>O rotulo pode faltar numa das leituras; dois nomes diferentes sao duas pessoas.</summary>
    private static bool IsSameSpeaker(DialogueLine line, TextBlock block) => line.Speaker == null || block.Speaker == null || line.Speaker == block.Speaker;

    /// <summary>A mesma caixa de dialogo: as falas comecam perto umas das outras. A segunda frase de uma caixa fica algumas linhas abaixo.</summary>
    private bool SamePlace(TextBlock block, RectI place)
    {
        int h = Math.Max(_lineHeight, block.LineHeight);
        return Math.Abs(block.Bounds.Y - place.Y) <= h * 5 &&
               (Math.Abs(block.Bounds.X - place.X) <= h * 6 || Math.Abs(block.Bounds.CenterX - place.CenterX) <= h * 6);
    }
}
