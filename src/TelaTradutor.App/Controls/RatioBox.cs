using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Caixa de proporcao fixa: ocupa a largura que recebe e tira a altura dela.</summary>
public sealed class RatioBox : Decorator
{
    /// <summary>Altura dividida pela largura: 0,625 e a caixa 16:10 da previa.</summary>
    public double Ratio { get; set; } = 0.625;

    protected override Size MeasureOverride(Size constraint)
    {
        double width = double.IsInfinity(constraint.Width) ? 0 : constraint.Width;
        var size = new Size(width, Math.Round(width * Ratio));
        Child?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(arrangeSize));
        return arrangeSize;
    }
}
