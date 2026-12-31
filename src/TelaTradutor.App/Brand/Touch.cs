using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>O que os modelos do tema fazem quando a pessoa toca: encolher sob o dedo, girar a seta, crescer ao abrir.</summary>
public static class Touch
{
    /// <summary>Apertado: a peca encolhe um pouco e, solta, volta com mola.</summary>
    public static readonly DependencyProperty DownProperty = DependencyProperty.RegisterAttached("Down", typeof(bool), typeof(Touch), new PropertyMetadata(false, OnDown));
    /// <summary>A seta de uma secao aberta da um quarto de volta.</summary>
    public static readonly DependencyProperty TurnedProperty = DependencyProperty.RegisterAttached("Turned", typeof(bool), typeof(Touch), new PropertyMetadata(false, OnTurned));
    /// <summary>Uma lista, um menu ou uma dica: cresce do RenderTransformOrigin cada vez que aparece.</summary>
    public static readonly DependencyProperty RisesProperty = DependencyProperty.RegisterAttached("Rises", typeof(bool), typeof(Touch), new PropertyMetadata(false, OnRises));
    /// <summary>Corta o conteudo nos cantos redondos do cartao (a borda do WPF arredonda so o proprio fundo).</summary>
    public static readonly DependencyProperty RoundProperty = DependencyProperty.RegisterAttached("Round", typeof(double), typeof(Touch), new PropertyMetadata(0.0, OnRound));

    public static bool GetDown(DependencyObject o) => (bool)o.GetValue(DownProperty);
    public static void SetDown(DependencyObject o, bool value) => o.SetValue(DownProperty, value);
    public static bool GetTurned(DependencyObject o) => (bool)o.GetValue(TurnedProperty);
    public static void SetTurned(DependencyObject o, bool value) => o.SetValue(TurnedProperty, value);
    public static bool GetRises(DependencyObject o) => (bool)o.GetValue(RisesProperty);
    public static void SetRises(DependencyObject o, bool value) => o.SetValue(RisesProperty, value);
    public static double GetRound(DependencyObject o) => (double)o.GetValue(RoundProperty);
    public static void SetRound(DependencyObject o, double value) => o.SetValue(RoundProperty, value);

    private static T Own<T>(FrameworkElement element) where T : Transform, new()
    {
        if (element.RenderTransform is T { IsFrozen: false } own) return own;
        var made = new T();
        element.RenderTransform = made;
        element.RenderTransformOrigin = new Point(.5, .5);
        return made;
    }

    private static void OnDown(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var scale = Own<ScaleTransform>((FrameworkElement)o);
        bool down = (bool)e.NewValue;
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            Motion.To(scale, side, down ? .955 : 1, down ? 90 : 420, down ? Motion.Sai : Motion.Mola);
    }

    private static void OnTurned(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var element = (FrameworkElement)o;
        var turn = Own<RotateTransform>(element);
        double angle = (bool)e.NewValue ? 90 : 0;
        if (element.IsLoaded) Motion.To(turn, RotateTransform.AngleProperty, angle, 380, Motion.Mola);
        else Motion.Set(turn, RotateTransform.AngleProperty, angle);
    }

    private static void OnRises(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var element = (FrameworkElement)o;
        element.IsVisibleChanged -= OnShown;
        if ((bool)e.NewValue) element.IsVisibleChanged += OnShown;
    }

    private static void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        if (e.NewValue is not true || !Motion.Enabled) return;
        var scale = new ScaleTransform();
        element.RenderTransform = scale;
        Motion.To(element, UIElement.OpacityProperty, 1, 140, Motion.Sai, from: 0);
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Motion.To(scale, side, 1, 320, Motion.Mola, from: .9);
    }

    private static void OnRound(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var element = (FrameworkElement)o;
        element.SizeChanged -= OnRounded;
        element.SizeChanged += OnRounded;
    }

    private static void OnRounded(object sender, SizeChangedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        double radius = GetRound(element);
        element.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
    }
}
