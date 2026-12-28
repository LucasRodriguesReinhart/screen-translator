using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TelaTradutor.Core;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using BrandIcon = TelaTradutor.App.Icon;

namespace TelaTradutor.App;

/// <summary>
/// A janela e a moldura em L da marca: haste (nome, menu e saude das etapas), pe (estado e
/// ligar) e o vazio, onde mora a pagina atual. Cuida so do que e da janela inteira: sessao,
/// atalhos globais, navegacao, barra compacta e encerramento.
/// </summary>
public partial class MainWindow : Window
{
    internal enum VisualMode { Off, Starting, On, Busy, Paused, Problem }

    /// <summary>O estado da sessao para quem olha: a mesma leitura vale para o pe, a pagina Traduzir e a barra compacta.</summary>
    internal readonly record struct Reading(VisualMode Mode, bool On, bool TranslatorDown)
    {
        public static Reading Of(SessionController session, Snapshot s)
        {
            bool on = session.IsOn || s.State is not (EngineState.Off or EngineState.Error);
            bool translatorDown = on && s.Translator is ServiceHealth.Offline or ServiceHealth.RateLimited or ServiceHealth.BadCredentials;
            var mode = s.State == EngineState.Error ? VisualMode.Problem
                : !on ? VisualMode.Off
                : s.State == EngineState.Starting ? VisualMode.Starting
                : s.State == EngineState.Paused ? VisualMode.Paused
                : translatorDown ? VisualMode.Problem
                : s.State == EngineState.Processing ? VisualMode.Busy
                : VisualMode.On;
            return new Reading(mode, on, translatorDown);
        }

        /// <summary>O quadrado de estado: contorno = desligado, cheio de Luz = ao vivo, Coral = com problema.</summary>
        public MarkKind Mark => Mode switch
        {
            VisualMode.Off => MarkKind.Off,
            VisualMode.Starting => MarkKind.Starting,
            VisualMode.Paused => MarkKind.Paused,
            VisualMode.Problem => MarkKind.Problem,
            _ => MarkKind.Live,
        };
    }

    private sealed record Hotkey(int Id, uint Key, string Name, Action Run);

    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly HistoryLog _history = new();
    private readonly Hotkey[] _hotkeys;
    private readonly Dictionary<ShellPage, IShellPage> _pages = new();
    private ShellPage _page;
    private CompactWindow? _compact;
    private bool _live;
    private bool _closing, _closed;

    public MainWindow(SettingsService settings, DiagnosticsService diagnostics)
    {
        InitializeComponent();
        _settings = settings;
        Motion.Reduced = Current.ReduceMotion;
        ThemeManager.Apply(Current.Theme, Current.Accent);
        Dress();
        ThemeManager.Changed += Dress;
        _session = new SessionController(Dispatcher, settings, diagnostics);
        _session.Changed += Show;
        _hotkeys = new[]
        {
            new Hotkey(0x5454, 0x54, "Ctrl+Alt+T", TogglePower),
            new Hotkey(0x5455, 0x48, "Ctrl+Alt+H", ToggleCaptions),
            new Hotkey(0x5456, 0x4D, "Ctrl+Alt+M", ToggleCompact),
        };

        Navigate(ShellPage.Translate);
        Show(_session.Current);
        SourceInitialized += OnSourceInitializedWindow;
        // Maximizada, a janela sem moldura passa alguns pixels da borda do monitor.
        StateChanged += (_, _) => Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
        // Depois que a janela aparece: carrega o reconhecimento enquanto o usuario olha, sem
        // disputar a placa de video com o primeiro desenho.
        ContentRendered += async (_, _) =>
        {
            await Task.Delay(700);
            if (!_closing) _session.Preload();
        };
    }

    private AppSettings Current => _settings.Current;

    /// <summary>A haste e o pe usam os tons da moldura, que mudam com o tema.</summary>
    private void Dress()
    {
        ThemeManager.Dress(Stem);
        ThemeManager.Dress(Foot);
    }

    // ---- paginas ----

    private void OnMenu(object sender, RoutedEventArgs e) => Navigate((ShellPage)Menu.Children.IndexOf((UIElement)sender));

    private void OnHealth(object sender, RoutedEventArgs e) => Navigate(ShellPage.Diagnostics);

    /// <summary>Troca a pagina do vazio (ela entra com o corte) e leva a barra acesa do menu ate o item.</summary>
    internal void Navigate(ShellPage page)
    {
        if (Host.Content != null && page == _page) return;
        // Sair da pagina com a pergunta aberta e responder "Agora nao".
        if (_pages.TryGetValue(ShellPage.Translate, out var asking)) ((TranslatePage)asking).CloseConsent(false);
        _page = page;
        ((RadioButton)Menu.Children[(int)page]).IsChecked = true;
        Motion.To(MenuLight, TranslateTransform.YProperty, (int)page * 45, 250, Motion.Vai);
        var view = Page(page);
        Host.Content = view;
        Cut.Reveal(Host, 280);
        view.Enter();
        view.Update(_session.Current);
    }

    private IShellPage Page(ShellPage page)
    {
        if (_pages.TryGetValue(page, out var existing)) return existing;
        IShellPage created;
        switch (page)
        {
            case ShellPage.Translate:
                var translate = new TranslatePage(_settings, _session, _history);
                translate.NavigateRequested += Navigate;
                // Com a pergunta aberta, a unica luz da vista e "Permitir e ligar".
                translate.AskingChanged += () => Power.IsEnabled = !translate.Asking;
                created = translate;
                break;
            case ShellPage.History:
                created = new HistoryPage(_history);
                break;
            case ShellPage.Context:
                created = new ContextPage();
                break;
            case ShellPage.Settings:
                var settings = new SettingsPage(_settings, _session);
                settings.Saved += OnSettingsSaved;
                created = settings;
                break;
            default:
                created = new DiagnosticsPage(_session.Diagnostics);
                break;
        }
        return _pages[page] = created;
    }

    private TranslatePage Translate => (TranslatePage)Page(ShellPage.Translate);

    private void OnSettingsSaved()
    {
        Translate.Reload();
        Show(_session.Current);
        _session.Restart();
    }

    // ---- ligar e desligar ----

    private void OnPower(object sender, RoutedEventArgs e) => TogglePower();

    private async void TogglePower()
    {
        if (_closing || Translate.Asking) return;
        if (_session.IsOn) { _session.TurnOff(); return; }
        if (!Current.OnlineConsent)
        {
            // A pergunta aparece na janela principal: ela sai da barra compacta e da barra de tarefas.
            if (_compact != null) ToggleCompact();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (!await AskConsent()) return;
            Current.OnlineConsent = true;
            _settings.Save();
        }
        _session.TurnOn();
    }

    internal Task<bool> AskConsent()
    {
        Navigate(ShellPage.Translate);
        return Translate.AskConsent();
    }

    internal void CloseConsent(bool answer) => Translate.CloseConsent(answer);

    // ---- estado ----

    internal void Show(Snapshot s)
    {
        var reading = Reading.Of(_session, s);
        var (word, detail) = reading.Mode switch
        {
            VisualMode.Off => ("Desligado", "Ctrl+Alt+T liga e desliga"),
            VisualMode.Starting => ("Preparando", s.Message),
            VisualMode.Paused => ("Pausado", s.Message),
            VisualMode.Problem when reading.TranslatorDown => ("Tradutor fora do ar", s.TranslatorError ?? s.Message),
            VisualMode.Problem => ("Algo deu errado", s.Message),
            _ when _session.CaptionsHidden => ("Ao vivo", "Legendas escondidas · Ctrl+Alt+H mostra de novo"),
            _ => ("Ao vivo", Pace(s)),
        };
        StateSquare.Kind = reading.Mark;
        StateWord.Text = word;
        detail = detail.ReplaceLineEndings(" ");
        StateDetail.Text = detail;
        StateDetail.ToolTip = detail.Length > 0 ? detail : null;

        // Falhou ao ligar: o botao tenta de novo.
        string power = !reading.On ? "Ligar" : reading.Mode == VisualMode.Starting ? "Cancelar" : "Desligar";
        if (Power.Content as string != power)
        {
            Power.Content = power;
            BrandIcon.SetGlyph(Power, power switch { "Ligar" => "jogar", "Cancelar" => "fechar", _ => "pausar" });
            // Desligado, o botao e a unica coisa acesa; ligado, a luz passa para o que esta sendo lido.
            if (reading.On) Power.ClearValue(StyleProperty);
            else Power.SetResourceReference(StyleProperty, "MainButton");
            Cut.Reveal(Power, 300);
        }
        BrandIcon.SetGlyph(Captions, _session.CaptionsHidden ? "olho-cortado" : "olho");
        string captions = _session.CaptionsHidden ? "Mostrar as legendas (Ctrl+Alt+H)" : "Esconder as legendas para ver o original (Ctrl+Alt+H)";
        Captions.ToolTip = captions;
        AutomationProperties.SetName(Captions, captions);

        CaptureMark.Kind = !reading.On ? MarkKind.Off : s.CaptureFailures > 0 ? MarkKind.Warning : MarkKind.Working;
        ReadingMark.Kind = !reading.On ? MarkKind.Off : s.Device.Length == 0 ? MarkKind.Warning : MarkKind.Working;
        TranslatorMark.Kind = !reading.On ? MarkKind.Off : reading.TranslatorDown ? MarkKind.Problem
            : s.Translator == ServiceHealth.Online || s.Translated > 0 ? MarkKind.Working : MarkKind.Warning;
        AutomationProperties.SetName(Health, $"Abrir o diagnóstico. Captura: {Said(CaptureMark)}. Leitura: {Said(ReadingMark)}. Tradutor: {Said(TranslatorMark)}.");

        bool live = reading.Mode is VisualMode.On or VisualMode.Busy;
        if (live && !_live) RunSpark();
        _live = live;

        _history.Add(s);
        // Com a barra compacta aberta a janela esta escondida: a pagina so se atualiza ao voltar.
        if (_compact == null) _pages[_page].Update(s);
        _compact?.Update(reading, word, detail, _session.CaptionsHidden);
    }

    /// <summary>O ritmo ao vivo: quanto leva da mudanca na tela ate a legenda, e de que idioma para qual.</summary>
    private string Pace(Snapshot s)
    {
        string source = Current.SourceLanguage;
        if (source == "auto")
            source = s.Regions.Where(r => r.Language != null).GroupBy(r => r.Language!).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "";
        string? from = LangOption.Sources.FirstOrDefault(l => l.Code != "auto" && Base(l.Code) == Base(source))?.Short;
        string to = (LangOption.Targets.FirstOrDefault(l => l.Code == Current.TargetLanguage) ?? LangOption.Targets[0]).Short;
        string languages = ((from != null ? from + " " : "") + "para " + to).ToLower(Portuguese);
        return _session.Diagnostics.Stats(Stage.Total) is { } pace ? $"{pace.P50:F0} ms · {languages}" : languages;
    }

    private static string Base(string language) => language.Split('-')[0];

    private static string Said(StateMark mark) => mark.Kind switch
    {
        MarkKind.Off => "parada",
        MarkKind.Working => "funcionando",
        MarkKind.Warning => "atenção",
        _ => "com problema",
    };

    private void RunSpark()
    {
        if (!Motion.Enabled || Foot.ActualWidth <= 0) return;
        Spark.Visibility = Visibility.Visible;
        Motion.To(SparkShift, TranslateTransform.XProperty, Foot.ActualWidth, 700, Motion.Vai, from: -Spark.Width,
            done: () => Spark.Visibility = Visibility.Collapsed);
    }

    private void OnCaptions(object sender, RoutedEventArgs e) => ToggleCaptions();

    private void ToggleCaptions()
    {
        _session.CaptionsHidden = !_session.CaptionsHidden;
        Show(_session.Current);
    }

    // ---- barra compacta e janela ----

    private void OnCompact(object sender, RoutedEventArgs e) => ToggleCompact();

    private void ToggleCompact()
    {
        if (_closing || Translate.Asking) return;
        if (_compact is { } open)
        {
            CloseCompact(open);
            Show();
            WindowState = WindowState.Normal;
            Activate();
            Show(_session.Current);
            return;
        }
        var compact = _compact = new CompactWindow(Current.CompactPosition);
        // Fechada pela barra de tarefas: a janela principal esta oculta, entao encerra o programa.
        compact.Closed += (_, _) => { if (_compact == compact) Close(); };
        compact.PowerClicked += TogglePower;
        compact.CaptionsClicked += ToggleCaptions;
        compact.ExpandClicked += ToggleCompact;
        compact.Show();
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

    /// <summary>Outra copia do programa foi aberta: esta vem para a frente.</summary>
    internal void BringToFront()
    {
        if (_closing) return;
        if (_compact != null) ToggleCompact();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        // O Windows pode negar o foco a quem esta em segundo plano; a janela sobe mesmo assim.
        Topmost = true;
        Topmost = false;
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
            ThemeManager.Changed -= Dress;
            if (_compact is { } compact) CloseCompact(compact);
            _settings.Save();
            await _session.DisposeAsync();
        }
        catch (Exception ex) { _session.Diagnostics.Log("Falha ao fechar", ex); }
        _closed = true;
        Application.Current.Shutdown();
    }
}
