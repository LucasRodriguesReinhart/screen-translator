using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>Empilha os filhos, com uma divisoria entre eles, e mostra so os que cabem inteiros: nenhum aparece cortado pela metade.</summary>
public sealed class FitPanel : Panel
{
    private static readonly DependencyProperty RuleProperty = DependencyProperty.Register("Rule", typeof(Brush), typeof(FitPanel),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private readonly List<double> _rules = new();

    public FitPanel() => SetResourceReference(RuleProperty, "Linha");

    protected override void OnRender(DrawingContext dc)
    {
        foreach (double y in _rules) dc.DrawRectangle((Brush)GetValue(RuleProperty), null, new Rect(0, Math.Round(y) - 1, ActualWidth, 1));
    }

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
        _rules.Clear();
        foreach (UIElement child in InternalChildren)
        {
            fits = fits && y + child.DesiredSize.Height <= finalSize.Height + 0.5;
            if (fits && y > 0) _rules.Add(y);
            child.Arrange(fits ? new Rect(0, y, finalSize.Width, child.DesiredSize.Height) : new Rect());
            if (fits) y += child.DesiredSize.Height;
        }
        InvalidateVisual();
        return finalSize;
    }
}
