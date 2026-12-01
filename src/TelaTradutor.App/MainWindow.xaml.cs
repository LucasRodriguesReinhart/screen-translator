using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using CaptureMode = TelaTradutor.Core.CaptureMode;

namespace TelaTradutor.App;

public partial class MainWindow : Window
{
    private sealed record CaptureChoice(string Label, CaptureMode Mode, MonitorInfo? Monitor = null, WindowInfo? Window = null, bool PickRegion = false)
    {
        public override string ToString() => Label;
    }

    private const int HotkeyId = 0x5454;
    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private DiagnosticsWindow? _diagnosticsWindow;
    private bool _loading = true;
    private VisualMode _visual = (VisualMode)(-1);
    private readonly SolidColorBrush _powerFill = new(Colors.White);
    private readonly Dictionary<TextBlock, (int Value, DispatcherTimer? Timer)> _counters = new();
    private TaskCompletionSource<bool>? _consent;

    private enum VisualMode { Off, Starting, On, Busy, Problem }
    private bool _closing, _closed;

    public MainWindow(SettingsService settings, DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _settings = settings;
        _session = new SessionController(Dispatcher, settings, diagnostics);
        _session.Changed += Show;

        PowerButton.Background = _powerFill;
        SourceBox.ItemsSource = LangOption.Sources;
        TargetBox.ItemsSource = LangOption.Targets;
        LoadChoices();
        Show(_session.Current);
        SourceInitialized += OnSourceInitializedWindow;
        // Depois que a janela aparece: carrega o reconhecimento enquanto o usuario olha.
        ContentRendered += (_, _) => _session.Preload();
        _loading = false;
    }

    private AppSettings Current => _settings.Current;

    private void LoadChoices()
    {
        bool previous = _loading;
        _loading = true;
        SourceBox.SelectedItem = LangOption.Sources.FirstOrDefault(l => l.Code == Current.SourceLanguage) ?? LangOption.Sources[0];
        TargetBox.SelectedItem = LangOption.Targets.FirstOrDefault(l => l.Code == Current.TargetLanguage) ?? LangOption.Targets[0];
        LoadCaptureChoices();
        _loading = previous;
    }

    private void LoadCaptureChoices()
    {
        bool previous = _loading;
        _loading = true;
        var monitors = DesktopInfo.Monitors();
        var chosen = monitors.FirstOrDefault(m => m.DeviceName == Current.MonitorDevice) ?? monitors[0];
        var items = monitors.Select(m => new CaptureChoice("Tela inteira: " + m.Label, CaptureMode.Monitor, m)).ToList();
        foreach (var w in DesktopInfo.Windows())
            items.Add(new CaptureChoice("Janela: " + w.Label, CaptureMode.Window, Window: w));
        if (Current.CaptureMode == CaptureMode.Region && Current.Region is { } r)
            items.Add(new CaptureChoice($"Região {r[2]}x{r[3]} em {chosen.DeviceName.Replace(@"\\.\", "")}", CaptureMode.Region, chosen));
        items.Add(new CaptureChoice("Selecionar uma região...", CaptureMode.Region, PickRegion: true));

        CaptureChoice? selected = Current.CaptureMode switch
        {
            CaptureMode.Window => items.FirstOrDefault(i => i.Window != null && i.Window.Title == Current.WindowTitle && i.Window.ProcessName == Current.WindowProcess)
                                  ?? items.FirstOrDefault(i => i.Window?.ProcessName == Current.WindowProcess),
            CaptureMode.Region => items.FirstOrDefault(i => i.Mode == CaptureMode.Region && !i.PickRegion),
            _ => null,
        };
        if (selected == null && Current.CaptureMode == CaptureMode.Window)
        {
            selected = new CaptureChoice($"Janela: {Current.WindowTitle} (fechada)", CaptureMode.Window,
                Window: new WindowInfo(IntPtr.Zero, Current.WindowTitle, Current.WindowProcess));
            items.Add(selected);
        }
        CaptureBox.ItemsSource = items;
        CaptureBox.SelectedItem = selected ?? items.First(i => i.Monitor?.DeviceName == chosen.DeviceName);
        _loading = previous;
    }

    private void SaveAndRestart()
    {
        _settings.Save();
        _session.Restart();
    }

    private void OnSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SourceBox.SelectedItem is not LangOption l) return;
        Current.SourceLanguage = l.Code;
        SaveAndRestart();
    }

    private void OnTargetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TargetBox.SelectedItem is not LangOption l) return;
        Current.TargetLanguage = l.Code;
        SaveAndRestart();
    }

    private void OnCaptureOpened(object? sender, EventArgs e) => LoadCaptureChoices();

    private void OnCaptureChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CaptureBox.SelectedItem is not CaptureChoice choice) return;
        if (choice.PickRegion)
        {
            Dispatcher.BeginInvoke(PickRegion);
            return;
        }
        Current.CaptureMode = choice.Mode;
        if (choice.Monitor != null) Current.MonitorDevice = choice.Monitor.DeviceName;
        if (choice.Window != null)
        {
            Current.WindowTitle = choice.Window.Title;
            Current.WindowProcess = choice.Window.ProcessName;
        }
        SaveAndRestart();
    }

    private void PickRegion()
    {
        var monitors = DesktopInfo.Monitors();
        var monitor = monitors.FirstOrDefault(m => m.DeviceName == Current.MonitorDevice) ?? monitors[0];
        bool wasOn = _session.IsOn;
        _session.TurnOff();
        WindowState = WindowState.Minimized;
        var selector = new RegionSelectorWindow(monitor);
        if (selector.ShowDialog() == true && selector.Selection is { } region)
        {
            Current.CaptureMode = CaptureMode.Region;
            Current.MonitorDevice = monitor.DeviceName;
            Current.Region = new[] { region.X, region.Y, region.W, region.H };
            _settings.Save();
        }
        WindowState = WindowState.Normal;
        Activate();
        LoadCaptureChoices();
        if (wasOn) _session.TurnOn();
    }

    private void OnPower(object sender, RoutedEventArgs e) => Toggle();

    private async void Toggle()
    {
        if (_closing || _consent != null) return;
        if (_session.IsOn) { _session.TurnOff(); return; }
        if (!Current.OnlineConsent)
        {
            if (!await AskConsent()) return;
            Current.OnlineConsent = true;
            _settings.Save();
        }
        _session.TurnOn();
    }

    private Task<bool> AskConsent()
    {
        _consent = new TaskCompletionSource<bool>();
        ConsentText.Text =
            $"Os textos reconhecidos na tela serão enviados pela internet ao serviço gratuito {ProviderName(Current.Provider)} para serem traduzidos.\n\n" +
            "As imagens da tela são analisadas somente no seu computador e não são salvas.\n\n" +
            "Aplicativos excluídos e janelas sensíveis podem ser configurados em Configurações > Privacidade.";
        ConsentLayer.Visibility = Visibility.Visible;
        var ease = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut };
        ConsentLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.18)));
        ConsentScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1, TimeSpan.FromSeconds(0.28)) { EasingFunction = ease });
        ConsentScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1, TimeSpan.FromSeconds(0.28)) { EasingFunction = ease });
        return _consent.Task;
    }

    private void CloseConsent(bool answer)
    {
        var pending = _consent;
        _consent = null;
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(0.15));
        fade.Completed += (_, _) => ConsentLayer.Visibility = Visibility.Collapsed;
        ConsentLayer.BeginAnimation(OpacityProperty, fade);
        pending?.TrySetResult(answer);
    }

    private void OnConsentYes(object sender, RoutedEventArgs e) => CloseConsent(true);
    private void OnConsentNo(object sender, RoutedEventArgs e) => CloseConsent(false);

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private static string ProviderName(ProviderKind kind) => kind switch
    {
        ProviderKind.DeepL => "DeepL API Free",
        _ => "Google Tradutor (com reserva MyMemory)",
    };

    private void Show(Snapshot s)
    {
        bool on = _session.IsOn;
        bool translatorDown = on && s.Translator is ServiceHealth.Offline or ServiceHealth.RateLimited or ServiceHealth.BadCredentials;
        var (label, brush) = s.State switch
        {
            EngineState.Starting => ("Preparando", "Warning"),
            EngineState.Running => ("Ligado", "Accent"),
            EngineState.Processing => ("Traduzindo", "Accent"),
            EngineState.Paused => ("Pausado", "Warning"),
            EngineState.Error => ("Erro", "Danger"),
            _ => ("Desligado", "Muted"),
        };
        if (translatorDown) (label, brush) = ("Tradutor com falha", "Danger");

        StateText.Text = label;
        StateDot.Fill = (Brush)FindResource(brush);
        MessageText.Text = s.Message;

        var mode = !on ? VisualMode.Off
            : s.State == EngineState.Starting ? VisualMode.Starting
            : s.State is EngineState.Error or EngineState.Paused || translatorDown ? VisualMode.Problem
            : s.State == EngineState.Processing ? VisualMode.Busy
            : VisualMode.On;
        SetVisual(mode);

        CountTo(RecognizedCount, s.Blocks);
        CountTo(TranslatedCount, s.Translated);
        CountTo(DisplayedCount, s.Displayed);
        // Tudo que foi reconhecido e nao esta na tela, por qualquer motivo.
        CountTo(HiddenCount, Math.Max(0, s.Blocks - s.Displayed));
        HiddenCount.Foreground = (Brush)FindResource(s.NotShown + s.Failed > 0 ? "Warning" : "Text");

        CaptureText.Text = on ? $"Captura: {s.CaptureStatus}" : "Captura: parada";
        DeviceText.Text = on ? $"Leitura: {(s.Device.Length > 0 ? s.Device : "carregando")}" : "Leitura: parada";
        TranslatorText.Text = "Tradutor: " + (on && s.TranslatorName.Length > 0
            ? s.TranslatorName + " - " + s.Translator switch
            {
                ServiceHealth.Online => "conectado",
                ServiceHealth.Offline => "sem conexão",
                ServiceHealth.RateLimited => "limite atingido",
                ServiceHealth.BadCredentials => "chave recusada",
                // Sem pedido novo nesta sessao: o que aparece veio da memoria.
                _ => s.Translated > 0 ? "usando traduções já feitas" : "aguardando texto",
            }
            : ProviderName(Current.Provider));
        CaptureDot.Fill = (Brush)FindResource(!on ? "Muted" : s.CaptureFailures > 0 ? "Warning" : "Success");
        DeviceDot.Fill = (Brush)FindResource(!on ? "Muted" : s.Device.Length == 0 ? "Warning" : "Success");
        TranslatorDot.Fill = (Brush)FindResource(!on ? "Muted" : translatorDown ? "Danger" : s.Translator == ServiceHealth.Online ? "Success" : "Warning");

        _diagnosticsWindow?.Update(s);
    }

    private static readonly Color Orange = Color.FromRgb(0xD9, 0x77, 0x57);
    private static readonly Color OrangeDark = Color.FromRgb(0xC1, 0x5F, 0x3C);

    /// <summary>Transicoes do botao, do brilho e do mascote entre os estados.</summary>
    private void SetVisual(VisualMode mode)
    {
        if (mode == _visual) return;
        var previous = _visual;
        _visual = mode;
        var quick = TimeSpan.FromSeconds(0.35);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        bool lit = mode is VisualMode.On or VisualMode.Busy or VisualMode.Problem;

        // Preenchimento do botao: branco -> laranja.
        var fill = mode switch
        {
            VisualMode.Off => Colors.White,
            VisualMode.Starting => Color.FromRgb(0xFB, 0xED, 0xE6),
            VisualMode.Problem => OrangeDark,
            _ => Orange,
        };
        _powerFill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(fill, quick) { EasingFunction = ease });
        var ink = (Brush)FindResource(lit ? "Card" : "Accent");
        PowerIcon.Stroke = ink;
        PowerText.Foreground = lit ? Brushes.White : (Brush)FindResource("Text");
        PowerText.Text = mode == VisualMode.Off ? "LIGAR" : "DESLIGAR";

        // Toque: o botao afunda e volta.
        if (previous >= 0)
        {
            var press = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.45) };
            press.KeyFrames.Add(new EasingDoubleKeyFrame(0.93, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.12)), ease));
            press.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.45)), new ElasticEase { Oscillations = 1, Springiness = 4 }));
            PowerScale.BeginAnimation(ScaleTransform.ScaleXProperty, press);
            PowerScale.BeginAnimation(ScaleTransform.ScaleYProperty, press);
        }

        // Brilho ao redor.
        Glow.BeginAnimation(OpacityProperty, new DoubleAnimation(lit ? 1 : mode == VisualMode.Starting ? 0.45 : 0, TimeSpan.FromSeconds(0.6)) { EasingFunction = ease });

        // Anel girando enquanto prepara.
        if (mode == VisualMode.Starting)
        {
            Loader.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.25)));
            LoaderSpin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else
        {
            var hide = new DoubleAnimation(0, TimeSpan.FromSeconds(0.3));
            hide.Completed += (_, _) => { if (_visual != VisualMode.Starting) LoaderSpin.BeginAnimation(RotateTransform.AngleProperty, null); };
            Loader.BeginAnimation(OpacityProperty, hide);
        }

        // Ondas saindo do botao enquanto traduz.
        Ripple(Ripple1, Ripple1Scale, mode is VisualMode.On or VisualMode.Busy, 0, mode == VisualMode.Busy ? 1.4 : 2.4);
        Ripple(Ripple2, Ripple2Scale, mode is VisualMode.On or VisualMode.Busy, mode == VisualMode.Busy ? 0.7 : 1.2, mode == VisualMode.Busy ? 1.4 : 2.4);

        Buddy.SetMood(mode switch
        {
            VisualMode.Off => MascotMood.Sleeping,
            VisualMode.Busy => MascotMood.Working,
            VisualMode.Problem => MascotMood.Worried,
            _ => MascotMood.Awake,
        });
    }

    private static void Ripple(UIElement ring, ScaleTransform scale, bool active, double delay, double period)
    {
        if (!active)
        {
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.3)));
            return;
        }
        var time = TimeSpan.FromSeconds(period);
        var grow = new DoubleAnimation(1, 1.36, time) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        var fade = new DoubleAnimation(0.55, 0, time) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(delay) };
        Timeline.SetDesiredFrameRate(grow, 30);
        Timeline.SetDesiredFrameRate(fade, 30);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        ring.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>O numero "corre" ate o valor novo.</summary>
    private void CountTo(TextBlock target, int value)
    {
        _counters.TryGetValue(target, out var state);
        if (state.Value == value && target.Text == value.ToString()) return;
        state.Timer?.Stop();
        int from = int.TryParse(target.Text, out var shown) ? shown : 0;
        if (from == value) { target.Text = value.ToString(); _counters[target] = (value, null); return; }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            double t = Math.Min(1, watch.Elapsed.TotalMilliseconds / 450);
            double eased = 1 - Math.Pow(1 - t, 3);
            target.Text = ((int)Math.Round(from + (value - from) * eased)).ToString();
            if (t >= 1) timer.Stop();
        };
        _counters[target] = (value, timer);
        timer.Start();
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_settings) { Owner = this };
        if (window.ShowDialog() == true)
        {
            LoadChoices();
            Show(_session.Current);
            _session.Restart();
        }
    }

    private void OnDiagnosticsClick(object sender, MouseButtonEventArgs e) => OpenDiagnostics();
    private void OnDiagnostics(object sender, RoutedEventArgs e) => OpenDiagnostics();

    private void OpenDiagnostics()
    {
        if (_diagnosticsWindow == null)
        {
            _diagnosticsWindow = new DiagnosticsWindow(_session.Diagnostics) { Owner = this };
            _diagnosticsWindow.Closed += (_, _) => _diagnosticsWindow = null;
            _diagnosticsWindow.Show();
        }
        _diagnosticsWindow.Activate();
        _diagnosticsWindow.Update(_session.Current);
    }

    private void OnSourceInitializedWindow(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(Hook);
        // Ctrl+Alt+T, sem repeticao automatica.
        if (!Win32.RegisterHotKey(handle, HotkeyId, 0x0001 | 0x0002 | 0x4000, 0x54))
            _session.Diagnostics.Log("O atalho Ctrl+Alt+T já está em uso por outro programa.");
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0312 && w.ToInt64() == HotkeyId)
        {
            Toggle();
            handled = true;
        }
        return IntPtr.Zero;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closed) return;
        // Encerra os servicos antes de fechar a janela, sem travar a interface.
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        // A janela nao pode ser ocultada de dentro do proprio evento Closing.
        Dispatcher.BeginInvoke(ShutdownAsync);
    }

    private async void ShutdownAsync()
    {
        try
        {
            Win32.UnregisterHotKey(new WindowInteropHelper(this).Handle, HotkeyId);
            Hide();
            _diagnosticsWindow?.Close();
            _settings.Save();
            await _session.DisposeAsync();
        }
        catch (Exception ex) { _session.Diagnostics.Log("Falha ao fechar", ex); }
        _closed = true;
        Application.Current.Shutdown();
    }
}
