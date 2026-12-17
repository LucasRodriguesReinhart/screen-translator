using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TelaTradutor.App;

/// <summary>
/// Vocabulario de movimento do programa: poucas curvas e duracoes, usadas em todo lugar.
/// Com as animacoes desligadas (aqui ou no Windows) tudo vai direto ao estado final.
/// </summary>
public static class Motion
{
    public static bool Reduced { get; set; }
    public static bool Enabled => !Reduced && SystemParameters.ClientAreaAnimation;

    // Entra rapido e assenta; sai acelerando; repique so para o que "pula".
    public static readonly IEasingFunction Settle = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction Sweep = Frozen(new QuinticEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction Leave = Frozen(new CubicEase { EasingMode = EasingMode.EaseIn });
    public static readonly IEasingFunction Swing = Frozen(new SineEase { EasingMode = EasingMode.EaseInOut });
    public static readonly IEasingFunction Pop = Frozen(new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut });

    private static IEasingFunction Frozen(EasingFunctionBase ease)
    {
        ease.Freeze();
        return ease;
    }

    /// <summary>Anima uma propriedade numerica ate o valor.</summary>
    public static void To(IAnimatable target, DependencyProperty property, double value, double ms = 220,
        IEasingFunction? ease = null, double delay = 0, double? from = null, Action? done = null)
    {
        if (!Enabled || ms <= 0 && delay <= 0)
        {
            Set(target, property, value);
            done?.Invoke();
            return;
        }
        var animation = new DoubleAnimation(value, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = ease ?? Settle,
            BeginTime = TimeSpan.FromMilliseconds(delay),
        };
        if (from is { } start)
        {
            animation.From = start;
            // Durante a espera o elemento ja fica no ponto de partida.
            if (delay > 0) Set(target, property, start);
        }
        if (done != null) animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
    }

    public static void To(IAnimatable target, DependencyProperty property, Color value, double ms = 300, double delay = 0)
    {
        if (!Enabled || ms <= 0 && delay <= 0)
        {
            Set(target, property, value);
            return;
        }
        target.BeginAnimation(property, new ColorAnimation(value, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = Settle,
            BeginTime = TimeSpan.FromMilliseconds(delay),
        });
    }

    /// <summary>Para a animacao e fixa o valor.</summary>
    public static void Set(IAnimatable target, DependencyProperty property, object value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    /// <summary>Vai e volta sem parar (30 quadros por segundo: enfeite nao disputa a placa com o jogo).</summary>
    public static void Loop(IAnimatable target, DependencyProperty property, double from, double to, double ms,
        bool reverse = true, IEasingFunction? ease = null, double delay = 0)
    {
        if (!Enabled) return;
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            AutoReverse = reverse,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease ?? (reverse ? Swing : null),
            BeginTime = TimeSpan.FromMilliseconds(delay),
        };
        Timeline.SetDesiredFrameRate(animation, 30);
        target.BeginAnimation(property, animation);
    }

    /// <summary>Entrada em cascata: cada item sobe e aparece um pouco depois do anterior.</summary>
    public static void Cascade(IEnumerable<FrameworkElement> items, double step = 45, double rise = 14, double delay = 0)
    {
        if (!Enabled) return;
        int i = 0;
        foreach (var item in items)
        {
            var move = new TranslateTransform();
            item.RenderTransform = move;
            double wait = delay + i++ * step;
            To(move, TranslateTransform.YProperty, 0, 420, Sweep, wait, rise);
            To(item, UIElement.OpacityProperty, 1, 260, Settle, wait, 0);
        }
    }

    private static readonly DependencyProperty NextTextProperty =
        DependencyProperty.RegisterAttached("NextText", typeof(string), typeof(Motion));

    /// <summary>Troca um texto: o antigo sobe e some, o novo chega por baixo.</summary>
    public static void Swap(TextBlock block, string text, double distance = 8, Action? changed = null)
    {
        if ((block.GetValue(NextTextProperty) as string ?? block.Text) == text) return;
        bool first = block.Text.Length == 0;
        block.SetValue(NextTextProperty, text);
        if (!Enabled || first)
        {
            block.Text = text;
            changed?.Invoke();
            return;
        }
        if (block.RenderTransform is not TranslateTransform { IsFrozen: false } move) block.RenderTransform = move = new TranslateTransform();
        To(move, TranslateTransform.YProperty, -distance, 110, Leave);
        To(block, UIElement.OpacityProperty, 0, 110, Leave, done: () =>
        {
            block.Text = block.GetValue(NextTextProperty) as string ?? "";
            changed?.Invoke();
            To(move, TranslateTransform.YProperty, 0, 260, Sweep, 0, distance);
            To(block, UIElement.OpacityProperty, 1, 200, Settle, 0, 0);
        });
    }
}

/// <summary>Botoes afundam ao clicar e voltam com um leve repique.</summary>
public static class Press
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(Press),
        new PropertyMetadata(false, (o, e) =>
        {
            if (o is not ButtonBase button) return;
            button.PreviewMouseLeftButtonDown -= Down;
            button.PreviewMouseLeftButtonUp -= Up;
            button.MouseLeave -= Up;
            if (e.NewValue is not true) return;
            button.PreviewMouseLeftButtonDown += Down;
            button.PreviewMouseLeftButtonUp += Up;
            button.MouseLeave += Up;
        }));

    public static void SetEnabled(DependencyObject o, bool value) => o.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);

    private static void Down(object sender, RoutedEventArgs e) => Go((ButtonBase)sender, 0.95, 70, Motion.Settle);

    private static void Up(object sender, RoutedEventArgs e)
    {
        var button = (ButtonBase)sender;
        if (button.RenderTransform is ScaleTransform { ScaleX: < 1 }) Go(button, 1, 260, Motion.Pop);
    }

    private static void Go(ButtonBase button, double to, double ms, IEasingFunction ease)
    {
        if (button.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
        {
            button.RenderTransformOrigin = new Point(0.5, 0.5);
            button.RenderTransform = scale = new ScaleTransform();
        }
        Motion.To(scale, ScaleTransform.ScaleXProperty, to, ms, ease);
        Motion.To(scale, ScaleTransform.ScaleYProperty, to, ms, ease);
    }
}

/// <summary>Chave liga/desliga: a bolinha estica enquanto corre.</summary>
public static class Toggle
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(Toggle),
        new PropertyMetadata(false, (o, e) =>
        {
            if (o is not CheckBox box || e.NewValue is not true) return;
            box.Loaded += (_, _) => Move(box, false);
            box.Checked += (_, _) => Move(box, true);
            box.Unchecked += (_, _) => Move(box, true);
        }));

    public static void SetEnabled(DependencyObject o, bool value) => o.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);

    private static void Move(CheckBox box, bool animate)
    {
        box.ApplyTemplate(); // numa pagina ainda escondida o modelo nao foi montado
        if (box.Template?.FindName("PART_Knob", box) is not Border knob || box.Template.FindName("PART_On", box) is not Border on) return;
        bool active = box.IsChecked == true;
        if (knob.RenderTransform is not TranslateTransform { IsFrozen: false } move) knob.RenderTransform = move = new TranslateTransform();
        if (!animate || !Motion.Enabled)
        {
            Motion.Set(move, TranslateTransform.XProperty, active ? 18.0 : 0.0);
            Motion.Set(on, UIElement.OpacityProperty, active ? 1.0 : 0.0);
            return;
        }
        Motion.To(move, TranslateTransform.XProperty, active ? 18 : 0, 240, Motion.Sweep);
        Motion.To(on, UIElement.OpacityProperty, active ? 1 : 0, 180);
        var stretch = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(20, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70)), Motion.Settle));
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(16, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(230)), Motion.Settle));
        knob.BeginAnimation(FrameworkElement.WidthProperty, stretch);
    }
}
