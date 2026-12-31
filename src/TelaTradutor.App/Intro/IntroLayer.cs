using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TelaTradutor.Core;

namespace TelaTradutor.App;

/// <summary>
/// Um instante da abertura, com a conta do video da marca. As medidas sao as da caixa de 120 do
/// simbolo: ate onde subiu a haste do L (Top), ate onde foi o pe (Foot), quanto acendeu de cada
/// trecho do N (0 a 1) e quanto do nome ja entrou (0 a 1).
/// </summary>
internal readonly record struct IntroFrame(double Top, double Foot, double Left, double Diagonal, double Right, double Name)
{
    /// <summary>Altura do N ate o pe do L, corte horizontal da diagonal e a inclinacao dela.</summary>
    private const double Tall = 89, Notch = 20.96, Lean = 0.742;

    /// <summary>"t" vai de 0 a 1 ao longo do movimento da marca.</summary>
    public static IntroFrame At(double t)
    {
        double rise = Vai(t / .24), foot = 120 * Vai((t - .15) / .24), light = Vai((t - .36) / .36);
        double top = 120 - 120 * rise;
        // O N acende como um caminho so: sobe a haste, desce a diagonal e sobe a outra haste.
        double slant = Math.Sqrt((87 - Notch) * (87 - Notch) + Tall * Tall);
        double way = light * (Tall + slant + Tall);
        return new IntroFrame(top, top < Tall && foot > 33 ? foot : 33,
            Limit(way / Tall), Limit((way - Tall) / slant), Limit((way - Tall - slant) / Tall), Sai((t - .66) / .28));
    }

    public Geometry L() => Shape(Foot > 33
        ? new Point[] { new(0, Top), new(33, Top), new(33, Tall), new(Foot, Tall), new(Foot, 120), new(0, 120) }
        : new Point[] { new(0, Top), new(33, Top), new(33, 120), new(0, 120) });

    /// <summary>Os trechos cabem dentro do contorno do N e giram todos para o mesmo lado: juntos fazem uma forma so, sem emendas.</summary>
    public Geometry N()
    {
        var parts = new List<Point[]>();
        if (Left > 0) parts.Add(new Point[] { new(32, Tall - Tall * Left), new(49.5, Tall - Tall * Left), new(49.5, Tall + 1), new(32, Tall + 1) });
        if (Left == 1) parts.Add(new Point[] { new(32, 0), new(33 + Notch, 0), new(49.5, 16.5 / Lean), new(32, 16.5 / Lean) });
        if (Diagonal > 0)
        {
            double x = (87 - Notch) * Diagonal, y = Tall * Diagonal, end = Diagonal == 1 ? Tall + 1 : y;
            parts.Add(new Point[] { new(33, 0), new(33 + Notch, 0), new(33 + Notch + x, y), new(33 + Notch + x, end), new(33 + x, end), new(33 + x, y) });
        }
        if (Right > 0) parts.Add(new Point[] { new(103.5, Tall - Tall * Right), new(120, Tall - Tall * Right), new(120, Tall + 1), new(103.5, Tall + 1) });
        return Shape(parts.ToArray());
    }

    internal static Geometry Shape(params Point[][] figures)
    {
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var context = shape.Open())
            foreach (var points in figures)
            {
                context.BeginFigure(points[0], isFilled: true, isClosed: true);
                context.PolyLineTo(points[1..], isStroked: false, isSmoothJoin: false);
            }
        shape.Freeze();
        return shape;
    }

    private static double Limit(double x) => Math.Clamp(x, 0, 1);
    /// <summary>Acelera e freia.</summary>
    private static double Vai(double x) => (x = Limit(x)) < .5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2;
    /// <summary>So freia.</summary>
    private static double Sai(double x) => 1 - Math.Pow(1 - Limit(x), 3);
}

/// <summary>
/// A abertura da empresa: cobre a janela (de branco no tema claro, do azul da noite no escuro), faz o
/// movimento da marca (primeiro o canto, depois a luz, depois o nome) e sai com o corte do N, que revela a janela pronta embaixo. Um clique ou uma tecla
/// pula. No fim ela se tira da janela e nada dela continua andando.
/// </summary>
internal sealed class IntroLayer : FrameworkElement
{
    /// <summary>Em segundos: o movimento na primeira vez (o do video) e nas seguintes, e o corte que revela a janela.</summary>
    public const double First = 1.8, Again = 1.0, Reveal = 0.5;

    private static readonly DependencyProperty SecondsProperty = DependencyProperty.Register("Seconds", typeof(double), typeof(IntroLayer),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>As cores da marca: a luz do N e sempre a dela, seja qual for a cor escolhida no programa.</summary>
    internal static readonly Brush Light = Frozen(Color.FromRgb(0x2A, 0x4D, 0xFF)), Night = Frozen(Color.FromRgb(0x05, 0x08, 0x1A));

    /// <summary>O fundo e o desenho (o L e o nome) trocam de lugar com o tema.</summary>
    private readonly Brush _ground = ThemeManager.IsDark ? Night : Brushes.White, _ink = ThemeManager.IsDark ? Brushes.White : Night;

    /// <summary>A largura do bloco da marca nas medidas dele, e a altura ate a linha de base do nome.</summary>
    private const double BlockWidth = 441.27, BlockHeight = 556.43, NameTop = 496.43;

    private readonly Window _window;
    private readonly Panel _root;
    private readonly double _motion;
    private bool _done;

    /// <summary>O movimento chegou a comecar.</summary>
    public bool Played { get; private set; }

    /// <summary>A abertura acabou ou foi pulada, e ja saiu da janela.</summary>
    public event Action? Finished;

    /// <summary>
    /// Quanto dura o movimento da marca desta vez, ou nulo quando a abertura nao aparece: desligada nos
    /// Ajustes, animacoes reduzidas (no programa ou no Windows), ou programa aberto de novo porque outra
    /// copia chamou enquanto ele fechava. A janela que nasce minimizada so se sabe depois: e com OnState.
    /// </summary>
    public static double? Length(AppSettings settings, bool motion, bool called) =>
        !settings.ShowIntro || !motion || called ? null
        : settings.IntroSeen ? Again : First;

    /// <summary>Cobre a janela. Fica parada, so o fundo, ate Play.</summary>
    public IntroLayer(Window window, Grid root, double motion)
    {
        (_window, _root, _motion) = (window, root, motion);
        ClipToBounds = true;
        // Sem isto a faixa de arrastar da janela ficaria com o clique que pula.
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        Grid.SetRowSpan(this, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(this, Math.Max(1, root.ColumnDefinitions.Count));
        root.Children.Add(this);
        window.PreviewKeyDown += OnKey;
        window.StateChanged += OnState;
        window.IsVisibleChanged += OnVisible;
    }

    private bool Revealing => (double)GetValue(SecondsProperty) > _motion;

    public void Play()
    {
        if (_done) return;
        Played = true;
        double total = _motion + Reveal;
        var clock = new DoubleAnimation(0, total, TimeSpan.FromSeconds(total));
        clock.Completed += (_, _) => Finish();
        BeginAnimation(SecondsProperty, clock);
    }

    /// <summary>Para num instante, em segundos desde o comeco.</summary>
    public void Seek(double seconds)
    {
        BeginAnimation(SecondsProperty, null);
        SetValue(SecondsProperty, seconds);
    }

    /// <summary>Vai direto para a janela.</summary>
    public void Finish()
    {
        if (_done) return;
        _done = true;
        BeginAnimation(SecondsProperty, null);
        _window.PreviewKeyDown -= OnKey;
        _window.StateChanged -= OnState;
        _window.IsVisibleChanged -= OnVisible;
        _root.Children.Remove(this);
        Finished?.Invoke();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        Finish();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        // Com a janela coberta a tecla so pula; Alt+F4 continua fechando, e durante o corte a tecla ja e da janela.
        e.Handled = !Revealing && e.Key != Key.System;
        Finish();
    }

    private void OnState(object? sender, EventArgs e)
    {
        if (_window.WindowState == WindowState.Minimized) Finish();
    }

    private void OnVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!_window.IsVisible) Finish();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight, seconds = (double)GetValue(SecondsProperty);
        if (width <= 0 || height <= 0) return;

        // A proporcao do video: o simbolo tem 0,5333 da altura da janela, em pixel inteiro.
        double pixel = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX;
        double Snap(double value) => Math.Round(value / pixel) * pixel;
        double side = Snap(height * 576 / 1080), scale = side / BlockWidth;
        double left = Snap((width - side) / 2), top = Snap((height - BlockHeight * scale) / 2);

        // O corte: a camada fica parada e perde o que esta a esquerda da diagonal. O bloco sai uma haste do L
        // na frente da janela, para o L nao se misturar com ela.
        bool cut = seconds > _motion;
        double lean = Cut.Slope * height, edge = 0;
        if (cut)
        {
            edge = (width + lean) * Motion.Vai.Ease(Math.Min(1, (seconds - _motion) / Reveal)) - lean;
            dc.DrawGeometry(_ground, null, Right(edge));
            dc.PushClip(Right(edge + side * 33 / 120));
        }
        else dc.DrawRectangle(_ground, null, new Rect(0, 0, width, height));

        var frame = IntroFrame.At(seconds / _motion);
        dc.PushTransform(new TranslateTransform(left, top));
        dc.PushTransform(new ScaleTransform(side / 120, side / 120));
        dc.DrawGeometry(Light, null, frame.N());
        dc.DrawGeometry(_ink, null, frame.L());
        dc.Pop();
        if (frame.Name > 0)
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            if (frame.Name < 1) dc.PushClip(NameClip(frame.Name));
            dc.DrawGeometry(_ink, null, Logo.BlockStudios);
            if (frame.Name < 1) dc.Pop();
            dc.Pop();
        }
        dc.Pop();
        if (cut) dc.Pop();

        Geometry Right(double x) => IntroFrame.Shape(new Point[] { new(x, 0), new(width + lean, 0), new(width + lean, height), new(x + lean, height) });
    }

    /// <summary>O nome entra da esquerda para a direita, por tras da diagonal do N. Nas medidas do bloco.</summary>
    internal static Geometry NameClip(double amount)
    {
        const double lean = 60 * Cut.Slope;
        double x = -lean + (BlockWidth + lean) * amount;
        return IntroFrame.Shape(new Point[] { new(-lean, NameTop - 3), new(x, NameTop - 3), new(x + lean, NameTop + 63), new(-lean, NameTop + 63) });
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
