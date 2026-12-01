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

/// <summary>Arraste um retangulo sobre o monitor para limitar a area analisada.</summary>
public sealed class RegionSelectorWindow : Window
{
    private readonly MonitorInfo _monitor;
    private readonly Canvas _canvas = new();
    private readonly Rectangle _rect = new()
    {
        Stroke = new SolidColorBrush(Color.FromRgb(61, 220, 132)),
        StrokeThickness = 2,
        Fill = new SolidColorBrush(Color.FromArgb(40, 61, 220, 132)),
        Visibility = Visibility.Collapsed,
    };
    private Point? _start;

    /// <summary>Regiao escolhida, em pixels fisicos relativos ao monitor.</summary>
    public RectI? Selection { get; private set; }

    public RegionSelectorWindow(MonitorInfo monitor)
    {
        _monitor = monitor;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(110, 8, 10, 10));
        Topmost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        var hint = new TextBlock
        {
            Text = "Arraste para selecionar a área a traduzir. Esc cancela.",
            Foreground = Brushes.White, FontSize = 18, Padding = new Thickness(16, 8, 16, 8),
            Background = new SolidColorBrush(Color.FromArgb(220, 16, 19, 18)),
        };
        Canvas.SetLeft(hint, 40);
        Canvas.SetTop(hint, 40);
        _canvas.Background = Brushes.Transparent;
        _canvas.Children.Add(hint);
        _canvas.Children.Add(_rect);
        Content = _canvas;

        SourceInitialized += (_, _) => Win32.SetWindowPos(new WindowInteropHelper(this).Handle, Win32.HWND_TOPMOST,
            _monitor.Bounds.X, _monitor.Bounds.Y, _monitor.Bounds.W, _monitor.Bounds.H, 0);
        Loaded += (_, _) =>
        {
            Win32.SetWindowPos(new WindowInteropHelper(this).Handle, Win32.HWND_TOPMOST,
                _monitor.Bounds.X, _monitor.Bounds.Y, _monitor.Bounds.W, _monitor.Bounds.H, 0);
            Activate();
            Focus();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) DialogResult = false; };
        MouseLeftButtonDown += (_, e) =>
        {
            _start = e.GetPosition(_canvas);
            _rect.Visibility = Visibility.Visible;
            CaptureMouse();
            Update(_start.Value);
        };
        MouseMove += (_, e) => { if (_start != null) Update(e.GetPosition(_canvas)); };
        MouseLeftButtonUp += (_, e) =>
        {
            if (_start is not { } start) return;
            var end = e.GetPosition(_canvas);
            _start = null;
            ReleaseMouseCapture();
            var a = _canvas.PointToScreen(start);
            var b = _canvas.PointToScreen(end);
            var region = RectI.FromEdges((int)Math.Min(a.X, b.X), (int)Math.Min(a.Y, b.Y), (int)Math.Max(a.X, b.X), (int)Math.Max(a.Y, b.Y))
                .Offset(-_monitor.Bounds.X, -_monitor.Bounds.Y);
            if (region.W < 64 || region.H < 64) { _rect.Visibility = Visibility.Collapsed; return; }
            Selection = region;
            DialogResult = true;
        };
    }

    private void Update(Point current)
    {
        var start = _start!.Value;
        Canvas.SetLeft(_rect, Math.Min(start.X, current.X));
        Canvas.SetTop(_rect, Math.Min(start.Y, current.Y));
        _rect.Width = Math.Abs(current.X - start.X);
        _rect.Height = Math.Abs(current.Y - start.Y);
    }
}
