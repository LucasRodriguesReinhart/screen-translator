using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TelaTradutor.App;

/// <summary>
/// O movimento do programa: molas curtas, que respondem na hora e assentam sem tremer. Com as animacoes
/// desligadas (aqui ou no Windows) tudo vai direto ao estado final.
/// </summary>
public static class Motion
{
    public static bool Reduced { get; set; }
    public static bool Enabled => !Reduced && SystemParameters.ClientAreaAnimation;

    /// <summary>Acelera e freia: a curva da abertura.</summary>
    public static readonly IEasingFunction Vai = Frozen(new PassageEase { EasingMode = EasingMode.EaseIn });
    /// <summary>So freia.</summary>
    public static readonly IEasingFunction Sai = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    /// <summary>Mola: sai depressa, passa 2% do lugar e volta.</summary>
    public static readonly IEasingFunction Mola = Frozen(new SpringEase { EasingMode = EasingMode.EaseIn });

    private sealed class PassageEase : EasingFunctionBase
    {
        private static readonly KeySpline Curve = new(.7, 0, .2, 1);
        protected override double EaseInCore(double t) => Curve.GetSplineProgress(t);
        protected override Freezable CreateInstanceCore() => new PassageEase();
    }

    /// <summary>Um corpo preso a uma mola pouco amortecida, parado no comeco e assentado (0,1%) no fim.</summary>
    private sealed class SpringEase : EasingFunctionBase
    {
        private const double Damping = .78, Speed = 9.2;
        private static readonly double Swing = Speed * Math.Sqrt(1 - Damping * Damping);
        protected override double EaseInCore(double t) => t >= 1 ? 1
            : 1 - Math.Exp(-Damping * Speed * t) * (Math.Cos(Swing * t) + Damping * Speed / Swing * Math.Sin(Swing * t));
        protected override Freezable CreateInstanceCore() => new SpringEase();
    }

    private static IEasingFunction Frozen(EasingFunctionBase ease)
    {
        ease.Freeze();
        return ease;
    }

    /// <summary>Anima uma propriedade numerica ate o valor.</summary>
    public static void To(IAnimatable target, DependencyProperty property, double value, double ms, IEasingFunction ease,
        double? from = null, Action? done = null)
    {
        if (!Enabled)
        {
            Set(target, property, value);
            done?.Invoke();
            return;
        }
        var animation = new DoubleAnimation(value, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, From = from };
        if (done != null) animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
    }

    /// <summary>Para a animacao e fixa o valor.</summary>
    public static void Set(IAnimatable target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    /// <summary>
    /// O elemento aparece vindo de perto (dx, dy) enquanto deixa de ser transparente. No fim nada fica animado:
    /// a transparencia e o deslocamento custam uma camada por quadro.
    /// </summary>
    public static void Enter(FrameworkElement element, double dx = 0, double dy = 0, double ms = 380)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (!Enabled)
        {
            element.RenderTransform = Transform.Identity;
            return;
        }
        To(element, UIElement.OpacityProperty, 1, ms * .55, Sai, from: 0, done: () => element.BeginAnimation(UIElement.OpacityProperty, null));
        if (dx == 0 && dy == 0) return;
        var move = new TranslateTransform();
        element.RenderTransform = move;
        void Rest() { if (element.RenderTransform == move) element.RenderTransform = Transform.Identity; }
        if (dx != 0) To(move, TranslateTransform.XProperty, 0, ms, Mola, from: dx, done: Rest);
        if (dy != 0) To(move, TranslateTransform.YProperty, 0, ms, Mola, from: dy, done: Rest);
    }

    /// <summary>Troca de conteudo no mesmo lugar: o novo surge por cima do antigo sem nada sair do lugar.</summary>
    public static void Swap(FrameworkElement element, double ms = 220) =>
        To(element, UIElement.OpacityProperty, 1, ms, Sai, from: .25, done: () => element.BeginAnimation(UIElement.OpacityProperty, null));
}
