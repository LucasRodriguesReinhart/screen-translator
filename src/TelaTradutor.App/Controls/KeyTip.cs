using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Dica de um botao que tambem tem atalho: o que ele faz e, a direita, as teclas. O atalho so aparece se funciona.</summary>
public sealed class KeyTip : ToolTip
{
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Keys _keys = new() { Margin = new Thickness(10, 0, 0, 0) };

    public KeyTip()
    {
        SetResourceReference(StyleProperty, typeof(ToolTip));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { _text, _keys } };
        // A dica e uma placa Noite nos dois temas: as teclas usam os tons da placa.
        ThemeManager.Dress(row, plate: true);
        Content = row;
    }

    public string Text { get => _text.Text; set => _text.Text = value; }
    public string Combo { set => _keys.Combo = value; }

    /// <summary>Falso quando outro programa ficou com o atalho.</summary>
    public bool Works { get => _keys.Visibility == Visibility.Visible; set => _keys.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
}
