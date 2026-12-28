using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TelaTradutor.App;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class SettingsRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open();
        window.Navigate(ShellPage.Settings);
        var page = (SettingsPage)((ContentControl)window.FindName("Host")).Content;
        for (int i = 0; i < 6; i++)
        {
            page.OpenPage(i);
            Pump(i == 0 ? 500 : 200);
            sheet.Shot($"ajustes-{i + 1}", host);
        }

        // Com mudanca por salvar: Descartar e Salvar aparecem na barra.
        page.OpenPage(1);
        ((Slider)page.FindName("FontScale")).Value = 1.3;
        ((CheckBox)page.FindName("ShowOriginal")).IsChecked = true;
        Pump(200);
        sheet.Shot("ajustes-7", host);
        ((Button)page.FindName("Discard")).RaiseEvent(new System.Windows.RoutedEventArgs(ButtonBase.ClickEvent));

        // O servico que pede chave.
        page.OpenPage(2);
        ((ComboBox)page.FindName("Provider")).SelectedIndex = 1;
        ((PasswordBox)page.FindName("ApiKey")).Password = "chave-inventada:fx";
        Pump(200);
        sheet.Shot("ajustes-8", host);
    }
}
