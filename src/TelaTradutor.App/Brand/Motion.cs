using System.Windows;
using System.Windows.Media.Animation;

namespace TelaTradutor.App;

/// <summary>
/// Movimento da marca: so duas curvas, sem quique, mola nem elastico. Com as animacoes
/// desligadas (aqui ou no Windows) tudo vai direto ao estado final.
/// </summary>
public static class Motion
{
    public static bool Reduced { get; set; }
    public static bool Enabled => !Reduced && SystemParameters.ClientAreaAnimation;

    /// <summary>Acelera e freia: a curva das passagens da marca, cubic-bezier(.7, 0, .2, 1).</summary>
    public static readonly IEasingFunction Vai = Frozen(new PassageEase { EasingMode = EasingMode.EaseIn });
    /// <summary>So freia.</summary>
    public static readonly IEasingFunction Sai = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

    private sealed class PassageEase : EasingFunctionBase
    {
        private static readonly KeySpline Curve = new(.7, 0, .2, 1);
        protected override double EaseInCore(double t) => Curve.GetSplineProgress(t);
        protected override Freezable CreateInstanceCore() => new PassageEase();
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
}
