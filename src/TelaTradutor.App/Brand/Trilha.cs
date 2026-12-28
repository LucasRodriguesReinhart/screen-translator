using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>
/// O padrao Trilha da marca: o N repetido como pista continua, apagado. No maximo uma peca
/// acende: um N so, que pode andar pela pista enquanto o programa prepara a leitura.
/// </summary>
public sealed class Trilha : FrameworkElement
{
    // Medidas da marca: corte da diagonal, inclinacao, haste, altura, largura e periodo do N; distancia entre as pistas.
    private const double Notch = 20.96, Slope = 0.742, Stem = 16.5, Tall = 89, Wide = 87, Period = 70.5, Step = 120;
    private const int Columns = 9, Rows = 5, WalkRow = 2;
    private static readonly Geometry[] Lanes = Enumerable.Range(0, Rows).Select(r => Polygon(LanePoints(r * Step))).ToArray();

    private static readonly DependencyProperty DimProperty = DependencyProperty.Register("Dim", typeof(Brush), typeof(Trilha),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LightProperty = DependencyProperty.Register("Light", typeof(Brush), typeof(Trilha),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private int _lit = -1;
    private bool _walking;

    /// <summary>A luz anda pela pista do meio, N por N (parada no primeiro N quando as animacoes estao desligadas).</summary>
    public bool Walking
    {
        get => _walking;
        set
        {
            if (value == _walking) return;
            _walking = value;
            _lit = value ? 0 : -1;
            Run();
            InvalidateVisual();
        }
    }

    public Trilha()
    {
        SetResourceReference(DimProperty, "Padrao");
        SetResourceReference(LightProperty, "Luz");
        ClipToBounds = true;
        _timer.Tick += (_, _) =>
        {
            _lit = (_lit + 1) % Columns;
            InvalidateVisual();
        };
        // Nada roda com o padrao escondido.
        IsVisibleChanged += (_, _) => Run();
    }

    private void Run() => _timer.IsEnabled = _walking && IsVisible && Motion.Enabled;

    protected override void OnRender(DrawingContext dc)
    {
        // Mesmo enquadramento dos esbocos: a pista preenche a caixa e sobra para fora, centralizada.
        double viewWidth = Columns * Period - 40, viewHeight = Rows * Step - 60;
        double scale = Math.Max(ActualWidth / viewWidth, ActualHeight / viewHeight);
        dc.PushTransform(new TranslateTransform((ActualWidth - viewWidth * scale) / 2, (ActualHeight - viewHeight * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.PushTransform(new TranslateTransform(-20, -30));
        var dim = (Brush)GetValue(DimProperty);
        foreach (var lane in Lanes) dc.DrawGeometry(dim, null, lane);
        if (_lit >= 0) dc.DrawGeometry((Brush)GetValue(LightProperty), null, Polygon(OnePoints(_lit, WalkRow * Step)));
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Uma pista inteira: os N colados, com a haste de um sendo a do seguinte.</summary>
    private static List<Point> LanePoints(double y)
    {
        var top = new List<Point> { new(0, y + Tall), new(0, y) };
        var bottom = new List<Point> { new(Stem, y + Tall) };
        for (int i = 0; i < Columns; i++)
        {
            double x = i * Period;
            top.Add(new(x + Notch, y));
            top.Add(new(x + Period, y + (Period - Notch) / Slope));
            top.Add(new(x + Period, y));
            bottom.Add(new(x + Stem, y + Stem / Slope));
            bottom.Add(new(x + Wide - Notch, y + Tall));
            bottom.Add(new(x + Wide, y + Tall));
        }
        top.Add(new(Columns * Period + Stem, y));
        bottom.Reverse();
        top.AddRange(bottom);
        return top;
    }

    /// <summary>Um N so da pista.</summary>
    private static List<Point> OnePoints(int index, double y)
    {
        double x = index * Period;
        return new()
        {
            new(x, y), new(x, y + Tall), new(x + Stem, y + Tall), new(x + Stem, y + Stem / Slope), new(x + Wide - Notch, y + Tall),
            new(x + Wide, y + Tall), new(x + Wide, y), new(x + Period, y), new(x + Period, y + (Period - Notch) / Slope), new(x + Notch, y),
        };
    }

    private static Geometry Polygon(List<Point> points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], true, true);
            context.PolyLineTo(points.Skip(1).ToList(), false, false);
        }
        geometry.Freeze();
        return geometry;
    }
}
