using System.Windows;
using System.Windows.Controls.Primitives;

namespace TelaTradutor.App;

/// <summary>
/// Onde as dicas abrem: coladas no controle, nunca na ponta do mouse. A distancia e o
/// VerticalOffset da dica (6 px no tema; 4 nos botoes da janela e das barras de baixo).
/// </summary>
public static class Tips
{
    /// <summary>Embaixo do controle, as bordas esquerdas no mesmo prumo; sem lugar embaixo, em cima.</summary>
    public static readonly CustomPopupPlacementCallback Below = (popup, target, gap) => new[] { At(0, target.Height + gap.Y), At(0, -popup.Height - gap.Y) };

    /// <summary>Botoes da janela: embaixo, as bordas direitas no mesmo prumo.</summary>
    public static readonly CustomPopupPlacementCallback BelowRight = (popup, target, gap) => new[] { At(target.Width - popup.Width, target.Height + gap.Y) };

    /// <summary>Botoes da barra de baixo de uma pagina: em cima (embaixo fica o pe), a esquerda ou a direita como o botao.</summary>
    public static readonly CustomPopupPlacementCallback Above = (popup, _, gap) => new[] { At(0, -popup.Height - gap.Y) };
    public static readonly CustomPopupPlacementCallback AboveRight = (popup, target, gap) => new[] { At(target.Width - popup.Width, -popup.Height - gap.Y) };

    private static CustomPopupPlacement At(double x, double y) => new(new Point(x, y), PopupPrimaryAxis.Horizontal);
}
