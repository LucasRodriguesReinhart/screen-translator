using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Empilha os filhos e mostra so os que cabem inteiros: nenhum aparece cortado pela metade.</summary>
public sealed class FitPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            if (height + child.DesiredSize.Height > availableSize.Height) break;
            height += child.DesiredSize.Height;
            width = Math.Max(width, child.DesiredSize.Width);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        bool fits = true;
        foreach (UIElement child in InternalChildren)
        {
            fits = fits && y + child.DesiredSize.Height <= finalSize.Height + 0.5;
            child.Arrange(fits ? new Rect(0, y, finalSize.Width, child.DesiredSize.Height) : new Rect());
            if (fits) y += child.DesiredSize.Height;
        }
        return finalSize;
    }
}
