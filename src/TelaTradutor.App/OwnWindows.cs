using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TelaTradutor.Core.Capture;

namespace TelaTradutor.App;

/// <summary>
/// Conta ao motor quais janelas sao do programa: as animacoes delas nao sao mudanca de tela
/// (fariam o leitor trabalhar a toa). Listas suspensas, dicas e menus tambem sao janelas do
/// Windows, criadas a cada abertura; o WPF avisa quando o conteudo delas entra em uma.
/// </summary>
internal static class OwnWindows
{
    private static readonly HashSet<IntPtr> Known = new();
    private static bool _watching;

    public static void Watch()
    {
        if (_watching) return;
        _watching = true;
        foreach (var type in new[] { typeof(Window), typeof(ToolTip), typeof(ContextMenu), typeof(ComboBoxItem) })
            EventManager.RegisterClassHandler(type, FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded));
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (PresentationSource.FromVisual((FrameworkElement)sender) is not HwndSource source) return;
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
