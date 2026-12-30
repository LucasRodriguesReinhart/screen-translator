using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>Algo esta acontecendo e nao se sabe quanto falta: oito tracos em roda, com o escuro andando de um para o outro.</summary>
public sealed class Spinner : FrameworkElement
{
    private const int Spokes = 8;
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Spinner),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private int _head;

    public Spinner()
    {
        SetResourceReference(InkProperty, "Apagado");
        IsHitTestVisible = false;
        _timer.Tick += (_, _) =>
        {
            _head = (_head + 1) % Spokes;
            InvalidateVisual();
        };
        // Nada roda escondido.
        IsVisibleChanged += (_, _) => _timer.IsEnabled = IsVisible && Motion.Enabled;
    }

    protected override Size MeasureOverride(Size availableSize) => new(20, 20);

    protected override void OnRender(DrawingContext dc)
    {
        double side = Math.Min(ActualWidth, ActualHeight), center = side / 2;
        var pen = new Pen((Brush)GetValue(InkProperty), side * .11) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        for (int i = 0; i < Spokes; i++)
        {
            double angle = 2 * Math.PI * i / Spokes, behind = (_head - i + Spokes) % Spokes;
            var way = new Vector(Math.Sin(angle), -Math.Cos(angle));
            dc.PushOpacity(1 - .8 * behind / (Spokes - 1));
            dc.DrawLine(pen, new Point(center, center) + way * side * .24, new Point(center, center) + way * side * .43);
            dc.Pop();
        }
    }
}
