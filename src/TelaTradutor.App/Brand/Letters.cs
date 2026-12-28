using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// A letra de um texto de jogo. O mesmo ideograma se desenha de um jeito em cada lingua: quem escolhe a
/// letra do Windows e o idioma da linha, nao a ordem das reservas do tema.
/// </summary>
public static class Letters
{
    private static readonly Dictionary<string, FontFamily> Faces = new()
    {
        ["ja"] = Face("Yu Gothic UI"), ["zh-CN"] = Face("Microsoft YaHei UI"), ["zh-TW"] = Face("Microsoft JhengHei UI"), ["ko"] = Face("Malgun Gothic"),
    };

    private static FontFamily Face(string own) => new($"/TelaTradutor;component/Fonts/#Archivo SemiBold, {own}, Segoe UI");

    /// <summary>Escreve no TextBlock o idioma do texto dele. As outras linguas ficam com a letra do tema.</summary>
    public static void Speak(TextBlock text, string? language)
    {
        if (language == null || !Faces.TryGetValue(language, out var face)) return;
        text.Language = XmlLanguage.GetLanguage(language);
        text.FontFamily = face;
    }
}
