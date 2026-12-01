using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TelaTradutor.App;

public enum MascotMood { Sleeping, Awake, Working, Worried }

/// <summary>
/// Bichinho em pixel-art laranja. Dorme com o tradutor desligado, acorda com um
/// pulo ao ligar, anda e olha em volta enquanto le a tela e treme quando algo falha.
/// </summary>
public sealed class Mascot : Canvas
{
    public const double Cell = 6;
    private static readonly Color Body = Color.FromRgb(0xD9, 0x77, 0x57);
    private static readonly Color Ink = Color.FromRgb(0x1F, 0x1E, 0x1B);

    // 14 x 9 celulas. B = corpo, E = olho.
    private static readonly string[] Shape =
    {
        "..BBBBBBBBBB..",
        "..BBBBBBBBBB..",
        "..BBEBBBBEBB..",
        "BBBBEBBBBEBBBB",
        "BBBBBBBBBBBBBB",
        "..BBBBBBBBBB..",
        "..BBBBBBBBBB..",
    };
    private static readonly int[] LegColumns = { 3, 5, 8, 10 };

    private readonly Canvas _figure = new() { Width = 14 * Cell, Height = 9 * Cell };
    private readonly TranslateTransform _hop = new();
    private readonly ScaleTransform _breath = new(1, 1, 7 * Cell, 7 * Cell);
    private readonly TranslateTransform _shake = new();
    private readonly ScaleTransform _eyeLid = new(1, 1, 0, 3.5 * Cell);
    private readonly TranslateTransform _gaze = new();
    private readonly TranslateTransform[] _legs = new TranslateTransform[4];
    private readonly TextBlock[] _sleepZ = new TextBlock[3];
    private readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(1.4) };
    private readonly Random _random = new();
    private MascotMood _mood = (MascotMood)(-1);

    public MascotMood Mood => _mood;

    public Mascot()
    {
        Width = 14 * Cell;
        Height = 9 * Cell + 8;
        ClipToBounds = false;
        IsHitTestVisible = false;
        // Contorno creme: separa o mascote do botao quando este fica laranja.
        Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 5, Color = Color.FromRgb(0xFA, 0xF9, 0xF5), Opacity = 1 };
        var body = new SolidColorBrush(Body);
        body.Freeze();
        var ink = new SolidColorBrush(Ink);
        ink.Freeze();

        // O corpo e uma unica forma: pixels separados abririam frestas ao "respirar".
        var eyes = new Canvas { RenderTransform = new TransformGroup { Children = { _eyeLid, _gaze } } };
        var silhouette = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int y = 0; y < Shape.Length; y++)
            for (int x = 0; x < Shape[y].Length; x++)
            {
                char c = Shape[y][x];
                if (c == '.') continue;
                silhouette.Children.Add(new RectangleGeometry(new Rect(x * Cell, y * Cell, Cell, Cell)));
                if (c == 'E') eyes.Children.Add(Pixel(ink, x, y));
            }
        silhouette.Freeze();
        _figure.Children.Add(new Path { Data = silhouette, Fill = body });
        _figure.Children.Add(eyes);

        for (int i = 0; i < 4; i++)
        {
            _legs[i] = new TranslateTransform();
            // A perna sobe um pouco por dentro do corpo para nao abrir fresta ao andar.
            var leg = new Rectangle { Width = Cell, Height = 2.5 * Cell, Fill = body, RenderTransform = _legs[i] };
            SetLeft(leg, LegColumns[i] * Cell);
            SetTop(leg, 6.5 * Cell);
            _figure.Children.Add(leg);
        }
        _figure.RenderTransform = new TransformGroup { Children = { _breath, _shake, _hop } };
        SetTop(_figure, 8);
        Children.Add(_figure);

        for (int i = 0; i < _sleepZ.Length; i++)
        {
            _sleepZ[i] = new TextBlock
            {
                Text = "z", FontFamily = new FontFamily("Georgia"), FontWeight = FontWeights.Bold,
                FontSize = 11 + i * 3, Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0x9A, 0x8C)), Opacity = 0,
                RenderTransform = new TranslateTransform(),
            };
            SetLeft(_sleepZ[i], 13 * Cell + i * 7);
            SetTop(_sleepZ[i], 4 - i * 6);
            Children.Add(_sleepZ[i]);
        }

        _blink.Tick += (_, _) => Blink();
        _look.Tick += (_, _) => LookAround();
        Unloaded += (_, _) => { _blink.Stop(); _look.Stop(); };
        SetMood(MascotMood.Sleeping);
    }

    private static Rectangle Pixel(Brush brush, int x, int y)
    {
        // Sobreposicao de 0,5 px evita frestas entre os "pixels" ao escalar.
        var r = new Rectangle { Width = Cell + 0.5, Height = Cell + 0.5, Fill = brush };
        SetLeft(r, x * Cell);
        SetTop(r, y * Cell);
        return r;
    }

    private static DoubleAnimation Anim(double? from, double to, double seconds, IEasingFunction? ease = null,
        bool forever = false, bool reverse = false, double beginSeconds = 0) => new()
    {
        From = from, To = to, Duration = TimeSpan.FromSeconds(seconds), EasingFunction = ease,
        RepeatBehavior = forever ? RepeatBehavior.Forever : new RepeatBehavior(1), AutoReverse = reverse,
        BeginTime = TimeSpan.FromSeconds(beginSeconds),
    };

    public void SetMood(MascotMood mood)
    {
        if (mood == _mood) return;
        var previous = _mood;
        _mood = mood;
        _blink.Stop();
        _look.Stop();
        _gaze.BeginAnimation(TranslateTransform.XProperty, Anim(null, 0, 0.2));
        foreach (var leg in _legs) leg.BeginAnimation(TranslateTransform.YProperty, null);
        foreach (var z in _sleepZ)
        {
            z.BeginAnimation(OpacityProperty, Anim(null, 0, 0.3));
            ((TranslateTransform)z.RenderTransform).BeginAnimation(TranslateTransform.YProperty, null);
        }
        _breath.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        switch (mood)
        {
            case MascotMood.Sleeping:
                _eyeLid.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(null, 0.18, 0.35));
                _hop.BeginAnimation(TranslateTransform.YProperty, Anim(null, 3, 0.5, new CubicEase()));
                _breath.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1, 0.95, 1.6, new SineEase(), forever: true, reverse: true));
                for (int i = 0; i < _sleepZ.Length; i++)
                {
                    var fade = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(3), BeginTime = TimeSpan.FromSeconds(i * 0.9) };
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.3)));
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                    _sleepZ[i].BeginAnimation(OpacityProperty, fade);
                    ((TranslateTransform)_sleepZ[i].RenderTransform).BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(6, -10, TimeSpan.FromSeconds(3)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(i * 0.9) });
                }
                break;

            case MascotMood.Awake:
            case MascotMood.Working:
                _eyeLid.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(null, 1, 0.15));
                if (previous is MascotMood.Sleeping or MascotMood.Worried || (int)previous < 0)
                    Hop();
                else
                    _hop.BeginAnimation(TranslateTransform.YProperty, Anim(null, 0, 0.3, new CubicEase()));
                _breath.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1, 1.03, 1.1, new SineEase(), forever: true, reverse: true));
                _blink.Interval = TimeSpan.FromSeconds(2.5 + _random.NextDouble() * 2);
                _blink.Start();
                if (mood == MascotMood.Working)
                {
                    // Passinhos alternados e olhar varrendo a tela.
                    for (int i = 0; i < 4; i++)
                        _legs[i].BeginAnimation(TranslateTransform.YProperty, Anim(0, -Cell * 0.8, 0.18, null, forever: true, reverse: true, beginSeconds: (i % 2) * 0.18));
                    _look.Start();
                    LookAround();
                }
                break;

            case MascotMood.Worried:
                _eyeLid.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(null, 0.45, 0.2));
                _hop.BeginAnimation(TranslateTransform.YProperty, Anim(null, 2, 0.3));
                var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.5) };
                foreach (var (x, t) in new[] { (0d, 0d), (-4d, 0.1), (4d, 0.2), (-3d, 0.3), (2d, 0.4), (0d, 0.5) })
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
                _shake.BeginAnimation(TranslateTransform.XProperty, shake);
                break;
        }
    }

    /// <summary>Pulo de alegria (ao acordar).</summary>
    public void Hop()
    {
        var hop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.6) };
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(-22, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.22)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.5)), new BounceEase { Bounces = 1, Bounciness = 3, EasingMode = EasingMode.EaseOut }));
        _hop.BeginAnimation(TranslateTransform.YProperty, hop);
    }

    private void Blink()
    {
        _blink.Interval = TimeSpan.FromSeconds(2.2 + _random.NextDouble() * 3);
        _eyeLid.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(1, 0.1, 0.07, reverse: true));
    }

    private void LookAround()
    {
        double target = (_random.Next(3) - 1) * Cell * 0.9;
        _gaze.BeginAnimation(TranslateTransform.XProperty, Anim(null, target, 0.25, new CubicEase()));
    }
}
