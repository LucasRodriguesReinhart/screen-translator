using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TelaTradutor.Core.Native;
using BrandIcon = TelaTradutor.App.Icon;

namespace TelaTradutor.App;

/// <summary>
/// Barra pequena, sempre visivel, para usar por cima do que se le ou joga. Nao rouba o foco ao ser
/// clicada, lembra onde foi deixada e fica translucida quando ninguem mexe nela.
/// </summary>
public partial class CompactWindow : Window
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    /// <summary>Quanto da barra se ve quando ninguem mexe nela.</summary>
    internal const double RestOpacity = 0.55;

    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromSeconds(4) };
    private Point? _grab;
    /// <summary>Em pausa ou com problema a barra fica inteira a vista: ha algo para a pessoa saber.</summary>
    private bool _alert;

    public event Action? PowerClicked, CaptionsClicked, ExpandClicked;

    /// <summary>"busy": os atalhos que outro programa tomou. As dicas nao os mostram.</summary>
    public CompactWindow(double[]? position, IReadOnlyCollection<string>? busy = null)
    {
        InitializeComponent();
        if (busy != null) (PowerTip.Works, HideTip.Works, ExpandTip.Works) =
            (!busy.Contains(MainWindow.PowerKeys), !busy.Contains(MainWindow.CaptionKeys), !busy.Contains(MainWindow.CompactKeys));
        ThemeManager.Dress(Root);

        var area = SystemParameters.WorkArea;
        Left = position?[0] ?? area.Right - 350;
        Top = position?[1] ?? area.Top + 12;
        Loaded += (_, _) => KeepInside();
        SourceInitialized += (_, _) =>
        {
            // Clicar na barra nao tira o foco do programa de baixo; mesmo assim ela aparece na barra de tarefas.
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(handle, -20, (IntPtr)((long)GetWindowLongPtr(handle, -20) | Win32.WS_EX_NOACTIVATE | 0x40000));
        };
        Closed += (_, _) => _rest.Stop();

        _rest.Tick += (_, _) =>
        {
            _rest.Stop();
            if (!IsMouseOver && !_alert) Motion.To(Root, OpacityProperty, RestOpacity, 400, Motion.Sai);
        };
        MouseEnter += (_, _) => Wake();
        MouseLeave += (_, _) => _rest.Start();
        _rest.Start();

        Root.MouseLeftButtonDown += OnGrab;
        Root.MouseMove += OnDrag;
        Root.MouseLeftButtonUp += (_, _) => { _grab = null; Root.ReleaseMouseCapture(); };
    }

    /// <summary>Volta a aparecer inteira e conta o descanso de novo.</summary>
    private void Wake()
    {
        _rest.Stop();
        Motion.To(Root, OpacityProperty, 1, 120, Motion.Sai);
        if (!IsMouseOver) _rest.Start();
    }

    /// <summary>A posicao salva pode ser de um monitor que nao esta mais ligado.</summary>
    private void KeepInside()
    {
        var at = Inside(new Rect(Left, Top, ActualWidth, ActualHeight), new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
        Left = at.X;
        Top = at.Y;
    }

    /// <summary>O canto mais perto em que a barra cabe inteira na area dos monitores.</summary>
    internal static Point Inside(Rect bar, Rect screens) => new(
        Math.Clamp(bar.X, screens.X, Math.Max(screens.X, screens.Right - bar.Width)), Math.Clamp(bar.Y, screens.Y, Math.Max(screens.Y, screens.Bottom - bar.Height)));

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
        _alert = reading.Mode is MainWindow.VisualMode.Paused or MainWindow.VisualMode.Problem;
        string word = reading.Mode switch
        {
            MainWindow.VisualMode.Off => "Desligado",
            MainWindow.VisualMode.Starting => "Preparando",
            MainWindow.VisualMode.Paused => "Em pausa",
            MainWindow.VisualMode.Problem => "Com problema",
            _ when captionsHidden => "Escondidas",
            _ => "Ao vivo",
        };
        // Os textos lidos chegam a toda hora; so uma mudanca de estado acende a barra que descansava.
        if (word != StateText.Text) Wake();
        StateText.Text = word;
        TipTitle.Text = headline;
        TipMessage.Text = message;
        TipMessage.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Desligado, ou parado num erro, o botao de ligar e a unica coisa acesa.
        bool starting = reading.Mode == MainWindow.VisualMode.Starting;
        BrandIcon.SetGlyph(PowerButton, !reading.Running ? "jogar" : starting ? "fechar" : "pausar");
        BrandIcon.SetGlyphSize(PowerButton, starting ? 16 : 20);
        Field.SetLit(PowerButton, !reading.Running);
        PowerTip.Text = reading.Failed ? "Tentar de novo" : !reading.On ? "Ligar" : starting ? "Cancelar" : "Desligar";
        BrandIcon.SetGlyph(HideButton, captionsHidden ? "olho-cortado" : "olho");
        Field.SetMarked(HideButton, captionsHidden);
        HideButton.IsEnabled = reading.Captioning;
        HideTip.Text = (captionsHidden ? "Mostrar" : "Esconder") + " as legendas";
        AutomationProperties.SetName(HideButton, HideTip.Text);
    }

    private void OnPower(object sender, RoutedEventArgs e) => PowerClicked?.Invoke();
    private void OnCaptions(object sender, RoutedEventArgs e) => CaptionsClicked?.Invoke();
    private void OnExpand(object sender, RoutedEventArgs e) => ExpandClicked?.Invoke();
}
