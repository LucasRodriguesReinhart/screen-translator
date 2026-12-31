using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.App;

/// <summary>
/// Os ajustes, em seis abas. Os controles guardam um rascunho: nada vale ate Salvar, e
/// Descartar e Salvar so aparecem quando o rascunho difere do que esta gravado. Tema, cor
/// e animacoes mudam na hora, para a pessoa ver antes de salvar.
/// </summary>
public partial class SettingsPage : UserControl, IShellPage
{
    private sealed record Option<T>(T Value, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly string[] LightNames = { "Azul", "Laranja", "Rosa", "Roxo", "Ciano", "Dourado" };
    private static readonly (string Keys, string Does)[] ShortcutList =
    {
        ("Ctrl+Alt+T", "Ligar ou desligar a tradução"), ("Ctrl+Alt+H", "Esconder ou mostrar as legendas"), ("Ctrl+Alt+M", "Trocar entre a janela e a barra compacta"),
    };

    private readonly SettingsService _settings;
    private readonly SessionController? _session;
    private readonly Dictionary<ProviderKind, string> _keys = new();
    private ProviderKind _provider;
    private AccentColor _accent;
    private bool _savedConsent, _savedTraining;
    private bool _ready;
    private bool _pending, _lit;
    private bool _live;
    /// <summary>O ultimo Salvar vale nesta sessao, mas nao chegou ao disco: a barra fica, para tentar de novo.</summary>
    private bool _unwritten;
    /// <summary>As preferencias que os controles mostram. O arquivo que estava preso ao abrir e lido depois, e ai elas sao outras.</summary>
    private AppSettings? _filled;

    /// <summary>As preferencias foram gravadas.</summary>
    public event Action? Saved;
    /// <summary>A pessoa quer ler os termos ou a politica.</summary>
    public event Action<Legal.Document>? ReadRequested;
    /// <summary>O caderno de treino. So e chamado com a permissao ligada: sem ela, nem a pasta e tocada.</summary>
    internal Func<TrainingNotebook>? Notebook { get; set; }
    /// <summary>Passou a haver, ou deixou de haver, mudanca por salvar (ou como salva-la).</summary>
    public event Action? PendingChanged;

    public SettingsPage(SettingsService settings, SessionController? session = null)
    {
        InitializeComponent();
        _settings = settings;
        _session = session;
        foreach (var accent in Enum.GetValues<AccentColor>())
        {
            var swatch = new RadioButton { Background = new SolidColorBrush(ThemeManager.Light(accent)), ToolTip = LightNames[(int)accent], Margin = new Thickness(-1, 0, -1, 0) };
            swatch.SetResourceReference(StyleProperty, "Swatch");
            AutomationProperties.SetName(swatch, LightNames[(int)accent]);
            swatch.Checked += (_, _) => _accent = accent;
            Lights.Children.Add(swatch);
        }
        VersionText.Text = MainWindow.Product;
        Languages.Release = () => session?.Local.Rest();
        Languages.Counted += (ready, all) => LanguagesOpen.Content = $"Idiomas no computador ({ready} de {all})";
        if (session != null) Languages.Show(session.Local.Packs, settings.Current.TargetLanguage);
        ShowShortcuts(Array.Empty<string>());
        Reset();

        Tabs.Picked += OpenPage;
        // Qualquer mudanca num controle mexe no rascunho. Marcar cobre as chaves, as amostras de
        // cor e os segmentados; desmarcar so conta nas chaves (nos outros, vem junto com o marcar).
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => Touched()));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is CheckBox) Touched(); }));
        AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => Touched()));
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Touched()));
        AddHandler(PasswordBox.PasswordChangedEvent, new RoutedEventHandler((_, _) => Touched()));
        // As barras de rolagem tambem sao RangeBase: so os controles deslizantes contam.
        AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, e) => { if (e.OriginalSource is Slider) Touched(); }));
        Preview.SizeChanged += (_, e) => { if (e.WidthChanged) UpdatePreview(); };
        KeyDown += OnKey;
        // Uma opcao ja escolhida consumiria o Enter sem fazer nada.
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && e.OriginalSource is RadioButton { IsChecked: true }) OnKey(this, e); };
    }

    private AppSettings Current => _settings.Current;

    /// <summary>Ha o que salvar e nada impede: a cor e do botao Salvar.</summary>
    public bool Lit => _lit;

    /// <summary>O rascunho difere do que esta gravado.</summary>
    internal bool Dirty => _unwritten || JsonSerializer.Serialize(Store(Current.Clone())) != JsonSerializer.Serialize(Current);

    public void Enter()
    {
        if (_filled != Current) Reset();
        if (_settings.LoadError == null) _unwritten = false;
        // A lingua que a pessoa le e escolhida noutra pagina, e e dela que a lista parte.
        if (_session != null) Languages.Show(_session.Local.Packs, Current.TargetLanguage);
        // A permissao de envio tambem muda fora daqui (na pergunta ao ligar): o rascunho acompanha.
        if (Current.OnlineConsent != _savedConsent) Consent.IsChecked = _savedConsent = Current.OnlineConsent;
        if (Current.Training != _savedTraining) Training.IsChecked = _savedTraining = Current.Training;
        ShowNotebook();
        ForgetButton.Visibility = Visibility.Visible;
        Forgotten.Visibility = Visibility.Collapsed;
        Touched();
    }

    /// <summary>
    /// A lista de atalhos. O que outro programa ja usa ganha contorno vermelho nas teclas e, embaixo do
    /// nome, o aviso (nunca so a cor).
    /// </summary>
    internal void ShowShortcuts(IReadOnlyCollection<string> busy)
    {
        Shortcuts.Children.Clear();
        foreach (var (keys, does) in ShortcutList)
        {
            bool taken = busy.Contains(keys), first = Shortcuts.Children.Count == 0;
            var text = new StackPanel { Margin = new Thickness(0, 12, 12, 12), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = does, TextTrimming = TextTrimming.CharacterEllipsis });
            if (taken)
            {
                var mark = new StateMark { Kind = MarkKind.Problem, Style = (Style)FindResource("NoteMark") };
                DockPanel.SetDock(mark, Dock.Left);
                var note = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
                note.Children.Add(mark);
                note.Children.Add(new TextBlock { Text = "Em uso por outro programa. Feche-o e abra o Tela Tradutor de novo.", Style = (Style)FindResource("Note") });
                text.Children.Add(note);
            }
            var caps = new Keys { Combo = keys, Busy = taken, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(caps, Dock.Right);
            var row = new DockPanel { MinHeight = 50, Margin = new Thickness(0, 0, 16, 0) };
            row.Children.Add(caps);
            row.Children.Add(text);
            var line = new NamedGroup { Child = row, BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0), Margin = new Thickness(0, 0, -16, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "Linha");
            AutomationProperties.SetName(line, keys + ": " + does + (taken ? ", em uso por outro programa" : ""));
            Shortcuts.Children.Add(line);
        }
    }

    /// <summary>Ao vivo, salvar reinicia a traducao: a barra avisa antes.</summary>
    public void Update(Snapshot snapshot)
    {
        bool live = snapshot.State is not (EngineState.Off or EngineState.Error);
        if (live == _live) return;
        _live = live;
        Touched();
    }

    /// <summary>Enter salva e Esc descarta. Uma lista aberta e os campos de varias linhas ficam com essas teclas para eles.</summary>
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Pending.Visibility != Visibility.Visible || e.OriginalSource is TextBox { AcceptsReturn: true }) return;
        if (e.Key == Key.Enter && Save.IsEnabled) OnSave(this, e);
        else if (e.Key == Key.Escape) OnDiscard(this, e);
        else return;
        e.Handled = true;
    }

    internal void OpenPage(int index)
    {
        Tabs.Selected = index;
        for (int i = 0; i < Panels.Children.Count; i++)
        {
            var panel = (ScrollViewer)Panels.Children[i];
            panel.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            if (i == index) panel.ScrollToTop();
        }
        Pinned.Visibility = Panels.Children[1].Visibility;
        UpdatePreview();
        if (Panels.IsVisible) Motion.Enter(Panels, dy: 10);
    }

    // ---- rascunho ----

    /// <summary>Volta o rascunho ao que esta gravado.</summary>
    private void Reset()
    {
        _keys.Clear();
        foreach (var kind in Enum.GetValues<ProviderKind>())
            if (Current.GetKey(kind) is { } key) _keys[kind] = key;
        Fill(_filled = Current);
        _unwritten = false;
        Touched();
    }

    private void Fill(AppSettings s)
    {
        _ready = false;
        Choose(Profile, s.Profile, (PerformanceProfile.Automatic, "Automático"),
            (PerformanceProfile.Precision, "Precisão (imagem borrada e letra miúda; mais lento)"), (PerformanceProfile.Performance, "Desempenho (para computadores simples)"));
        Choose(Device, s.Device, (ComputeDevice.Auto, "Automático (placa de vídeo quando possível)"), (ComputeDevice.Cpu, "Somente o processador"),
            (ComputeDevice.Gpu, "Placa de vídeo"));
        Choose(Provider, s.Provider, (ProviderKind.Local, "Neste computador, sem internet (na hora)"), (ProviderKind.GoogleWeb, "Google gratuito, com reserva MyMemory (sem chave)"),
            (ProviderKind.DeepL, "DeepL API Free (chave gratuita)"));

        ThemeBox.Selected = (int)s.Theme;
        ((RadioButton)Lights.Children[(int)s.Accent]).IsChecked = true;
        ReduceMotion.IsChecked = s.ReduceMotion;
        ShowIntro.IsChecked = s.ShowIntro;

        DisplayBox.Selected = (int)s.Display;
        CaptionThemeBox.Selected = (int)s.CaptionTheme;
        MatchColors.IsChecked = s.MatchColors;
        FontScale.Value = s.FontScale;
        FixedFont.Value = s.FixedFontSize;
        MinFont.Value = s.MinFontSize;
        Opacity_.Value = s.BackgroundOpacity;
        AnimateCaptions.IsChecked = s.AnimateCaptions;
        ShowOriginal.IsChecked = s.ShowOriginal;
        ShowReading.IsChecked = s.ShowReading;

        OnlineRefine.IsChecked = s.OnlineRefine;
        WaitForTyping.IsChecked = s.WaitForTyping;
        RememberTranslations.IsChecked = s.RememberTranslations;
        (AiUrl.Text, AiModel.Text, AiKey.Password) = (s.ContextAiBaseUrl, s.ContextAiModelName, s.ContextAiKey ?? "");
        ShowUrlProblem();
        ShowModelProblem();

        Confidence.Value = s.MinConfidence;
        Sensitivity.Value = s.Sensitivity;
        Vertical.IsChecked = s.VerticalText;
        ExtraScripts.IsChecked = s.ExtraScripts;

        Interval.Value = s.IntervalMs;
        ForceGdi.IsChecked = s.ForceGdiCapture;

        Consent.IsChecked = _savedConsent = s.OnlineConsent;
        Training.IsChecked = _savedTraining = s.Training;
        PauseSensitive.IsChecked = s.PauseOnSensitive;
        KeepLog.IsChecked = s.KeepLog;
        SensitiveTitles.Text = string.Join(", ", s.SensitiveTitles);
        Excluded.Text = string.Join(", ", s.ExcludedProcesses);

        _provider = s.Provider;
        ShowProvider();
        _ready = true;
    }

    private static void Choose<T>(ComboBox box, T selected, params (T Value, string Name)[] items)
    {
        var options = items.Select(i => new Option<T>(i.Value, i.Name)).ToList();
        box.ItemsSource = options;
        box.SelectedItem = options.FirstOrDefault(o => Equals(o.Value, selected)) ?? options[0];
    }

    private static T Value<T>(ComboBox box) => ((Option<T>)box.SelectedItem).Value;

    /// <summary>Algo mudou no rascunho: a aparencia muda na hora, os rotulos acompanham e a barra mostra se ha o que salvar.</summary>
    private void Touched()
    {
        if (!_ready) return;
        ThemeManager.Apply((AppTheme)ThemeBox.Selected, _accent);
        Motion.Reduced = ReduceMotion.IsChecked == true;
        LightName.Text = LightNames[(int)_accent];
        // Com as animacoes reduzidas a abertura nao toca: a opcao espera, sem perder o que estava marcado.
        ShowIntro.IsEnabled = !Motion.Reduced;
        Field.SetHint(ShowIntro, Motion.Reduced ? "Com as animações reduzidas, a abertura não aparece." : "Dura menos de dois segundos. Um clique ou uma tecla pula.");
        ScaleValue.Text = $"{FontScale.Value:P0}";
        FixedValue.Text = FixedFont.Value == 0 ? "Desligado, acompanha o original" : $"{FixedFont.Value:F0} px";
        MinFontValue.Text = $"{MinFont.Value:F0} px";
        OpacityValue.Text = $"{Opacity_.Value:P0}";
        ConfidenceValue.Text = $"{Confidence.Value:P0}";
        SensitivityValue.Text = Sensitivity.Value.ToString("F2", CultureInfo.GetCultureInfo("pt-BR"));
        IntervalValue.Text = $"{Interval.Value:F0} ms";
        ProviderNote.Visibility = Value<ProviderKind>(Provider) == Current.Provider || Value<ProviderKind>(Provider) == ProviderKind.Local ? Visibility.Collapsed : Visibility.Visible;
        ForgetNote.Visibility = Current.RememberTranslations && RememberTranslations.IsChecked != true ? Visibility.Visible : Visibility.Collapsed;
        PendingText.Text = _unwritten ? "Não foi gravado" : UrlProblem != null ? "Corrija o endereço" : ModelProblem != null ? "Falta o modelo" : _live ? "Salvar reinicia a tradução" : "Mudanças por salvar";
        ShowPendingText();
        UpdatePreview();
        // Quem conserta o endereco ve o erro sumir na hora; um erro novo espera a pessoa sair do campo.
        if (AiUrlProblem.Visibility == Visibility.Visible) ShowUrlProblem();
        if (AiModelProblem.Visibility == Visibility.Visible) ShowModelProblem();
        bool pending = Dirty, lit = pending && UrlProblem == null && ModelProblem == null;
        if (pending && Pending.Visibility != Visibility.Visible) Motion.Enter(Pending, dy: 40, ms: 460);
        Pending.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        Save.IsEnabled = lit;
        if (pending == _pending && lit == _lit) return;
        (_pending, _lit) = (pending, lit);
        PendingChanged?.Invoke();
    }

    private void ShowPendingText()
    {
        PendingText.ToolTip = _unwritten ? _settings.LoadError : null;
        UnwrittenMark.Visibility = _unwritten ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A previa usa o mesmo posicionamento e o mesmo desenho das legendas de verdade.</summary>
    private void UpdatePreview()
    {
        if (!_ready || Pinned.Visibility != Visibility.Visible) return;
        var s = new AppSettings { TargetLanguage = "pt-BR", Accent = _accent };
        StoreCaptions(s);
        PreviewBrush.ImageSource = CaptionPreview.Draw(Math.Max(468, (int)Preview.ActualWidth), 96, s);
    }

    private void OnProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        Remember();
        _provider = Value<ProviderKind>(Provider);
        ShowProvider();
    }

    private void Remember()
    {
        if (_provider == ProviderKind.DeepL) _keys[_provider] = ApiKey.Password;
    }

    private void ShowProvider()
    {
        ApiKey.Password = _keys.GetValueOrDefault(_provider, "");
        KeyPanel.Visibility = _provider == ProviderKind.DeepL ? Visibility.Visible : Visibility.Collapsed;
        LocalPanel.Visibility = _provider == ProviderKind.Local ? Visibility.Visible : Visibility.Collapsed;
        ProviderInfo.Text = _provider switch
        {
            ProviderKind.Local => "A mais rápida e a mais reservada: nenhum texto sai do computador, não há limite de uso e funciona sem internet.",
            ProviderKind.DeepL => "API oficial, plano gratuito com cota mensal. Só são aceitas chaves do plano Free (terminam em “:fx”), que nunca cobram. Se ele falhar, se a cota acabar ou em “Traduzir de novo”, os textos vão para o Google gratuito.",
            _ => "Funciona sem cadastro e sem custo. Não é uma API oficial: pode limitar ou falhar. Se falhar, ou em “Traduzir de novo”, os textos vão para o MyMemory (gratuito, com limite diário).",
        };
    }

    private void OnLanguages(object sender, RoutedEventArgs e) => LanguagesPanel.Visibility = LanguagesOpen.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    // ---- servidor proprio de IA ----

    private string? UrlProblem => AiUrl.Text.Trim().Length == 0 ? null : AiAddress.Problem(AiUrl.Text);
    private string? ModelProblem => AiUrl.Text.Trim().Length > 0 && AiModel.Text.Trim().Length == 0 ? AiAddress.NoModel : null;

    private void OnOwnServer(object sender, RoutedEventArgs e)
    {
        bool open = OwnServer.IsChecked == true;
        OwnServerPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) return;
        // A secao fica no fim da aba: sem rolar, ela abriria fora da vista.
        OwnServerPanel.UpdateLayout();
        OwnServerPanel.BringIntoView();
    }

    /// <summary>Aberta por quem precisa do servidor proprio: a aba e a secao dele ja a vista.</summary>
    internal void ShowOwnServer()
    {
        OpenPage(2);
        OwnServer.IsChecked = true;
        OnOwnServer(this, new RoutedEventArgs());
    }

    private void OnAiUrlLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        ShowUrlProblem();
        // Quem vai agora escrever o modelo nao precisa ouvir que ele falta.
        if (e.NewFocus != AiModel) ShowModelProblem();
    }

    private void OnAiModelLeft(object sender, KeyboardFocusChangedEventArgs e) => ShowModelProblem();

    private void ShowUrlProblem() => ShowProblem(AiUrl, AiUrlProblem, AiUrlProblemText, UrlProblem);
    private void ShowModelProblem() => ShowProblem(AiModel, AiModelProblem, AiModelProblemText, ModelProblem);

    private static void ShowProblem(TextBox field, FrameworkElement line, TextBlock block, string? problem)
    {
        line.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        Field.SetWrong(field, problem != null);
        if (problem != null && problem != block.Text) Notice.Announce(block, problem);
        else if (problem == null) block.Text = "";
    }

    // ---- caderno de treino ----

    private void ShowNotebook()
    {
        int count = Current.Training && Notebook != null ? Notebook().Count : 0;
        NotebookPanel.Visibility = Current.Training ? Visibility.Visible : Visibility.Collapsed;
        NotebookCount.Text = count == 0 ? "Caderno vazio" : count == 1 ? "Caderno com 1 trecho" : $"Caderno com {count:N0} trechos";
        NotebookView.Visibility = NotebookSend.Visibility = NotebookClear.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClearNotebook()
    {
        bool gone = Notebook?.Invoke().Clear() ?? true;
        NotebookNotice.Say(gone ? "O caderno de treino foi apagado." : "Não foi possível apagar o caderno: o arquivo está aberto em outro programa.", problem: !gone);
    }

    private void OnNotebookView(object sender, RoutedEventArgs e)
    {
        if (!LegalLayer.Go(Notebook!().Path)) NotebookNotice.Say("O Windows não encontrou um programa para abrir o caderno.", problem: true);
    }

    private void OnNotebookSend(object sender, RoutedEventArgs e)
    {
        if (LegalLayer.Go("explorer.exe", $"/select,\"{Notebook!().Path}\"")) NotebookNotice.Say("O arquivo está selecionado no Explorador. Mande-o à LN STUDIOS por onde preferir. Não o publique: ele tem partes do que você leu.", stay: true);
    }

    private void OnNotebookClear(object sender, RoutedEventArgs e)
    {
        ClearNotebook();
        ShowNotebook();
    }

    private void OnTerms(object sender, RoutedEventArgs e) => ReadRequested?.Invoke(Legal.Document.Terms);
    private void OnPrivacy(object sender, RoutedEventArgs e) => ReadRequested?.Invoke(Legal.Document.Privacy);

    private void OnForget(object sender, RoutedEventArgs e)
    {
        if (!ForgetAll()) return;
        ForgetButton.Visibility = Visibility.Collapsed;
        Forgotten.Visibility = Visibility.Visible;
    }

    private bool ForgetAll()
    {
        bool gone = _session?.Forget() ?? true;
        if (!gone) ForgetFailed.Say("Não foi possível apagar: o arquivo está em uso.", problem: true);
        return gone;
    }

    private void OnDefaults(object sender, RoutedEventArgs e)
    {
        Fill(new AppSettings { OnlineConsent = Current.OnlineConsent, Training = Current.Training, Provider = Current.Provider, ContextAiBaseUrl = AiUrl.Text, ContextAiModelName = AiModel.Text, ContextAiKey = AiKey.Password });
        Touched();
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => Reset();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        bool forget = ForgetNote.Visibility == Visibility.Visible;
        bool withdrew = Current.Training && Training.IsChecked != true;
        Store(Current);
        bool written = _settings.Save();
        // Quem retira a permissao nao deixa nada para tras.
        if (withdrew) ClearNotebook();
        _savedTraining = Current.Training;
        ShowNotebook();
        // Com a traducao desligada, quem apagaria o arquivo e so a proxima ligacao; o aviso promete agora.
        if (forget) ForgetAll();
        // A gravacao achou o arquivo que estava preso ao abrir: os controles passam a mostrar o que ele traz.
        if (_filled != Current) Reset();
        _unwritten = !written;
        // Trocar de servico derruba a permissao: a chave mostra o que ficou gravado.
        Consent.IsChecked = _savedConsent = Current.OnlineConsent;
        Touched();
        if (_unwritten) Notice.Announce(PendingText, PendingText.Text);
        Saved?.Invoke();
    }

    private static List<string> Split(string text) =>
        text.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private void StoreCaptions(AppSettings s)
    {
        s.Display = (DisplayMode)DisplayBox.Selected;
        s.CaptionTheme = (CaptionTheme)CaptionThemeBox.Selected;
        s.FontScale = (float)FontScale.Value;
        s.FixedFontSize = (float)FixedFont.Value;
        s.MinFontSize = (float)MinFont.Value;
        s.BackgroundOpacity = (float)Opacity_.Value;
        s.MatchColors = MatchColors.IsChecked == true;
        s.ShowOriginal = ShowOriginal.IsChecked == true;
        s.ShowReading = ShowReading.IsChecked == true;
        s.AnimateCaptions = AnimateCaptions.IsChecked == true;
    }

    /// <summary>Passa o rascunho para as preferencias dadas (as gravadas, ao salvar; uma copia, para comparar).</summary>
    private AppSettings Store(AppSettings s)
    {
        Remember();
        StoreCaptions(s);
        s.Theme = (AppTheme)ThemeBox.Selected;
        s.Accent = _accent;
        s.ReduceMotion = ReduceMotion.IsChecked == true;
        s.ShowIntro = ShowIntro.IsChecked == true;
        s.OnlineRefine = OnlineRefine.IsChecked == true;
        s.WaitForTyping = WaitForTyping.IsChecked == true;
        s.RememberTranslations = RememberTranslations.IsChecked == true;
        s.IntervalMs = (int)Interval.Value;
        s.ForceGdiCapture = ForceGdi.IsChecked == true;
        s.Profile = Value<PerformanceProfile>(Profile);
        s.Device = Value<ComputeDevice>(Device);
        s.VerticalText = Vertical.IsChecked == true;
        s.ExtraScripts = ExtraScripts.IsChecked == true;
        s.MinConfidence = (float)Confidence.Value;
        s.Sensitivity = (float)Sensitivity.Value;
        // Trocar de servico exige novo consentimento.
        var provider = Value<ProviderKind>(Provider);
        bool consent = Consent.IsChecked == true && (provider == s.Provider || provider == ProviderKind.Local || !s.OnlineConsent);
        // Tirar a permissao tambem desliga a segunda opiniao do Google: senao o programa perguntaria de novo na hora.
        if (s.OnlineConsent && !consent && provider == ProviderKind.Local) s.OnlineRefine = false;
        s.Provider = provider;
        s.OnlineConsent = consent;
        s.Training = Training.IsChecked == true;
        // A chave so e regravada quando muda: cada gravacao a cifra de um jeito diferente.
        foreach (var (kind, key) in _keys)
            if ((s.GetKey(kind) ?? "") != key.Trim()) s.SetKey(kind, key);
        (s.ContextAiBaseUrl, s.ContextAiModelName) = (AiUrl.Text.Trim(), AiModel.Text.Trim());
        if ((s.ContextAiKey ?? "") != AiKey.Password.Trim()) s.ContextAiKey = AiKey.Password;
        // Com a funcao ligada, por ou tirar o endereco troca quem a faz.
        s.UseContextAi(s.ContextAi != ContextAiMode.Off);
        s.PauseOnSensitive = PauseSensitive.IsChecked == true;
        s.KeepLog = KeepLog.IsChecked == true;
        s.SensitiveTitles = Split(SensitiveTitles.Text);
        s.ExcludedProcesses = Split(Excluded.Text);
        return s;
    }
}
