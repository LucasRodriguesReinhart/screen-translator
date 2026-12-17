using System.Windows;
using Microsoft.Win32;
using TelaTradutor.Core;

namespace TelaTradutor.App;

/// <summary>Troca a paleta (clara ou escura) com o programa aberto.</summary>
public static class ThemeManager
{
    private static AppTheme _theme = AppTheme.Light;
    private static bool _watching;
    public static bool IsDark { get; private set; }

    /// <summary>A paleta mudou: quem anima cores precisa ler as novas.</summary>
    public static event Action? Changed;

    public static void Apply(AppTheme theme)
    {
        _theme = theme;
        bool dark = theme == AppTheme.Dark || theme == AppTheme.System && WindowsIsDark();
        Watch(theme == AppTheme.System);
        if (dark == IsDark) return;
        IsDark = dark;
        // A paleta e a primeira da lista em App.xaml.
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"/TelaTradutor;component/Palette.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative),
        };
        Changed?.Invoke();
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
        if (e.Category == UserPreferenceCategory.General) Application.Current?.Dispatcher.BeginInvoke(() => Apply(_theme));
    }
}
