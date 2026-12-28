using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TelaTradutor.Core;
using TelaTradutor.Core.Context.Ai;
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
            // Se nem a leitura funciona, o erro que importa e o dela.
            bool translatorDown = on && s.State != EngineState.Error && s.Translator is ServiceHealth.Offline or ServiceHealth.RateLimited or ServiceHealth.BadCredentials;
            var mode = s.State == EngineState.Error ? VisualMode.Problem
                : !on ? VisualMode.Off
                : s.State == EngineState.Starting ? VisualMode.Starting
                : s.State == EngineState.Paused ? VisualMode.Paused
                : translatorDown ? VisualMode.Problem
                : s.State == EngineState.Processing ? VisualMode.Busy
                : VisualMode.On;
            return new Reading(mode, on, translatorDown);
        }

        /// <summary>O quadrado de estado: contorno = desligado ou preparando, cheio de Luz = ao vivo, meio cheio = em pausa, Coral = com problema.</summary>
        public MarkKind Mark => Mode switch
        {
            VisualMode.Off or VisualMode.Starting => MarkKind.Off,
            VisualMode.Paused => MarkKind.Attention,
            VisualMode.Problem => MarkKind.Problem,
            _ => MarkKind.Live,
        };

        /// <summary>O motor nao conseguiu ligar, ou parou de ler: o botao principal tenta de novo.</summary>
        public bool Failed => Mode == VisualMode.Problem && !TranslatorDown;

        /// <summary>Ligado e sem falha. Falhou, a sessao pode continuar aberta, mas para quem olha e como desligado: a luz e do botao.</summary>
        public bool Running => On && !Failed;
    }

    private sealed record Hotkey(int Id, uint Key, string Name, Action Run);

    /// <summary>O nome com a versao: aparece no fim de Ajustes, Aparencia, e no cabecalho do relatorio do diagnostico.</summary>
    internal const string Product = "TelaTradutor 8.0";
    /// <summary>Abaixo desta largura a janela e estreita: o detalhe do estado encurta e a pagina Traduzir se rearruma.</summary>
    internal const double NarrowWidth = 900;
    /// <summary>O painel de permissao deixa livre um triangulo no canto de cima a direita: 176 px no topo, com a inclinacao do N.</summary>
    private const double ConsentCorner = 176;

    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private readonly SettingsService _settings;
    private readonly SessionController _session;
    private readonly HistoryLog _history = new();
    private readonly Hotkey[] _hotkeys;
    private readonly List<string> _busyHotkeys = new();
    private readonly bool _quiet;
    private readonly Dictionary<ShellPage, IShellPage> _pages = new();
    private ShellPage _page;
    private CompactWindow? _compact;
    private TaskCompletionSource<bool>? _consent;
    private Snapshot _shown;
    private IntroLayer? _intro;
    private bool? _powerLit;
    private bool _sparked;
    private bool _closing, _closed;
    /// <summary>Como a janela estava antes de ir para a barra de tarefas: normal ou maximizada.</summary>
    private WindowState _standing;

    /// <summary>"called": o programa abriu de novo porque outra copia chamou enquanto ele fechava.</summary>
    public MainWindow(SettingsService settings, DiagnosticsService diagnostics, bool called) : this(settings, diagnostics, quiet: false, start: null)
    {
        if (IntroLayer.Length(Current, Motion.Enabled, called) is { } seconds) Cover(seconds);
    }

    /// <summary>
    /// Com quiet a janela nao registra os atalhos globais, nao carrega o reconhecimento ao abrir, nao
    /// toma o foco, nao faz a abertura nem mostra a barra compacta: e como os testes a criam, para nao mexer no computador
    /// de quem os roda. "start" troca o motor de verdade por um de mentira e "ai", a IA.
    /// </summary>
    internal MainWindow(SettingsService settings, DiagnosticsService diagnostics, bool quiet, EngineStart? start = null, IAiControl? ai = null)
    {
        InitializeComponent();
        _settings = settings;
        _quiet = quiet;
        Motion.Reduced = Current.ReduceMotion;
        ThemeManager.Apply(Current.Theme, Current.Accent);
        Dress();
        ThemeManager.Changed += Dress;
        // A dica e uma placa Noite nos dois temas: as teclas dentro dela usam os tons da placa.
        ThemeManager.Dress(CompactTip, plate: true);
        _session = new SessionController(Dispatcher, settings, diagnostics, start, ai);
        _session.Changed += Show;
        _shown = _session.Current;
        _hotkeys = new[]
        {
            new Hotkey(0x5454, 0x54, "Ctrl+Alt+T", TogglePower),
            new Hotkey(0x5455, 0x48, "Ctrl+Alt+H", ToggleCaptions),
            new Hotkey(0x5456, 0x4D, "Ctrl+Alt+M", ToggleCompact),
        };

        Navigate(ShellPage.Translate);
        Show(_session.Current);
        SourceInitialized += OnSourceInitializedWindow;
        StateChanged += (_, _) => OnStateChanged();
        Root.SizeChanged += (_, e) =>
        {
            // Na primeira medida ainda nao ha tamanho anterior: a janela pode ja abrir estreita.
            if (e.PreviousSize.Width > 0 && e.PreviousSize.Width < NarrowWidth == e.NewSize.Width < NarrowWidth) return;
            ConsentTitle.SetResourceReference(StyleProperty, e.NewSize.Width < NarrowWidth ? "Title34" : "Title40");
            Show(_shown);
        };
        Consent.SizeChanged += (_, _) => { if (Asking) CutConsent(); };
        // Depois que a janela aparece: carrega o reconhecimento enquanto o usuario olha, sem
        // disputar a placa de video com o primeiro desenho.
        if (!quiet) ContentRendered += async (_, _) =>
        {
            await Task.Delay(700);
            if (!_closing) _session.Preload();
        };
    }

    private AppSettings Current => _settings.Current;
    internal SessionController Session => _session;

    /// <summary>
    /// Poe a abertura por cima da janela. O movimento so comeca depois do primeiro desenho, com a janela
    /// ja montada embaixo: a parte pesada de abrir nao rouba quadros dele.
    /// </summary>
    internal IntroLayer Cover(double seconds)
    {
        var intro = _intro = new IntroLayer(this, Root, seconds);
        ContentRendered += Begin;
        intro.Finished += () =>
        {
            ContentRendered -= Begin;
            _intro = null;
            // Vai para o disco quando algo for salvo ou ao fechar: gravar agora travaria a janela que acabou de aparecer.
            // Quem nao chegou a ve-la (a janela nasceu minimizada) ainda tem direito a da primeira vez.
            if (intro.Played) Current.IntroSeen = true;
        };
        return intro;

        void Begin(object? sender, EventArgs e) => _intro?.Play();
    }

    /// <summary>
    /// Toda acao acaba com a abertura antes, venha do atalho global ou de um leitor de tela, que alcanca
    /// os botoes cobertos: ninguem age numa janela que nao ve.
    /// </summary>
    private void EndIntro() => _intro?.Finish();

    /// <summary>A haste, o pe e o painel de permissao usam os tons da moldura, que mudam com o tema.</summary>
    private void Dress()
    {
        ThemeManager.Dress(Stem);
        ThemeManager.Dress(Foot);
        ThemeManager.Dress(Consent);
    }

    // ---- paginas ----

    private void OnMenu(object sender, RoutedEventArgs e) => Navigate((ShellPage)Menu.Children.IndexOf((UIElement)sender));

    private void OnHealth(object sender, RoutedEventArgs e) => Navigate(ShellPage.Diagnostics);

    /// <summary>Troca a pagina do vazio (ela entra com o corte) e leva a barra acesa do menu ate o item.</summary>
    internal void Navigate(ShellPage page)
    {
        EndIntro();
        if (Host.Content != null && page == _page) return;
        // Sair da pagina com a pergunta aberta e responder "Agora nao".
        CloseConsent(false);
        Consent.Visibility = Visibility.Collapsed;
        int before = (int)_page;
        _page = page;
        ((RadioButton)Menu.Children[(int)page]).IsChecked = true;
        Motion.To(MenuLight, TranslateTransform.YProperty, (int)page * 45, 250, Motion.Vai, from: before * 45);
        var view = Page(page);
        Host.Content = view;
        Cut.Reveal(Host, 280);
        view.Enter();
        view.Update(_shown);
        ShowPower();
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
                created = translate;
                break;
            case ShellPage.History:
                created = new HistoryPage(_history, _session.Game, _session.RetranslateAsync);
                break;
            case ShellPage.Context:
                var context = new ContextPage(_settings, _session);
                context.NavigateRequested += to =>
                {
                    Navigate(to);
                    // A pagina so manda para Ajustes quando falta algo no servidor proprio.
                    if (_pages[_page] is SettingsPage asked) asked.ShowOwnServer();
                };
                context.LitChanged += ShowPower;
                created = context;
                break;
            case ShellPage.Settings:
                var settings = new SettingsPage(_settings, _session);
                settings.Saved += OnSettingsSaved;
                settings.PendingChanged += ShowPower;
                settings.ShowShortcuts(_busyHotkeys);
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
        // Sem a permissao (desmarcada, ou perdida ao trocar de servico) nada mais sai: a traducao para, e
        // com outro servico a pergunta aparece na hora.
        if (_session.Provider is { } used && !Current.OnlineConsent)
        {
            _session.TurnOff();
            if (used != Current.Provider) TogglePower();
        }
        else _session.Restart();
    }

    // ---- ligar e desligar ----

    private void OnPower(object sender, RoutedEventArgs e) => TogglePower();

    private async void TogglePower()
    {
        EndIntro();
        if (_closing || Asking) return;
        if (_session.IsOn)
        {
            // Com a sessao aberta e parada num erro o botao diz "Tentar de novo": desliga e liga.
            bool retry = Reading.Of(_session, _shown).Failed;
            _session.TurnOff();
            if (!retry) return;
        }
        if (!Current.OnlineConsent)
        {
            // A pergunta aparece na janela principal, que pode estar na barra compacta, minimizada ou atras do jogo.
            BringToFront();
            if (!await AskConsent()) return;
            Current.OnlineConsent = true;
            _settings.Save();
        }
        _session.TurnOn();
    }

    // ---- permissao de envio ----

    private bool Asking => _consent != null;

    /// <summary>Pergunta, por cima da pagina Traduzir, se os textos lidos podem ir para a internet.</summary>
    internal Task<bool> AskConsent()
    {
        Navigate(ShellPage.Translate);
        _consent = new TaskCompletionSource<bool>();
        ConsentService.Text = $"Os textos lidos na tela serão enviados pela internet ao serviço gratuito {ProviderName(Current.Provider)} para serem traduzidos.";
        // A pagina fica atras do painel: nem o mouse nem o teclado a alcancam.
        Host.IsEnabled = false;
        Consent.Visibility = Visibility.Visible;
        Consent.IsHitTestVisible = true;
        Consent.UpdateLayout();
        Motion.To(CutConsent(), TranslateTransform.XProperty, Consent.ActualWidth - ConsentCorner, 320, Motion.Vai, from: -Cut.Slope * Consent.ActualHeight);
        ConsentYes.Focus();
        ShowPower();
        return _consent.Task;
    }

    internal void CloseConsent(bool answer)
    {
        if (_consent is not { } pending) return;
        _consent = null;
        // O painel sai pela mesma diagonal. A resposta ja vale e a pagina ja esta em uso enquanto ele sai.
        Consent.IsHitTestVisible = false;
        Motion.To(CutConsent(), TranslateTransform.XProperty, -Cut.Slope * Consent.ActualHeight, 200, Motion.Sai, done: () =>
        {
            if (!Asking) Consent.Visibility = Visibility.Collapsed;
        });
        Host.IsEnabled = true;
        ShowPower();
        pending.TrySetResult(answer);
    }

    private void OnConsentYes(object sender, RoutedEventArgs e) => CloseConsent(true);
    private void OnConsentNo(object sender, RoutedEventArgs e) => CloseConsent(false);

    /// <summary>O recorte do painel: a diagonal do N, parada a 176 px do canto. Devolve o que a move: ela vem da esquerda e volta para la.</summary>
    private TranslateTransform CutConsent()
    {
        double width = Consent.ActualWidth, height = Consent.ActualHeight;
        var move = new TranslateTransform(width - ConsentCorner, 0);
        Consent.Clip = Cut.Edge(width, height, move);
        return move;
    }

    private static string ProviderName(ProviderKind kind) => kind switch
    {
        ProviderKind.DeepL => "DeepL API Free",
        _ => "Google Tradutor (com reserva MyMemory)",
    };

    // ---- estado ----

    internal void Show(Snapshot s)
    {
        _shown = s;
        var reading = Reading.Of(_session, s);
        bool hidden = _session.CaptionsHidden;
        // O detalhe e uma linha so e nunca aparece cortado: ele traz a causa em poucas palavras e, na janela
        // estreita, so o que cabe (o tempo, o atalho).
        bool narrow = Root.ActualWidth is > 0 and < NarrowWidth;
        var (word, detail) = reading.Mode switch
        {
            VisualMode.Off => ("Desligado", narrow ? "Ctrl+Alt+T" : "Ctrl+Alt+T liga e desliga"),
            VisualMode.Starting => ("Preparando", narrow ? "" : "Carregando os modelos de leitura"),
            VisualMode.Paused => ("Em pausa", narrow ? "" : Reason(s.Message)),
            VisualMode.Problem when reading.TranslatorDown => ("Tradutor fora do ar", narrow ? "" : Cause(s.Translator)),
            VisualMode.Problem => ("Algo deu errado", narrow ? "" : s.Message.StartsWith("Falha ao ler a tela") ? "Falha ao ler a tela" : "Não foi possível ligar"),
            _ when hidden => ("Ao vivo", narrow ? "Escondidas" : "Legendas escondidas · Ctrl+Alt+H mostra"),
            _ => ("Ao vivo", Pace(s, narrow)),
        };
        StateSquare.Kind = reading.Mark;
        StateWord.Text = word;
        StateDetail.Text = detail;
        // A mensagem inteira (o que o motor disse, o que o tradutor respondeu) fica na dica e na pagina Traduzir.
        string whole = reading.Mode switch
        {
            VisualMode.Starting or VisualMode.Paused => s.Message,
            VisualMode.Problem => reading.TranslatorDown ? s.TranslatorError ?? s.Message : s.Message,
            _ => detail,
        };
        whole = whole.ReplaceLineEndings(" ");
        StateBlock.ToolTip = whole.Length > 0 ? whole : null;

        ShowPower();
        // Com as legendas escondidas o botao fica marcado.
        Field.SetMarked(Captions, hidden);
        BrandIcon.SetGlyph(Captions, hidden ? "olho-cortado" : "olho");
        Captions.ToolTip = hidden ? "Mostrar as legendas (Ctrl+Alt+H)" : "Esconder as legendas para ver o original (Ctrl+Alt+H)";
        AutomationProperties.SetName(Captions, hidden ? "Mostrar as legendas" : "Esconder as legendas");

        // Saude das etapas, em quatro niveis: apagado (desligado), funcionando, atencao e com problema.
        bool off = !reading.Running;
        Health(CaptureRow, CaptureMark, off ? MarkKind.Off : s.CaptureFailures > 0 ? MarkKind.Attention : MarkKind.Working, "Captura: desligada", "Captura: com falhas");
        Health(ReadingRow, ReadingMark, off ? MarkKind.Off : s.Device.Length == 0 ? MarkKind.Attention : MarkKind.Working, "Leitura: desligada", "Leitura: preparando");
        Health(TranslatorRow, TranslatorMark, off ? MarkKind.Off : reading.TranslatorDown ? MarkKind.Problem : s.Translator == ServiceHealth.Unknown && s.Translated == 0 ? MarkKind.Attention : MarkKind.Working,
            "Tradutor: desligado", "Tradutor: ainda sem resposta");
        AutomationProperties.SetName(HealthBlock, $"Abrir o diagnóstico. {CaptureRow.ToolTip}. {ReadingRow.ToolTip}. {TranslatorRow.ToolTip}.");

        // A linha acesa corre uma vez a cada vez que se liga, junto com a luz que sai do botao; voltar de uma
        // pausa ou de um erro nao a repete.
        if (reading.Mode == VisualMode.Off) _sparked = false;
        else if (!_sparked && reading.Running)
        {
            _sparked = true;
            RunSpark();
        }

        _history.Add(s, _session.Game.Current?.Key);
        // Na barra compacta ou minimizada ninguem ve a pagina: ela so se atualiza ao voltar.
        if (_compact == null && WindowState != WindowState.Minimized) _pages[_page].Update(s);
        _compact?.Update(reading, word, whole, hidden);
    }

    /// <summary>Uma linha da saude: o quadrado e, na dica, o estado por extenso (nunca so a cor).</summary>
    private static void Health(FrameworkElement row, StateMark mark, MarkKind kind, string stopped, string attention)
    {
        mark.Kind = kind;
        row.ToolTip = kind switch
        {
            MarkKind.Off => stopped,
            MarkKind.Attention => attention,
            MarkKind.Working => stopped.Split(':')[0] + ": funcionando",
            _ => stopped.Split(':')[0] + ": fora do ar",
        };
    }

    /// <summary>
    /// O motivo da pausa em poucas palavras: da mensagem do motor entra a primeira frase, sem o "Pausado"
    /// (a palavra do estado ja diz), sem o parentese (o nome do programa ou a palavra achada) e sem o ponto.
    /// </summary>
    internal static string Reason(string message)
    {
        string line = message.ReplaceLineEndings(" ").Replace("Pausado: ", "").Replace("A janela escolhida está", "Janela").Replace(" escolhida", "").Replace(" selecionada", "");
        int end = line.IndexOfAny(new[] { '.', '(' });
        line = (end < 0 ? line : line[..end]).Trim();
        return line.Length == 0 ? line : char.ToUpper(line[0], Portuguese) + line[1..];
    }

    /// <summary>Do erro do tradutor, so a causa.</summary>
    private static string Cause(ServiceHealth health) => health switch
    {
        ServiceHealth.RateLimited => "Limite de uso atingido",
        ServiceHealth.BadCredentials => "Chave de API recusada",
        _ => "Sem conexão",
    };

    /// <summary>
    /// O botao de ligar. Desligado, e a unica coisa acesa da vista; ligado, a luz passa para o que esta
    /// sendo lido. Tambem perde a luz enquanto outro botao aceso esta a vista: "Salvar", nos Ajustes
    /// com mudanca por salvar, o que resolve a IA em Nomes e contexto, e "Permitir e ligar", na pergunta (ai ele e a barra compacta esperam).
    /// </summary>
    private void ShowPower()
    {
        var reading = Reading.Of(_session, _shown);
        Power.IsEnabled = CompactButton.IsEnabled = !Asking;
        string power = reading.Failed ? "Tentar de novo" : !reading.On ? "Ligar" : reading.Mode == VisualMode.Starting ? "Cancelar" : "Desligar";
        bool changed = Power.Content as string != power;
        if (changed) Cut.Keep(Power, PowerBefore);
        bool lit = !reading.Running && !(_pages.GetValueOrDefault(_page) is SettingsPage { Savable: true } or ContextPage { Lit: true });
        if (lit != _powerLit)
        {
            _powerLit = lit;
            if (lit) Power.SetResourceReference(StyleProperty, "MainButton");
            else Power.ClearValue(StyleProperty);
        }
        if (!changed) return;
        Power.Content = power;
        BrandIcon.SetGlyph(Power, power switch { "Cancelar" => null, "Desligar" => "pausar", _ => "jogar" });
        // A luz sai do botao, ou volta a ele, pelo corte. Desligar e mais curto que ligar.
        Cut.Reveal(Power, power == "Ligar" ? 200 : 300, before: PowerBefore);
    }

    /// <summary>O ritmo ao vivo: quanto leva da mudanca na tela ate a legenda, e de que idioma para qual.</summary>
    private string Pace(Snapshot s, bool narrow)
    {
        var pace = _session.Diagnostics.Stats(Stage.Total);
        if (narrow) return pace != null ? $"{pace.P50:F0} ms" : "";
        string source = Current.SourceLanguage;
        if (source == "auto")
            source = s.Regions.Where(r => r.Language != null).GroupBy(r => r.Language!).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "";
        string? from = LangOption.Sources.FirstOrDefault(l => l.Code != "auto" && Base(l.Code) == Base(source))?.Short;
        string to = (LangOption.Targets.FirstOrDefault(l => l.Code == Current.TargetLanguage) ?? LangOption.Targets[0]).Short;
        string languages = ((from != null ? from + " " : "") + "para " + to).ToLower(Portuguese);
        return pace != null ? $"{pace.P50:F0} ms · {languages}" : languages;
    }

    private static string Base(string language) => language.Split('-')[0];

    private void RunSpark()
    {
        if (!Motion.Enabled || Foot.ActualWidth <= 0) return;
        Spark.Visibility = Visibility.Visible;
        Motion.To(SparkShift, TranslateTransform.XProperty, Foot.ActualWidth, 450, Motion.Vai, from: -Spark.Width,
            done: () => Spark.Visibility = Visibility.Collapsed);
    }

    private void OnCaptions(object sender, RoutedEventArgs e) => ToggleCaptions();

    private void ToggleCaptions()
    {
        EndIntro();
        _session.CaptionsHidden = !_session.CaptionsHidden;
        Show(_session.Current);
    }

    // ---- barra compacta e janela ----

    private void OnCompact(object sender, RoutedEventArgs e) => ToggleCompact();

    private void ToggleCompact()
    {
        EndIntro();
        if (_closing || Asking) return;
        if (_compact is { } open)
        {
            CloseCompact(open);
            Show();
            Restore();
            if (!_quiet) Activate();
            Show(_session.Current);
            return;
        }
        var compact = _compact = new CompactWindow(Current.CompactPosition);
        // Fechada pela barra de tarefas: a janela principal esta oculta, entao encerra o programa.
        compact.Closed += (_, _) => { if (_compact == compact) Close(); };
        compact.PowerClicked += TogglePower;
        compact.CaptionsClicked += ToggleCaptions;
        compact.ExpandClicked += ToggleCompact;
        if (!_quiet) compact.Show();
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
        Restore();
        if (_quiet) return;
        Activate();
        // O Windows pode negar o foco a quem esta em segundo plano; a janela sobe mesmo assim.
        Topmost = true;
        Topmost = false;
    }

    private void OnStateChanged()
    {
        // Maximizada, a janela sem moldura passa alguns pixels da borda do monitor.
        Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
        bool minimized = WindowState == WindowState.Minimized;
        if (!minimized) _standing = WindowState;
        // Para o WPF a janela minimizada continua visivel: esconder a pagina para os relogios e a luz que anda.
        var visibility = minimized ? Visibility.Hidden : Visibility.Visible;
        if (Host.Visibility == visibility) return;
        Host.Visibility = visibility;
        if (!minimized) _pages[_page].Update(_shown);
    }

    /// <summary>Tira a janela da barra de tarefas, do tamanho que ela estava.</summary>
    internal void Restore()
    {
        if (WindowState == WindowState.Minimized) WindowState = _standing;
    }

    /// <summary>A barra compacta aberta, se houver.</summary>
    internal CompactWindow? Compact => _compact;

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // ---- atalhos e encerramento ----

    private void OnSourceInitializedWindow(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(Hook);
        // No Windows 11 as janelas nascem de canto redondo; a marca e de canto vivo (o 10 ignora o pedido).
        int square = 1;
        Win32.DwmSetWindowAttribute(handle, 33, ref square, sizeof(int));
        if (_quiet) return;
        // Ctrl+Alt+tecla, sem repeticao automatica. O que outro programa ja usa aparece marcado nos Ajustes.
        foreach (var hotkey in _hotkeys)
        {
            if (Win32.RegisterHotKey(handle, hotkey.Id, 0x0001 | 0x0002 | 0x4000, hotkey.Key)) continue;
            _busyHotkeys.Add(hotkey.Name);
            _session.Diagnostics.Log($"O atalho {hotkey.Name} já está em uso por outro programa.");
        }
        if (_pages.GetValueOrDefault(ShellPage.Settings) is SettingsPage settings) settings.ShowShortcuts(_busyHotkeys);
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
