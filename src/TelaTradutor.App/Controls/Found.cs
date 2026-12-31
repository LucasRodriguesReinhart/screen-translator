using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace TelaTradutor.App;

/// <summary>
/// Texto de uma linha de lista com os trechos achados pela busca marcados: fundo na cor escolhida pela pessoa e a
/// letra na cor que se le sobre ela. O peso nao muda, entao nada sai do lugar.
/// </summary>
public static class Found
{
    public static readonly DependencyProperty TextProperty = Register<string?>("Text", null);
    public static readonly DependencyProperty SearchProperty = Register("Search", "");

    public static void SetText(TextBlock block, string? value) => block.SetValue(TextProperty, value);
    public static void SetSearch(TextBlock block, string? value) => block.SetValue(SearchProperty, value);

    private static DependencyProperty Register<T>(string name, T initial) =>
        DependencyProperty.RegisterAttached(name, typeof(T), typeof(Found), new PropertyMetadata(initial, (o, _) => Build((TextBlock)o)));

    private static void Build(TextBlock block)
    {
        // Celula que so usa o estilo (a hora) tem o proprio texto: nao mexe nela.
        if (block.GetValue(TextProperty) is not string text) return;
        string search = ((string?)block.GetValue(SearchProperty) ?? "").Trim();
        block.Inlines.Clear();
        int from = 0;
        while (search.Length > 0 && text.IndexOf(search, from, StringComparison.CurrentCultureIgnoreCase) is >= 0 and var at)
        {
            block.Inlines.Add(new Run(text[from..at]));
            var mark = new Run(text.Substring(at, search.Length));
            mark.SetResourceReference(TextElement.BackgroundProperty, "Luz");
            mark.SetResourceReference(TextElement.ForegroundProperty, "LuzTinta");
            block.Inlines.Add(mark);
            from = at + search.Length;
        }
        block.Inlines.Add(new Run(text[from..]));
    }
}
