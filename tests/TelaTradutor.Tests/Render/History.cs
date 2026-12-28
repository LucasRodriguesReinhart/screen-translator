using System.Windows.Controls;
using TelaTradutor.App;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class HistoryRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open(ShellRender.Game);
        window.Navigate(ShellPage.History);
        Pump(500);
        sheet.Shot("historico-3", host);

        ShellRender.Talk(window);
        Pump(500);
        var page = (HistoryPage)((ContentControl)window.FindName("Host")).Content;
        var list = (ListBox)page.FindName("List");
        var search = (TextBox)page.FindName("Search");
        list.SelectedIndex = 3;
        Pump(200);
        sheet.Shot("historico-1", host);

        search.Text = "floresta";
        list.SelectedIndex = 0;
        Pump(200);
        sheet.Shot("historico-2", host);

        search.Text = "dragão";
        Pump(200);
        sheet.Shot("historico-6", host);
    }
}
