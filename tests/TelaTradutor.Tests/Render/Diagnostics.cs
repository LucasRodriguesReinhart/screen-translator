using System.ComponentModel;
using System.Windows.Controls;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class DiagnosticsRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open(ShellRender.Game);
        var page = Open(window);
        Pump(500);
        sheet.Shot("diagnostico-9", host);

        // Medicoes inventadas, na ordem de grandeza das de verdade.
        var random = new Random(8);
        foreach (var (stage, typical, count) in new[] { (Stage.Capture, 3.0, 390), (Stage.Detect, 36, 290), (Stage.Recognize, 70, 290), (Stage.Translate, 90, 86), (Stage.Layout, 1, 280), (Stage.Total, 200, 86) })
            for (int i = 0; i < count; i++) sheet.Diagnostics.Record(stage, typical * (0.7 + Math.Pow(random.NextDouble(), 2) * 1.2));
        sheet.Diagnostics.Log("Reconhecimento carregado ao abrir o programa em 2140 ms.");
        sheet.Diagnostics.Log("Captura: DXGI Desktop Duplication em DISPLAY1.");
        sheet.Diagnostics.Log("Falha no ciclo: TimeoutException: A captura não respondeu a tempo.\n   at TelaTradutor.Core.Pipeline.LiveTranslator.Cycle()\n" +
                              "   at System.Runtime.CompilerServices.TaskAwaiter.HandleNonSuccessAndDebuggerNotification(Task task, ConfigureAwaitOptions options)");
        sheet.Diagnostics.Log("Google: resposta lenta (1,9 s). O MyMemory ficou de reserva.");

        void Shot(string name, int tab)
        {
            page.OpenPage(tab);
            // Fora da tela nao ha relogio: a pagina e atualizada na mao.
            page.Refresh();
            Pump(200);
            sheet.Shot(name, host);
        }

        window.Show(Live(4) with { Pending = 1 });
        Pump(1000);
        Shot("diagnostico-1", 0);
        Shot("diagnostico-4", 1);
        Shot("diagnostico-6", 2);

        var table = (DataGrid)page.FindName("Regions");
        table.SelectedIndex = 1;
        ((CheckBox)page.FindName("Freeze")).IsChecked = true;
        Shot("diagnostico-3", 0);
        ((CheckBox)page.FindName("Freeze")).IsChecked = false;
        table.SelectedIndex = -1;

        window.Show(Live(4) with
        {
            Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão. Verifique a internet.", Displayed = 0, Translated = 0, Failed = 5,
            Regions = Live(4).Regions.Select(r => r.Status == "Rejeitado" ? r : r with { Status = "Falhou", Translation = null, Reason = "Google: sem conexão. Verifique a internet." }).ToArray(),
        });
        Shot("diagnostico-8", 0);

        // Janela maior: so o painel cresce; a tabela ordenada pela certeza.
        (window, host) = sheet.Open(ShellRender.Game, 1060, 724);
        page = Open(window);
        window.Show(Live(4));
        Pump(1000);
        table = (DataGrid)page.FindName("Regions");
        table.Items.SortDescriptions.Add(new SortDescription("Confidence", ListSortDirection.Descending));
        table.Columns[3].SortDirection = ListSortDirection.Descending;
        Shot("diagnostico-10", 0);

        // A menor janela permitida: os numeros encolhem e o Desempenho fica sem Media e Amostras.
        (window, host) = sheet.Open(ShellRender.Game, 800, 540);
        page = Open(window);
        window.Show(Live(4));
        Pump(1000);
        Shot("diagnostico-11", 0);
        Shot("diagnostico-12", 1);
    }

    private static DiagnosticsPage Open(MainWindow window)
    {
        window.Navigate(ShellPage.Diagnostics);
        return (DiagnosticsPage)((ContentControl)window.FindName("Host")).Content;
    }
}
