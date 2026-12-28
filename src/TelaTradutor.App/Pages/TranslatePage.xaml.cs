using System.Windows;
using System.Windows.Controls;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>
/// A pagina de entrada: o que ler, de que idioma para qual, a previa do que esta sendo lido
/// e as ultimas falas.
/// </summary>
public partial class TranslatePage : UserControl, IShellPage
{
    private sealed record CaptureChoice(string Label, MonitorInfo? Monitor = null, WindowInfo? Window = null)
    {
        public override string ToString() => Label;
    }

    private const int ShownLines = 3;
    /// <summary>A haste da janela: a pagina e estreita quando a janela tem menos de MainWindow.NarrowWidth.</summary>
    private const double Stem = 212;

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly HistoryLog _history;
    private readonly List<HistoryEntry> _lines = new();
    private bool _narrow;
    private bool _loading = true;

    /// <summary>A pessoa pediu outra pagina (o historico).</summary>
    public event Action<ShellPage>? NavigateRequested;

    public TranslatePage(SettingsService settings, SessionController session, HistoryLog history)
    {
        InitializeComponent();
        _settings = settings;
        _session = session;
        _history = history;
        SourceBox.ItemsSource = LangOption.Sources;
        TargetBox.ItemsSource = LangOption.Targets;
        ModeBox.Picked += OnModePicked;
        SizeChanged += (_, e) => Fit(e.NewSize.Width < MainWindow.NarrowWidth - Stem);
        Reload();
        ShowLines();
    }

    private AppSettings Current => _settings.Current;

    public void Enter() => LoadCapture(Current.CaptureMode);

    /// <summary>Janela estreita: titulo menor, blocos mais juntos, previa de 168 px e os idiomas um embaixo do outro.</summary>
    private void Fit(bool narrow)
    {
        if (narrow == _narrow) return;
        _narrow = narrow;
        LeftColumn.Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(432);
        GapColumn.Width = narrow ? new GridLength(20) : new GridLength(1, GridUnitType.Star);
        RightColumn.Width = narrow ? new GridLength(168) : new GridLength(100000, GridUnitType.Star);
        TitleText.SetResourceReference(StyleProperty, narrow ? "Title34" : "Title40");
        double gap = narrow ? 12 : 18;
        SentenceRow.Margin = new Thickness(0, gap, 0, 0);
        ModeLabel.Margin = LanguageLabel.Margin = new Thickness(0, gap + 3, 0, 10);
        Grid.SetColumnSpan(SourceBox, narrow ? 3 : 1);
        Grid.SetRow(TargetBox, narrow ? 1 : 0);
        Grid.SetColumn(TargetBox, narrow ? 0 : 2);
        Grid.SetColumnSpan(TargetBox, narrow ? 3 : 1);
        TargetBox.Margin = new Thickness(0, narrow ? 8 : 0, 0, 0);
        // Empilhados, a seta entra no comeco do segundo campo e o texto dele recua.
        if (narrow) TargetBox.Padding = new Thickness(44, 0, 12, 0);
        else TargetBox.ClearValue(PaddingProperty);
        Grid.SetRow(Arrow, narrow ? 1 : 0);
        Grid.SetColumn(Arrow, narrow ? 0 : 1);
        Arrow.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        Arrow.Margin = narrow ? new Thickness(14, 8, 0, 0) : new Thickness(6, 0, 6, 0);
        ShowLines();
    }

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
            MonitorBox.SelectedItem = items.First(i => i.Monitor == Chosen(monitors));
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
        // A regiao fica no monitor lembrado do modo Tela; com mais de um, o texto diz qual.
        else RegionText.Text = Current.Region is not { } r ? "Nenhuma área marcada"
            : $"{r[2]} × {r[3]} px" + (monitors.Count > 1 ? $" · Monitor {Number(Chosen(monitors))}" : "");
        _loading = previous;
    }

    private MonitorInfo Chosen(List<MonitorInfo> monitors) => monitors.FirstOrDefault(m => m.DeviceName == Current.MonitorDevice) ?? monitors[0];

    private static string Number(MonitorInfo m) => m.DeviceName.Replace(@"\\.\DISPLAY", "");

    private static string Named(MonitorInfo m, bool several) =>
        $"Monitor {Number(m)}{(several && m.Primary ? " (principal)" : "")} · {m.Bounds.W} × {m.Bounds.H}{(m.Scale != 1 ? $" · {m.Scale * 100:F0}%" : "")}";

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

    /// <summary>As janelas abertas e os monitores mudam: cada lista e refeita toda vez que abre.</summary>
    private void OnWindowsOpened(object? sender, EventArgs e) => LoadCapture(CaptureMode.Window);

    private void OnMonitorsOpened(object? sender, EventArgs e) => LoadCapture(CaptureMode.Monitor);

    /// <summary>Fechou a lista sem escolher janela: a pagina volta ao modo que continua valendo.</summary>
    internal void OnWindowsClosed(object? sender, EventArgs e)
    {
        if (Current.CaptureMode != CaptureMode.Window) LoadCapture(Current.CaptureMode);
    }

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
        var monitor = Chosen(DesktopInfo.Monitors());
        var window = Window.GetWindow(this)!;
        bool wasOn = _session.IsOn;
        var before = window.WindowState;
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
        window.WindowState = before;
        window.Activate();
        LoadCapture(Current.CaptureMode);
        if (wasOn) _session.TurnOn();
        Update(_session.Current);
    }

    private void OnHistory(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(ShellPage.History);

    // ---- estado ----

    public void Update(Snapshot s)
    {
        var reading = MainWindow.Reading.Of(_session, s);
        var mode = reading.Mode;
        string what = Current.CaptureMode switch
        {
            CaptureMode.Window => "A JANELA",
            CaptureMode.Region => "A REGIÃO",
            _ => "A TELA",
        };
        // Com o tradutor fora do ar a leitura continua: o titulo tambem.
        string title = mode switch
        {
            MainWindow.VisualMode.Off => "TRADUZIR\n" + what,
            MainWindow.VisualMode.Starting => "PREPARANDO",
            MainWindow.VisualMode.Paused => "EM PAUSA",
            _ when reading.Failed => "ALGO DEU\nERRADO",
            _ => "TRADUZINDO\n" + what,
        };
        if (TitleText.Text != title)
        {
            TitleText.Text = title;
            Cut.Reveal(TitleText, mode == MainWindow.VisualMode.Off ? 200 : 280);
        }

        bool problem = mode == MainWindow.VisualMode.Problem;
        Sentence.Text = (mode switch
        {
            MainWindow.VisualMode.Off => Current.CaptureMode switch
            {
                CaptureMode.Window => "Lê só a janela que você escolheu e mostra a tradução por cima.",
                CaptureMode.Region => "Lê só a área que você marcou e mostra a tradução por cima.",
                _ => "Lê o texto que aparece e mostra a tradução por cima, na mesma hora.",
            },
            MainWindow.VisualMode.Starting => "Carregando os modelos de leitura.",
            MainWindow.VisualMode.Problem when reading.TranslatorDown => s.TranslatorError ?? s.Message,
            MainWindow.VisualMode.On or MainWindow.VisualMode.Busy when _session.CaptionsHidden => "Legendas escondidas. Ctrl+Alt+H mostra de novo.",
            _ => s.Message,
        }).ReplaceLineEndings(" ");
        ProblemMark.Visibility = Shown(problem);
        Sentence.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Tinta" : "Apagado");
        SentenceRow.MaxWidth = problem ? double.PositiveInfinity : 326;
        // A frase tem lugar para duas linhas; o que passar disso fica na dica.
        Sentence.ToolTip = mode == MainWindow.VisualMode.Off ? null : Sentence.Text;

        // Preparando e em pausa nada e lido: fica o padrao, com a luz andando enquanto prepara.
        bool reads = reading.Running && mode is not (MainWindow.VisualMode.Starting or MainWindow.VisualMode.Paused);
        Pattern.Walking = mode == MainWindow.VisualMode.Starting;
        Pattern.Visibility = Shown(!reads);
        Map.Show(reads ? Area(s) : default, s.Regions);
        PreviewText.Text = mode switch
        {
            // Quantos dos textos lidos estao com a legenda na tela.
            _ when reads => s.Displayed >= s.Blocks ? $"{s.Blocks} na tela" : $"{s.Displayed} de {s.Blocks} na tela",
            MainWindow.VisualMode.Starting => "A leitura já vai começar.",
            MainWindow.VisualMode.Paused => "A leitura está em pausa.",
            _ => "Ligue para ver o que é lido.",
        };
        ShowLines();
    }

    /// <summary>
    /// A area lida, nas coordenadas dos textos (pixels do monitor): a regiao marcada, a janela escolhida
    /// ou o monitor inteiro. Se algum texto ficar fora da janela achada aqui, vale o monitor.
    /// </summary>
    private RectI Area(Snapshot s)
    {
        var monitor = s.Monitor?.Bounds ?? default;
        if (Current.CaptureMode == CaptureMode.Region && Current.Region is { } r) return new RectI(r[0], r[1], r[2], r[3]);
        if (Current.CaptureMode == CaptureMode.Window && WindowBox.SelectedItem is CaptureChoice { Window: { } chosen } && chosen.Handle != IntPtr.Zero)
        {
            var bounds = Win32.VisibleBounds(chosen.Handle);
            var window = new RectI(bounds.X - monitor.X, bounds.Y - monitor.Y, bounds.W, bounds.H);
            if (!window.IsEmpty && s.Regions.All(text => window.Contains(text.Bounds))) return window;
        }
        return new RectI(0, 0, monitor.W, monitor.H);
    }

    /// <summary>As ultimas falas: o original apagado em cima, a traducao embaixo. So as que cabem inteiras aparecem.</summary>
    private void ShowLines()
    {
        var latest = _history.Entries.Take(ShownLines).ToList();
        // Na janela estreita o atalho nao cabe ao lado do rotulo; o menu leva ao historico.
        HistoryLink.Visibility = Shown(latest.Count > 0 && !_narrow);
        if (Lines.Children.Count > 0 && latest.SequenceEqual(_lines)) return;
        bool fresh = _lines.Count > 0 && latest.Count > 0 && latest[0] != _lines[0];
        _lines.Clear();
        _lines.AddRange(latest);
        Lines.Children.Clear();
        if (latest.Count == 0) Lines.Children.Add(Line(Strong("Nada traduzido ainda"), Small("As traduções aparecem aqui.")));
        foreach (var entry in latest) Lines.Children.Add(Line(Small(entry.Original.ReplaceLineEndings(" ")), Strong(entry.Translation.ReplaceLineEndings(" "))));
        // A fala nova entra com o corte.
        if (fresh && Lines.Children[0] is FrameworkElement first) first.Loaded += (_, _) => Cut.Reveal(first, 200, Motion.Sai);
    }

    /// <summary>Uma fala (o original em cima, numa linha so; a traducao embaixo, em ate duas) ou o aviso de lista vazia.</summary>
    private static Border Line(TextBlock above, TextBlock below)
    {
        above.Margin = new Thickness(0, 0, 0, 1);
        var line = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 9, 0, 9), Child = new StackPanel { Children = { above, below } } };
        line.SetResourceReference(Border.BorderBrushProperty, "Linha");
        return line;
    }

    private static TextBlock Small(string text)
    {
        var small = new TextBlock { Text = text, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
        small.SetResourceReference(StyleProperty, "Support");
        return small;
    }

    private static TextBlock Strong(string text)
    {
        var strong = new TextBlock { Text = text, FontSize = 15.5, FontWeight = FontWeights.SemiBold, LineHeight = 23, MaxHeight = 46, TextTrimming = TextTrimming.CharacterEllipsis };
        strong.SetResourceReference(StyleProperty, "CellText");
        return strong;
    }
}
