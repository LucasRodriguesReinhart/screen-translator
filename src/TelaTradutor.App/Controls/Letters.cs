using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// A letra de um texto lido, escolhida pelo idioma dele. Japones, chines e coreano dividem os mesmos
/// codigos de ideograma, mas cada um tem o seu desenho: a reserva unica do tema daria o japones a todos.
/// </summary>
public static class Letters
{
    public static readonly DependencyProperty LanguageProperty = DependencyProperty.RegisterAttached("Language", typeof(string), typeof(Letters),
        new PropertyMetadata(null, (o, e) => Choose((TextBlock)o, (string?)e.NewValue)));

    private static readonly Dictionary<string, FontFamily> Families = new();

    public static string? GetLanguage(DependencyObject o) => (string?)o.GetValue(LanguageProperty);
    public static void SetLanguage(DependencyObject o, string? value) => o.SetValue(LanguageProperty, value);

    private static void Choose(TextBlock block, string? language)
    {
        // A leitura diz so "zh"; quem escolheu o idioma na lista tem o codigo inteiro.
        var (tag, own) = language switch
        {
            "ja" => ("ja-JP", "Yu Gothic UI"),
            "zh-TW" => ("zh-TW", "Microsoft JhengHei UI"),
            "zh" or "zh-CN" => ("zh-CN", "Microsoft YaHei UI"),
            "ko" => ("ko-KR", "Malgun Gothic"),
            _ => (null, null),
        };
        if (tag == null || own == null)
        {
            block.ClearValue(FrameworkElement.LanguageProperty);
            block.ClearValue(TextBlock.FontFamilyProperty);
            return;
        }
        if (!Families.TryGetValue(own, out var family) && block.TryFindResource("LetraTexto") is FontFamily text)
            Families[own] = family = new FontFamily(text.BaseUri, text.Source.Split(',')[0] + ", " + own + ", Segoe UI");
        block.Language = XmlLanguage.GetLanguage(tag);
        if (family != null) block.FontFamily = family;
    }
}
