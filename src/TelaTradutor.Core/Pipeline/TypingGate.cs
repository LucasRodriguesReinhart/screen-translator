using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// Falas de jogo aparecem letra a letra. Sem isto, cada pedaco ("Ontem a", "Ontem a noi")
/// ia ao tradutor e piscava na tela. O trecho que esta crescendo espera parar de crescer.
/// </summary>
public static class TypingGate
{
    /// <summary>Quanto tempo sem letra nova ate considerar a fala completa.</summary>
    public const int SettleMs = 320;
    /// <summary>Com pontuacao final a fala provavelmente acabou: espera bem menos.</summary>
    public const int SettleAfterPeriodMs = 140;
    /// <summary>Texto que nunca para de crescer (creditos, registro): traduz mesmo assim.</summary>
    public const int MaxHoldMs = 6000;
    /// <summary>
    /// Quanto a legenda do comeco (TextBlock.Held) espera a do texto inteiro, contado da ultima letra. O tradutor ja teria
    /// respondido (o pior tempo medido foi 3,2 s): depois disso, meia legenda engana mais do que ajuda.
    /// </summary>
    public const int MaxHeldMs = 5000;

    /// <summary>O texto novo e o antigo com mais letras no fim, no mesmo lugar?</summary>
    public static bool IsGrowth(TextBlock old, TextBlock now)
    {
        if (old.Vertical != now.Vertical || now.ReadingOnly) return false;
        string a = Normalize(old.Text), b = Normalize(now.Text);
        if (b.Length <= a.Length || a.Length == 0) return false;
        // Mesmo canto inicial (em coluna vertical, o canto direito).
        int near = Math.Max(old.LineHeight, now.LineHeight) * 3 / 4 + 4;
        int dx = now.Vertical ? now.Bounds.Right - old.Bounds.Right : now.Bounds.X - old.Bounds.X;
        if (Math.Abs(dx) > near || Math.Abs(now.Bounds.Y - old.Bounds.Y) > near) return false;
        // A ultima letra pode ter sido lida pela metade (ou fundida com a seguinte).
        int tail = a.Length <= 2 ? a.Length : Math.Max(2, a.Length / 6);
        int same = 0;
        while (same < a.Length && a[same] == b[same]) same++;
        return same >= a.Length - tail && (same > 0 || a.Length <= 2);
    }

    /// <summary>
    /// De um texto que IsGrowth aceitou: o novo comeca mesmo pelo antigo inteiro? IsGrowth so faz o texto esperar um pouco, e
    /// pode errar: com 2 letras, "ミカ" que da lugar a "ユウタ" passa por crescimento. Numa fala que ja tem corpo, a ultima letra
    /// pode ter sido lida pela metade.
    /// </summary>
    public static bool Continues(TextBlock old, TextBlock now)
    {
        var a = Normalize(old.Text);
        return Normalize(now.Text).StartsWith(a.Length > 6 ? a[..^1] : a, StringComparison.Ordinal);
    }

    /// <summary>
    /// Os dois textos so diferem nos numeros: e um contador ("SCORE 99" e "SCORE 100"), nao uma fala
    /// ganhando letras. Segurado a cada valor, ele passaria o jogo inteiro sem legenda.
    /// </summary>
    public static bool IsCounter(TextBlock old, TextBlock now)
    {
        if (old.Vertical != now.Vertical || !now.Text.Any(char.IsDigit) || !old.Text.Any(char.IsDigit)) return false;
        int near = Math.Max(old.LineHeight, now.LineHeight);
        return Math.Abs(old.Bounds.CenterY - now.Bounds.CenterY) <= near && old.Bounds.X < now.Bounds.Right && now.Bounds.X < old.Bounds.Right &&
               WithoutDigits(old.Text) == WithoutDigits(now.Text);
    }

    private static string WithoutDigits(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c) && !char.IsDigit(c)));

    private static string Normalize(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>
    /// Fim de frase como no agrupador, mais a nota musical (que fecha a fala, mas no agrupador
    /// grudaria um item de menu no de cima). Reticencias nao contam em nenhum dos dois: a fala
    /// costuma parar nelas no meio da frase, e liberar cedo mandaria meia frase ao tradutor.
    /// </summary>
    public static bool EndsSentence(string text)
    {
        var t = text.TrimEnd(' ', '"', '\'', ')', ']', '」', '』', '）', '”');
        return t.Length > 0 && (t[^1] == '♪' || TextGrouper.EndsSentence(t));
    }

    /// <summary>Milissegundos que faltam para liberar o trecho (0 = pode traduzir).</summary>
    public static int Remaining(TextBlock block, long nowMs)
    {
        if (block.GrewAt == 0) return 0;
        if (nowMs - block.GrowingSince >= MaxHoldMs) return 0;
        int settle = EndsSentence(block.Text) ? SettleAfterPeriodMs : SettleMs;
        return (int)Math.Max(0, settle - (nowMs - block.GrewAt));
    }
}
