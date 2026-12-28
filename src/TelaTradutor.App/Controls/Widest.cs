using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>
/// As listas crescem com a janela ate 1100 px. Dai em diante o que sobra fica entre elas e a barra de
/// rolagem, que continua a 10 px da borda direita da janela.
/// </summary>
internal static class Widest
{
    public const double List = 1100;
    private const double Gap = 10, Bar = 12;

    /// <summary>Vale para listas cujo Padding e o vao entre as linhas e a barra (sempre com lugar guardado).</summary>
    public static void Limit(Control list) => list.SizeChanged += (_, e) =>
    {
        if (e.WidthChanged) list.Padding = list.Padding with { Right = Math.Max(Gap, e.NewSize.Width - Bar - List) };
    };
}
