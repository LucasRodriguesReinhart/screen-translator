using System.Windows;

namespace TelaTradutor.App;

/// <summary>Frase de apoio de uma opcao: os modelos da caixa de marcar e da chave a mostram embaixo do nome.</summary>
public static class Field
{
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Field));

    public static string? GetHint(DependencyObject o) => (string?)o.GetValue(HintProperty);
    public static void SetHint(DependencyObject o, string? value) => o.SetValue(HintProperty, value);
}
