using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.Core.Native;

namespace TelaTradutor.App;

/// <summary>
/// Barra pequena, sempre visivel, para usar durante o jogo. Nao rouba o foco ao ser
/// clicada, lembra onde foi deixada e fica translucida quando ninguem mexe nela.
/// </summary>
public partial class CompactWindow : Window
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private readonly SolidColorBrush _ink = new(Colors.Black), _powerInk = new(Mascot.Cream);
    private readonly Mascot _buddy = new(2.5);
    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromSeconds(4) };
    private MainWindow.VisualMode _mode = (MainWindow.VisualMode)(-1);
    private Point? _grab;

    public event Action? PowerClicked, CaptionsClicked, ExpandClicked;

    public CompactWindow(double[]? position)
    {
        InitializeComponent();
        StateText.Foreground = HideButton.Foreground = ExpandButton.Foreground = _ink;
        PowerIcon.Stroke = _powerInk;
        Perch.Children.Add(_buddy);
        Paint(0);

        var area = SystemParameters.WorkArea;
        Left = position?[0] ?? area.Right - 290;
        Top = position?[1] ?? area.Top + 12;
        Loaded += (_, _) => KeepInside();
        SourceInitialized += (_, _) =>
        {
            // Clicar na barra nao tira o foco do jogo; mesmo assim ela aparece na barra de tarefas.
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(handle, -20, (IntPtr)((long)GetWindowLongPtr(handle, -20) | Win32.WS_EX_NOACTIVATE | 0x40000));
        };
        ThemeManager.Changed += OnTheme;
        Closed += (_, _) => { ThemeManager.Changed -= OnTheme; _rest.Stop(); };

        _rest.Tick += (_, _) =>
        {
            _rest.Stop();
            if (!IsMouseOver) Motion.To(Root, OpacityProperty, 0.55, 500);
        };
        MouseEnter += (_, _) => { _rest.Stop(); Motion.To(Root, OpacityProperty, 1, 120); };
        MouseLeave += (_, _) => { _buddy.LookAt(0); _rest.Start(); };
        MouseMove += (_, e) => _buddy.LookAt(e.GetPosition(_buddy).X - _buddy.Width / 2);
        _rest.Start();

        Root.MouseLeftButtonDown += OnGrab;
        Root.MouseMove += OnDrag;
        Root.MouseLeftButtonUp += (_, _) => { _grab = null; Root.ReleaseMouseCapture(); };
    }

    /// <summary>A posicao salva pode ser de um monitor que nao esta mais ligado.</summary>
    private void KeepInside()
    {
        double x = SystemParameters.VirtualScreenLeft, y = SystemParameters.VirtualScreenTop;
        Left = Math.Clamp(Left, x, Math.Max(x, x + SystemParameters.VirtualScreenWidth - ActualWidth));
        Top = Math.Clamp(Top, y, Math.Max(y, y + SystemParameters.VirtualScreenHeight - ActualHeight));
        Motion.To(Root, OpacityProperty, 1, 220, from: 0);
        _buddy.Hop(10, 200);
    }

    private void OnGrab(object sender, MouseButtonEventArgs e)
    {
        _grab = e.GetPosition(this);
        Root.CaptureMouse();
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (_grab is not { } grab || e.LeftButton != MouseButtonState.Pressed) return;
        var at = e.GetPosition(this);
        Left += at.X - grab.X;
        Top += at.Y - grab.Y;
    }

    private void OnTheme() => Paint(0);

    private void Paint(double delay)
    {
        bool lit = (int)_mode >= (int)MainWindow.VisualMode.On;
        Motion.To(_ink, SolidColorBrush.ColorProperty, lit ? Mascot.Cream : ((SolidColorBrush)FindResource("StageInk")).Color, 200, delay);
    }

    internal void Update(MainWindow.VisualMode mode, string headline, string message, bool captionsHidden)
    {
        Motion.Swap(StateText, mode switch
        {
            MainWindow.VisualMode.Off => "Desligado",
            MainWindow.VisualMode.Starting => "Preparando",
            MainWindow.VisualMode.Paused => "Em pausa",
            MainWindow.VisualMode.Problem => "Com problema",
            _ => captionsHidden ? "Escondidas" : "Traduzindo",
        }, 6);
        StateText.ToolTip = headline + ". " + message;
        HideButton.Content = captionsHidden ? "" : "";
        HideButton.ToolTip = (captionsHidden ? "Mostrar" : "Esconder") + " as legendas (Ctrl+Alt+H)";
        if (mode == _mode) return;

        bool first = (int)_mode < 0;
        bool wasLit = !first && _mode >= MainWindow.VisualMode.On, lit = mode >= MainWindow.VisualMode.On;
        _mode = mode;
        var (a, b) = mode switch
        {
            MainWindow.VisualMode.Paused => (Color.FromRgb(0x84, 0x77, 0x66), Color.FromRgb(0x5A, 0x4F, 0x42)),
            MainWindow.VisualMode.Problem => (Color.FromRgb(0xA5, 0x40, 0x35), Color.FromRgb(0x74, 0x28, 0x20)),
            _ => (Color.FromRgb(0xCC, 0x6A, 0x47), Color.FromRgb(0xA3, 0x4A, 0x2B)),
        };
        if (lit)
        {
            Motion.To(ColorA, GradientStop.ColorProperty, a, wasLit ? 400 : 0);
            Motion.To(ColorB, GradientStop.ColorProperty, b, wasLit ? 400 : 0);
        }
        if (lit != wasLit || first)
        {
            double radius = lit ? 262 : 0, ms = first ? 0 : 520;
            Motion.To(Wave, EllipseGeometry.RadiusXProperty, radius, ms);
            Motion.To(Wave, EllipseGeometry.RadiusYProperty, radius, ms);
            Motion.To(DiscScale, ScaleTransform.ScaleXProperty, lit ? 1 : 0, first ? 0 : 320, lit ? Motion.Pop : Motion.Leave);
            Motion.To(DiscScale, ScaleTransform.ScaleYProperty, lit ? 1 : 0, first ? 0 : 320, lit ? Motion.Pop : Motion.Leave);
            Motion.To(_powerInk, SolidColorBrush.ColorProperty, lit ? Color.FromRgb(0xB8, 0x56, 0x36) : Mascot.Cream, 200);
            Paint(first ? 0 : 90);
        }
        _buddy.SetMood(mode switch
        {
            MainWindow.VisualMode.Off => MascotMood.Sleeping,
            MainWindow.VisualMode.Paused or MainWindow.VisualMode.Problem => MascotMood.Worried,
            _ => MascotMood.Awake,
        });
    }

    private void OnPower(object sender, RoutedEventArgs e) => PowerClicked?.Invoke();
    private void OnCaptions(object sender, RoutedEventArgs e) => CaptionsClicked?.Invoke();
    private void OnExpand(object sender, RoutedEventArgs e) => ExpandClicked?.Invoke();
}
