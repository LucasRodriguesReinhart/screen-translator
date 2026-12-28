using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>Uma fala que ja passou: o original, a legenda que foi MOSTRADA e quem falou.</summary>
public sealed record DialogueLine(string Original, string Shown, string? Speaker);

/// <summary>
/// As ultimas falas da cena, para um tradutor que use contexto (etapa B; hoje ninguem le). Vive so
/// na memoria: nunca vai para arquivo nem para o diagnostico. Recebe apenas trechos que ganharam
/// legenda, ou seja, que ja passaram pelas regras de privacidade. Pode ser lida de qualquer thread.
/// </summary>
public sealed class DialogueMemory
{
    /// <summary>Sem fala nova por este tempo, a cena e outra.</summary>
    public const int PauseMs = 90_000;
    private const int Capacity = 12;

    private readonly object _gate = new();
    private readonly List<(DialogueLine Line, long BlockId)> _lines = new();
    private RectI _place;
    private int _lineHeight;
    private string? _language, _game;
    private long _lastAt;

    /// <summary>As falas da cena, da mais antiga para a mais nova.</summary>
    public IReadOnlyList<DialogueLine> Recent { get { lock (_gate) return _lines.Select(l => l.Line).ToList(); } }

    public void Clear() { lock (_gate) _lines.Clear(); }

    /// <summary>Fala, e nao menu nem placar: tem quem fale, foi digitada na tela, ou e uma frase com ponto final.</summary>
    public static bool IsDialogue(TextBlock block) =>
        !block.IsLabel && !block.ReadingOnly && block.Text.Count(char.IsLetter) >= 2 &&
        (block.Speaker != null || block.GrowingSince != 0 || TextGrouper.EndsSentence(block.Text) && !block.Text.Any(char.IsDigit));

    /// <summary>A fala de block ganhou a legenda shown. A mesma fala com legenda nova so troca a legenda.</summary>
    public void Add(TextBlock block, string shown, string? game, long nowMs)
    {
        if (!IsDialogue(block)) return;
        lock (_gate)
        {
            var language = TextFilters.GuessLanguage(block.Text);
            // Kanji puro e "zh" para o palpite local: dentro de uma cena japonesa continua sendo ela.
            bool otherLanguage = language != _language && !(language is "zh" or "ja" && _language is "zh" or "ja");
            if (_lines.Count > 0 && (nowMs - _lastAt > PauseMs || otherLanguage || game != _game || !SamePlace(block))) _lines.Clear();
            (_lastAt, _language, _game, _place, _lineHeight) = (nowMs, language, game, block.Bounds, block.LineHeight);

            var line = new DialogueLine(block.Text, shown, block.Speaker);
            int known = _lines.FindIndex(l => l.BlockId == block.Id);
            // Fala que saiu pela metade (o jogo parou no meio dela) da lugar a completa. "うん。" dito por um e
            // "うん。行こう。" dito por outro sao duas falas.
            if (known < 0 && _lines.Count > 0 && _lines[^1].Line is var last && last.Speaker == block.Speaker && !TextGrouper.EndsSentence(last.Original) &&
                block.Text.StartsWith(last.Original, StringComparison.Ordinal)) known = _lines.Count - 1;
            if (known >= 0) _lines[known] = (line, block.Id);
            else _lines.Add((line, block.Id));
            if (_lines.Count > Capacity) _lines.RemoveAt(0);
        }
    }

    /// <summary>A mesma caixa de dialogo: as falas comecam perto umas das outras. A segunda frase de uma caixa fica algumas linhas abaixo.</summary>
    private bool SamePlace(TextBlock block)
    {
        int h = Math.Max(_lineHeight, block.LineHeight);
        return Math.Abs(block.Bounds.Y - _place.Y) <= h * 5 &&
               (Math.Abs(block.Bounds.X - _place.X) <= h * 6 || Math.Abs(block.Bounds.CenterX - _place.CenterX) <= h * 6);
    }
}
