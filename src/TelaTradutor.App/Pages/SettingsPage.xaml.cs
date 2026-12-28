using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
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

    private readonly SettingsService _settings;
    private readonly SessionController? _session;
    private readonly Dictionary<ProviderKind, string> _keys = new();
    private ProviderKind _provider;
    private AccentColor _accent;
    private bool _savedConsent;
    private bool _ready;

    /// <summary>As preferencias foram gravadas.</summary>
    public event Action? Saved;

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

    public void Enter()
    {
        // A permissao de envio tambem muda fora daqui (na pergunta ao ligar): o rascunho acompanha.
        if (Current.OnlineConsent != _savedConsent) Consent.IsChecked = _savedConsent = Current.OnlineConsent;
        ForgetButton.Content = "Apagar traduções guardadas";
        ForgetButton.IsEnabled = true;
        Touched();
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
        ScaleLabel.Text = $"Tamanho das letras: {FontScale.Value:P0}";
        FixedLabel.Text = FixedFont.Value == 0 ? "Tamanho fixo: desligado, acompanha o original" : $"Tamanho fixo: {FixedFont.Value:F0} px";
        MinFontLabel.Text = $"Menor letra permitida: {MinFont.Value:F0} px";
        OpacityLabel.Text = $"Opacidade: {Opacity_.Value:P0}";
        ConfidenceLabel.Text = $"Certeza mínima para traduzir: {Confidence.Value:P0}";
        SensitivityLabel.Text = $"Limiar para achar textos: {Sensitivity.Value:F2}";
        IntervalLabel.Text = $"Olhar a tela a cada {Interval.Value:F0} ms";
        UpdatePreview();
        Pending.Visibility = Dirty ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A previa usa o mesmo posicionamento e o mesmo desenho das legendas de verdade.</summary>
    private void UpdatePreview()
    {
        int width = (int)Math.Ceiling(Preview.ActualWidth);
        if (!_ready || Panels.Children[1].Visibility != Visibility.Visible || width < 300) return;
        var s = new AppSettings { TargetLanguage = "pt-BR" };
        StoreCaptions(s);
        PreviewBrush.ImageSource = CaptionPreview.Draw(width, 136, s);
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
            ProviderKind.DeepL => "API oficial, plano gratuito com cota mensal. Só são aceitas chaves do plano Free (terminam em \":fx\"), que nunca cobram. Se a cota acabar, o Google gratuito assume.",
            _ => "Funciona sem cadastro e sem custo. Não é uma API oficial: pode limitar ou falhar. Quando falha, o MyMemory (gratuito, com limite diário) assume sozinho.",
        };
    }

    private void OnForget(object sender, RoutedEventArgs e)
    {
        _session?.Forget();
        ForgetButton.Content = "Traduções apagadas";
        ForgetButton.IsEnabled = false;
    }

    private void OnDefaults(object sender, RoutedEventArgs e)
    {
        Fill(new AppSettings { OnlineConsent = Current.OnlineConsent, Provider = Current.Provider });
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
        s.PauseOnSensitive = PauseSensitive.IsChecked == true;
        s.SensitiveTitles = Split(SensitiveTitles.Text);
        s.ExcludedProcesses = Split(Excluded.Text);
        return s;
    }
}
