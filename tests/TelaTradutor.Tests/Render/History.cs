using System.Windows.Controls;
using TelaTradutor.App;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class HistoryRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open();
        window.Navigate(ShellPage.History);
        Pump(500);
        sheet.Shot("historico-1", host);

        ShellRender.Talk(window);
        window.Show(Snapshot.Idle(EngineState.Off, ""));
        Pump(500);
        sheet.Shot("historico-2", host);

        var page = (HistoryPage)((ContentControl)window.FindName("Host")).Content;
        ((ListBox)page.FindName("List")).SelectedIndex = 1;
        Pump(200);
        sheet.Shot("historico-3", host);

        ((ListBox)page.FindName("List")).SelectedIndex = -1;
        ((TextBox)page.FindName("Search")).Text = "dragão";
        Pump(200);
        sheet.Shot("historico-4", host);
    }
}
