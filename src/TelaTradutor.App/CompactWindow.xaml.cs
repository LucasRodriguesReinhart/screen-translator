using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.Core.Native;
using BrandIcon = TelaTradutor.App.Icon;

namespace TelaTradutor.App;

/// <summary>
/// Barra pequena, sempre visivel, para usar durante o jogo. Nao rouba o foco ao ser
/// clicada, lembra onde foi deixada e fica translucida quando ninguem mexe nela.
/// </summary>
public partial class CompactWindow : Window
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromSeconds(4) };
    private Point? _grab;

    public event Action? PowerClicked, CaptionsClicked, ExpandClicked;

    public CompactWindow(double[]? position)
    {
        InitializeComponent();
        ThemeManager.Dress(Root, plate: true);
        Root.SizeChanged += (_, e) => Plate.Points = new PointCollection
        {
            new(0, 0), new(e.NewSize.Width - Cut.Slope * e.NewSize.Height, 0), new(e.NewSize.Width, e.NewSize.Height), new(0, e.NewSize.Height),
        };

        var area = SystemParameters.WorkArea;
        Left = position?[0] ?? area.Right - 350;
        Top = position?[1] ?? area.Top + 12;
        Loaded += (_, _) => KeepInside();
        SourceInitialized += (_, _) =>
        {
            // Clicar na barra nao tira o foco do jogo; mesmo assim ela aparece na barra de tarefas.
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(handle, -20, (IntPtr)((long)GetWindowLongPtr(handle, -20) | Win32.WS_EX_NOACTIVATE | 0x40000));
        };
        Closed += (_, _) => _rest.Stop();

        _rest.Tick += (_, _) =>
        {
            _rest.Stop();
            if (!IsMouseOver) Motion.To(Root, OpacityProperty, 0.55, 500, Motion.Sai);
        };
        MouseEnter += (_, _) => { _rest.Stop(); Motion.To(Root, OpacityProperty, 1, 120, Motion.Sai); };
        MouseLeave += (_, _) => _rest.Start();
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

    internal void Update(MainWindow.Reading reading, string headline, string message, bool captionsHidden)
    {
        Mark.Kind = reading.Mark;
        StateText.Text = reading.Mode switch
        {
            MainWindow.VisualMode.Off => "Desligado",
            MainWindow.VisualMode.Starting => "Preparando",
            MainWindow.VisualMode.Paused => "Pausado",
            MainWindow.VisualMode.Problem => "Com problema",
            _ => "Ao vivo",
        };
        StateText.ToolTip = headline + ". " + message;
        BrandIcon.SetGlyph(PowerButton, reading.On ? "pausar" : "jogar");
        BrandIcon.SetGlyph(HideButton, captionsHidden ? "olho-cortado" : "olho");
        HideButton.ToolTip = (captionsHidden ? "Mostrar" : "Esconder") + " as legendas (Ctrl+Alt+H)";
    }

    private void OnPower(object sender, RoutedEventArgs e) => PowerClicked?.Invoke();
    private void OnCaptions(object sender, RoutedEventArgs e) => CaptionsClicked?.Invoke();
    private void OnExpand(object sender, RoutedEventArgs e) => ExpandClicked?.Invoke();
}
