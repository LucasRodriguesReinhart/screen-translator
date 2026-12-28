using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using TelaTradutor.Core.Capture;

namespace TelaTradutor.App;

/// <summary>
/// Conta ao motor quais janelas sao do programa: as mudancas nelas nao sao mudanca de tela
/// (fariam o leitor trabalhar a toa). Listas suspensas, dicas e menus tambem sao janelas do
/// Windows, criadas a cada abertura.
/// </summary>
public static class OwnWindows
{
    private static readonly HashSet<IntPtr> Known = new();
    private static bool _watching;

    public static void Watch()
    {
        if (_watching) return;
        _watching = true;
        var handler = new RoutedEventHandler((sender, _) => Count((Visual)sender));
        // O Loaded so chega a janela que tem quem o assine nela; a primeira medida chega a todas.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((sender, _) => Count((Visual)sender)));
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, handler);
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, handler);
    }

    /// <summary>No Popup de um modelo (a lista da ComboBox): a janela dele conta enquanto esta aberta.</summary>
    public static readonly DependencyProperty CountedProperty = DependencyProperty.RegisterAttached("Counted", typeof(bool), typeof(OwnWindows),
        new PropertyMetadata((o, _) => ((Popup)o).Opened += (sender, _) => Count(((Popup)sender!).Child)));

    public static bool GetCounted(Popup popup) => (bool)popup.GetValue(CountedProperty);
    public static void SetCounted(Popup popup, bool value) => popup.SetValue(CountedProperty, value);

    private static void Count(Visual content)
    {
        if (PresentationSource.FromVisual(content) is not HwndSource source) return;
        var handle = source.Handle;
        if (handle == IntPtr.Zero || !Known.Add(handle)) return;
        DesktopInfo.RegisterOwn(handle);
        source.Disposed += (_, _) =>
        {
            Known.Remove(handle);
            DesktopInfo.UnregisterOwn(handle);
        };
    }
}
