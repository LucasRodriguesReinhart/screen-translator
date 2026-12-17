using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TelaTradutor.App;

public enum MascotMood { Sleeping, Awake, Working, Worried }

/// <summary>
/// Bichinho em pixel-art. Dorme com o tradutor desligado, acorda com um pulo ao ligar,
/// anda enquanto le a tela, treme quando algo falha e segue o mouse com os olhos.
/// Os movimentos continuos so rodam com a janela em uso (ver <see cref="Lively"/>).
/// </summary>
public sealed class Mascot : Canvas
{
    public static readonly Color Orange = Color.FromRgb(0xD9, 0x77, 0x57);
    public static readonly Color Cream = Color.FromRgb(0xFF, 0xF8, 0xEF);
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

    private readonly double _cell;
    private readonly SolidColorBrush _body = new(Orange);
    private readonly TranslateTransform _hop = new();
    private readonly ScaleTransform _squash;
    private readonly TranslateTransform _shake = new();
    private readonly ScaleTransform _eyeLid;
    private readonly TranslateTransform _gaze = new();
    private readonly TranslateTransform[] _legs = new TranslateTransform[4];
    private readonly TextBlock[] _sleepZ = new TextBlock[3];
    private readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(1.4) };
    private readonly Random _random = new();
    private MascotMood _mood = (MascotMood)(-1);
    private bool _lively;

    public MascotMood Mood => _mood;

    public Mascot() : this(6) { }

    public Mascot(double cell)
    {
        _cell = cell;
        _squash = new ScaleTransform(1, 1, 7 * cell, 9 * cell);
        _eyeLid = new ScaleTransform(1, 1, 0, 3 * cell);
        Width = 14 * cell;
        Height = 9 * cell;
        ClipToBounds = false;
        IsHitTestVisible = false;
        var ink = new SolidColorBrush(Ink);
        ink.Freeze();

        // O corpo e uma unica forma: pixels separados abririam frestas ao se deformar.
        var figure = new Canvas { Width = Width, Height = Height };
        var eyes = new Canvas { RenderTransform = new TransformGroup { Children = { _eyeLid, _gaze } } };
        var silhouette = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int y = 0; y < Shape.Length; y++)
            for (int x = 0; x < Shape[y].Length; x++)
            {
                char c = Shape[y][x];
                if (c == '.') continue;
                silhouette.Children.Add(new RectangleGeometry(new Rect(x * cell, y * cell, cell, cell)));
                if (c != 'E') continue;
                var eye = new Rectangle { Width = cell, Height = cell, Fill = ink };
                SetLeft(eye, x * cell);
                SetTop(eye, y * cell);
                eyes.Children.Add(eye);
            }
        silhouette.Freeze();
        figure.Children.Add(new Path { Data = silhouette, Fill = _body });
        figure.Children.Add(eyes);

        for (int i = 0; i < 4; i++)
        {
            _legs[i] = new TranslateTransform();
            // A perna sobe um pouco por dentro do corpo para nao abrir fresta ao andar.
            var leg = new Rectangle { Width = cell, Height = 2.5 * cell, Fill = _body, RenderTransform = _legs[i] };
            SetLeft(leg, LegColumns[i] * cell);
            SetTop(leg, 6.5 * cell);
            figure.Children.Add(leg);
        }
        figure.RenderTransform = new TransformGroup { Children = { _squash, _shake, _hop } };
        Children.Add(figure);

        for (int i = 0; i < _sleepZ.Length; i++)
        {
            _sleepZ[i] = new TextBlock
            {
                Text = "z", FontFamily = new FontFamily("Bahnschrift, Segoe UI"), FontWeight = FontWeights.Bold,
                FontSize = cell * (1.9 + i * 0.5), Opacity = 0, RenderTransform = new TranslateTransform(),
            };
            _sleepZ[i].SetResourceReference(TextBlock.ForegroundProperty, "Word");
            SetLeft(_sleepZ[i], 13 * cell + i * cell * 1.2);
            SetTop(_sleepZ[i], -cell * 0.8 - i * cell);
            Children.Add(_sleepZ[i]);
        }

        _blink.Tick += (_, _) => Blink();
        _look.Tick += (_, _) => Gaze((_random.Next(3) - 1) * 0.9, 250);
        Unloaded += (_, _) => { _blink.Stop(); _look.Stop(); };
        SetMood(MascotMood.Sleeping);
    }

    /// <summary>Movimentos continuos ligados? Desligue quando a janela nao esta em uso.</summary>
    public bool Lively
    {
        get => _lively;
        set
        {
            if (value == _lively) return;
            _lively = value;
            Idle();
        }
    }

    /// <summary>Cor do corpo: laranja sobre o creme, creme sobre o laranja.</summary>
    public void Tint(Color color, double ms = 300, double delay = 0) => Motion.To(_body, SolidColorBrush.ColorProperty, color, ms, delay);

    /// <summary>Olha para um lado (deslocamento horizontal em relacao ao proprio rosto).</summary>
    public void LookAt(double dx)
    {
        if (_mood is MascotMood.Sleeping or MascotMood.Working) return;
        Gaze(Math.Clamp(dx / 130, -1, 1) * 0.9, 160);
    }

    private void Gaze(double cells, double ms) => Motion.To(_gaze, TranslateTransform.XProperty, cells * _cell, ms);

    public void SetMood(MascotMood mood)
    {
        if (mood == _mood) return;
        var previous = _mood;
        bool first = (int)previous < 0; // ao nascer, ja aparece no humor certo
        _mood = mood;
        Gaze(0, 200);
        switch (mood)
        {
            case MascotMood.Sleeping:
                Motion.To(_eyeLid, ScaleTransform.ScaleYProperty, 0.18, first ? 0 : 350);
                break;
            case MascotMood.Worried:
                Motion.To(_eyeLid, ScaleTransform.ScaleYProperty, 0.45, 200);
                Shake();
                break;
            default:
                Motion.To(_eyeLid, ScaleTransform.ScaleYProperty, 1, 150);
                if (previous is MascotMood.Sleeping or MascotMood.Worried) Hop();
                break;
        }
        Idle();
    }

    /// <summary>Liga ou desliga os movimentos continuos do humor atual.</summary>
    private void Idle()
    {
        _blink.Stop();
        _look.Stop();
        foreach (var leg in _legs) Motion.Set(leg, TranslateTransform.YProperty, 0.0);
        foreach (var z in _sleepZ)
        {
            Motion.Set(z, OpacityProperty, 0.0);
            Motion.Set(z.RenderTransform, TranslateTransform.YProperty, 0.0);
        }
        bool sleeping = _mood == MascotMood.Sleeping;
        if (!_lively || !Motion.Enabled)
        {
            Motion.To(_squash, ScaleTransform.ScaleYProperty, sleeping ? 0.95 : 1, 300);
            // Parado, um "z" fixo ainda conta que ele dorme.
            if (sleeping) _sleepZ[1].Opacity = 0.9;
            return;
        }

        if (sleeping)
        {
            Motion.Loop(_squash, ScaleTransform.ScaleYProperty, 0.98, 0.92, 1700);
            for (int i = 0; i < _sleepZ.Length; i++)
            {
                var fade = new DoubleAnimationUsingKeyFrames
                {
                    RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(3.2), BeginTime = TimeSpan.FromSeconds(i * 0.9),
                };
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.3)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                Timeline.SetDesiredFrameRate(fade, 30);
                _sleepZ[i].BeginAnimation(OpacityProperty, fade);
                Motion.Loop(_sleepZ[i].RenderTransform, TranslateTransform.YProperty, _cell, -_cell * 1.7, 3200, reverse: false, delay: i * 900);
            }
            return;
        }

        _blink.Interval = TimeSpan.FromSeconds(2.5 + _random.NextDouble() * 2);
        _blink.Start();
        if (_mood == MascotMood.Working)
        {
            // Passinhos alternados e olhar varrendo a tela.
            for (int i = 0; i < 4; i++)
                Motion.Loop(_legs[i], TranslateTransform.YProperty, 0, -_cell * 0.8, 180, delay: i % 2 * 180);
            _look.Start();
        }
    }

    private static void Keys(IAnimatable target, DependencyProperty property, double delay, params (double Ms, double Value, IEasingFunction? Ease)[] keys)
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, value, ease) in keys)
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), ease));
        target.BeginAnimation(property, animation);
    }

    /// <summary>Pulo: agacha, estica no ar, amassa ao cair e assenta.</summary>
    public void Hop(double height = 26, double delay = 0)
    {
        if (!Motion.Enabled) return;
        Keys(_hop, TranslateTransform.YProperty, delay, (0, 0, null), (90, 0, null), (290, -height, Motion.Settle), (480, 0, Motion.Leave), (640, 0, null));
        Keys(_squash, ScaleTransform.ScaleYProperty, delay, (0, 1, null), (90, 0.8, Motion.Settle), (200, 1.14, Motion.Settle), (480, 1.04, null),
            (540, 0.82, Motion.Settle), (720, 1, Motion.Pop));
        Keys(_squash, ScaleTransform.ScaleXProperty, delay, (0, 1, null), (90, 1.12, Motion.Settle), (200, 0.93, Motion.Settle), (480, 0.98, null),
            (540, 1.12, Motion.Settle), (720, 1, Motion.Pop));
    }

    private void Shake()
    {
        if (!Motion.Enabled) return;
        double s = _cell * 0.8;
        Keys(_shake, TranslateTransform.XProperty, 0, (0, 0, null), (80, -s, null), (170, s, null), (260, -s * 0.7, null), (350, s * 0.4, null), (450, 0, null));
    }

    private void Blink()
    {
        _blink.Interval = TimeSpan.FromSeconds(2.2 + _random.NextDouble() * 3);
        if (_mood == MascotMood.Worried || !Motion.Enabled) return;
        Keys(_eyeLid, ScaleTransform.ScaleYProperty, 0, (0, 1, null), (70, 0.1, null), (150, 1, null));
    }
}
