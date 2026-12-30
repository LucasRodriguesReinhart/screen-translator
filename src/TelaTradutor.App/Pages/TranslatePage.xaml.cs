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
/// e as ultimas traducoes.
/// </summary>
public partial class TranslatePage : UserControl, IShellPage
{
    internal sealed record CaptureChoice(string Label, MonitorInfo? Monitor = null, WindowInfo? Window = null)
    {
        /// <summary>A janela lembrada nao esta aberta agora.</summary>
        public bool Closed => Window is { Handle: 0 };
        public override string ToString() => Label + (Closed ? " (fechada)" : "");
    }

    /// <summary>Mais traducoes do que cabem na janela mais alta: aparecem as que couberem inteiras.</summary>
    private const int ShownLines = 20;

    /// <summary>De onde vem as listas; os testes trocam para nao depender das janelas e dos monitores de quem os roda.</summary>
    internal static Func<List<MonitorInfo>> Monitors = DesktopInfo.Monitors;
    internal static Func<List<WindowInfo>> Windows = DesktopInfo.Windows;
    /// <summary>A janela que o motor vai ler com esta escolha: a pagina nunca mostra como aberta uma que ele nao acha.</summary>
    internal static Func<string, string, WindowInfo?> FindWindow = DesktopInfo.Find;
    internal static Func<RectI, bool> Protected = DesktopInfo.Protected;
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

    /// <summary>As escolhas mudaram (o modo, a area, o idioma): a barra de baixo depende delas.</summary>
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

    /// <summary>As duas colunas dividem a largura; a dos controles nao passa de 420 px. Na janela estreita o titulo diminui.</summary>
    private void Fit(double width)
    {
        // Em pixels, e nao com asterisco e maximo: com o arredondamento o Grid passaria a sobra para as outras colunas.
        double room = Math.Max(0, width - 22), left = Math.Clamp(Math.Round(room * .5), Math.Min(room, 330), 420);
        LeftColumn.Width = new GridLength(left);
        RightColumn.Width = new GridLength(Math.Clamp(room - left, 0, 620));
        bool narrow = width < MainWindow.NarrowWidth - MainWindow.Side;
        if (narrow == _narrow) return;
        _narrow = narrow;
        TitleText.SetResourceReference(StyleProperty, narrow ? "Title34" : "Title40");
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
            CaptureMode.Window => "a janela",
            CaptureMode.Region => "a região",
            _ => "a tela",
        };
        // Com o tradutor fora do ar a leitura continua: o titulo tambem.
        string title = mode switch
        {
            MainWindow.VisualMode.Off => "Traduzir " + what,
            MainWindow.VisualMode.Starting => "Preparando",
            MainWindow.VisualMode.Paused => "Em pausa",
            _ when reading.Failed => "Algo deu errado",
            _ => "Traduzindo " + what,
        };
        if (TitleText.Text != title)
        {
            TitleText.Text = title;
            Motion.Enter(TitleText, dy: 10);
        }

        // Preferencias que nao abriram ou nao foram gravadas: a pessoa precisa saber antes de ligar.
        string? file = mode == MainWindow.VisualMode.Off ? _settings.LoadError : null;
        bool problem = mode == MainWindow.VisualMode.Problem || file != null, hidden = _session.CaptionsHidden;
        Sentence.Text = (mode switch
        {
            MainWindow.VisualMode.Off when file != null => file,
            MainWindow.VisualMode.Off => capture switch
            {
                CaptureMode.Window => "Lê só a janela que você escolheu e põe a tradução no lugar do texto.",
                CaptureMode.Region => "Lê só a área que você marcou e põe a tradução no lugar do texto.",
                _ => "Lê o que aparece na tela e põe a tradução no lugar do texto, na mesma hora.",
            },
            MainWindow.VisualMode.Starting => "Carregando o reconhecimento de texto.",
            MainWindow.VisualMode.Paused => Pause(s.Message),
            MainWindow.VisualMode.Problem => reading.TranslatorDown ? Outage(s) : Failure(s.Message),
            _ when hidden => "Legendas escondidas. " + (CaptionKeysWork ? "Ctrl+Alt+H mostra de novo." : "O botão Legendas mostra de novo."),
            _ when s.Blocks == 0 && (_waited || _found) && Closed(s) => "Este programa não deixa a tela dele ser lida. Se der, abra a mesma página no navegador.",
            _ when _waited => "Nenhum texto achado ainda. Confira se ele está à vista. Se é um jogo em tela cheia, use o modo janela sem bordas.",
            _ => "Cada texto que aparecer é trocado pela tradução.",
        }).ReplaceLineEndings(" ");
        ProblemMark.Visibility = Shown(problem);
        Sentence.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Tinta" : "Apagado");
        Sentence.ToolTip = Sentence.Text;

        // Preparando e em pausa nada e lido: fica o desenho da pagina, com as linhas ganhando cor enquanto prepara.
        bool reads = reading.Captioning && mode != MainWindow.VisualMode.Paused;
        Pattern.Walking = mode == MainWindow.VisualMode.Starting;
        Pattern.Visibility = Shown(!reads);
        Frame.SetResourceReference(Panel.BackgroundProperty, "PadraoFundo");
        Map.Show(reads ? Area(s) : default, s.Regions, captions: !hidden);
        // Quantos dos textos lidos estao com a legenda na tela.
        int displayed = hidden ? 0 : s.Displayed;
        PreviewText.Text = mode switch
        {
            _ when reads => s.Blocks == 0 ? "Nenhum texto agora" : displayed >= s.Blocks ? Texts(s.Blocks) : $"{displayed} de {Texts(s.Blocks)}",
            MainWindow.VisualMode.Starting => "A leitura já vai começar.",
            MainWindow.VisualMode.Paused => "Em pausa, nada é lido.",
            MainWindow.VisualMode.Off when capture == CaptureMode.Region && Current.Region == null => "Marque a área para começar.",
            _ => "Ligue para ver o que é lido.",
        };
        ShowLines();
    }

    private static string Texts(int count) => count == 1 ? "1 texto na tela" : count + " textos na tela";

    /// <summary>Por que a leitura parou, para quem nao sabe o que e "foco". O nome da janela sensivel fica na dica da barra de baixo.</summary>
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

    /// <summary>O programa que esta na area lida proibe a captura: por isso nenhum texto aparece.</summary>
    private bool Closed(Snapshot s)
    {
        var area = Area(s);
        var monitor = s.Monitor?.Bounds ?? default;
        return Protected(area with { X = area.X + monitor.X, Y = area.Y + monitor.Y });
    }

    /// <summary>As ultimas traducoes: o original apagado em cima, a traducao embaixo. So as que cabem inteiras aparecem.</summary>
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
        // A nova empurra as outras para baixo.
        if (fresh) for (int i = 0; i < Math.Min(6, Lines.Children.Count); i++) Motion.Enter((FrameworkElement)Lines.Children[i], dy: i == 0 ? -14 : -28);
    }

    /// <summary>Uma traducao (o original em cima, numa linha so; a traducao embaixo, em ate duas) ou o aviso de lista vazia.</summary>
    private static Border Line(TextBlock above, TextBlock below) =>
        new() { Padding = new Thickness(0, 9, 16, 10), Child = new StackPanel { Children = { above, below } } };

    private static TextBlock Small(string text, string? language = null, bool wrap = false)
    {
        var small = new TextBlock { Text = text, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
        small.SetResourceReference(StyleProperty, "Support");
        Letters.SetLanguage(small, language);
        return small;
    }

    private static TextBlock Strong(string text)
    {
        var strong = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, MaxHeight = 44, TextTrimming = TextTrimming.CharacterEllipsis };
        strong.SetResourceReference(StyleProperty, "CellText");
        return strong;
    }
}
