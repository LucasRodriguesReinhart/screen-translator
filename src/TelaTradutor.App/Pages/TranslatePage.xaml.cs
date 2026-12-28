using System.Windows;
using System.Windows.Controls;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.App;

/// <summary>
/// A pagina de entrada: o que ler, de que idioma para qual, a previa do que esta sendo lido
/// e as ultimas falas. O pedido de permissao de envio aparece aqui, por cima dela.
/// </summary>
public partial class TranslatePage : UserControl, IShellPage
{
    private sealed record CaptureChoice(string Label, MonitorInfo? Monitor = null, WindowInfo? Window = null);

    private const int ShownLines = 3;

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly HistoryLog _history;
    private readonly List<HistoryEntry> _lines = new();
    private TaskCompletionSource<bool>? _consent;
    private bool _loading = true;

    /// <summary>A pessoa pediu outra pagina (o historico).</summary>
    public event Action<ShellPage>? NavigateRequested;

    /// <summary>A pergunta de permissao abriu ou fechou.</summary>
    public event Action? AskingChanged;

    public bool Asking => _consent != null;

    public TranslatePage(SettingsService settings, SessionController session, HistoryLog history)
    {
        InitializeComponent();
        _settings = settings;
        _session = session;
        _history = history;
        SourceBox.ItemsSource = LangOption.Sources;
        TargetBox.ItemsSource = LangOption.Targets;
        ModeBox.Picked += OnModePicked;
        Reload();
        ShowLines();
    }

    private AppSettings Current => _settings.Current;

    public void Enter() => LoadCapture(Current.CaptureMode);

    // ---- escolhas ----

    /// <summary>Le as escolhas das preferencias de novo (depois de salvar os Ajustes).</summary>
    public void Reload()
    {
        _loading = true;
        SourceBox.SelectedItem = LangOption.Sources.FirstOrDefault(l => l.Code == Current.SourceLanguage) ?? LangOption.Sources[0];
        TargetBox.SelectedItem = LangOption.Targets.FirstOrDefault(l => l.Code == Current.TargetLanguage) ?? LangOption.Targets[0];
        LoadCapture(Current.CaptureMode);
        _loading = false;
    }

    /// <summary>Mostra o seletor do modo: monitores, janelas abertas ou a regiao marcada.</summary>
    private void LoadCapture(CaptureMode mode)
    {
        bool previous = _loading;
        _loading = true;
        ModeBox.Selected = (int)mode;
        var monitors = DesktopInfo.Monitors();
        var monitor = monitors.FirstOrDefault(m => m.DeviceName == Current.MonitorDevice) ?? monitors[0];
        // Com um monitor so nao ha o que escolher: fica o texto.
        MonitorText.Visibility = Shown(mode == CaptureMode.Monitor && monitors.Count == 1);
        MonitorBox.Visibility = Shown(mode == CaptureMode.Monitor && monitors.Count > 1);
        WindowRow.Visibility = Shown(mode == CaptureMode.Window);
        RegionRow.Visibility = Shown(mode == CaptureMode.Region);
        if (mode == CaptureMode.Monitor)
        {
            var items = monitors.Select(m => new CaptureChoice(Named(m, monitors.Count > 1), m)).ToList();
            MonitorText.Text = items[0].Label;
            MonitorBox.ItemsSource = items;
            MonitorBox.SelectedItem = items.First(i => i.Monitor == monitor);
        }
        else if (mode == CaptureMode.Window)
        {
            var items = DesktopInfo.Windows().Select(w => new CaptureChoice(w.Label, Window: w)).ToList();
            var selected = items.FirstOrDefault(i => i.Window!.Title == Current.WindowTitle && i.Window.ProcessName == Current.WindowProcess)
                           ?? items.FirstOrDefault(i => i.Window!.ProcessName == Current.WindowProcess && Current.WindowProcess.Length > 0);
            if (selected == null && Current.CaptureMode == CaptureMode.Window && Current.WindowTitle.Length > 0)
            {
                selected = new CaptureChoice($"{Current.WindowTitle} (fechada)", Window: new WindowInfo(IntPtr.Zero, Current.WindowTitle, Current.WindowProcess));
                items.Add(selected);
            }
            WindowBox.ItemsSource = items;
            WindowBox.SelectedItem = selected;
            WindowHint.Visibility = Shown(selected == null);
        }
        else RegionText.Text = Current.Region is { } r
            ? $"{r[2]} × {r[3]} px" + (monitors.Count > 1 ? " em " + monitor.DeviceName.Replace(@"\\.\", "") : "")
            : "Nenhuma área marcada";
        _loading = previous;
    }

    private static string Named(MonitorInfo m, bool several) =>
        $"Monitor {m.DeviceName.Replace(@"\\.\DISPLAY", "")}{(several && m.Primary ? " (principal)" : "")} · {m.Bounds.W} × {m.Bounds.H}";

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private void SaveAndRestart()
    {
        _settings.Save();
        _session.Restart();
        Update(_session.Current);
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
        if (mode == CaptureMode.Window)
        {
            // Sem janela lembrada, abre a lista; nada muda ate a pessoa escolher.
            if (WindowBox.SelectedItem is CaptureChoice choice) Use(choice);
            else Dispatcher.BeginInvoke(() => WindowBox.IsDropDownOpen = true);
            return;
        }
        Current.CaptureMode = mode;
        SaveAndRestart();
    }

    /// <summary>As janelas abertas mudam o tempo todo: a lista e refeita cada vez que abre.</summary>
    private void OnWindowsOpened(object? sender, EventArgs e) => LoadCapture(CaptureMode.Window);

    private void OnCaptureChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ((ComboBox)sender).SelectedItem is CaptureChoice choice) Use(choice);
    }

    private void Use(CaptureChoice choice)
    {
        WindowHint.Visibility = Visibility.Collapsed;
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
        var window = Window.GetWindow(this)!;
        bool wasOn = _session.IsOn;
        _session.TurnOff();
        window.WindowState = WindowState.Minimized;
        var selector = new RegionSelectorWindow(monitor);
        if (selector.ShowDialog() == true && selector.Selection is { } region)
        {
            Current.CaptureMode = CaptureMode.Region;
            Current.MonitorDevice = monitor.DeviceName;
            Current.Region = new[] { region.X, region.Y, region.W, region.H };
            _settings.Save();
        }
        window.WindowState = WindowState.Normal;
        window.Activate();
        LoadCapture(Current.CaptureMode);
        if (wasOn) _session.TurnOn();
        Update(_session.Current);
    }

    private void OnHistory(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(ShellPage.History);

    // ---- permissao de envio ----

    public Task<bool> AskConsent()
    {
        _consent = new TaskCompletionSource<bool>();
        ConsentText.Text =
            $"Os textos lidos na tela serão enviados pela internet ao serviço gratuito {ProviderName(Current.Provider)} para serem traduzidos.\n\n" +
            "As imagens da tela são analisadas só no seu computador e não são salvas.\n\n" +
            "Você pode excluir aplicativos e janelas em Ajustes > Privacidade.";
        // A pagina some atras do painel: o teclado nao alcanca o que esta escondido.
        Body.Visibility = Visibility.Hidden;
        Consent.Visibility = Visibility.Visible;
        Cut.Reveal(Consent, 280);
        ConsentYes.Focus();
        AskingChanged?.Invoke();
        return _consent.Task;
    }

    public void CloseConsent(bool answer)
    {
        if (_consent is not { } pending) return;
        _consent = null;
        Consent.Visibility = Visibility.Collapsed;
        Body.Visibility = Visibility.Visible;
        AskingChanged?.Invoke();
        pending.TrySetResult(answer);
    }

    private void OnConsentYes(object sender, RoutedEventArgs e) => CloseConsent(true);
    private void OnConsentNo(object sender, RoutedEventArgs e) => CloseConsent(false);

    private static string ProviderName(ProviderKind kind) => kind switch
    {
        ProviderKind.DeepL => "DeepL API Free",
        _ => "Google Tradutor (com reserva MyMemory)",
    };

    // ---- estado ----

    public void Update(Snapshot s)
    {
        var reading = MainWindow.Reading.Of(_session, s);
        string title = (reading.On ? "TRADUZINDO" : "TRADUZIR") + "\n" + Current.CaptureMode switch
        {
            CaptureMode.Window => "A JANELA",
            CaptureMode.Region => "A REGIÃO",
            _ => "A TELA",
        };
        if (TitleText.Text != title)
        {
            TitleText.Text = title;
            Cut.Reveal(TitleText, 280);
        }
        bool problem = reading.Mode == MainWindow.VisualMode.Problem;
        Sentence.Text = reading.Mode switch
        {
            MainWindow.VisualMode.Off => "Lê o texto que aparece e mostra a tradução por cima, na mesma hora.",
            MainWindow.VisualMode.Problem when reading.TranslatorDown => s.TranslatorError ?? s.Message,
            _ => s.Message,
        };
        ProblemMark.Visibility = Shown(problem);
        Sentence.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Tinta" : "Apagado");

        // Preparando e em pausa nada e lido: fica o padrao, com a luz andando enquanto prepara.
        bool reads = reading.On && reading.Mode is not (MainWindow.VisualMode.Starting or MainWindow.VisualMode.Paused);
        Pattern.Walking = reading.Mode == MainWindow.VisualMode.Starting;
        Pattern.Visibility = Shown(!reads);
        Map.Visibility = Shown(reads);
        if (reads) Map.Show(s);
        PreviewText.Text = reading.Mode switch
        {
            _ when reads => Count(s),
            MainWindow.VisualMode.Starting => "Preparando a leitura.",
            MainWindow.VisualMode.Paused => "A leitura está em pausa.",
            _ => "Ligue para ver o que está sendo lido.",
        };
        ShowLines();
    }

    private static string Count(Snapshot s) => s.Blocks switch
    {
        0 => "Nenhum texto lido agora",
        1 => "1 texto lido agora",
        _ => $"{s.Blocks} textos lidos agora",
    } + (s.Blocks > 0 && s.Displayed != s.Blocks ? $", {s.Displayed} na tela" : "");

    /// <summary>As ultimas falas: o original apagado em cima, a traducao embaixo. So as que cabem inteiras aparecem.</summary>
    private void ShowLines()
    {
        var latest = _history.Entries.Take(ShownLines).ToList();
        if (Lines.Children.Count > 0 && latest.SequenceEqual(_lines)) return;
        bool fresh = _lines.Count > 0 && latest.Count > 0 && latest[0] != _lines[0];
        _lines.Clear();
        _lines.AddRange(latest);
        Lines.Children.Clear();
        if (latest.Count == 0) Lines.Children.Add(Line("Últimas falas", "As falas traduzidas aparecem aqui.", empty: true));
        foreach (var entry in latest) Lines.Children.Add(Line(entry.Original.ReplaceLineEndings(" "), entry.Translation.ReplaceLineEndings(" "), empty: false));
        // A fala nova entra com o corte.
        if (fresh && Lines.Children[0] is FrameworkElement first) first.Loaded += (_, _) => Cut.Reveal(first, 200);
    }

    private Border Line(string above, string below, bool empty)
    {
        var small = new TextBlock { Text = above, FontSize = 14.5, LineHeight = 22, MaxHeight = 44 };
        var main = new TextBlock { Text = below, FontSize = 15.5, LineHeight = 23, MaxHeight = 46, Margin = new Thickness(0, 1, 0, 0) };
        foreach (var text in new[] { small, main })
        {
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        }
        small.SetResourceReference(TextBlock.ForegroundProperty, "Apagado");
        if (empty) main.SetResourceReference(TextBlock.ForegroundProperty, "Apagado");
        else main.FontWeight = FontWeights.SemiBold;
        var line = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 9, 0, 9), Child = new StackPanel { Children = { small, main } } };
        line.SetResourceReference(Border.BorderBrushProperty, "Linha");
        return line;
    }
}
