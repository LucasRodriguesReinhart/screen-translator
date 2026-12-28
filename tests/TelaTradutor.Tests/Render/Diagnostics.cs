using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class DiagnosticsRender
{
    private static RegionReport Text(int id, string original, string? translation, string status, string? reason, float confidence, string? language) =>
        new(id, new RectI(60, 40 * id, 200, 30), original, translation, status, reason, confidence, language);

    private static readonly RegionReport[] Texts =
    {
        Text(1, "メニュー", "Menu", "Exibido", null, .98f, "ja"), Text(2, "120/120", null, "Rejeitado", "Somente números ou símbolos", .99f, null),
        Text(3, "北の森へ向かおう。", "Vamos para a floresta do norte.", "Exibido", null, .96f, "ja"), Text(4, "クエスト", null, "Rejeitado", "Cortado pela janela do TelaTradutor", .97f, null),
        Text(5, "菜单", "Menu", "Exibido", null, .98f, "zh"), Text(6, "드디어 만났네요.", "Finalmente nos encontramos.", "Exibido", null, .97f, "ko"),
        Text(7, "ずっと探して", null, "Reconhecido", "Esperando a fala terminar de aparecer", .91f, null), Text(8, "セーブ", "Salvar", "Não exibido", "Sem espaço para uma legenda legível", .95f, "ja"),
        Text(9, "大事な話がある。", "Tenho uma coisa importante para dizer.", "Exibido", null, .94f, "ja"), Text(10, "装備を変更する", null, "Traduzindo", null, .98f, null),
    };

    private static readonly Snapshot Reading = Live(4) with { Blocks = 10, Translated = 6, Displayed = 5, Pending = 1, Regions = Texts };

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
        sheet.Diagnostics.Log("Reconhecimento carregado ao abrir o programa em 412 ms.");
        sheet.Diagnostics.Log("Traduções guardadas: 1284 carregadas.");
        sheet.Diagnostics.Log("O tradutor devolveu resposta vazia para um trecho de 14 caracteres.");
        sheet.Diagnostics.Log("Falha no ciclo: TimeoutException: A captura não respondeu a tempo.\n   at TelaTradutor.Core.Pipeline.LiveTranslator.Cycle()\n" +
                              "   at System.Runtime.CompilerServices.TaskAwaiter.HandleNonSuccessAndDebuggerNotification(Task task, ConfigureAwaitOptions options)");
        sheet.Diagnostics.Log("O ciclo demorou para encerrar.");

        void Shot(string name, int tab)
        {
            page.OpenPage(tab);
            // Fora da tela nao ha relogio: a pagina e atualizada na mao.
            page.Refresh();
            Pump(200);
            sheet.Shot(name, host);
        }

        window.Show(Reading);
        Pump(1000);
        Shot("diagnostico-1", 0);
        Shot("diagnostico-4", 1);
        Shot("diagnostico-6", 2);
        // Um registro comprido abre no fim, onde estao as linhas mais novas.
        for (int i = 0; i < 12; i++) sheet.Diagnostics.Log($"O tradutor devolveu resposta vazia para um trecho de {9 + i} caracteres.");
        var (other, otherHost) = sheet.Open(ShellRender.Game);
        var fresh = Open(other);
        other.Show(Reading);
        fresh.Refresh();
        fresh.OpenPage(2);
        Pump(1000);
        sheet.Shot("diagnostico-7", otherHost);

        var table = (DataGrid)page.FindName("Regions");
        table.SelectedIndex = 7;
        ((CheckBox)page.FindName("Freeze")).IsChecked = true;
        Shot("diagnostico-3", 0);
        HiddenWindows.Find<ScrollViewer>(table).First().ScrollToBottom();
        Shot("diagnostico-3", 0);
        ((CheckBox)page.FindName("Freeze")).IsChecked = false;
        table.SelectedIndex = -1;
        HiddenWindows.Find<ScrollViewer>(table).First().ScrollToTop();

        window.Show(Reading with
        {
            Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão. Verifique a internet.", Blocks = 3, Displayed = 0, Translated = 0, Failed = 2,
            Regions = new[]
            {
                Texts[0] with { Status = "Falhou", Translation = null, Reason = "Google: sem conexão. Verifique a internet.", Language = null },
                Text(2, "やっと会えたね。", null, "Falhou", "Google: sem conexão. Verifique a internet.", .97f, null), Texts[9],
            },
        });
        Shot("diagnostico-8", 0);
        ((Notice)page.FindName("Notice")).Say("Área de transferência ocupada. Tente de novo.", problem: true);
        Shot("diagnostico-aviso", 0);

        // Janela maior: so o painel cresce; a tabela ordenada pela certeza.
        (window, host) = sheet.Open(ShellRender.Game, 1060, 724);
        page = Open(window);
        window.Show(Reading with { Blocks = 8, Displayed = 6, Regions = Texts.Where(text => text.Id is not (2 or 7 or 8)).Append(Text(11, "Press any button to continue", "Aperte qualquer botão para continuar", "Exibido", null, .99f, "en")).ToArray() });
        Pump(1000);
        table = (DataGrid)page.FindName("Regions");
        table.Items.SortDescriptions.Add(new SortDescription("Confidence", ListSortDirection.Ascending));
        table.Columns[3].SortDirection = ListSortDirection.Ascending;
        Shot("diagnostico-10", 0);

        // Janela muito maior: as listas param em 1100 px e a barra de rolagem continua na borda.
        foreach (var tab in new[] { 0, 1 })
        {
            (window, host) = sheet.Open(ShellRender.Game, 1600, 724);
            page = Open(window);
            window.Show(Reading);
            Pump(1000);
            Shot(tab == 0 ? "diagnostico-grande" : "diagnostico-grande-tempos", tab);
        }

        // A menor janela permitida: os numeros encolhem e o Desempenho fica sem Media e Amostras.
        (window, host) = sheet.Open(ShellRender.Game, 800, 540);
        page = Open(window);
        window.Show(Reading with { CaptureFailures = 2, CaptureUnstable = true, Pending = 12, Failed = 10 });
        Pump(1000);
        Shot("diagnostico-11", 0);
        window.Show(Reading with { Blocks = 128, Translated = 126, Displayed = 126 });
        Shot("diagnostico-12", 1);
    }

    private static DiagnosticsPage Open(MainWindow window)
    {
        window.Navigate(ShellPage.Diagnostics);
        return (DiagnosticsPage)((ContentControl)window.FindName("Host")).Content;
    }
}
