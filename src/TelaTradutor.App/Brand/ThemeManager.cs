using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using TelaTradutor.Core;

namespace TelaTradutor.App;

/// <summary>Troca o tema (claro ou escuro) e a cor com o programa aberto.</summary>
public static class ThemeManager
{
    /// <summary>As seis cores que a pessoa pode escolher: a cor, o texto sobre ela e ela mesma como texto no tema claro e no escuro.</summary>
    private static readonly Dictionary<AccentColor, (string Light, string Ink, string TextDay, string TextNight)> Lights = new()
    {
        [AccentColor.Blue] = ("#0A66F0", "#FFFFFF", "#0A5BD8", "#6CB0FF"),
        [AccentColor.Coral] = ("#FF8A1F", "#201000", "#AD4C00", "#FFB066"),
        [AccentColor.Pink] = ("#D92B6B", "#FFFFFF", "#C2215C", "#FF9CC0"),
        [AccentColor.Violet] = ("#7447EB", "#FFFFFF", "#6A3DE0", "#C0A8FF"),
        [AccentColor.Sky] = ("#0B7C99", "#FFFFFF", "#08708A", "#6FD0EA"),
        [AccentColor.Copper] = ("#F2B705", "#201500", "#7D5C00", "#FFD35C"),
    };

    /// <summary>Tons que os componentes trocam sobre uma placa escura (a barra compacta, as dicas), escura nos dois temas.</summary>
    private static readonly (string Key, string Plate)[] PlateTones =
    {
        ("Fundo", "Placa"), ("Tinta", "PlacaTinta"), ("Apagado", "PlacaApagado"), ("Inativo", "PlacaInativo"),
        ("Linha", "PlacaLinha"), ("Campo", "PlacaCampo"), ("Realce", "PlacaCampo"),
    };

    private static AppTheme _theme = AppTheme.Light;
    private static AccentColor _accent = AccentColor.Blue;
    private static bool _watching;
    public static bool IsDark { get; private set; }

    /// <summary>O tema ou a luz mudou: quem guarda tons proprios precisa ler os novos.</summary>
    public static event Action? Changed;

    public static Color Light(AccentColor accent) => Parse(Lights[accent].Light);
    /// <summary>O texto sobre a luz.</summary>
    public static Color Ink(AccentColor accent) => Parse(Lights[accent].Ink);

    public static void Apply(AppTheme theme, AccentColor accent)
    {
        _theme = theme;
        bool dark = theme == AppTheme.Dark || theme == AppTheme.System && WindowsIsDark();
        Watch(theme == AppTheme.System);
        if (dark == IsDark && accent == _accent) return;
        var resources = Application.Current.Resources;
        // A paleta e a primeira da lista em App.xaml.
        if (dark != IsDark) resources.MergedDictionaries[0] = Palette(dark ? "Noite" : "Dia");
        IsDark = dark;
        _accent = accent;
        var (light, ink, day, night) = Lights[accent];
        resources["Luz"] = Frozen(light);
        resources["LuzTinta"] = Frozen(ink);
        resources["LuzTexto"] = Frozen(dark ? night : day);
        resources["Escolha"] = Frozen((dark ? "#3D" : "#24") + light[1..]);
        Changed?.Invoke();
    }

    /// <summary>Numa placa escura os componentes usam os tons dela: grava-os nos recursos do elemento, por cima dos do tema.</summary>
    public static void Dress(FrameworkElement element)
    {
        foreach (var (key, plate) in PlateTones) element.Resources[key] = Application.Current.Resources[plate];
        element.Resources["LuzTexto"] = Frozen(Lights[_accent].TextNight);
    }

    private static ResourceDictionary Palette(string name) => new() { Source = new Uri($"/TelaTradutor;component/Brand/Palette.{name}.xaml", UriKind.Relative) };

    private static Color Parse(string color) => (Color)ColorConverter.ConvertFromString(color);

    private static SolidColorBrush Frozen(string color)
    {
        var brush = new SolidColorBrush(Parse(color));
        brush.Freeze();
        return brush;
    }

    private static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    private static void Watch(bool on)
    {
        if (on == _watching) return;
        _watching = on;
        if (on) SystemEvents.UserPreferenceChanged += OnPreference;
        else SystemEvents.UserPreferenceChanged -= OnPreference;
    }

    private static void OnPreference(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) Application.Current?.Dispatcher.BeginInvoke(() => Apply(_theme, _accent));
    }
}
