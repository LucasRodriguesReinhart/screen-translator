using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Onde as dicas abrem: coladas no controle, nunca na ponta do mouse. A distancia e o
/// VerticalOffset da dica (4 px no tema). Abrem meio segundo depois de o mouse parar.
/// </summary>
public static class Tips
{
    static Tips()
    {
        ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(500));
        // A dica fica fora da arvore do dono: a cor do contorno, que muda na moldura, e buscada onde ela esta pendurada.
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((sender, _) =>
        {
            var tip = (ToolTip)sender;
            if (tip.PlacementTarget is FrameworkElement owner) tip.Resources["DicaContorno"] = owner.TryFindResource("DicaContorno");
        }));
    }

    /// <summary>Embaixo do controle, as bordas esquerdas no mesmo prumo; sem lugar embaixo, em cima.</summary>
    public static readonly CustomPopupPlacementCallback Below = (popup, target, gap) => new[] { At(0, target.Height + gap.Y), At(0, -popup.Height - gap.Y) };

    /// <summary>Botoes da janela: embaixo, as bordas direitas no mesmo prumo.</summary>
    public static readonly CustomPopupPlacementCallback BelowRight = (popup, target, gap) => new[] { At(target.Width - popup.Width, target.Height + gap.Y) };

    /// <summary>A menos de 60 px do fim da janela (o pe, a barra de baixo de uma pagina): em cima, a esquerda ou a direita como o controle.</summary>
    public static readonly CustomPopupPlacementCallback Above = (popup, _, gap) => new[] { At(0, -popup.Height - gap.Y) };
    public static readonly CustomPopupPlacementCallback AboveRight = (popup, target, gap) => new[] { At(target.Width - popup.Width, -popup.Height - gap.Y) };

    private static CustomPopupPlacement At(double x, double y) => new(new Point(x, y), PopupPrimaryAxis.Horizontal);

    /// <summary>Num texto que termina em reticencias: o texto inteiro vira a dica, que so abre quando ele nao coube.</summary>
    public static readonly DependencyProperty WholeProperty = DependencyProperty.RegisterAttached("Whole", typeof(bool), typeof(Tips), new PropertyMetadata(OnWhole));

    public static bool GetWhole(DependencyObject o) => (bool)o.GetValue(WholeProperty);
    public static void SetWhole(DependencyObject o, bool value) => o.SetValue(WholeProperty, value);

    private static void OnWhole(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var text = (TextBlock)o;
        text.ToolTipOpening -= OnOpening;
        BindingOperations.ClearBinding(text, FrameworkElement.ToolTipProperty);
        if (e.NewValue is not true) return;
        text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = text });
        text.ToolTipOpening += OnOpening;
    }

    private static void OnOpening(object sender, ToolTipEventArgs e) => e.Handled = !IsCut((TextBlock)sender);

    /// <summary>O texto, numa linha so, e mais largo que o lugar dele.</summary>
    internal static bool IsCut(TextBlock text)
    {
        var whole = new FormattedText(text.Text, CultureInfo.CurrentUICulture, text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(text).PixelsPerDip);
        return whole.WidthIncludingTrailingWhitespace > text.ActualWidth;
    }
}
