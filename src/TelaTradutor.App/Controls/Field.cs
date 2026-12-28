using System.Windows;

namespace TelaTradutor.App;

/// <summary>O que os modelos do tema leem alem das propriedades de cada controle.</summary>
public static class Field
{
    /// <summary>Frase de apoio de uma opcao: os modelos da caixa de marcar e da chave a mostram embaixo do nome.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Field));
    /// <summary>Botao marcado (neutro ou de icone): fica cheio de Tinta enquanto o que ele liga esta valendo.</summary>
    public static readonly DependencyProperty MarkedProperty = DependencyProperty.RegisterAttached("Marked", typeof(bool), typeof(Field));
    /// <summary>Botao de icone aceso: cheio de Luz. So um por vez, como tudo o que acende.</summary>
    public static readonly DependencyProperty LitProperty = DependencyProperty.RegisterAttached("Lit", typeof(bool), typeof(Field));

    public static string? GetHint(DependencyObject o) => (string?)o.GetValue(HintProperty);
    public static void SetHint(DependencyObject o, string? value) => o.SetValue(HintProperty, value);
    public static bool GetMarked(DependencyObject o) => (bool)o.GetValue(MarkedProperty);
    public static void SetMarked(DependencyObject o, bool value) => o.SetValue(MarkedProperty, value);
    public static bool GetLit(DependencyObject o) => (bool)o.GetValue(LitProperty);
    public static void SetLit(DependencyObject o, bool value) => o.SetValue(LitProperty, value);
}
