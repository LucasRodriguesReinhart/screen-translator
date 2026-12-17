using System.Windows;
using System.Windows.Controls;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.App;

public partial class SettingsWindow : Window
{
    private sealed record Option<T>(T Value, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly SettingsService _settings;
    private readonly SessionController? _session;
    private readonly Dictionary<ProviderKind, string> _keys = new();
    private ProviderKind _provider;
    private bool _ready;

    public SettingsWindow(SettingsService settings, SessionController? session = null)
    {
        InitializeComponent();
        _settings = settings;
        _session = session;
        var s = settings.Current;
        foreach (var kind in Enum.GetValues<ProviderKind>())
            if (s.GetKey(kind) is { } key) _keys[kind] = key;
        Load(s);

        ThemeBox.Picked += i =>
        {
            ThemeManager.Apply((AppTheme)i);
            UpdatePreview();
        };
        DisplayBox.Picked += _ => UpdatePreview();
        CaptionThemeBox.Picked += _ => UpdatePreview();
        MatchColors.Click += (_, _) => UpdatePreview();
        ShowOriginal.Click += (_, _) => UpdatePreview();
        ReduceMotion.Click += (_, _) => Motion.Reduced = ReduceMotion.IsChecked == true;
        Preview.SizeChanged += (_, _) => UpdatePreview();
        Nav.Picked += i => OpenPage(i, animate: true);
        OpenPage(0, animate: false);
    }

    private void Load(AppSettings s)
    {
        _ready = false;
        Fill(Profile, s.Profile, (PerformanceProfile.Automatic, "Automático (preciso com placa de vídeo, rápido sem)"),
            (PerformanceProfile.Precision, "Precisão"), (PerformanceProfile.Performance, "Desempenho"));
        Fill(Device, s.Device, (ComputeDevice.Auto, "Automático (placa de vídeo quando possível)"), (ComputeDevice.Cpu, "Somente o processador"),
            (ComputeDevice.Gpu, "Placa de vídeo"));
        Fill(Provider, s.Provider, (ProviderKind.GoogleWeb, "Google gratuito, com reserva MyMemory (sem chave)"),
            (ProviderKind.DeepL, "DeepL API Free (chave gratuita)"));

        ThemeBox.Selected = (int)s.Theme;
        ReduceMotion.IsChecked = s.ReduceMotion;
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

        Consent.IsChecked = s.OnlineConsent;
        PauseSensitive.IsChecked = s.PauseOnSensitive;
        SensitiveTitles.Text = string.Join(", ", s.SensitiveTitles);
        Excluded.Text = string.Join(", ", s.ExcludedProcesses);

        _provider = s.Provider;
        ShowProvider();
        _ready = true;
        UpdateLabels();
    }

    internal void OpenPage(int index, bool animate)
    {
        for (int i = 0; i < Pages.Children.Count; i++)
        {
            var page = (ScrollViewer)Pages.Children[i];
            page.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            if (i != index) continue;
            page.ScrollToTop();
            if (animate) Motion.Cascade(((StackPanel)page.Content).Children.OfType<FrameworkElement>(), step: 28, rise: 10);
        }
    }

    private static void Fill<T>(ComboBox box, T selected, params (T Value, string Name)[] items)
    {
        var options = items.Select(i => new Option<T>(i.Value, i.Name)).ToList();
        box.ItemsSource = options;
        box.SelectedItem = options.FirstOrDefault(o => Equals(o.Value, selected)) ?? options[0];
    }

    private static T Value<T>(ComboBox box) => ((Option<T>)box.SelectedItem).Value;

    private void OnSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_ready) UpdateLabels();
    }

    private void UpdateLabels()
    {
        ScaleLabel.Text = $"Tamanho das letras: {FontScale.Value:P0}";
        FixedLabel.Text = FixedFont.Value == 0 ? "Tamanho fixo: desligado, acompanha o original" : $"Tamanho fixo: {FixedFont.Value:F0} px";
        MinFontLabel.Text = $"Menor letra permitida: {MinFont.Value:F0} px";
        OpacityLabel.Text = $"Opacidade: {Opacity_.Value:P0}";
        ConfidenceLabel.Text = $"Certeza mínima para traduzir: {Confidence.Value:P0}";
        SensitivityLabel.Text = $"Limiar para achar textos: {Sensitivity.Value:F2}";
        IntervalLabel.Text = $"Olhar a tela a cada {Interval.Value:F0} ms";
        UpdatePreview();
    }

    /// <summary>A previa usa o mesmo posicionamento e o mesmo desenho das legendas de verdade.</summary>
    private void UpdatePreview()
    {
        int width = (int)Math.Ceiling(Preview.ActualWidth);
        if (!_ready || width < 300) return;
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
        var current = _settings.Current;
        Load(new AppSettings { OnlineConsent = current.OnlineConsent, Provider = current.Provider });
        ThemeManager.Apply(AppTheme.Light);
        Motion.Reduced = false;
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

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Remember();
        var s = _settings.Current;
        StoreCaptions(s);
        s.Theme = (AppTheme)ThemeBox.Selected;
        s.ReduceMotion = ReduceMotion.IsChecked == true;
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
        foreach (var (kind, key) in _keys) s.SetKey(kind, key);
        s.PauseOnSensitive = PauseSensitive.IsChecked == true;
        s.SensitiveTitles = Split(SensitiveTitles.Text);
        s.ExcludedProcesses = Split(Excluded.Text);
        _settings.Save();
        DialogResult = true;
    }
}
