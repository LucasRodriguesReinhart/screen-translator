using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>
/// Coluna de opcoes: ocupa a largura que houver ate um limite e fica sempre a esquerda (um
/// MaxWidth comum centralizaria a coluna, e na marca nada e centralizado).
/// </summary>
public sealed class Column : StackPanel
{
    public double Limit { get; set; } = 560;

    public Column() => HorizontalAlignment = HorizontalAlignment.Left;

    protected override Size MeasureOverride(Size constraint)
    {
        double width = Math.Min(constraint.Width, Limit);
        var size = base.MeasureOverride(new Size(width, constraint.Height));
        return new Size(width, size.Height);
    }
}
