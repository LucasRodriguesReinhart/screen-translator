using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>
/// O padrao Trilha da marca: o N repetido em linhas continuas, apagado. No maximo uma peca
/// acende: um N so, que pode andar pela linha enquanto o programa prepara a leitura.
/// </summary>
public sealed class Trilha : FrameworkElement
{
    // Medidas da marca: corte da diagonal, inclinacao, haste, altura, largura e periodo do N; distancia entre as linhas.
    private const double Notch = 20.96, Slope = 0.742, Stem = 16.5, Tall = 89, Wide = 87, Period = 70.5, Step = 120;
    // O recorte e um so em todos os tamanhos, de 16 por 10: a linha do meio inteira e a metade de baixo e a de cima
    // das vizinhas; dos lados elas saem do quadro. A luz anda pelos N da linha do meio que se veem.
    private const int Columns = 7, Seen = 5;
    private static readonly Rect View = new(20, -75.5, 384, 240), ShortView = new(0, 0, (Seen - 1) * Period + Wide, Tall);
    private static readonly Geometry[] Lanes = { Polygon(LanePoints(-Step, Columns)), Polygon(LanePoints(0, Columns)), Polygon(LanePoints(Step, Columns)) };
    private static readonly Geometry[] ShortLane = { Polygon(LanePoints(0, Seen)) };

    private static readonly DependencyProperty DimProperty = DependencyProperty.Register("Dim", typeof(Brush), typeof(Trilha),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LightProperty = DependencyProperty.Register("Light", typeof(Brush), typeof(Trilha),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private int _lit = -1;
    private bool _walking;
    private bool _short;

    /// <summary>A luz anda pela linha do meio, N por N (parada no terceiro N quando as animacoes estao desligadas).</summary>
    public bool Walking
    {
        get => _walking;
        set
        {
            if (value == _walking) return;
            _walking = value;
            _lit = value ? 2 : -1;
            Run();
            InvalidateVisual();
        }
    }

    /// <summary>A pista curta, ao lado de um texto: uma linha de cinco N, de 83 x 20.</summary>
    public bool Short
    {
        get => _short;
        set
        {
            _short = value;
            if (value) SetResourceReference(DimProperty, "Linha");
        }
    }

    public Trilha()
    {
        SetResourceReference(DimProperty, "Padrao");
        SetResourceReference(LightProperty, "Luz");
        ClipToBounds = true;
        _timer.Tick += (_, _) =>
        {
            _lit = (_lit + 1) % Seen;
            InvalidateVisual();
        };
        // Nada roda com o padrao escondido.
        IsVisibleChanged += (_, _) => Run();
    }

    private void Run() => _timer.IsEnabled = _walking && IsVisible && Motion.Enabled;

    protected override Size MeasureOverride(Size availableSize) => _short ? new Size(83, 20) : base.MeasureOverride(availableSize);

    protected override void OnRender(DrawingContext dc)
    {
        var view = _short ? ShortView : View;
        double scale = Math.Max(ActualWidth / view.Width, ActualHeight / view.Height);
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.PushTransform(new TranslateTransform(-view.X, -view.Y));
        var dim = (Brush)GetValue(DimProperty);
        foreach (var lane in _short ? ShortLane : Lanes) dc.DrawGeometry(dim, null, lane);
        if (_lit >= 0) dc.DrawGeometry((Brush)GetValue(LightProperty), null, Polygon(OnePoints(_lit, 0)));
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Uma linha inteira: os N colados, com a haste de um sendo a do seguinte.</summary>
    private static List<Point> LanePoints(double y, int columns)
    {
        var top = new List<Point> { new(0, y + Tall), new(0, y) };
        var bottom = new List<Point> { new(Stem, y + Tall) };
        for (int i = 0; i < columns; i++)
        {
            double x = i * Period;
            top.Add(new(x + Notch, y));
            top.Add(new(x + Period, y + (Period - Notch) / Slope));
            top.Add(new(x + Period, y));
            bottom.Add(new(x + Stem, y + Stem / Slope));
            bottom.Add(new(x + Wide - Notch, y + Tall));
            bottom.Add(new(x + Wide, y + Tall));
        }
        top.Add(new(columns * Period + Stem, y));
        bottom.Reverse();
        top.AddRange(bottom);
        return top;
    }

    /// <summary>Um N so da linha.</summary>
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
