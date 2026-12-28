using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Um atalho escrito tecla por tecla: uma caixa com contorno para cada uma.</summary>
public sealed class Keys : StackPanel
{
    public Keys() => Orientation = Orientation.Horizontal;

    /// <summary>As teclas separadas por "+": "Ctrl+Alt+T".</summary>
    public string Combo
    {
        set
        {
            Children.Clear();
            foreach (var key in value.Split('+'))
            {
                var cap = new Border
                {
                    Margin = new Thickness(Children.Count > 0 ? 4 : 0, 0, 0, 0),
                    Child = new TextBlock { Text = key, FontSize = 14.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };
                cap.SetResourceReference(StyleProperty, "KeyCap");
                Children.Add(cap);
            }
        }
    }

    /// <summary>Outro programa ja usa o atalho: as teclas ganham contorno Coral.</summary>
    public bool Busy
    {
        set
        {
            foreach (Border cap in Children)
                if (value) cap.SetResourceReference(Border.BorderBrushProperty, "Problema");
                else cap.ClearValue(Border.BorderBrushProperty);
        }
    }
}
