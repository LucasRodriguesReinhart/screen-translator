using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Native;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.App;

/// <summary>
/// A pagina de entrada: o que ler, de que idioma para qual, a previa do que esta sendo lido
/// e as ultimas falas.
/// </summary>
public partial class TranslatePage : UserControl, IShellPage
{
    internal sealed record CaptureChoice(string Label, MonitorInfo? Monitor = null, WindowInfo? Window = null)
    {
        /// <summary>A janela lembrada nao esta aberta agora.</summary>
        public bool Closed => Window is { Handle: 0 };
        public override string ToString() => Label + (Closed ? " (fechada)" : "");
    }

    /// <summary>Mais falas do que cabem na janela mais alta: aparecem as que couberem inteiras.</summary>
    private const int ShownLines = 20;
    /// <summary>A haste da janela: a pagina e estreita quando a janela tem menos de MainWindow.NarrowWidth.</summary>
    private const double Stem = 212;

    /// <summary>De onde vem as listas; os testes trocam para nao depender das janelas e dos monitores de quem os roda.</summary>
    internal static Func<List<MonitorInfo>> Monitors = DesktopInfo.Monitors;
    internal static Func<List<WindowInfo>> Windows = DesktopInfo.Windows;
    /// <summary>A janela que o motor vai ler com esta escolha: a pagina nunca mostra como aberta uma que ele nao acha.</summary>
    internal static Func<string, string, WindowInfo?> FindWindow = DesktopInfo.Find;
    /// <summary>Tira a janela da frente e pede a area; nulo = desistiu.</summary>
    internal static Func<MonitorInfo, Window, RectI?> AskArea = (monitor, window) =>
    {
        var before = window.WindowState;
        window.WindowState = WindowState.Minimized;
        var selector = new RegionSelectorWindow(monitor);
        bool marked = selector.ShowDialog() == true;
        window.WindowState = before;
        window.Activate();
        return marked ? selector.Selection : null;
    };

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly HistoryLog _history;
    private readonly List<HistoryEntry> _lines = new();
    private bool _narrow;
    private bool _loading = true;
    private Snapshot _shown;
    /// <summary>Lendo ha 5 s sem achar nenhum texto: a frase passa a dizer o que tentar.</summary>
    private readonly DispatcherTimer _patience = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _found, _waited;

    /// <summary>A pessoa pediu outra pagina (o historico).</summary>
    public event Action<ShellPage>? NavigateRequested;

    /// <summary>As escolhas mudaram (o modo, a area, o idioma): o pe da janela depende delas.</summary>
    public event Action? Changed;

    /// <summary>A pessoa esta marcando a area, com a leitura parada.</summary>
    internal bool Picking { get; private set; }

    /// <summary>Falso quando outro programa ficou com o atalho das legendas: a frase nao o cita.</summary>
    public bool CaptionKeysWork { get; set; } = true;

    public TranslatePage(SettingsService settings, SessionController session, HistoryLog history)
    {
        InitializeComponent();
        _settings = settings;
        _session = session;
        _history = history;
        _shown = session.Current;
        SourceBox.ItemsSource = LangOption.Sources;
        TargetBox.ItemsSource = LangOption.Targets;
        ModeBox.Picked += OnModePicked;
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
        // Com outra pagina a vista os textos continuam chegando: um deles basta para nao dizer que nada foi achado.
        session.Changed += Watch;
        _patience.Tick += (_, _) =>
        {
            _patience.Stop();
            _waited = true;
            if (IsVisible) Update(_shown);
        };
        Reload();
        ShowLines();
    }

    private AppSettings Current => _settings.Current;

    public void Enter() => LoadCapture(Current.CaptureMode);

    /// <summary>Janela estreita: titulo menor, blocos mais juntos, frase de duas linhas e previa de 168 px.</summary>
    private void Fit(double width)
    {
        bool narrow = width < MainWindow.NarrowWidth - Stem;
        // Em pixels, e nao com asterisco e maximo: com o arredondamento o Grid passaria a sobra para as outras colunas.
        // Na estreita quem estica e a esquerda, e a coluna do resto some. 452 = as margens (36 e 32), a coluna esquerda (348) e o vao (36).
        RightColumn.Width = new GridLength(narrow ? 168 : Math.Clamp(width - 452, 168, 480));
        RestColumn.Width = new GridLength(narrow ? 0 : 1, narrow ? GridUnitType.Pixel : GridUnitType.Star);
        if (narrow == _narrow) return;
        _narrow = narrow;
        LeftColumn.Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(348);
        GapColumn.Width = new GridLength(narrow ? 20 : 36);
        TitleText.SetResourceReference(StyleProperty, narrow ? "Title34" : "Title40");
        double gap = narrow ? 12 : 18;
        SentenceRow.Height = narrow ? 48 : 72;
        SentenceRow.Margin = new Thickness(0, gap, 0, 0);
        ModeLabel.Margin = LanguageLabel.Margin = new Thickness(0, gap, 0, 7);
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
        var monitors = Monitors();
        // Com um monitor so nao ha o que escolher: fica o texto.
        MonitorText.Visibility = Shown(mode == CaptureMode.Monitor && monitors.Count == 1);
        MonitorBox.Visibility = Shown(mode == CaptureMode.Monitor && monitors.Count > 1);
        WindowBox.Visibility = Shown(mode == CaptureMode.Window);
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
            var items = Windows().Select(w => new CaptureChoice(w.Label, Window: w)).ToList();
            var open = Current.WindowProcess.Length > 0 ? FindWindow(Current.WindowProcess, Current.WindowTitle) : null;
            var selected = open == null ? null : items.FirstOrDefault(i => i.Window!.Handle == open.Handle);
            if (selected == null && Current.WindowTitle.Length > 0)
            {
                // A lembrada continua na lista, no fim. So fica escolhida se o modo em uso for este.
                var closed = new WindowInfo(IntPtr.Zero, Current.WindowTitle, Current.WindowProcess);
                items.Add(new CaptureChoice(closed.Label, Window: closed));
                if (Current.CaptureMode == CaptureMode.Window) selected = items[^1];
            }
            WindowBox.ItemsSource = items;
            WindowBox.SelectedItem = selected;
        }
        else ShowArea(monitors);
        _loading = previous;
    }

    private MonitorInfo Chosen(List<MonitorInfo> monitors) => monitors.FirstOrDefault(m => m.DeviceName == Current.MonitorDevice) ?? monitors[0];

    private static string Number(MonitorInfo m) => m.DeviceName.Replace(@"\\.\DISPLAY", "");

    /// <summary>A regiao marcada e o monitor dela; sem area, o botao que a marca e o que acende na tela.</summary>
    private void ShowArea(List<MonitorInfo> monitors)
    {
        bool marked = Current.Region != null;
        RegionText.Text = Current.Region is { } r ? $"{r[2]} × {r[3]} px" : "Nenhuma área";
        RegionText.FontWeight = marked ? FontWeights.SemiBold : FontWeights.Normal;
        RegionText.SetResourceReference(TextBlock.ForegroundProperty, marked ? "Tinta" : "Apagado");
        RegionMonitor.Text = "Monitor " + Number(Chosen(monitors));
        RegionMonitor.Visibility = Shown(marked);
        RegionButton.Content = marked ? "Marcar de novo" : "Marcar a área";
        if (marked) RegionButton.ClearValue(StyleProperty);
        else RegionButton.SetResourceReference(StyleProperty, "MainButton");
    }

    private static string Named(MonitorInfo m, bool several) =>
        $"Monitor {Number(m)} · {m.Bounds.W} × {m.Bounds.H}{(several && m.Scale != 1 ? $" · {m.Scale * 100:F0}%" : "")}";

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private void SaveAndRestart()
    {
        _settings.Save();
        _session.Restart();
        Changed?.Invoke();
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
        // Lendo, trocar para uma regiao que nao existe pararia a traducao: a area e marcada antes. Desligado,
        // a pagina mostra que ela falta.
        if (mode == CaptureMode.Region && Current.Region == null && _session.IsOn)
        {
            Dispatcher.BeginInvoke(PickRegion);
            return;
        }
        LoadCapture(mode);
        if (mode == CaptureMode.Window)
        {
            // Sem janela lembrada, abre a lista; nada muda ate a pessoa escolher.
            if (WindowBox.SelectedItem is CaptureChoice choice) Use(choice);
            else
            {
                Changed?.Invoke();
                Dispatcher.BeginInvoke(() => WindowBox.IsDropDownOpen = true);
            }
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
        if (Current.CaptureMode == CaptureMode.Window) return;
        LoadCapture(Current.CaptureMode);
        Changed?.Invoke();
    }

    private void OnCaptureChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ((ComboBox)sender).SelectedItem is CaptureChoice choice) Use(choice);
    }

    private void Use(CaptureChoice choice)
    {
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

    internal void PickRegion()
    {
        var monitor = Chosen(Monitors());
        bool wasOn = _session.IsOn;
        _session.Hold();
        Picking = true;
        try
        {
            if (AskArea(monitor, Window.GetWindow(this)!) is { } region)
            {
                Current.CaptureMode = CaptureMode.Region;
                Current.MonitorDevice = monitor.DeviceName;
                Current.Region = new[] { region.X, region.Y, region.W, region.H };
                _settings.Save();
            }
            LoadCapture(Current.CaptureMode);
        }
        finally
        {
            Picking = false;
            if (wasOn) _session.Resume();
        }
        Changed?.Invoke();
    }

    private void OnHistory(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke(ShellPage.History);

    // ---- estado ----

    /// <summary>Conta o tempo lendo sem achar nada. Parar, por qualquer motivo, recomeca a conta; uma pausa so a interrompe.</summary>
    private void Watch(Snapshot s)
    {
        var reading = MainWindow.Reading.Of(_session, s);
        if (!reading.Captioning) _found = _waited = false;
        else if (s.Blocks > 0) (_found, _waited) = (true, false);
        bool waiting = reading.Captioning && reading.Mode != MainWindow.VisualMode.Paused && !_found && !_waited;
        if (waiting != _patience.IsEnabled) _patience.IsEnabled = waiting;
    }

    public void Update(Snapshot s)
    {
        _shown = s;
        Watch(s);
        var reading = MainWindow.Reading.Of(_session, s);
        var mode = reading.Mode;
        // Desligado, os textos falam do modo a vista: com a lista de janelas aberta ele ainda nao vale.
        var capture = mode == MainWindow.VisualMode.Off ? (CaptureMode)ModeBox.Selected : Current.CaptureMode;
        string what = capture switch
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
            Cut.Reveal(TitleText, 280);
        }

        // Preferencias que nao abriram ou nao foram gravadas: a pessoa precisa saber antes de ligar.
        string? file = mode == MainWindow.VisualMode.Off ? _settings.LoadError : null;
        bool problem = mode == MainWindow.VisualMode.Problem || file != null, hidden = _session.CaptionsHidden;
        Sentence.Text = (mode switch
        {
            MainWindow.VisualMode.Off when file != null => file,
            MainWindow.VisualMode.Off => capture switch
            {
                CaptureMode.Window => "Lê só a janela que você escolheu e mostra a tradução por cima.",
                CaptureMode.Region => "Lê só a área que você marcou e mostra a tradução por cima.",
                _ => "Lê o texto que aparece e mostra a tradução por cima, na mesma hora.",
            },
            MainWindow.VisualMode.Starting => "Carregando o reconhecimento de texto.",
            MainWindow.VisualMode.Paused => Pause(s.Message),
            MainWindow.VisualMode.Problem => reading.TranslatorDown ? Outage(s) : Failure(s.Message),
            _ when hidden => "Legendas escondidas. " + (CaptionKeysWork ? "Ctrl+Alt+H mostra de novo." : "O botão Legendas mostra de novo."),
            _ when _waited => "Nenhum texto achado ainda. Se o jogo está em tela cheia, use o modo janela sem bordas.",
            _ => "Cada texto que aparecer ganha uma legenda.",
        }).ReplaceLineEndings(" ");
        ProblemMark.Visibility = Shown(problem);
        Sentence.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Tinta" : "Apagado");
        Sentence.ToolTip = Sentence.Text;

        // Preparando e em pausa nada e lido: fica o padrao, com a luz andando enquanto prepara.
        bool reads = reading.Captioning && mode != MainWindow.VisualMode.Paused;
        Pattern.Walking = mode == MainWindow.VisualMode.Starting;
        Pattern.Visibility = Shown(!reads);
        Frame.SetResourceReference(Panel.BackgroundProperty, reads ? "Fundo" : "PadraoFundo");
        Map.Show(reads ? Area(s) : default, s.Regions, captions: !hidden);
        PreviewTitle.Text = reads ? "Onde há texto" : "Prévia";
        // Quantos dos textos lidos estao com a legenda na tela.
        int displayed = hidden ? 0 : s.Displayed;
        PreviewText.Text = mode switch
        {
            _ when reads => s.Blocks == 0 ? "Nenhum texto agora" : displayed >= s.Blocks ? $"{s.Blocks} na tela" : $"{displayed} de {s.Blocks} na tela",
            MainWindow.VisualMode.Starting => "A leitura já vai começar.",
            MainWindow.VisualMode.Paused => "Em pausa, nada é lido.",
            MainWindow.VisualMode.Off when capture == CaptureMode.Region && Current.Region == null => "Marque a área para começar.",
            _ => "Ligue para ver o que é lido.",
        };
        ShowLines();
    }

    /// <summary>Por que a leitura parou, para quem nao sabe o que e "foco". O nome da janela sensivel fica na dica do pe.</summary>
    private static string Pause(string message) => message.Contains("janela sensível")
        ? "Uma janela sensível está na frente. A tradução volta quando ela sair."
        : message.Replace("Pausado: ", "");

    /// <summary>O erro do tradutor e o que acontece agora: ele volta sozinho, menos se a chave nao serve.</summary>
    private static string Outage(Snapshot s) => (s.TranslatorError ?? s.Message) + (s.Translator == ServiceHealth.BadCredentials
        ? " Confira a chave em Ajustes > Tradução."
        : " O programa tenta de novo sozinho.");

    /// <summary>O erro do motor, sempre dizendo o que nao deu certo: alguns chegam so com a causa.</summary>
    internal static string Failure(string message)
    {
        if (message.StartsWith("Não foi possível") || message.StartsWith("Falha ")) return message;
        // So a primeira letra de uma palavra comum fica minuscula: "O Windows", mas nao "GPU".
        bool word = message.Length > 1 && !char.IsUpper(message[1]);
        return "Não foi possível iniciar: " + (word ? char.ToLower(message[0]) + message[1..] : message);
    }

    /// <summary>A dica da frase so abre quando ela nao coube.</summary>
    private void OnSentenceTip(object sender, ToolTipEventArgs e) => e.Handled = !IsLong(Sentence);

    /// <summary>A dica do campo traz o nome inteiro da janela, se ele nao coube.</summary>
    private void OnWindowTip(object sender, ToolTipEventArgs e) => e.Handled = WindowBox.SelectedItem is not CaptureChoice choice || !IsCut(WindowBox, choice.Label);

    private static bool IsCut(DependencyObject root, string label)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock text ? text.Text == label && Tips.IsCut(text) : IsCut(child, label)) return true;
        }
        return false;
    }

    /// <summary>O texto precisa de mais linhas do que o lugar dele tem.</summary>
    internal static bool IsLong(TextBlock text)
    {
        var whole = new FormattedText(text.Text, System.Globalization.CultureInfo.CurrentUICulture, text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(text).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(1, text.ActualWidth), LineHeight = text.LineHeight,
        };
        return whole.Height > ((FrameworkElement)text.Parent).ActualHeight + 1;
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
        if (latest.Count == 0) Lines.Children.Add(Line(Strong("Nada traduzido ainda"), Small("As traduções aparecem aqui.", wrap: true)));
        foreach (var entry in latest) Lines.Children.Add(Line(Small(entry.Original.ReplaceLineEndings(" "), entry.Language), Strong(entry.Translation.ReplaceLineEndings(" "))));
        // A fala nova entra com o corte.
        if (fresh && Lines.Children[0] is FrameworkElement first) first.Loaded += (_, _) => Cut.Reveal(first, 200, Motion.Sai);
    }

    /// <summary>Uma fala (o original em cima, numa linha so; a traducao embaixo, em ate duas) ou o aviso de lista vazia.</summary>
    private static Border Line(TextBlock above, TextBlock below)
    {
        var line = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8, 0, 8), Child = new StackPanel { Children = { above, below } } };
        line.SetResourceReference(Border.BorderBrushProperty, "Linha");
        return line;
    }

    private static TextBlock Small(string text, string? language = null, bool wrap = false)
    {
        var small = new TextBlock { Text = text, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
        small.SetResourceReference(StyleProperty, "Support");
        Letters.SetLanguage(small, language);
        return small;
    }

    private static TextBlock Strong(string text)
    {
        var strong = new TextBlock { Text = text, FontSize = 15.5, FontWeight = FontWeights.SemiBold, MaxHeight = 48, TextTrimming = TextTrimming.CharacterEllipsis };
        strong.SetResourceReference(StyleProperty, "CellText");
        return strong;
    }
}
