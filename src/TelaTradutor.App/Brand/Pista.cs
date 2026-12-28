using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>
/// A pista curta da marca: uma linha da Trilha com cinco N, apagada, e um N aceso que anda por ela
/// enquanto algo demora sem ter medida. Sem animacoes, fica acesa no N do meio.
/// </summary>
public sealed class Pista : FrameworkElement
{
    private const int Count = 5;
    private const double Period = 70.5, Wide = 87, Tall = 89, Side = 20;
    private static readonly Geometry Letter = Frozen();

    private static readonly DependencyProperty DimProperty = DependencyProperty.Register("Dim", typeof(Brush), typeof(Pista),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LightProperty = DependencyProperty.Register("Light", typeof(Brush), typeof(Pista),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private int _lit = Count / 2;

    public Pista()
    {
        SetResourceReference(DimProperty, "Linha");
        SetResourceReference(LightProperty, "Luz");
        _timer.Tick += (_, _) =>
        {
            _lit = (_lit + 1) % Count;
            InvalidateVisual();
        };
        // Nada roda com a pista escondida.
        IsVisibleChanged += (_, _) => _timer.IsEnabled = IsVisible && Motion.Enabled;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Ceiling((Period * (Count - 1) + Wide) * Side / Tall), Side);

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(Side / Tall, Side / Tall));
        // As hastes vizinhas se sobrepoem: o N aceso vai por cima.
        for (int i = 0; i < Count; i++) if (i != _lit) Draw(dc, i, (Brush)GetValue(DimProperty));
        Draw(dc, _lit, (Brush)GetValue(LightProperty));
        dc.Pop();
    }

    private static void Draw(DrawingContext dc, int index, Brush brush)
    {
        dc.PushTransform(new TranslateTransform(index * Period, 0));
        dc.DrawGeometry(brush, null, Letter);
        dc.Pop();
    }

    private static Geometry Frozen()
    {
        var letter = Geometry.Parse("M0 0H20.96L70.5 66.77V0H87V89H66.04L16.5 22.24V89H0Z");
        letter.Freeze();
        return letter;
    }
}
