using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>
/// O palco: ao ligar, uma onda laranja nasce no botao, toma a parte de cima da janela e
/// traduz as palavras por onde passa; ao desligar, volta para dentro do botao.
/// </summary>
public partial class MainWindow
{
    internal enum VisualMode { Off, Starting, On, Busy, Paused, Problem }

    private const double Full = 380, ButtonRadius = 74;
    private const double SpreadMs = 640, ShrinkMs = 460;
    private static readonly IEasingFunction Spread = new SineEase { EasingMode = EasingMode.EaseOut };

    private readonly SolidColorBrush _ink = new(Colors.Black), _inkSoft = new(Colors.Black), _wordInk = new(Colors.Black), _powerInk = new(Mascot.Cream);
    private VisualMode _visual = (VisualMode)(-1);
    private long _pulsedAt;

    private static bool IsLit(VisualMode mode) => mode is not (VisualMode.Off or VisualMode.Starting);

    private void InitStage()
    {
        TitleText.Foreground = Headline.Foreground = _ink;
        MessageText.Foreground = _inkSoft;
        Words.Ink = _wordInk;
        PowerIcon.Stroke = PowerText.Foreground = _powerInk;
        foreach (var button in TitleRow.Children.OfType<System.Windows.Controls.Button>()) button.Foreground = _inkSoft;

        PowerButton.MouseEnter += (_, _) => Motion.To(DiscHover, OpacityProperty, 0.14, 160);
        PowerButton.MouseLeave += (_, _) => Motion.To(DiscHover, OpacityProperty, 0, 220);
        PreviewMouseMove += (_, e) => Buddy.LookAt(e.GetPosition(Buddy).X - Buddy.Width / 2);
        MouseLeave += (_, _) => Buddy.LookAt(0);
        Activated += (_, _) => SetLively(true);
        Deactivated += (_, _) => SetLively(false);
        ThemeManager.Changed += () => PaintInk(0, 0);
    }

    /// <summary>Enfeites continuos so com a janela em uso: jogando, o programa fica quieto.</summary>
    internal void SetLively(bool lively)
    {
        Words.Lively = lively;
        Buddy.Lively = lively;
    }

    private Color Paint(string key) => ((SolidColorBrush)FindResource(key)).Color;

    /// <summary>Cores que precisam contrastar com o palco, creme ou laranja.</summary>
    private void PaintInk(double ms, double delay)
    {
        bool lit = IsLit(_visual);
        Motion.To(_ink, SolidColorBrush.ColorProperty, lit ? Mascot.Cream : Paint("StageInk"), ms, delay);
        Motion.To(_inkSoft, SolidColorBrush.ColorProperty, lit ? Color.FromRgb(0xFF, 0xEC, 0xDF) : Paint("StageMuted"), ms, delay);
        Motion.To(_wordInk, SolidColorBrush.ColorProperty, lit ? Color.FromArgb(0xB8, 0xFF, 0xE3, 0xD2) : Paint("Word"), ms, delay);
    }

    internal void SetVisual(VisualMode mode)
    {
        if (mode == _visual) return;
        var previous = _visual;
        bool first = (int)previous < 0;
        bool wasLit = !first && IsLit(previous), lit = IsLit(mode);
        _visual = mode;

        var (hot, warm, deep) = mode switch
        {
            VisualMode.Paused => (Color.FromRgb(0x94, 0x85, 0x72), Color.FromRgb(0x76, 0x69, 0x59), Color.FromRgb(0x5A, 0x4F, 0x42)),
            VisualMode.Problem => (Color.FromRgb(0xB9, 0x4C, 0x40), Color.FromRgb(0x98, 0x38, 0x2E), Color.FromRgb(0x74, 0x28, 0x20)),
            _ => (Color.FromRgb(0xE0, 0x83, 0x5F), Color.FromRgb(0xC4, 0x63, 0x3F), Color.FromRgb(0xA3, 0x4A, 0x2B)),
        };
        double paint = wasLit ? 400 : 0;
        if (lit || first)
        {
            Motion.To(GradHot, GradientStop.ColorProperty, hot, paint);
            Motion.To(GradWarm, GradientStop.ColorProperty, warm, paint);
            Motion.To(GradDeep, GradientStop.ColorProperty, deep, paint);
        }

        PowerText.Text = mode switch { VisualMode.Off => "LIGAR", VisualMode.Starting => "CANCELAR", _ => "DESLIGAR" };
        if (first) PaintInk(0, 0);
        else if (lit != wasLit)
        {
            if (lit) Expand(previous == VisualMode.Starting); else Shrink();
        }
        if (mode == VisualMode.Starting || previous == VisualMode.Starting) Halo(mode == VisualMode.Starting, mode == VisualMode.Off);

        Buddy.SetMood(mode switch
        {
            VisualMode.Off => MascotMood.Sleeping,
            VisualMode.Busy => MascotMood.Working,
            VisualMode.Paused or VisualMode.Problem => MascotMood.Worried,
            _ => MascotMood.Awake,
        });
    }

    private void Expand(bool halo)
    {
        double start = halo ? 104 : ButtonRadius - 4;
        double When(double distance) => SpreadMs * 2 / Math.PI * Math.Asin(Math.Clamp((distance - start) / (Full - start), 0, 1));

        Motion.To(StageFill, OpacityProperty, 1, 160);
        Grow(Full, SpreadMs, Spread, start);
        Words.Turn(true, When);
        PaintInk(220, When(110));
        // O branco nasce no centro do botao logo atras da onda.
        Motion.To(DiscOnScale, ScaleTransform.ScaleXProperty, 1, 420, Motion.Pop, 90);
        Motion.To(DiscOnScale, ScaleTransform.ScaleYProperty, 1, 420, Motion.Pop, 90);
        Motion.To(_powerInk, SolidColorBrush.ColorProperty, Color.FromRgb(0xB8, 0x56, 0x36), 200, 130);
        Buddy.Tint(Mascot.Cream, 180, 40);
    }

    private void Shrink()
    {
        double When(double distance) => ShrinkMs / Math.PI * Math.Acos(Math.Clamp(1 - 2 * (1 - distance / Full), -1, 1));

        Grow(0, ShrinkMs, Motion.Swing);
        Words.Turn(false, When);
        PaintInk(200, When(150));
        Motion.To(DiscOnScale, ScaleTransform.ScaleXProperty, 0, 260, Motion.Leave, 140);
        Motion.To(DiscOnScale, ScaleTransform.ScaleYProperty, 0, 260, Motion.Leave, 140);
        Motion.To(_powerInk, SolidColorBrush.ColorProperty, Mascot.Cream, 180, 240);
        Buddy.Tint(Mascot.Orange, 180, When(100));
    }

    private void Grow(double radius, double ms, IEasingFunction ease, double? from = null)
    {
        Motion.To(Wave, EllipseGeometry.RadiusXProperty, radius, ms, ease, from: from);
        Motion.To(Wave, EllipseGeometry.RadiusYProperty, radius, ms, ease, from: from);
    }

    /// <summary>Preparando: um halo respira ao redor do botao e o anel gira.</summary>
    private void Halo(bool on, bool cancelled)
    {
        Motion.To(Loader, OpacityProperty, on ? 1 : 0, 220, done: () =>
        {
            if (_visual != VisualMode.Starting) LoaderSpin.BeginAnimation(RotateTransform.AngleProperty, null);
        });
        if (on)
        {
            Motion.Loop(LoaderSpin, RotateTransform.AngleProperty, 0, 360, 1150, reverse: false);
            Motion.To(StageFill, OpacityProperty, 0.28, 120);
            Grow(106, 420, Motion.Pop, ButtonRadius - 6);
        }
        else if (cancelled) Grow(0, 260, Motion.Leave);
    }

    /// <summary>Uma onda fina sai do botao a cada traducao nova.</summary>
    private void Beat()
    {
        long now = Environment.TickCount64;
        if (!Motion.Enabled || !IsVisible || WindowState == WindowState.Minimized || now - _pulsedAt < 650) return;
        _pulsedAt = now;
        Motion.To(PulseScale, ScaleTransform.ScaleXProperty, 1.75, 900, Motion.Sweep, from: 1);
        Motion.To(PulseScale, ScaleTransform.ScaleYProperty, 1.75, 900, Motion.Sweep, from: 1);
        Motion.To(Pulse, OpacityProperty, 0, 800, Motion.Settle, from: 0.7);
    }

    /// <summary>Entrada ao abrir: o mascote cai em cima do botao e os controles sobem em cascata.</summary>
    internal void Enter()
    {
        if (!Motion.Enabled) return;
        Motion.Cascade(Sheet.Children.OfType<FrameworkElement>(), delay: 120);
        var fall = new TranslateTransform();
        Buddy.RenderTransform = fall;
        Motion.To(fall, TranslateTransform.YProperty, 0, 620, new BounceEase { Bounces = 2, Bounciness = 4.5 }, 80, -90);
        Motion.To(Words, OpacityProperty, 1, 600, Motion.Settle, 260, 0);
    }
}
