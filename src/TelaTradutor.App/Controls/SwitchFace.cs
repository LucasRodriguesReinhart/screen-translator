using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// A chave: um trilho de 50 x 30 e o botao branco, que desliza com mola e alarga enquanto esta apertado. Um
/// elemento so, desenhado a mao: uma pagina de ajustes tem mais de dez delas.
/// </summary>
public sealed class SwitchFace : FrameworkElement
{
    private const double Wide = 50, Tall = 30, Gap = 2.5;

    public static readonly DependencyProperty OnProperty = DependencyProperty.Register(nameof(On), typeof(bool), typeof(SwitchFace),
        new PropertyMetadata(false, (o, e) => ((SwitchFace)o).Move(ShareProperty!, (bool)e.NewValue ? 1 : 0, 420, Motion.Mola)));
    public static readonly DependencyProperty HeldProperty = DependencyProperty.Register(nameof(Held), typeof(bool), typeof(SwitchFace),
        new PropertyMetadata(false, (o, e) => ((SwitchFace)o).Move(StretchProperty!, (bool)e.NewValue ? 1 : 0, 220, Motion.Sai)));
    private static readonly DependencyProperty ShareProperty = Drawn("Share", 0.0);
    private static readonly DependencyProperty StretchProperty = Drawn("Stretch", 0.0);
    private static readonly DependencyProperty RailProperty = Drawn<Brush?>("Rail", null);
    private static readonly DependencyProperty LightProperty = Drawn<Brush?>("Light", null);
    private static readonly Brush Near = Shade(.16), Far = Shade(.07);

    public SwitchFace()
    {
        SetResourceReference(RailProperty, "Chave");
        SetResourceReference(LightProperty, "Luz");
        IsHitTestVisible = false;
    }

    public bool On { get => (bool)GetValue(OnProperty); set => SetValue(OnProperty, value); }
    public bool Held { get => (bool)GetValue(HeldProperty); set => SetValue(HeldProperty, value); }

    private static DependencyProperty Drawn<T>(string name, T initial) => DependencyProperty.Register(name, typeof(T), typeof(SwitchFace),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    private static Brush Shade(double opacity)
    {
        var brush = new SolidColorBrush(Colors.Black) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    /// <summary>Antes de aparecer, ou mudada pelo programa com a pagina escondida, a chave ja nasce no lugar.</summary>
    private void Move(DependencyProperty property, double value, double ms, System.Windows.Media.Animation.IEasingFunction ease)
    {
        if (IsVisible) Motion.To(this, property, value, ms, ease);
        else Motion.Set(this, property, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Wide, Tall);

    protected override void OnRender(DrawingContext dc)
    {
        double share = (double)GetValue(ShareProperty), knob = Tall - 2 * Gap, wide = knob + 5 * (double)GetValue(StretchProperty);
        var rail = new Rect(0, 0, Wide, Tall);
        dc.DrawRoundedRectangle((Brush)GetValue(RailProperty), null, rail, Tall / 2, Tall / 2);
        if (share > 0)
        {
            dc.PushOpacity(Math.Min(1, share));
            dc.DrawRoundedRectangle((Brush)GetValue(LightProperty), null, rail, Tall / 2, Tall / 2);
            dc.Pop();
        }
        double x = Math.Clamp(Gap + share * (Wide - 2 * Gap - wide), 1, Wide - wide - 1);
        var face = new Rect(x, Gap, wide, knob);
        dc.DrawRoundedRectangle(Far, null, new Rect(x - 1, Gap + 1, wide + 2, knob + 1), knob / 2 + 1, knob / 2 + 1);
        dc.DrawRoundedRectangle(Near, null, new Rect(x - .25, Gap + .75, wide + .5, knob + .25), knob / 2, knob / 2);
        dc.DrawRoundedRectangle(Brushes.White, null, face, knob / 2, knob / 2);
    }
}
