using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using CaptureMode = TelaTradutor.Core.CaptureMode;

namespace TelaTradutor.App;

public partial class MainWindow : Window
{
    private sealed record CaptureChoice(string Label, MonitorInfo? Monitor = null, WindowInfo? Window = null)
    {
        public override string ToString() => Label;
    }

    private sealed record Hotkey(int Id, uint Key, string Name, Action Run);

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly HistoryLog _history = new();
    private readonly Hotkey[] _hotkeys;
    private DiagnosticsWindow? _diagnosticsWindow;
    private HistoryWindow? _historyWindow;
    private CompactWindow? _compact;
    private TaskCompletionSource<bool>? _consent;
    private bool _loading = true;
    private bool _closing, _closed;

    public MainWindow(SettingsService settings, DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _settings = settings;
        ApplyAppearance();
        _session = new SessionController(Dispatcher, settings, diagnostics);
        _session.Changed += Show;
        _hotkeys = new[]
        {
            new Hotkey(0x5454, 0x54, "Ctrl+Alt+T", TogglePower),
            new Hotkey(0x5455, 0x48, "Ctrl+Alt+H", ToggleCaptions),
            new Hotkey(0x5456, 0x4D, "Ctrl+Alt+M", ToggleCompact),
        };

        InitStage();
        SourceBox.ItemsSource = LangOption.Sources;
        TargetBox.ItemsSource = LangOption.Targets;
        ModeBox.Picked += OnModePicked;
        LoadChoices();
        ShowLast(null);
        Show(_session.Current);
        SourceInitialized += OnSourceInitializedWindow;
        Loaded += (_, _) => Enter();
        // Depois que a janela aparece: carrega o reconhecimento enquanto o usuario olha. A
        // pausa deixa a animacao de entrada terminar antes de ocupar a placa de video.
        ContentRendered += async (_, _) =>
        {
            await Task.Delay(700);
            if (!_closing) _session.Preload();
        };
        _loading = false;
    }

    private AppSettings Current => _settings.Current;

    private void ApplyAppearance()
    {
        Motion.Reduced = Current.ReduceMotion;
        ThemeManager.Apply(Current.Theme);
    }

    // ---- escolhas ----

    private void LoadChoices()
    {
        bool previous = _loading;
        _loading = true;
        SourceBox.SelectedItem = LangOption.Sources.FirstOrDefault(l => l.Code == Current.SourceLanguage) ?? LangOption.Sources[0];
        TargetBox.SelectedItem = LangOption.Targets.FirstOrDefault(l => l.Code == Current.TargetLanguage) ?? LangOption.Targets[0];
        Words.SetTarget(Current.TargetLanguage);
        LoadCapture(Current.CaptureMode);
        _loading = previous;
    }

    /// <summary>Mostra o seletor do modo: monitores, janelas abertas ou a regiao marcada.</summary>
    private void LoadCapture(CaptureMode mode)
    {
        bool previous = _loading;
        _loading = true;
        ModeBox.Selected = (int)mode;
        CaptureBox.Visibility = mode == CaptureMode.Region ? Visibility.Collapsed : Visibility.Visible;
        RegionRow.Visibility = mode == CaptureMode.Region ? Visibility.Visible : Visibility.Collapsed;

        var monitors = DesktopInfo.Monitors();
        var monitor = monitors.FirstOrDefault(m => m.DeviceName == Current.MonitorDevice) ?? monitors[0];
        var items = new List<CaptureChoice>();
        CaptureChoice? selected = null;
        if (mode == CaptureMode.Monitor)
        {
            items.AddRange(monitors.Select(m => new CaptureChoice(m.Label, m)));
            selected = items.First(i => i.Monitor == monitor);
        }
        else if (mode == CaptureMode.Window)
        {
            items.AddRange(DesktopInfo.Windows().Select(w => new CaptureChoice(w.Label, Window: w)));
            selected = items.FirstOrDefault(i => i.Window!.Title == Current.WindowTitle && i.Window.ProcessName == Current.WindowProcess)
                       ?? items.FirstOrDefault(i => i.Window!.ProcessName == Current.WindowProcess && Current.WindowProcess.Length > 0);
            if (selected == null && Current.CaptureMode == CaptureMode.Window && Current.WindowTitle.Length > 0)
            {
                selected = new CaptureChoice($"{Current.WindowTitle} (fechada)", Window: new WindowInfo(IntPtr.Zero, Current.WindowTitle, Current.WindowProcess));
                items.Add(selected);
            }
        }
        else RegionText.Text = Current.Region is { } r
            ? $"{r[2]} × {r[3]} px" + (monitors.Count > 1 ? " em " + monitor.DeviceName.Replace(@"\\.\", "") : "")
            : "Nenhuma área marcada";
        CaptureBox.ItemsSource = items;
        CaptureBox.SelectedItem = selected;
        CaptureHint.Visibility = mode == CaptureMode.Window && selected == null ? Visibility.Visible : Visibility.Collapsed;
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
        Words.SetTarget(l.Code);
        SaveAndRestart();
    }

    private void OnModePicked(int index)
    {
        if (_loading) return;
        var mode = (CaptureMode)index;
        if (mode == CaptureMode.Region && Current.Region == null)
        {
            Dispatcher.BeginInvoke(PickRegion);
            return;
        }
        LoadCapture(mode);
        Motion.Cascade(new FrameworkElement[] { Picker }, rise: 8);
        if (mode == CaptureMode.Window)
        {
            // Sem janela lembrada, abre a lista; nada muda ate a pessoa escolher.
            if (CaptureBox.SelectedItem is CaptureChoice choice) Use(choice);
            else Dispatcher.BeginInvoke(() => CaptureBox.IsDropDownOpen = true);
            return;
        }
        Current.CaptureMode = mode;
        SaveAndRestart();
    }

    private void OnCaptureOpened(object? sender, EventArgs e) => LoadCapture((CaptureMode)ModeBox.Selected);

    private void OnCaptureChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && CaptureBox.SelectedItem is CaptureChoice choice) Use(choice);
    }

    private void Use(CaptureChoice choice)
    {
        CaptureHint.Visibility = Visibility.Collapsed;
        if (choice.Monitor != null)
        {
            Current.CaptureMode = CaptureMode.Monitor;
            Current.MonitorDevice = choice.Monitor.DeviceName;
        }
        else
        {
            Current.CaptureMode = CaptureMode.Window;
            Current.WindowTitle = choice.Window!.Title;
            Current.WindowProcess = choice.Window.ProcessName;
        }
        SaveAndRestart();
    }

    private void OnPickRegion(object sender, RoutedEventArgs e) => PickRegion();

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
        LoadCapture(Current.CaptureMode);
        if (wasOn) _session.TurnOn();
    }

    // ---- ligar e desligar ----

    private void OnPower(object sender, RoutedEventArgs e) => TogglePower();

    private async void TogglePower()
    {
        if (_closing || _consent != null) return;
        if (_session.IsOn) { _session.TurnOff(); return; }
        if (!Current.OnlineConsent)
        {
            if (_compact != null) ToggleCompact(); // a pergunta aparece na janela principal
            if (!await AskConsent()) return;
            Current.OnlineConsent = true;
            _settings.Save();
        }
        _session.TurnOn();
    }

    internal Task<bool> AskConsent()
    {
        _consent = new TaskCompletionSource<bool>();
        ConsentText.Text =
            $"Os textos lidos na tela serão enviados pela internet ao serviço gratuito {ProviderName(Current.Provider)} para serem traduzidos.\n\n" +
            "As imagens da tela são analisadas só no seu computador e não são salvas.\n\n" +
            "Você pode excluir aplicativos e janelas em Configurações > Privacidade.";
        ConsentLayer.Visibility = Visibility.Visible;
        Motion.To(ConsentLayer, OpacityProperty, 1, 180, from: 0);
        Motion.To(ConsentScale, ScaleTransform.ScaleXProperty, 1, 320, Motion.Pop, from: 0.9);
        Motion.To(ConsentScale, ScaleTransform.ScaleYProperty, 1, 320, Motion.Pop, from: 0.9);
        return _consent.Task;
    }

    internal void CloseConsent(bool answer)
    {
        var pending = _consent;
        _consent = null;
        Motion.To(ConsentLayer, OpacityProperty, 0, 150, done: () => { if (_consent == null) ConsentLayer.Visibility = Visibility.Collapsed; });
        pending?.TrySetResult(answer);
    }

    private void OnConsentYes(object sender, RoutedEventArgs e) => CloseConsent(true);
    private void OnConsentNo(object sender, RoutedEventArgs e) => CloseConsent(false);

    private static string ProviderName(ProviderKind kind) => kind switch
    {
        ProviderKind.DeepL => "DeepL API Free",
        _ => "Google Tradutor (com reserva MyMemory)",
    };

    // ---- estado ----

    internal void Show(Snapshot s)
    {
        bool on = _session.IsOn || s.State is not (EngineState.Off or EngineState.Error);
        bool translatorDown = on && s.Translator is ServiceHealth.Offline or ServiceHealth.RateLimited or ServiceHealth.BadCredentials;
        var mode = s.State == EngineState.Error ? VisualMode.Problem
            : !on ? VisualMode.Off
            : s.State == EngineState.Starting ? VisualMode.Starting
            : s.State == EngineState.Paused ? VisualMode.Paused
            : translatorDown ? VisualMode.Problem
            : s.State == EngineState.Processing ? VisualMode.Busy
            : VisualMode.On;
        var (headline, message) = mode switch
        {
            VisualMode.Off => ("Pronto para traduzir", "Clique em LIGAR ou aperte Ctrl+Alt+T."),
            VisualMode.Starting => ("Preparando", s.Message),
            VisualMode.Paused => ("Em pausa", s.Message),
            VisualMode.Problem when translatorDown => ("Tradutor fora do ar", s.TranslatorError ?? s.Message),
            VisualMode.Problem => ("Algo deu errado", s.Message),
            _ when _session.CaptionsHidden => ("Legendas escondidas", "Ctrl+Alt+H mostra de novo."),
            _ => (Current.CaptureMode switch
            {
                CaptureMode.Window => "Traduzindo a janela",
                CaptureMode.Region => "Traduzindo a região",
                _ => "Traduzindo a tela",
            }, s.Message),
        };
        Motion.Swap(Headline, headline, 10);
        if (MessageText.Text != message) MessageText.Text = message;
        SetVisual(mode);
        if (mode == VisualMode.Problem && !on) PowerText.Text = "LIGAR"; // falhou ao ligar: o botao tenta de novo

        Dot(CaptureDot, !on ? "Rail" : s.CaptureFailures > 0 ? "Warning" : "Success");
        Dot(DeviceDot, !on ? "Rail" : s.Device.Length == 0 ? "Warning" : "Success");
        Dot(TranslatorDot, !on ? "Rail" : translatorDown ? "Danger" : s.Translator == ServiceHealth.Online || s.Translated > 0 ? "Success" : "Warning");
        CountText.Text = !on || s.Blocks == 0 ? "" : s.Displayed == s.Blocks ? $"{s.Blocks} na tela" : $"{s.Displayed} de {s.Blocks} na tela";

        if (_history.Add(s) is { } entry)
        {
            ShowLast(entry);
            Beat();
        }
        _diagnosticsWindow?.Update(s);
        _compact?.Update(mode, headline, message, _session.CaptionsHidden);
    }

    private static void Dot(System.Windows.Shapes.Shape dot, string key) => dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);

    private void ShowLast(HistoryEntry? entry)
    {
        Motion.Swap(LastOriginal, entry?.Original.ReplaceLineEndings(" ") ?? "Nada traduzido ainda", 6);
        Motion.Swap(LastTranslation, entry?.Translation.ReplaceLineEndings(" ") ?? "As traduções aparecem aqui.", 6, () =>
        {
            LastTranslation.SetResourceReference(TextBlock.ForegroundProperty, entry == null ? "Muted" : "Text");
            LastTranslation.FontWeight = entry == null ? FontWeights.Normal : FontWeights.SemiBold;
        });
    }

    private void OnHideCaptions(object sender, RoutedEventArgs e) => ToggleCaptions();

    private void ToggleCaptions()
    {
        _session.CaptionsHidden = !_session.CaptionsHidden;
        HideButton.Content = _session.CaptionsHidden ? "\uED1A" : "\uE7B3";
        HideButton.ToolTip = _session.CaptionsHidden ? "Mostrar as legendas (Ctrl+Alt+H)" : "Esconder as legendas para ver o original (Ctrl+Alt+H)";
        HideButton.SetResourceReference(ForegroundProperty, _session.CaptionsHidden ? "AccentText" : "Muted");
        Show(_session.Current);
    }

    // ---- outras janelas ----

    private void OnCompact(object sender, RoutedEventArgs e) => ToggleCompact();

    private void ToggleCompact()
    {
        if (_closing || _consent != null) return;
        if (_compact is { } open)
        {
            CloseCompact(open);
            Show();
            WindowState = WindowState.Normal;
            Activate();
            return;
        }
        var compact = _compact = new CompactWindow(Current.CompactPosition);
        // Fechada pela barra de tarefas: a janela principal esta oculta, entao encerra o programa.
        compact.Closed += (_, _) => { if (_compact == compact) Close(); };
        _compact.PowerClicked += TogglePower;
        _compact.CaptionsClicked += ToggleCaptions;
        _compact.ExpandClicked += ToggleCompact;
        _compact.Show();
        Show(_session.Current);
        Hide();
    }

    private void CloseCompact(CompactWindow window)
    {
        _compact = null;
        Current.CompactPosition = new[] { window.Left, window.Top };
        _settings.Save();
        window.Close();
    }

    private void OnHistory(object sender, RoutedEventArgs e)
    {
        if (_historyWindow == null)
        {
            _historyWindow = new HistoryWindow(_history) { Owner = this };
            _historyWindow.Closed += (_, _) => _historyWindow = null;
            _historyWindow.Show();
        }
        _historyWindow.Activate();
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_settings, _session) { Owner = this };
        bool saved = window.ShowDialog() == true;
        ApplyAppearance(); // a janela mostra o tema na hora; cancelar volta ao salvo
        if (!saved) return;
        LoadChoices();
        Show(_session.Current);
        _session.Restart();
    }

    private void OnDiagnostics(object sender, RoutedEventArgs e)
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

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // ---- atalhos e encerramento ----

    private void OnSourceInitializedWindow(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(Hook);
        // Ctrl+Alt+tecla, sem repeticao automatica.
        foreach (var hotkey in _hotkeys)
            if (!Win32.RegisterHotKey(handle, hotkey.Id, 0x0001 | 0x0002 | 0x4000, hotkey.Key))
                _session.Diagnostics.Log($"O atalho {hotkey.Name} já está em uso por outro programa.");
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0312 && _hotkeys.FirstOrDefault(h => h.Id == w.ToInt64()) is { } hotkey)
        {
            hotkey.Run();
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
            var handle = new WindowInteropHelper(this).Handle;
            foreach (var hotkey in _hotkeys) Win32.UnregisterHotKey(handle, hotkey.Id);
            Hide();
            if (_compact is { } compact) CloseCompact(compact);
            _diagnosticsWindow?.Close();
            _historyWindow?.Close();
            _settings.Save();
            await _session.DisposeAsync();
        }
        catch (Exception ex) { _session.Diagnostics.Log("Falha ao fechar", ex); }
        _closed = true;
        Application.Current.Shutdown();
    }
}
