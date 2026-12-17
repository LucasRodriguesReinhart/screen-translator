using System.Windows;
using System.Windows.Controls;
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
    private readonly RectangleGeometry _hole = new();
    private readonly RectangleGeometry _all = new();
    private readonly Rectangle _frame = new()
    {
        Stroke = new SolidColorBrush(Mascot.Orange), StrokeThickness = 3, RadiusX = 4, RadiusY = 4, Visibility = Visibility.Collapsed,
    };
    private readonly Border _size;
    private readonly TextBlock _sizeText = new() { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold };
    private readonly StackPanel _hint;
    private Point? _start;

    /// <summary>Regiao escolhida, em pixels fisicos relativos ao monitor.</summary>
    public RectI? Selection { get; private set; }

    public RegionSelectorWindow(MonitorInfo monitor)
    {
        _monitor = monitor;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        // Quase invisivel, mas recebe o mouse (transparencia total deixaria passar).
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        FontFamily = new FontFamily("Segoe UI");

        var shade = new Path
        {
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, _all, _hole),
            Fill = new SolidColorBrush(Color.FromArgb(150, 0x1B, 0x14, 0x0F)), IsHitTestVisible = false,
        };
        _size = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xB8, 0x56, 0x36)), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 4, 9, 4),
            Child = _sizeText, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        };
        _hint = new StackPanel { IsHitTestVisible = false, Width = 420 };
        var buddy = new Mascot { HorizontalAlignment = HorizontalAlignment.Center };
        buddy.SetMood(MascotMood.Awake);
        _hint.Children.Add(buddy);
        _hint.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xFA, 0xF7)), CornerRadius = new CornerRadius(14), Padding = new Thickness(24, 16, 24, 18),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Marque a área para traduzir", FontFamily = new FontFamily("Bahnschrift, Segoe UI"), FontSize = 22, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0x21, 0x1F, 0x1B)) },
                    new TextBlock { Text = "Clique e arraste por cima do texto. Esc cancela.", FontSize = 14, Margin = new Thickness(0, 5, 0, 0), TextAlignment = TextAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x6A, 0x60)) },
                },
            },
        });
        _canvas.Children.Add(shade);
        _canvas.Children.Add(_frame);
        _canvas.Children.Add(_size);
        _canvas.Children.Add(_hint);
        Content = _canvas;

        _canvas.SizeChanged += (_, e) =>
        {
            _all.Rect = new Rect(e.NewSize);
            Canvas.SetLeft(_hint, (e.NewSize.Width - _hint.Width) / 2);
            Canvas.SetTop(_hint, e.NewSize.Height * 0.38);
        };
        SourceInitialized += (_, _) => CoverMonitor();
        Loaded += (_, _) =>
        {
            CoverMonitor();
            Motion.To(shade, OpacityProperty, 1, 200, from: 0);
            Motion.Cascade(new FrameworkElement[] { _hint }, rise: 24);
            buddy.Hop(22, 260);
            Activate();
            Focus();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) DialogResult = false; };
        MouseLeftButtonDown += (_, e) =>
        {
            _start = e.GetPosition(_canvas);
            _frame.Visibility = _size.Visibility = Visibility.Visible;
            Motion.To(_hint, OpacityProperty, 0, 120);
            CaptureMouse();
            Update(_start.Value);
        };
        MouseMove += (_, e) => { if (_start != null) Update(e.GetPosition(_canvas)); };
        MouseLeftButtonUp += (_, e) =>
        {
            if (_start is not { } start) return;
            _start = null;
            ReleaseMouseCapture();
            var region = ToPixels(start, e.GetPosition(_canvas));
            if (region.W < Smallest || region.H < Smallest)
            {
                _frame.Visibility = _size.Visibility = Visibility.Collapsed;
                _hole.Rect = Rect.Empty;
                Motion.To(_hint, OpacityProperty, 1, 200);
                return;
            }
            Selection = region;
            DialogResult = true;
        };
    }

    private void CoverMonitor() => Win32.SetWindowPos(new WindowInteropHelper(this).Handle, Win32.HWND_TOPMOST,
        _monitor.Bounds.X, _monitor.Bounds.Y, _monitor.Bounds.W, _monitor.Bounds.H, 0);

    private RectI ToPixels(Point a, Point b)
    {
        a = _canvas.PointToScreen(a);
        b = _canvas.PointToScreen(b);
        return RectI.FromEdges((int)Math.Min(a.X, b.X), (int)Math.Min(a.Y, b.Y), (int)Math.Max(a.X, b.X), (int)Math.Max(a.Y, b.Y))
            .Offset(-_monitor.Bounds.X, -_monitor.Bounds.Y);
    }

    private void Update(Point current)
    {
        var start = _start!.Value;
        var area = new Rect(start, current);
        _hole.Rect = area;
        Canvas.SetLeft(_frame, area.X);
        Canvas.SetTop(_frame, area.Y);
        _frame.Width = area.Width;
        _frame.Height = area.Height;
        var pixels = ToPixels(start, current);
        _sizeText.Text = pixels.W < Smallest || pixels.H < Smallest ? "Arraste mais um pouco" : $"{pixels.W} × {pixels.H}";
        Canvas.SetLeft(_size, area.X);
        Canvas.SetTop(_size, area.Y > 34 ? area.Y - 34 : area.Bottom + 8);
    }
}
