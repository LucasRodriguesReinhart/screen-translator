using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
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
/// A janela: a barra lateral (nome, menu e saude das etapas), a barra de baixo (estado e ligar) e, entre
/// elas, a pagina atual. Cuida so do que e da janela inteira: sessao, atalhos globais, navegacao, barra
/// compacta e encerramento.
/// </summary>
public partial class MainWindow : Window
{
    internal enum VisualMode { Off, Starting, On, Busy, Paused, Problem }

    /// <summary>O estado da sessao para quem olha: a mesma leitura vale para a barra de baixo, a pagina Traduzir e a barra compacta.</summary>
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

        /// <summary>O ponto de estado: contorno = desligado ou preparando, laranja = ao vivo, meio cheio = em pausa, vermelho = com problema.</summary>
        public MarkKind Mark => Mode switch
        {
            VisualMode.Off or VisualMode.Starting => MarkKind.Off,
            VisualMode.Paused => MarkKind.Attention,
            VisualMode.Problem => MarkKind.Problem,
            _ => MarkKind.Live,
        };

        /// <summary>O motor nao conseguiu ligar, ou parou de ler: o botao principal tenta de novo.</summary>
        public bool Failed => Mode == VisualMode.Problem && !TranslatorDown;

        /// <summary>Ha legendas para esconder ou mostrar: nem desligado, nem preparando, nem com falha.</summary>
        public bool Captioning => Running && Mode != VisualMode.Starting;

        /// <summary>Ligado e sem falha. Falhou, a sessao pode continuar aberta, mas para quem olha e como desligado: a luz e do botao.</summary>
        public bool Running => On && !Failed;
    }

    private sealed record Hotkey(int Id, uint Key, string Name, Action Run);

    /// <summary>O nome com a versao: aparece no fim de Ajustes, Aparencia, e no cabecalho do relatorio do diagnostico.</summary>
    internal static readonly string Product = "TelaTradutor " + typeof(MainWindow).Assembly.GetName().Version!.ToString(2);
    /// <summary>Abaixo desta largura a janela e estreita: o detalhe do estado encurta e a pagina Traduzir se rearruma.</summary>
    internal const double NarrowWidth = 900;
    /// <summary>A barra lateral com a folga dos lados: o que sobra da largura e da pagina.</summary>
    internal const double Side = 232;
    /// <summary>De um item do menu ao seguinte.</summary>
    private const double MenuStep = 46;

    internal const string PowerKeys = "Ctrl+Alt+T", CaptionKeys = "Ctrl+Alt+H", CompactKeys = "Ctrl+Alt+M";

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
    private bool _closing, _closed;
    /// <summary>O Windows desenha o contorno e os cantos redondos da janela.</summary>
    private bool _framed;
    /// <summary>A pergunta da permissao fechou porque a pessoa foi para outra pagina.</summary>
    private bool _walkedAway;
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
        _session = new SessionController(Dispatcher, settings, diagnostics, start, ai);
        _session.Changed += Show;
        _shown = _session.Current;
        _hotkeys = new[]
        {
            new Hotkey(0x5454, 0x54, PowerKeys, TogglePower),
            new Hotkey(0x5455, 0x48, CaptionKeys, ToggleCaptions),
            new Hotkey(0x5456, 0x4D, CompactKeys, ToggleCompact),
        };

        Terms.Opened += () => Reach(false);
        Terms.Closed += () => Reach(true);
        Navigate(ShellPage.Translate);
        Show(_session.Current);
        if (!quiet) AskTerms();
        SourceInitialized += OnSourceInitializedWindow;
        StateChanged += (_, _) => OnStateChanged();
        Root.SizeChanged += (_, e) =>
        {
            // Na primeira medida ainda nao ha tamanho anterior: a janela pode ja abrir estreita.
            if (e.PreviousSize.Width > 0 && e.PreviousSize.Width < NarrowWidth == e.NewSize.Width < NarrowWidth) return;
            Show(_shown);
        };
        // Depois que a janela aparece: carrega o reconhecimento enquanto o usuario olha, sem
        // disputar a placa de video com o primeiro desenho.
        if (!quiet) ContentRendered += async (_, _) =>
        {
            await Settled();
            if (_closing) return;
            _session.Preload();
            // Desligada por muito tempo, a traducao fecha os modelos: a pessoa voltou, e eles voltam antes de ela ligar.
            Activated += (_, _) => _session.Preload();
        };
    }

    /// <summary>A janela apareceu e a abertura, se houver, acabou ou foi pulada: carregar no meio dela travaria o movimento.</summary>
    internal async Task Settled()
    {
        await Task.Delay(700);
        if (_intro is not { } intro) return;
        var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        intro.Finished += over.SetResult;
        await over.Task;
    }

    private AppSettings Current => _settings.Current;
    internal SessionController Session => _session;
    /// <summary>Tradutor, leitor de imagens e voz de mentira para o Leitor, nos testes.</summary>
    internal ReaderTools? ReaderParts { get; set; }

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

    // ---- paginas ----

    private void OnMenu(object sender, RoutedEventArgs e) => Navigate((ShellPage)Menu.Children.IndexOf((UIElement)sender));

    private void OnHealth(object sender, RoutedEventArgs e) => Navigate(ShellPage.Diagnostics);

    /// <summary>Troca a pagina, que entra do lado para onde o menu andou, e leva a capsula do menu ate o item.</summary>
    internal void Navigate(ShellPage page)
    {
        EndIntro();
        if (Host.Content != null && page == _page) return;
        // Sair da pagina com a pergunta aberta e responder "Agora nao", e nada liga.
        _walkedAway = _consent != null;
        CloseConsent(false);
        Consent.Visibility = Visibility.Collapsed;
        int before = (int)_page;
        _page = page;
        ((RadioButton)Menu.Children[(int)page]).IsChecked = true;
        bool first = Host.Content == null;
        if (first) Motion.Set(MenuLight, TranslateTransform.YProperty, (int)page * MenuStep);
        else Motion.To(MenuLight, TranslateTransform.YProperty, (int)page * MenuStep, 420, Motion.Mola, from: before * MenuStep);
        var view = Page(page);
        Host.Content = view;
        if (!first) Motion.Enter(Host, dy: (int)page > before ? 18 : -18);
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
                translate.Changed += () => Show(_session.Current);
                created = translate;
                break;
            case ShellPage.Reader:
                created = new ReaderPage(_settings, ReaderParts ?? ReaderTools.Of(_session));
                break;
            case ShellPage.History:
                created = new HistoryPage(_history, _session.Game, _session.RetranslateAsync) { Reserve = () => ReserveName(Current), Learned = Learn };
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
                settings.PendingChanged += () =>
                {
                    ShowPower();
                    ShowPending(settings.Dirty);
                };
                settings.ReadRequested += Terms.Read;
                settings.Notebook = () => Notebook;
                settings.ShowShortcuts(_busyHotkeys);
                created = settings;
                break;
            default:
                created = new DiagnosticsPage(_session.Diagnostics);
                break;
        }
        return _pages[page] = created;
    }

    /// <summary>O item Ajustes do menu fica marcado enquanto ha mudanca por salvar, em qualquer pagina.</summary>
    private void ShowPending(bool pending)
    {
        var entry = (RadioButton)Menu.Children[(int)ShellPage.Settings];
        Field.SetPending(entry, pending);
        entry.ToolTip = pending ? "Há mudanças por salvar" : null;
    }

    private TranslatePage Translate => (TranslatePage)Page(ShellPage.Translate);

    private void OnSettingsSaved()
    {
        Translate.Reload();
        Show(_session.Current);
        // Sem a permissao (desmarcada, ou perdida ao trocar de servico) nada mais sai: a traducao para, e
        // com outro servico a pergunta aparece na hora.
        if (_session.Provider is { } used && Current.NeedsConsent)
        {
            _session.TurnOff();
            if (used != Current.Provider || Current.OnlineRefine) TogglePower();
        }
        else _session.Restart();
    }

    // ---- ligar e desligar ----

    private void OnPower(object sender, RoutedEventArgs e) => TogglePower();

    private async void TogglePower()
    {
        EndIntro();
        if (_closing || Asking) return;
        if (!_session.IsOn && AreaMissing)
        {
            // Quem marca a area e a pagina: da barra compacta, da barra de tarefas ou de tras do jogo, a janela volta com o botao aceso.
            BringToFront();
            Navigate(ShellPage.Translate);
            return;
        }
        if (_session.IsOn)
        {
            // Com a sessao aberta e parada num erro o botao diz "Tentar de novo": desliga e liga, com a IA de pe.
            bool retry = Reading.Of(_session, _shown).Failed;
            if (retry && !Current.NeedsConsent)
            {
                _session.Restart();
                return;
            }
            _session.TurnOff();
            if (!retry) return;
        }
        // Traduzindo neste computador nada sai dele, e nao ha o que perguntar.
        if (Current.NeedsConsent)
        {
            // A pergunta aparece na janela principal, que pode estar na barra compacta, minimizada ou atras do jogo.
            BringToFront();
            if (await AskConsent()) Current.OnlineConsent = true;
            // Sem a segunda opiniao do Google a traducao deste computador funciona do mesmo jeito.
            else if (Current.Provider == ProviderKind.Local && !_closing && !_walkedAway) Current.OnlineRefine = false;
            else return;
            _settings.Save();
        }
        _session.TurnOn();
    }

    // ---- termos e caderno de treino ----

    /// <summary>Na primeira abertura, e quando os textos mudam: o programa so anda depois de a pessoa concordar.</summary>
    internal void AskTerms()
    {
        if (Current.AgreedTerms >= Legal.Version) return;
        Terms.Ask(again: Current.AgreedTerms > 0, Current.Training, (agreed, training) =>
        {
            if (!agreed)
            {
                Close();
                return;
            }
            (Current.AgreedTerms, Current.Training) = (Legal.Version, training);
            _settings.Save();
        });
    }

    /// <summary>Com uma folha aberta, nem o mouse nem o teclado alcancam o resto da janela.</summary>
    private void Reach(bool on)
    {
        Host.IsEnabled = Stem.IsEnabled = on;
        ShowPower();
    }

    private TrainingNotebook? _notebook;
    /// <summary>So nasce quando alguem precisa dele: sem a permissao, nem a pasta e tocada.</summary>
    internal TrainingNotebook Notebook { get => _notebook ??= new(); set => _notebook = value; }
    private IReadOnlyList<RegionReport>? _noted;

    /// <summary>
    /// A traducao na tela foi feita por este computador. As do Google, do DeepL e de outras IAs nao entram no caderno: os termos
    /// desses servicos nao deixam treinar outro tradutor com elas.
    /// </summary>
    private bool OwnTranslation => Current is { Provider: ProviderKind.Local, ContextAi: ContextAiMode.Off } && !(Current.OnlineRefine && Current.OnlineConsent);

    /// <summary>Com a permissao, anota o que acabou de ser traduzido.</summary>
    private void NoteDown(Snapshot s)
    {
        if (!Current.Training || !OwnTranslation || s.Regions.Count == 0 || ReferenceEquals(s.Regions, _noted)) return;
        _noted = s.Regions;
        string from = Current.SourceLanguage == "auto" ? "" : Current.SourceLanguage;
        Notebook.Note(s.Regions.Where(r => r.Translation is { Length: > 0 }).Select(r => new Lesson(r.Original, r.Translation!, null, r.Language ?? from, s.Target)));
    }

    /// <summary>A pessoa corrigiu uma traducao ("right"), ou desfez a correcao (null). Com a permissao, o caderno acompanha.</summary>
    private void Learn(HistoryEntry entry, string? right)
    {
        if (!Current.Training) return;
        if (right == null) Notebook.Uncorrect(entry.Original, entry.Target);
        else Notebook.Correct(new Lesson(entry.Original, OwnTranslation ? entry.Before ?? entry.Translation : "", right, entry.Language ?? "", entry.Target));
    }

    // ---- permissao de envio ----

    private bool Asking => _consent != null || Terms.IsOpen;

    /// <summary>Pergunta, por cima da pagina Traduzir, se os textos lidos podem ir para a internet.</summary>
    internal Task<bool> AskConsent()
    {
        Navigate(ShellPage.Translate);
        _walkedAway = false;
        _consent = new TaskCompletionSource<bool>();
        ConsentService.Text = (Current.Provider == ProviderKind.Local
                ? "A tradução aparece na hora, feita neste computador. Para melhorá-la, os textos lidos na tela serão enviados pela internet ao Google Tradutor."
                : $"Os textos lidos na tela serão enviados pela internet ao serviço gratuito {ProviderName(Current.Provider)} para serem traduzidos.")
            + (Current.ContextAi == ContextAiMode.Custom ? " Vão também para o servidor próprio de IA que você indicou." : "");
        // O resto fica atras da folha: nem o mouse nem o teclado o alcancam.
        Host.IsEnabled = Stem.IsEnabled = false;
        Consent.Visibility = Visibility.Visible;
        Consent.IsHitTestVisible = true;
        Consent.UpdateLayout();
        Motion.To(Veil, OpacityProperty, 1, 260, Motion.Sai, from: 0);
        Motion.To(SheetShift, TranslateTransform.YProperty, 0, 520, Motion.Mola, from: Sheet.ActualHeight + 48);
        ConsentYes.Focus();
        ShowPower();
        return _consent.Task;
    }

    internal void CloseConsent(bool answer)
    {
        if (_consent is not { } pending) return;
        _consent = null;
        // A folha desce por onde subiu. A resposta ja vale e a pagina ja esta em uso enquanto ela sai.
        Consent.IsHitTestVisible = false;
        Motion.To(Veil, OpacityProperty, 0, 220, Motion.Sai);
        Motion.To(SheetShift, TranslateTransform.YProperty, Sheet.ActualHeight + 48, 260, Motion.Sai, done: () =>
        {
            if (_consent == null) Consent.Visibility = Visibility.Collapsed;
        });
        Host.IsEnabled = Stem.IsEnabled = true;
        ShowPower();
        pending.TrySetResult(answer);
    }

    private void OnConsentYes(object sender, RoutedEventArgs e) => CloseConsent(true);
    private void OnConsentNo(object sender, RoutedEventArgs e) => CloseConsent(false);

    /// <summary>Todos os que podem receber os textos: a permissao vale para o servico e para a reserva dele (ProviderFactory).</summary>
    internal static string ProviderName(ProviderKind kind) =>
        $"{(kind == ProviderKind.DeepL ? "DeepL API Free" : "Google Tradutor")} (se ele falhar, {ReserveName(kind)})";

    private static string ReserveName(ProviderKind kind) => kind == ProviderKind.DeepL ? "Google Tradutor" : "MyMemory";

    /// <summary>Quem mais recebe o texto em "Traduzir de novo"; null = ninguem: o tradutor deste computador daria a mesma resposta.</summary>
    private static string? ReserveName(AppSettings s) => s.Provider != ProviderKind.Local ? ReserveName(s.Provider) : s.OnlineConsent ? "Google Tradutor" : null;

    // ---- estado ----

    /// <summary>No modo Regiao sem area marcada nao ha o que ler: o Ligar espera.</summary>
    private bool AreaMissing => Current.CaptureMode == CaptureMode.Region && Current.Region == null;

    private bool Works(string hotkey) => !_busyHotkeys.Contains(hotkey);

    internal void Show(Snapshot s)
    {
        _shown = s;
        var reading = Reading.Of(_session, s);
        bool hidden = _session.CaptionsHidden && reading.Captioning;
        // O detalhe e uma linha so: traz a causa em poucas palavras e, na janela estreita, so o que cabe (o
        // atalho). Nunca cita um atalho que outro programa tomou.
        bool narrow = Root.ActualWidth is > 0 and < NarrowWidth;
        var (word, detail, brief) = reading.Mode switch
        {
            VisualMode.Off when AreaMissing => ("Desligado", "Falta marcar a área", ""),
            VisualMode.Off when !Works(PowerKeys) => ("Desligado", "Use o botão Ligar", ""),
            VisualMode.Off => ("Desligado", PowerKeys + " liga e desliga", PowerKeys),
            VisualMode.Starting => ("Preparando", "Carregando o reconhecimento", ""),
            VisualMode.Paused => ("Em pausa", Reason(s.Message), ""),
            VisualMode.Problem when reading.TranslatorDown => ("Tradutor fora do ar", Cause(s.Translator, s.TranslatorError), ""),
            VisualMode.Problem => ("Algo deu errado", Failure(s.Message), ""),
            _ when s.Downloading is { } coming => ("Baixando " + LangOption.NameOf(coming.Pack.Foreign).ToLower(Portuguese), $"{coming.Share:P0} · só na primeira vez", $"{coming.Share:P0}"),
            _ when hidden => ("Ao vivo", "Legendas escondidas" + (Works(CaptionKeys) ? $" · {CaptionKeys} mostra" : ""), "Escondidas"),
            _ => ("Ao vivo", Languages(s), ""),
        };
        StateSquare.Kind = reading.Mark;
        StateWord.Text = word;
        StateDetail.Text = narrow ? brief : detail;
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
        // Com as legendas escondidas o botao fica marcado; sem legendas na tela ele nao tem o que fazer.
        Captions.IsEnabled = reading.Captioning;
        Field.SetMarked(Captions, hidden);
        BrandIcon.SetGlyph(Captions, hidden ? "olho-cortado" : "olho");
        CaptionsTip.Text = hidden ? "Mostrar as legendas" : "Esconder as legendas";
        AutomationProperties.SetName(Captions, CaptionsTip.Text);
        CaptionsTip.Works = Works(CaptionKeys);
        PowerTip.Works = Works(PowerKeys);
        CompactTip.Works = Works(CompactKeys);

        // Saude das etapas, em quatro niveis: apagado (desligado), funcionando, atencao e com problema.
        bool off = !reading.Running;
        Health(CaptureRow, CaptureMark, CaptureText, off ? MarkKind.Off : s.CaptureUnstable ? MarkKind.Attention : MarkKind.Working, "Captura: desligada", "Captura: com falhas");
        Health(ReadingRow, ReadingMark, ReadingText, off ? MarkKind.Off : s.Device.Length == 0 || s.ReadingOnCpu ? MarkKind.Attention : MarkKind.Working, "Leitura: desligada",
            s.ReadingOnCpu ? "Leitura: mais lenta, no processador" : "Leitura: preparando");
        Health(TranslatorRow, TranslatorMark, TranslatorText, off ? MarkKind.Off : reading.TranslatorDown ? MarkKind.Problem : s.Translator == ServiceHealth.Unknown && s.Translated == 0 ? MarkKind.Attention : MarkKind.Working,
            "Tradutor: desligado", "Tradutor: esperando");
        AutomationProperties.SetName(HealthBlock, $"Abrir o diagnóstico. {CaptureRow.ToolTip}. {ReadingRow.ToolTip}. {TranslatorRow.ToolTip}.");

        _history.Add(s, _session.Game.Current?.Key);
        NoteDown(s);
        // Na barra compacta ou minimizada ninguem ve a pagina: ela so se atualiza ao voltar.
        if (_compact == null && WindowState != WindowState.Minimized) _pages[_page].Update(s);
        _compact?.Update(reading, word, whole, hidden);
    }

    /// <summary>Uma linha da saude: o ponto, na dica o estado por extenso (nunca so a cor) e, fora do normal, ele tambem depois do nome, ate a virgula.</summary>
    private static void Health(FrameworkElement row, StateMark mark, TextBlock text, MarkKind kind, string stopped, string attention)
    {
        string name = stopped.Split(':')[0];
        string tip = kind switch
        {
            MarkKind.Off => stopped,
            MarkKind.Attention => attention,
            MarkKind.Working => name + ": funcionando",
            _ => name + ": fora do ar",
        };
        mark.Kind = kind;
        row.ToolTip = tip;
        text.Text = kind is MarkKind.Off or MarkKind.Working ? name : tip.Split(',')[0].Replace(": ", " · ");
    }

    /// <summary>
    /// O motivo da pausa em poucas palavras: da mensagem do motor entra a primeira frase, sem o "Pausado"
    /// (a palavra do estado ja diz), sem o parentese (o nome do programa ou a palavra achada) e sem o ponto.
    /// </summary>
    internal static string Reason(string message)
    {
        if (message.Contains("janela sensível")) return "Uma janela sensível está na frente";
        string line = message.ReplaceLineEndings(" ").Replace("Pausado: ", "").Replace("A janela escolhida está", "Janela").Replace(" escolhida", "").Replace(" selecionada", "");
        int end = line.IndexOfAny(new[] { '.', '(' });
        return Capital((end < 0 ? line : line[..end]).Trim());
    }

    /// <summary>De um erro do motor, a primeira frase, sem o ponto e sem o "Nao foi possivel iniciar" (a palavra do estado ja diz; e a frase inteira nao cabe).</summary>
    internal static string Failure(string message)
    {
        string line = message.ReplaceLineEndings(" ").Replace("Não foi possível iniciar: ", "").Replace("Não foi possível iniciar o reconhecimento de texto", "O reconhecimento não iniciou");
        int end = line.IndexOf(". ", StringComparison.Ordinal);
        return Capital((end < 0 ? line : line[..end]).Trim().TrimEnd('.'));
    }

    private static string Capital(string line) => line.Length == 0 ? line : char.ToUpper(line[0], Portuguese) + line[1..];

    /// <summary>Do erro do tradutor, so a causa.</summary>
    private static string Cause(ServiceHealth health, string? error) => health switch
    {
        // O servico sem chave que barra o pedido descansa como num limite, mas a causa e outra.
        ServiceHealth.RateLimited => error?.Contains("recusou o pedido") == true ? "O serviço recusou" : "Limite de uso atingido",
        ServiceHealth.BadCredentials => "Chave de API recusada",
        _ when error?.Contains("baixar o idioma") == true => "O idioma não foi baixado",
        _ when error?.Contains("guardar o idioma") == true => "O disco está cheio",
        _ when error?.Contains("neste computador não abriu") == true => "O idioma não abriu",
        _ when error?.Contains("sem conexão") == true => "Sem conexão",
        _ when error?.Contains("demorou demais") == true => "Demorou para responder",
        // Resposta estranha, erro do servidor: culpar a internet mandaria a pessoa conferir o que esta bom.
        _ => "O serviço falhou",
    };

    /// <summary>
    /// O botao de ligar. Desligado, e a unica coisa acesa da vista; ligado, a cor passa para o que esta
    /// sendo lido. Tambem perde a cor enquanto a pagina tem outra coisa acesa ("Salvar", nos Ajustes com
    /// mudanca por salvar, ou o que resolve a IA, em Nomes e contexto) e espera, com a barra compacta,
    /// enquanto a pergunta esta aberta.
    /// </summary>
    private void ShowPower()
    {
        var reading = Reading.Of(_session, _shown);
        CompactButton.IsEnabled = !Asking;
        // Na janela pequena a folha dos termos chega embaixo dele.
        CompactButton.Visibility = Terms.IsOpen ? Visibility.Hidden : Visibility.Visible;
        Power.IsEnabled = !Asking && (reading.On || !AreaMissing);
        string power = reading.Failed ? "Tentar de novo" : !reading.On ? "Ligar" : reading.Mode == VisualMode.Starting ? "Cancelar" : "Desligar";
        bool changed = Power.Content as string != power;
        bool lit = !reading.Running && !_pages[_page].Lit;
        if (lit != _powerLit)
        {
            _powerLit = lit;
            if (lit) Power.SetResourceReference(StyleProperty, "MainButton");
            else Power.ClearValue(StyleProperty);
        }
        if (!changed) return;
        Power.Content = PowerTip.Text = power;
        BrandIcon.SetGlyph(Power, power switch { "Ligar" => "jogar", "Desligar" => "pausar", _ => null });
        Motion.Swap(Power);
    }

    /// <summary>De que idioma para qual. Quanto demora fica no Diagnostico: quem esta lendo nao precisa de milesimos de segundo.</summary>
    private string Languages(Snapshot s)
    {
        string source = Current.SourceLanguage;
        if (source == "auto")
            source = s.Regions.Where(r => r.Language != null).GroupBy(r => r.Language!).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "";
        string? from = LangOption.Sources.FirstOrDefault(l => l.Code != "auto" && Base(l.Code) == Base(source))?.Short;
        string to = (LangOption.Targets.FirstOrDefault(l => l.Code == Current.TargetLanguage) ?? LangOption.Targets[0]).Short;
        return ((from != null ? from + " " : "") + "para " + to).ToLower(Portuguese);
    }

    private static string Base(string language) => language.Split('-')[0];

    private void OnCaptions(object sender, RoutedEventArgs e) => ToggleCaptions();

    private void ToggleCaptions()
    {
        EndIntro();
        // O atalho global chega em qualquer estado; o botao, so quando ha legendas.
        if (!Reading.Of(_session, _shown).Captioning) return;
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
        var compact = _compact = new CompactWindow(Current.CompactPosition, _busyHotkeys);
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
        // Maximizada, a janela passa da borda do monitor a largura da borda de redimensionar.
        bool maximized = WindowState == WindowState.Maximized;
        Root.Margin = new Thickness(maximized ? ResizeFrame() : 0);
        Outline.BorderThickness = new Thickness(maximized || _framed ? 0 : 1);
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
        // O Windows 11 arredonda os cantos e desenha o contorno; o 10 recusa o pedido e o contorno fica o nosso.
        int round = 2;
        _framed = Win32.DwmSetWindowAttribute(handle, 33, ref round, sizeof(int)) == 0;
        OnStateChanged();
        if (_quiet) return;
        FitMonitor(handle);
        // Ctrl+Alt+tecla, sem repeticao automatica. O que outro programa ja usa aparece marcado nos Ajustes.
        foreach (var hotkey in _hotkeys)
        {
            if (Win32.RegisterHotKey(handle, hotkey.Id, 0x0001 | 0x0002 | 0x4000, hotkey.Key)) continue;
            _session.Diagnostics.Log($"O atalho {hotkey.Name} já está em uso por outro programa.");
            GiveUp(hotkey.Name);
        }
    }

    /// <summary>Outro programa ja tem o atalho: ele aparece marcado nos Ajustes e nenhum texto da janela o cita.</summary>
    internal void GiveUp(string hotkey)
    {
        _busyHotkeys.Add(hotkey);
        if (_pages.GetValueOrDefault(ShellPage.Settings) is SettingsPage settings) settings.ShowShortcuts(_busyHotkeys);
        Translate.CaptionKeysWork = Works(CaptionKeys);
        Show(_shown);
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    /// <summary>A borda de redimensionar do Windows (SM_CXSIZEFRAME mais SM_CXPADDEDBORDER), que fica fora do monitor com a janela maximizada.</summary>
    private double ResizeFrame()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        return (GetSystemMetricsForDpi(32, (uint)dpi.PixelsPerInchX) + GetSystemMetricsForDpi(92, (uint)dpi.PixelsPerInchX)) / dpi.DpiScaleX;
    }

    /// <summary>Num monitor pequeno (ou com escala grande) a janela abre no tamanho que cabe na area de trabalho.</summary>
    private void FitMonitor(IntPtr handle)
    {
        var info = new Win32.MONITORINFOEX { cbSize = Marshal.SizeOf<Win32.MONITORINFOEX>() };
        if (!Win32.GetMonitorInfo(MonitorFromWindow(handle, 2), ref info)) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var area = info.rcWork;
        var now = new Rect(Left, Top, Width, Height);
        var fit = Inside(now, new Rect(area.Left / scale, area.Top / scale, (area.Right - area.Left) / scale, (area.Bottom - area.Top) / scale));
        if (fit == now) return;
        MinWidth = Math.Min(MinWidth, fit.Width);
        MinHeight = Math.Min(MinHeight, fit.Height);
        (Left, Top, Width, Height) = (fit.X, fit.Y, fit.Width, fit.Height);
    }

    /// <summary>A janela inteira dentro da area: encolhe o que nao couber e anda o minimo.</summary>
    internal static Rect Inside(Rect window, Rect area)
    {
        double width = Math.Min(window.Width, area.Width), height = Math.Min(window.Height, area.Height);
        return new Rect(Math.Clamp(window.X, area.X, area.Right - width), Math.Clamp(window.Y, area.Y, area.Bottom - height), width, height);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0312 && _hotkeys.FirstOrDefault(h => h.Id == w.ToInt64()) is { } hotkey)
        {
            // Enquanto se marca a area os atalhos esperam: ligar no meio leria com as escolhas antigas.
            if (!Translate.Picking) hotkey.Run();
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
            _settings.Save();
            _notebook?.Flush();
            await _session.DisposeAsync();
        }
        catch (Exception ex) { _session.Diagnostics.Log("Falha ao fechar", ex); }
        _closed = true;
        Application.Current.Shutdown();
    }
}
