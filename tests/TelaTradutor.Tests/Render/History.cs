using System.Windows.Controls;
using TelaTradutor.App;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class HistoryRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open(ShellRender.Game);
        window.Session.Game.Open("Jogo de teste");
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

        // Corrigindo, e a linha ja corrigida.
        HiddenWindows.Press((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(3), System.Windows.Input.Key.F2);
        Pump(200);
        sheet.Shot("historico-corrigir", host);
        var field = HiddenWindows.Find<TextBox>(list).Single(box => ((Border)box.Parent).Visibility == System.Windows.Visibility.Visible);
        field.Text = "Esta porta não abre. Vamos procurar a chave.";
        HiddenWindows.Press(field, System.Windows.Input.Key.Enter);
        Pump(200);
        sheet.Shot("historico-corrigido", host);
        window.Session.Game.RemoveCorrection(((HistoryEntry)list.SelectedItem).Original, ((HistoryEntry)list.SelectedItem).Target);
        list.SelectedIndex = -1;

        search.Text = "floresta";
        list.SelectedIndex = 0;
        Pump(200);
        sheet.Shot("historico-2", host);

        search.Text = "dragão";
        Pump(200);
        sheet.Shot("historico-6", host);
    }
}
