using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Native;

namespace TelaTradutor.App;

/// <summary>
/// Arraste um retangulo sobre o monitor para limitar a area analisada. Fora dele a tela
/// escurece; dentro, fica como e.
/// </summary>
public sealed class RegionSelectorWindow : Window
{
    private const int Smallest = 64;
    private readonly MonitorInfo _monitor;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    // O veu e a dica, com um buraco no lugar da area marcada.
    private readonly Canvas _veil = new() { IsHitTestVisible = false };
    private readonly RectangleGeometry _all = new(), _hole = new(Rect.Empty);
    private readonly Path _frame = new() { Fill = Brushes.White, IsHitTestVisible = false };
    private readonly Border _size = new() { Height = 28, Padding = new Thickness(10, 0, 10, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly TextBlock _sizeText = new() { FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private Point? _start;

    /// <summary>Regiao escolhida, em pixels fisicos relativos ao monitor.</summary>
    public RectI? Selection { get; private set; }

    /// <summary>Encerra a escolha (verdadeiro = uma area foi marcada).</summary>
    internal Action<bool> Done { get; set; }

    public RegionSelectorWindow(MonitorInfo monitor)
    {
        _monitor = monitor;
        Done = marked => DialogResult = marked;
        Title = "Marque a área para traduzir";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        // Quase invisivel, mas recebe o mouse (transparencia total deixaria passar).
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        FontFamily = (FontFamily)FindResource("LetraTexto");
        UseLayoutRounding = true;

        var shade = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(140, 0x05, 0x08, 0x1A)) }; // Noite a 55%
        var hint = Hint();
        Typography.SetNumeralAlignment(_sizeText, FontNumeralAlignment.Tabular);
        _size.Child = _sizeText;
        _veil.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, _all, _hole);
        _veil.Children.Add(shade);
        _veil.Children.Add(hint);
        _canvas.Children.Add(_veil);
        _canvas.Children.Add(_frame);
        _canvas.Children.Add(_size);
        Content = _canvas;

        _canvas.SizeChanged += (_, e) =>
        {
            _all.Rect = new Rect(e.NewSize);
            (shade.Width, shade.Height) = (_veil.Width, _veil.Height) = (e.NewSize.Width, e.NewSize.Height);
            Canvas.SetLeft(hint, 0);
            Canvas.SetBottom(hint, 0);
        };
        SourceInitialized += (_, _) => CoverMonitor();
        Loaded += (_, _) =>
        {
            CoverMonitor();
            Motion.To(_veil, OpacityProperty, 1, 200, Motion.Sai, from: 0);
            Activate();
            Focus();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Done(false); };
        MouseLeftButtonDown += (_, e) => { CaptureMouse(); Press(e.GetPosition(_canvas)); };
        MouseMove += (_, e) => Drag(e.GetPosition(_canvas));
        MouseLeftButtonUp += (_, e) => Release(e.GetPosition(_canvas));
        // Outra janela tomou o mouse no meio do arrasto: volta ao comeco.
        LostMouseCapture += (_, _) => { if (_start != null) Clear(); };
    }

    /// <summary>A placa Noite colada no canto de baixo, com a ponta cortada na inclinacao do N.</summary>
    private Border Hint()
    {
        var title = new TextBlock { Text = "MARQUE A ÁREA PARA TRADUZIR", Style = (Style)FindResource("Title16"), Foreground = Brushes.White, TextWrapping = TextWrapping.NoWrap };
        var line = new TextBlock { Text = "Arraste para marcar. Esc cancela.", FontSize = 14.5, LineHeight = 20, Margin = new Thickness(0, 4, 0, 0) };
        line.SetResourceReference(TextBlock.ForegroundProperty, "MolduraApagado");
        var hint = new Border
        {
            Height = 64, Padding = new Thickness(26, 12, 73, 0), Background = (Brush)FindResource("Noite"),
            Child = new StackPanel { Children = { title, line } },
        };
        hint.SizeChanged += (_, e) =>
        {
            var (w, h) = (e.NewSize.Width, e.NewSize.Height);
            var shape = new StreamGeometry();
            using (var c = shape.Open())
            {
                c.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
                c.PolyLineTo(new[] { new Point(w - Cut.Slope * h, 0), new Point(w, h), new Point(0, h) }, isStroked: false, isSmoothJoin: false);
            }
            hint.Clip = shape;
        };
        return hint;
    }

    /// <summary>Num monitor com outra escala o Windows sugere outro tamanho: vale o do monitor inteiro.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        CoverMonitor();
    }

    private void CoverMonitor() => Win32.SetWindowPos(new WindowInteropHelper(this).Handle, Win32.HWND_TOPMOST,
        _monitor.Bounds.X, _monitor.Bounds.Y, _monitor.Bounds.W, _monitor.Bounds.H, 0);

    internal void Press(Point at)
    {
        _start = at;
        Drag(at);
    }

    internal void Drag(Point at)
    {
        if (_start is { } start) Show(ToPixels(start, at));
    }

    internal void Release(Point at)
    {
        if (_start is not { } start) return;
        _start = null;
        ReleaseMouseCapture();
        var region = ToPixels(start, at);
        if (!IsEnough(region))
        {
            Clear();
            return;
        }
        Selection = region;
        Done(true);
    }

    private static bool IsEnough(RectI region) => region.W >= Smallest && region.H >= Smallest;

    private void Clear()
    {
        _start = null;
        _hole.Rect = Rect.Empty;
        _frame.Data = null;
        _size.Visibility = Visibility.Collapsed;
    }

    /// <summary>Pixels fisicos por unidade do WPF: a janela cobre o monitor inteiro, seja qual for a escala dele.</summary>
    private double Scale => _monitor.Bounds.W / _canvas.ActualWidth;

    /// <summary>A area entre dois pontos, em pixels fisicos do monitor, sem passar das bordas dele.</summary>
    private RectI ToPixels(Point a, Point b)
    {
        // O mouse para no ultimo pixel: encostado na borda, a area vai ate o fim.
        static int At(double pixels, int length) => (int)Math.Round(pixels) is var p && p >= length - 1 ? length : Math.Max(0, p);
        int ax = At(a.X * Scale, _monitor.Bounds.W), bx = At(b.X * Scale, _monitor.Bounds.W);
        int ay = At(a.Y * Scale, _monitor.Bounds.H), by = At(b.Y * Scale, _monitor.Bounds.H);
        return RectI.FromEdges(Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by));
    }

    private void Show(RectI area)
    {
        double scale = Scale;
        _hole.Rect = new Rect(area.X / scale, area.Y / scale, area.W / scale, area.H / scale);
        _frame.Data = Frame(area, _monitor.Bounds.W, _monitor.Bounds.H, scale);

        bool enough = IsEnough(area);
        _sizeText.Text = enough ? $"{area.W} × {area.H}" : "Arraste mais um pouco";
        // A etiqueta acende quando a area ja serve.
        _size.SetResourceReference(Border.BackgroundProperty, enough ? "Luz" : "Noite");
        _sizeText.SetResourceReference(TextBlock.ForegroundProperty, enough ? "LuzTinta" : "MolduraTinta");
        _size.Visibility = Visibility.Visible;
        _size.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double above = _hole.Rect.Y - 38, below = _hole.Rect.Bottom + 10;
        double top = above >= 6 ? above : below + 28 <= _canvas.ActualHeight ? below : _hole.Rect.Y + 10;
        Canvas.SetLeft(_size, Math.Clamp(_hole.Rect.X - 4, 0, Math.Max(0, _canvas.ActualWidth - _size.DesiredSize.Width)));
        Canvas.SetTop(_size, top);
    }

    /// <summary>
    /// O contorno de 1,5 px e as cantoneiras em L (4 px de espessura, bracos de 18), por fora da
    /// area; encostados na borda do monitor, para dentro dela. Tudo em pixels inteiros.
    /// </summary>
    internal static Geometry Frame(RectI area, int width, int height, double scale)
    {
        int Px(double size) => Math.Max(1, (int)Math.Round(size * scale));
        var screen = new RectI(0, 0, width, height);
        int line = Px(1.5), thick = Px(4);
        int armX = thick + Math.Min(Px(18), area.W / 3), armY = thick + Math.Min(Px(18), area.H / 3);
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var c = shape.Open())
        {
            void Bar(int x, int y, int w, int h)
            {
                c.BeginFigure(new Point(x / scale, y / scale), isFilled: true, isClosed: true);
                c.PolyLineTo(new[] { new Point((x + w) / scale, y / scale), new Point((x + w) / scale, (y + h) / scale), new Point(x / scale, (y + h) / scale) }, false, false);
            }
            var o = area.Inflate(line, line).Intersect(screen);
            Bar(o.X, o.Y, o.W, line);
            Bar(o.X, o.Bottom - line, o.W, line);
            Bar(o.X, o.Y, line, o.H);
            Bar(o.Right - line, o.Y, line, o.H);
            var k = area.Inflate(thick, thick).Intersect(screen);
            foreach (int x in new[] { k.X, k.Right - armX })
                foreach (int y in new[] { k.Y, k.Bottom - thick }) Bar(x, y, armX, thick);
            foreach (int x in new[] { k.X, k.Right - thick })
                foreach (int y in new[] { k.Y, k.Bottom - armY }) Bar(x, y, thick, armY);
        }
        shape.Freeze();
        return shape;
    }
}
