using System.Windows.Controls;
using TelaTradutor.App;
using TelaTradutor.Core;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class DiagnosticsRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open();
        window.Navigate(ShellPage.Diagnostics);
        var page = (DiagnosticsPage)((ContentControl)window.FindName("Host")).Content;
        Pump(500);
        sheet.Shot("diagnostico-4", host);

        // Medicoes inventadas, na ordem de grandeza das de verdade.
        var random = new Random(8);
        foreach (var (stage, typical) in new[] { (Stage.Capture, 4.0), (Stage.Detect, 21), (Stage.Recognize, 34), (Stage.Translate, 260), (Stage.Layout, 2), (Stage.Total, 64) })
            for (int i = 0; i < 40; i++) sheet.Diagnostics.Record(stage, typical * (0.8 + random.NextDouble() * 0.6));
        sheet.Diagnostics.Log("Reconhecimento carregado ao abrir o programa em 2140 ms.");
        sheet.Diagnostics.Log("Captura: DXGI Desktop Duplication em DISPLAY1.");
        sheet.Diagnostics.Log("Google: resposta lenta (1,9 s). O MyMemory ficou de reserva.");

        ShellRender.Talk(window);
        // Fora da tela nao ha relogio: a pagina e atualizada na mao.
        page.Refresh();
        for (int i = 0; i < 3; i++)
        {
            page.OpenPage(i);
            Pump(i == 0 ? 900 : 200);
            sheet.Shot($"diagnostico-{i + 1}", host);
        }
    }
}
