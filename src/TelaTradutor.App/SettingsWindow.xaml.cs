using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Native;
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
    private readonly Dictionary<ProviderKind, string> _keys = new();
    private ProviderKind _provider;
    private bool _ready;

    public SettingsWindow(SettingsService settings)
    {
        InitializeComponent();
        _settings = settings;
        var s = settings.Current;

        Fill(Profile, s.Profile, (PerformanceProfile.Automatic, "Automático (preciso com GPU, rápido sem)"),
            (PerformanceProfile.Precision, "Precisão"), (PerformanceProfile.Performance, "Desempenho"));
        Fill(Device, s.Device, (ComputeDevice.Auto, "Automático (GPU quando possível)"), (ComputeDevice.Cpu, "Somente CPU"),
            (ComputeDevice.Gpu, "GPU (DirectML)"));
        Fill(Provider, s.Provider, (ProviderKind.GoogleWeb, "Google gratuito, com reserva MyMemory (sem chave)"),
            (ProviderKind.DeepL, "DeepL API Free (chave gratuita)"));
        Fill(Display, s.Display, (DisplayMode.Auto, "Automático"), (DisplayMode.Below, "Abaixo do original"), (DisplayMode.Replace, "Substituir o original"));

        Interval.Value = s.IntervalMs;
        ForceGdi.IsChecked = s.ForceGdiCapture;
        Vertical.IsChecked = s.VerticalText;
        ExtraScripts.IsChecked = s.ExtraScripts;
        Confidence.Value = s.MinConfidence;
        Sensitivity.Value = s.Sensitivity;
        foreach (var kind in Enum.GetValues<ProviderKind>())
            if (s.GetKey(kind) is { } key) _keys[kind] = key;
        FontScale.Value = s.FontScale;
        FixedFont.Value = s.FixedFontSize;
        MinFont.Value = s.MinFontSize;
        Opacity_.Value = s.BackgroundOpacity;
        MatchColors.IsChecked = s.MatchColors;
        ShowOriginal.IsChecked = s.ShowOriginal;
        ShowReading.IsChecked = s.ShowReading;
        Consent.IsChecked = s.OnlineConsent;
        PauseSensitive.IsChecked = s.PauseOnSensitive;
        SensitiveTitles.Text = string.Join(", ", s.SensitiveTitles);
        Excluded.Text = string.Join(", ", s.ExcludedProcesses);

        _provider = s.Provider;
        ShowProvider();
        UpdateLabels();
        _ready = true;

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
        IntervalLabel.Text = $"Intervalo entre verificações da tela: {Interval.Value:F0} ms (menor responde mais rápido e usa mais CPU)";
        ConfidenceLabel.Text = $"Confiança mínima para traduzir: {Confidence.Value:P0}";
        SensitivityLabel.Text = $"Limiar de detecção: {Sensitivity.Value:F2} (menor encontra mais textos e mais ruído)";
        ScaleLabel.Text = $"Escala da fonte: {FontScale.Value:P0}";
        FixedLabel.Text = FixedFont.Value == 0 ? "Tamanho da fonte: acompanha o original" : $"Tamanho fixo da fonte: {FixedFont.Value:F0} pt";
        MinFontLabel.Text = $"Densidade: fonte mínima {MinFont.Value:F0} pt (menor = cabem mais legendas)";
        OpacityLabel.Text = $"Opacidade das legendas: {Opacity_.Value:P0} (abaixo de 100% o original transparece)";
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

    private static List<string> Split(string text) =>
        text.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Remember();
        var s = _settings.Current;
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
        s.Display = Value<DisplayMode>(Display);
        s.FontScale = (float)FontScale.Value;
        s.FixedFontSize = (float)FixedFont.Value;
        s.MinFontSize = (float)MinFont.Value;
        s.BackgroundOpacity = (float)Opacity_.Value;
        s.MatchColors = MatchColors.IsChecked == true;
        s.ShowOriginal = ShowOriginal.IsChecked == true;
        s.ShowReading = ShowReading.IsChecked == true;
        s.PauseOnSensitive = PauseSensitive.IsChecked == true;
        s.SensitiveTitles = Split(SensitiveTitles.Text);
        s.ExcludedProcesses = Split(Excluded.Text);
        _settings.Save();
        DialogResult = true;
    }
}
