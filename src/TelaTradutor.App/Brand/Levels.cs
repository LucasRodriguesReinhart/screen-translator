using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// O padrao Niveis da marca: cinco L um dentro do outro, cada um 1,42 vez maior que o anterior, vistos
/// pelo canto de baixo. Nunca acende; so aparece na lista vazia do Historico.
/// </summary>
public sealed class Levels : FrameworkElement
{
    // Proporcoes do L da marca: altura da haste deitada sobre a largura da haste, e o vao entre um L e o seguinte.
    private const double First = 16.5, Growth = 1.42, Foot = 31d / 33, Space = 14.5 / 33;
    private const int Count = 5;
    private static readonly (Geometry[] Shapes, double Side) All = Build();

    private static readonly DependencyProperty EvenProperty = DependencyProperty.Register("Even", typeof(Brush), typeof(Levels),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty OddProperty = DependencyProperty.Register("Odd", typeof(Brush), typeof(Levels),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty BackProperty = DependencyProperty.Register("Back", typeof(Brush), typeof(Levels),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Levels()
    {
        SetResourceReference(EvenProperty, "Padrao2");
        SetResourceReference(OddProperty, "Padrao");
        SetResourceReference(BackProperty, "PadraoFundo");
        ClipToBounds = true;
        IsHitTestVisible = false;
    }

    protected override Size MeasureOverride(Size availableSize) => new(208, 130);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle((Brush)GetValue(BackProperty), null, new Rect(0, 0, ActualWidth, ActualHeight));
        // Do quadrado do desenho aparecem os tres quartos de baixo, presos no canto de baixo a esquerda.
        double scale = Math.Max(ActualWidth / All.Side, ActualHeight / (All.Side * .75));
        dc.PushTransform(new TranslateTransform(0, ActualHeight - All.Side * scale));
        dc.PushTransform(new ScaleTransform(scale, scale));
        for (int i = 0; i < Count; i++) dc.DrawGeometry((Brush)GetValue(i % 2 == 0 ? EvenProperty : OddProperty), null, All.Shapes[i]);
        dc.Pop();
        dc.Pop();
    }

    private static (Geometry[], double) Build()
    {
        var (at, wide) = (new double[Count], new double[Count]);
        double x = 0;
        for (int i = 0; i < Count; i++)
        {
            (at[i], wide[i]) = (x, First * Math.Pow(Growth, i));
            x += wide[i] * (1 + Space);
        }
        double all = x - wide[^1] * Space;
        return (at.Zip(wide, (left, stem) =>
        {
            double bottom = all - left;
            var shape = Geometry.Parse(FormattableString.Invariant($"M{left},0 H{left + stem} V{bottom - stem * Foot} H{all} V{bottom} H{left} Z"));
            shape.Freeze();
            return shape;
        }).ToArray(), all);
    }
}
