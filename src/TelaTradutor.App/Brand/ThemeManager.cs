using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using TelaTradutor.Core;

namespace TelaTradutor.App;

/// <summary>Troca o tema (Dia ou Noite) e a luz com o programa aberto.</summary>
public static class ThemeManager
{
    /// <summary>As seis luzes da marca: a cor, o texto sobre ela e a luz usada como texto pequeno no Dia e na Noite.</summary>
    private static readonly Dictionary<AccentColor, (string Light, string Ink, string TextDay, string TextNight)> Lights = new()
    {
        [AccentColor.Blue] = ("#2A4DFF", "#FFFFFF", "#2A4DFF", "#AEB8FF"),
        [AccentColor.Coral] = ("#FF5236", "#05081A", "#C3402F", "#FFA798"),
        [AccentColor.Pink] = ("#F0357E", "#05081A", "#C82D6D", "#F8A4C5"),
        [AccentColor.Violet] = ("#8A55FF", "#05081A", "#7B4DE6", "#C9B1FF"),
        [AccentColor.Sky] = ("#0A8FE6", "#05081A", "#0971B9", "#80C5F2"),
        [AccentColor.Copper] = ("#C97A00", "#05081A", "#9C6006", "#E1B673"),
    };

    /// <summary>Tons que os componentes trocam quando estao dentro da moldura.</summary>
    private static readonly (string Key, string Frame)[] FrameTones =
    {
        ("Fundo", "Moldura"), ("Tinta", "MolduraTinta"), ("Apagado", "MolduraApagado"),
        ("Inativo", "MolduraInativo"), ("Linha", "MolduraLinha"), ("Realce", "MolduraRealce"), ("Suave", "MolduraRealce"),
    };

    private static AppTheme _theme = AppTheme.Light;
    private static AccentColor _accent = AccentColor.Blue;
    private static ResourceDictionary? _day;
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
        // Sobre a moldura da Noite o Azul LN so tem 2,85:1: o anel de foco usa a luz clara.
        resources["MolduraFoco"] = Frozen(dark ? night : light);
        Changed?.Invoke();
    }

    /// <summary>
    /// Dentro da moldura (haste e pe) os componentes usam os tons da moldura: grava-os nos
    /// recursos do elemento, por cima dos do tema. A placa Noite (barra compacta) usa os
    /// da moldura do tema Dia nos dois temas.
    /// </summary>
    public static void Dress(FrameworkElement element, bool plate = false)
    {
        var from = plate ? _day ??= Palette("Dia") : Application.Current.Resources;
        foreach (var (key, frame) in FrameTones) element.Resources[key] = from[frame];
        // A moldura e escura tambem no Dia: a luz como texto e sempre a clara.
        element.Resources["LuzTexto"] = Frozen(Lights[_accent].TextNight);
        // A dica e uma placa escura: sobre a moldura e sobre o jogo, so o contorno branco a separa do fundo.
        element.Resources["DicaContorno"] = from["MolduraTinta"];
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
