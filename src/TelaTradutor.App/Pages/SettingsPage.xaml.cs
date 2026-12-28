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
/// Descartar e Salvar so aparecem quando o rascunho difere do que esta gravado. Tema, luz
/// e animacoes mudam na hora, para a pessoa ver antes de salvar.
/// </summary>
public partial class SettingsPage : UserControl, IShellPage
{
    private sealed record Option<T>(T Value, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly string[] LightNames = { "Azul LN", "Coral", "Rosa", "Violeta", "Céu", "Cobre" };
    private static readonly (string Keys, string Does)[] ShortcutList =
    {
        ("Ctrl+Alt+T", "Ligar ou desligar a tradução"), ("Ctrl+Alt+H", "Esconder ou mostrar as legendas"), ("Ctrl+Alt+M", "Trocar entre a janela e a barra compacta"),
    };

    private readonly SettingsService _settings;
    private readonly SessionController? _session;
    private readonly Dictionary<ProviderKind, string> _keys = new();
    private ProviderKind _provider;
    private AccentColor _accent;
    private bool _savedConsent;
    private bool _ready;
    private bool _pending, _savable;

    /// <summary>As preferencias foram gravadas.</summary>
    public event Action? Saved;
    /// <summary>Passou a haver, ou deixou de haver, mudanca por salvar (ou como salva-la).</summary>
    public event Action? PendingChanged;

    public SettingsPage(SettingsService settings, SessionController? session = null)
    {
        InitializeComponent();
        _settings = settings;
        _session = session;
        foreach (var accent in Enum.GetValues<AccentColor>())
        {
            var swatch = new RadioButton { Background = new SolidColorBrush(ThemeManager.Light(accent)), ToolTip = LightNames[(int)accent], Margin = new Thickness(0, 0, 4, 0) };
            swatch.SetResourceReference(StyleProperty, "Swatch");
            AutomationProperties.SetName(swatch, LightNames[(int)accent]);
            swatch.Checked += (_, _) => _accent = accent;
            Lights.Children.Add(swatch);
        }
        VersionText.Text = MainWindow.Product;
        ShowShortcuts(Array.Empty<string>());
        Reset();

        Tabs.Picked += OpenPage;
        // Qualquer mudanca num controle mexe no rascunho. Marcar cobre as chaves, as amostras de
        // luz e os segmentados; desmarcar so conta nas chaves (nos outros, vem junto com o marcar).
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => Touched()));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is CheckBox) Touched(); }));
        AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => Touched()));
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Touched()));
        AddHandler(PasswordBox.PasswordChangedEvent, new RoutedEventHandler((_, _) => Touched()));
        // As barras de rolagem tambem sao RangeBase: so os controles deslizantes contam.
        AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, e) => { if (e.OriginalSource is Slider) Touched(); }));
        Preview.SizeChanged += (_, _) => UpdatePreview();
    }

    private AppSettings Current => _settings.Current;

    /// <summary>O rascunho difere do que esta gravado.</summary>
    internal bool Dirty => JsonSerializer.Serialize(Store(Current.Clone())) != JsonSerializer.Serialize(Current);

    /// <summary>Ha o que salvar e nada impede: o botao Salvar esta aceso.</summary>
    internal bool Savable => _savable;

    public void Enter()
    {
        // A permissao de envio tambem muda fora daqui (na pergunta ao ligar): o rascunho acompanha.
        if (Current.OnlineConsent != _savedConsent) Consent.IsChecked = _savedConsent = Current.OnlineConsent;
        ForgetButton.Visibility = Visibility.Visible;
        Forgotten.Visibility = Visibility.Collapsed;
        Touched();
    }

    /// <summary>
    /// A lista de atalhos. O que outro programa ja usa ganha contorno Coral nas teclas e, embaixo do
    /// nome, o aviso (nunca so a cor).
    /// </summary>
    internal void ShowShortcuts(IReadOnlyCollection<string> busy)
    {
        Shortcuts.Children.Clear();
        foreach (var (keys, does) in ShortcutList)
        {
            bool taken = busy.Contains(keys);
            var text = new StackPanel { Margin = new Thickness(14, 14, 0, 0) };
            text.Children.Add(new TextBlock { Text = does, FontSize = 15.5, LineHeight = 16, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextTrimming = TextTrimming.CharacterEllipsis });
            if (taken)
            {
                var mark = new StateMark { Kind = MarkKind.Problem, Style = (Style)FindResource("NoteMark") };
                DockPanel.SetDock(mark, Dock.Left);
                var note = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
                note.Children.Add(mark);
                note.Children.Add(new TextBlock { Text = "em uso por outro programa", Style = (Style)FindResource("Note") });
                text.Children.Add(note);
            }
            var caps = new Keys { Combo = keys, Busy = taken, Margin = new Thickness(0, 9, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(caps, Dock.Left);
            var row = new DockPanel { MinHeight = taken ? 66 : 44 };
            row.Children.Add(caps);
            row.Children.Add(text);
            var line = new NamedGroup { Child = row, BorderThickness = new Thickness(0, Shortcuts.Children.Count > 0 ? 1 : 0, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "Linha");
            AutomationProperties.SetName(line, keys + ": " + does + (taken ? ", em uso por outro programa" : ""));
            Shortcuts.Children.Add(line);
        }
    }

    public void Update(Snapshot snapshot) { }

    internal void OpenPage(int index)
    {
        Tabs.Selected = index;
        for (int i = 0; i < Panels.Children.Count; i++)
        {
            var panel = (ScrollViewer)Panels.Children[i];
            panel.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            if (i == index) panel.ScrollToTop();
        }
        UpdatePreview();
    }

    // ---- rascunho ----

    /// <summary>Volta o rascunho ao que esta gravado.</summary>
    private void Reset()
    {
        _keys.Clear();
        foreach (var kind in Enum.GetValues<ProviderKind>())
            if (Current.GetKey(kind) is { } key) _keys[kind] = key;
        Fill(Current);
        Touched();
    }

    private void Fill(AppSettings s)
    {
        _ready = false;
        Choose(Profile, s.Profile, (PerformanceProfile.Automatic, "Automático (preciso com placa de vídeo, rápido sem)"),
            (PerformanceProfile.Precision, "Precisão"), (PerformanceProfile.Performance, "Desempenho"));
        Choose(Device, s.Device, (ComputeDevice.Auto, "Automático (placa de vídeo quando possível)"), (ComputeDevice.Cpu, "Somente o processador"),
            (ComputeDevice.Gpu, "Placa de vídeo"));
        Choose(Provider, s.Provider, (ProviderKind.GoogleWeb, "Google gratuito, com reserva MyMemory (sem chave)"),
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
        PauseSensitive.IsChecked = s.PauseOnSensitive;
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
        FixedValue.Text = FixedFont.Value == 0 ? "desligado, acompanha o original" : $"{FixedFont.Value:F0} px";
        MinFontValue.Text = $"{MinFont.Value:F0} px";
        OpacityValue.Text = $"{Opacity_.Value:P0}";
        ConfidenceValue.Text = $"{Confidence.Value:P0}";
        SensitivityValue.Text = $"{Sensitivity.Value:F2}";
        IntervalValue.Text = $"{Interval.Value:F0} ms";
        ProviderNote.Visibility = Value<ProviderKind>(Provider) == Current.Provider ? Visibility.Collapsed : Visibility.Visible;
        UpdatePreview();
        // Quem conserta o endereco ve o erro sumir na hora; um erro novo espera a pessoa sair do campo.
        if (AiUrlProblem.Visibility == Visibility.Visible) ShowUrlProblem();
        if (AiModelProblem.Visibility == Visibility.Visible) ShowModelProblem();
        bool pending = Dirty, savable = pending && UrlProblem == null && ModelProblem == null;
        Pending.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        Save.IsEnabled = savable;
        if (pending == _pending && savable == _savable) return;
        (_pending, _savable) = (pending, savable);
        PendingChanged?.Invoke();
    }

    /// <summary>A previa usa o mesmo posicionamento e o mesmo desenho das legendas de verdade.</summary>
    private void UpdatePreview()
    {
        int width = (int)Math.Ceiling(Preview.ActualWidth);
        if (!_ready || Panels.Children[1].Visibility != Visibility.Visible || width < 300) return;
        var s = new AppSettings { TargetLanguage = "pt-BR", Accent = _accent };
        StoreCaptions(s);
        PreviewBrush.ImageSource = CaptionPreview.Draw(width, (int)Preview.Height, s);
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
        if (_provider != ProviderKind.GoogleWeb) _keys[_provider] = ApiKey.Password;
    }

    private void ShowProvider()
    {
        ApiKey.Password = _keys.GetValueOrDefault(_provider, "");
        KeyPanel.Visibility = _provider == ProviderKind.GoogleWeb ? Visibility.Collapsed : Visibility.Visible;
        ProviderInfo.Text = _provider switch
        {
            ProviderKind.DeepL => "API oficial, plano gratuito com cota mensal. Só são aceitas chaves do plano Free (terminam em “:fx”), que nunca cobram. Se a cota acabar, o Google gratuito assume.",
            _ => "Funciona sem cadastro e sem custo. Não é uma API oficial: pode limitar ou falhar. Quando falha, o MyMemory (gratuito, com limite diário) assume sozinho.",
        };
    }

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
        if (problem == null) field.ClearValue(BorderBrushProperty);
        else field.SetResourceReference(BorderBrushProperty, "Problema");
        if (problem != null && problem != block.Text) Aloud.Say(block, problem);
        else if (problem == null) block.Text = "";
    }

    private void OnForget(object sender, RoutedEventArgs e)
    {
        _session?.Forget();
        ForgetButton.Visibility = Visibility.Collapsed;
        Forgotten.Visibility = Visibility.Visible;
    }

    private void OnDefaults(object sender, RoutedEventArgs e)
    {
        Fill(new AppSettings { OnlineConsent = Current.OnlineConsent, Provider = Current.Provider, ContextAiBaseUrl = AiUrl.Text, ContextAiModelName = AiModel.Text, ContextAiKey = AiKey.Password });
        Touched();
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => Reset();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Store(Current);
        _settings.Save();
        // Trocar de servico derruba a permissao: a chave mostra o que ficou gravado.
        Consent.IsChecked = _savedConsent = Current.OnlineConsent;
        Touched();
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
        bool consent = Consent.IsChecked == true && (provider == s.Provider || !s.OnlineConsent);
        s.Provider = provider;
        s.OnlineConsent = consent;
        // A chave so e regravada quando muda: cada gravacao a cifra de um jeito diferente.
        foreach (var (kind, key) in _keys)
            if ((s.GetKey(kind) ?? "") != key.Trim()) s.SetKey(kind, key);
        (s.ContextAiBaseUrl, s.ContextAiModelName) = (AiUrl.Text.Trim(), AiModel.Text.Trim());
        if ((s.ContextAiKey ?? "") != AiKey.Password.Trim()) s.ContextAiKey = AiKey.Password;
        // Com a funcao ligada, por ou tirar o endereco troca quem a faz.
        s.UseContextAi(s.ContextAi != ContextAiMode.Off);
        s.PauseOnSensitive = PauseSensitive.IsChecked == true;
        s.SensitiveTitles = Split(SensitiveTitles.Text);
        s.ExcludedProcesses = Split(Excluded.Text);
        return s;
    }
}
