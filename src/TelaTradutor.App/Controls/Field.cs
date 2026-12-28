using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace TelaTradutor.App;

/// <summary>O que os modelos do tema leem alem das propriedades de cada controle.</summary>
public static class Field
{
    /// <summary>Frase de apoio de uma opcao: os modelos da caixa de marcar e da chave a mostram embaixo do nome.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Field));
    /// <summary>Texto de exemplo: num campo vazio, ou numa lista suspensa sem escolha.</summary>
    public static readonly DependencyProperty ExampleProperty = DependencyProperty.RegisterAttached("Example", typeof(string), typeof(Field));
    /// <summary>Botao marcado (neutro ou de icone): fica cheio de Tinta enquanto o que ele liga esta valendo.</summary>
    public static readonly DependencyProperty MarkedProperty = DependencyProperty.RegisterAttached("Marked", typeof(bool), typeof(Field));
    /// <summary>Botao de icone aceso: cheio de Luz. So um por vez, como tudo o que acende.</summary>
    public static readonly DependencyProperty LitProperty = DependencyProperty.RegisterAttached("Lit", typeof(bool), typeof(Field));
    /// <summary>Item do menu com mudanca por salvar na pagina dele.</summary>
    public static readonly DependencyProperty PendingProperty = DependencyProperty.RegisterAttached("Pending", typeof(bool), typeof(Field));
    /// <summary>Campo com erro: contorno na cor Problema.</summary>
    public static readonly DependencyProperty WrongProperty = DependencyProperty.RegisterAttached("Wrong", typeof(bool), typeof(Field));
    /// <summary>Lista suspensa que abre para cima, como as dos idiomas, que ficam no fim da pagina.</summary>
    public static readonly DependencyProperty OpensUpProperty = DependencyProperty.RegisterAttached("OpensUp", typeof(bool), typeof(Field));
    /// <summary>Campo de busca: com algo escrito, ganha o X que limpa.</summary>
    public static readonly DependencyProperty ClearableProperty = DependencyProperty.RegisterAttached("Clearable", typeof(bool), typeof(Field));
    /// <summary>O foco chegou pelo teclado: mostra o anel. O mouse e o programa tambem dao foco, mas sem anel.</summary>
    public static readonly DependencyProperty RingedProperty = DependencyProperty.RegisterAttached("Ringed", typeof(bool), typeof(Field));
    /// <summary>Ha algo escrito no campo de texto ou de senha.</summary>
    public static readonly DependencyProperty FilledProperty = DependencyProperty.RegisterAttached("Filled", typeof(bool), typeof(Field));

    /// <summary>Apaga o que esta escrito no campo e deixa o cursor nele.</summary>
    public static readonly RoutedCommand Clear = new(nameof(Clear), typeof(Field));

    /// <summary>De um passo para cinco: quanto Page Up e Page Down andam num deslizante.</summary>
    public static readonly IValueConverter FiveSteps = new Times(5);

    static Field()
    {
        // O FocusVisualStyle do WPF nao serve a estes: num campo clicado ele nao aparece nem no teclado, e nos
        // outros daria a volta na linha inteira, e nao no quadrado, na chave ou no botao do deslizante.
        foreach (var type in new[] { typeof(TextBox), typeof(PasswordBox), typeof(CheckBox), typeof(Slider), typeof(DataGridRow) })
        {
            EventManager.RegisterClassHandler(type, Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnFocus), true);
            EventManager.RegisterClassHandler(type, Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnBlur), true);
        }
        EventManager.RegisterClassHandler(typeof(TextBox), System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((sender, _) => SetFilled((TextBox)sender, ((TextBox)sender).Text.Length > 0)), true);
        EventManager.RegisterClassHandler(typeof(PasswordBox), PasswordBox.PasswordChangedEvent,
            new RoutedEventHandler((sender, _) => SetFilled((PasswordBox)sender, ((PasswordBox)sender).SecurePassword.Length > 0)), true);
        CommandManager.RegisterClassCommandBinding(typeof(TextBox), new CommandBinding(Clear, (sender, _) =>
        {
            ((TextBox)sender).Clear();
            ((TextBox)sender).Focus();
        }));
    }

    private static void OnFocus(object sender, KeyboardFocusChangedEventArgs e) => SetRinged((DependencyObject)sender, InputManager.Current.MostRecentInputDevice is KeyboardDevice);

    private static void OnBlur(object sender, KeyboardFocusChangedEventArgs e) => SetRinged((DependencyObject)sender, false);

    public static string? GetHint(DependencyObject o) => (string?)o.GetValue(HintProperty);
    public static void SetHint(DependencyObject o, string? value) => o.SetValue(HintProperty, value);
    public static string? GetExample(DependencyObject o) => (string?)o.GetValue(ExampleProperty);
    public static void SetExample(DependencyObject o, string? value) => o.SetValue(ExampleProperty, value);
    public static bool GetMarked(DependencyObject o) => (bool)o.GetValue(MarkedProperty);
    public static void SetMarked(DependencyObject o, bool value) => o.SetValue(MarkedProperty, value);
    public static bool GetLit(DependencyObject o) => (bool)o.GetValue(LitProperty);
    public static void SetLit(DependencyObject o, bool value) => o.SetValue(LitProperty, value);
    public static bool GetPending(DependencyObject o) => (bool)o.GetValue(PendingProperty);
    public static void SetPending(DependencyObject o, bool value) => o.SetValue(PendingProperty, value);
    public static bool GetWrong(DependencyObject o) => (bool)o.GetValue(WrongProperty);
    public static void SetWrong(DependencyObject o, bool value) => o.SetValue(WrongProperty, value);
    public static bool GetOpensUp(DependencyObject o) => (bool)o.GetValue(OpensUpProperty);
    public static void SetOpensUp(DependencyObject o, bool value) => o.SetValue(OpensUpProperty, value);
    public static bool GetClearable(DependencyObject o) => (bool)o.GetValue(ClearableProperty);
    public static void SetClearable(DependencyObject o, bool value) => o.SetValue(ClearableProperty, value);
    public static bool GetRinged(DependencyObject o) => (bool)o.GetValue(RingedProperty);
    public static void SetRinged(DependencyObject o, bool value) => o.SetValue(RingedProperty, value);
    public static bool GetFilled(DependencyObject o) => (bool)o.GetValue(FilledProperty);
    public static void SetFilled(DependencyObject o, bool value) => o.SetValue(FilledProperty, value);

    private sealed class Times(double factor) : IValueConverter
    {
        public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) => (double)value * factor;
        public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
