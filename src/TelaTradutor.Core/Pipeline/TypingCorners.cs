using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// Cantos da tela onde ja se viu uma fala ser digitada nesta sessao. O primeiro pedaco de uma fala nao
/// cresceu de nada, entao o TypingGate nao o segurava e ele ia ao tradutor. No canto conhecido, um
/// trecho novo, curto e sem ponto final espera assentar como os demais. Fala que aparece inteira tem
/// ponto final ou e comprida, e nao espera.
/// </summary>
public sealed class TypingCorners
{
    private const int MaxCorners = 8, ShortAsian = 14, ShortLatin = 28;
    private readonly List<(int X, int Y, int Height, bool Vertical)> _corners = new();


    /// <summary>Esta fala esta sendo digitada: guarda onde ela comeca.</summary>
    public void Remember(TextBlock block)
    {
        if (Near(block)) return;
        if (_corners.Count == MaxCorners) _corners.RemoveAt(0);
        _corners.Add((Start(block), block.Bounds.Y, block.LineHeight, block.Vertical));
    }

    public bool IsFirstPiece(TextBlock block) =>
        _corners.Count > 0 && !TypingGate.EndsSentence(block.Text) &&
        block.Text.Length <= (block.Text.Any(TextGrouper.IsCjk) ? ShortAsian : ShortLatin) && Near(block);

    /// <summary>Em coluna vertical a fala comeca no canto direito.</summary>
    private static int Start(TextBlock block) => block.Vertical ? block.Bounds.Right : block.Bounds.X;

    private bool Near(TextBlock block) => _corners.Any(c =>
    {
        int near = Math.Max(c.Height, block.LineHeight) * 3 / 4 + 4;
        return c.Vertical == block.Vertical && Math.Abs(c.X - Start(block)) <= near && Math.Abs(c.Y - block.Bounds.Y) <= near;
    });
}
