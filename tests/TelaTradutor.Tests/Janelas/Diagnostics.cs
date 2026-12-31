using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A pagina de diagnostico: numeros, tabela e o descanso enquanto ninguem olha.</summary>
internal static class DiagnosticsScenarios
{
    internal static Snapshot Reading(int blocks, params RegionReport[] regions) => new()
    {
        State = EngineState.Running, Blocks = blocks, Translated = blocks - 1, Displayed = blocks - 1, CaptureStatus = "DXGI Desktop Duplication",
        Device = "GPU (DirectML), modelo preciso", TranslatorName = "Google (gratuito, não oficial)", Translator = ServiceHealth.Online, Regions = regions,
    };

    public static void Run(Bench bench)
    {
        Test("diagnostico: mostra os numeros, congela a lista e so trabalha enquanto esta a vista", () =>
        {
            var low = new RegionReport(1, new RectI(60, 600, 700, 40), "昨日の夜", "Ontem à noite", "Exibido", null, 0.98f, "ja");
            var high = new RegionReport(2, new RectI(60, 60, 90, 30), "はじめから", "Novo jogo", "Exibido", null, 0.97f, "ja");
            var number = new RegionReport(3, new RectI(60, 100, 90, 30), "120 / 300", null, "Rejeitado", "Só números", 0.99f, null);
            bench.Diagnostics.Record(Stage.Recognize, 42);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            bench.Diagnostics.Log("Falha de teste", new IOException($"The process cannot access the file '{home}\\AppData\\settings.json'"));
            var page = new DiagnosticsPage(bench.Diagnostics);
            var window = Host(page);
            window.Show();
            Pump(80);
            string Text(string name) => ((TextBlock)page.FindName(name)).Text;
            var regions = (DataGrid)page.FindName("Regions");

            Equal("Desligada", Text("CaptureText"), "desligado: detalhes");
            Equal("Tradução desligada", Text("EmptyTitle"), "desligado: a tabela vazia diz o que vai aparecer");
            Brush Tone(string key) => (Brush)page.FindResource(key);
            Assert(ReferenceEquals(Tone("Tinta"), ((TextBlock)page.FindName("Displayed")).Foreground), "zerado, nenhum numero aceso");

            var freeze = (CheckBox)page.FindName("Freeze");
            Assert(freeze.IsVisible && !freeze.IsEnabled, "sem textos, nada para congelar");

            page.Enter();
            page.Update(Reading(12, low, high, number) with { CaptureFailures = 2, Pending = 1, Failed = 3, TranslatorError = "Google: sem conexão." });
            Equal("12", Text("Blocks"), "lidos");
            Assert(freeze.IsEnabled, "com textos, da para congelar");
            page.OpenPage(1);
            Assert(!freeze.IsVisible, "congelar e so da aba dos textos");
            page.OpenPage(0);
            Equal("11", Text("Translated"), "traduzidos");
            Equal("11", Text("Displayed"), "na tela");
            Assert(ReferenceEquals(Tone("LuzTexto"), ((TextBlock)page.FindName("Displayed")).Foreground), "com legenda na tela, so esse numero acende");
            Equal("1", Text("Hidden_"), "sem exibir");
            Assert(Text("CaptureText").Contains("DXGI") && Text("TranslatorText").Contains("Google"), "detalhes: " + Text("CaptureText") + " / " + Text("TranslatorText"));
            Equal("2 falhas", Text("CaptureNote"), "falhas da captura");
            Equal("1 na fila · 3 com falha", Text("TranslatorNote"), "pendencias do tradutor");
            Equal("Erro do tradutor: Google: sem conexão.", Text("ErrorText"), "o erro ganha uma linha");
            Equal(Visibility.Visible, ((FrameworkElement)page.FindName("ErrorRow")).Visibility, "linha do erro");
            Equal(Visibility.Collapsed, ((FrameworkElement)page.FindName("Empty")).Visibility, "com textos, a tabela aparece");
            Equal(3, regions.Items.Count, "linhas");
            Equal("はじめから", ((RegionReport)regions.Items[0]).Original, "de cima para baixo, como na tela");
            // O motivo e a segunda linha do texto que tem um.
            regions.UpdateLayout();
            var reasons = Find<TextBlock>(regions).Where(block => block.Text == "Só números" && block.IsVisible).ToList();
            Equal(1, reasons.Count, "motivo na segunda linha");
            // A linha escolhida ganha a cor bem clara no fundo, e o texto continua o mesmo.
            regions.SelectedIndex = 1;
            Pump(40);
            var chosen = (DataGridRow)regions.ItemContainerGenerator.ContainerFromIndex(1);
            Assert(Find<Border>(chosen).Any(box => ReferenceEquals(Tone("Escolha"), box.Background)) && Find<TextBlock>(chosen).All(block => !ReferenceEquals(Tone("LuzTinta"), block.Foreground)), "a linha escolhida");
            regions.SelectedIndex = -1;
            // Varias linhas escolhidas (para copiar) continuam escolhidas quando a tabela muda.
            foreach (var row in new[] { high, number }) regions.SelectedItems.Add(row);
            page.Update(Reading(12, low with { Translation = "Na noite passada" }, high, number));
            page.Refresh();
            Equal("Novo jogo|120 / 300", string.Join("|", regions.SelectedItems.Cast<RegionReport>().Select(r => r.Translation ?? r.Original)), "as duas continuam escolhidas");
            regions.UnselectAll();
            // Os valores que nao cabem na janela estreita ficam inteiros na dica.
            Equal("GPU (DirectML), modelo preciso", (string)((TextBlock)page.FindName("ReadingText")).ToolTip, "dica da leitura");
            var timings = (ItemsControl)page.FindName("Timings");
            Equal(1, timings.Items.Count, "tempos por etapa");
            Equal("100 ms", Text("AxisEnd"), "o eixo vai ate a centena seguinte ao maior p95");
            var put = Notice.Put;
            string report = "";
            Notice.Put = text => report = text;
            try { Click(Find<Button>(page).First(b => b.Content as string == "Copiar relatório")); }
            finally { Notice.Put = put; }
            var notice = (Notice)page.FindName("Notice");
            Assert(report.Length > 0 && notice.IsVisible && !freeze.IsVisible, "copiar o relatorio avisa no lugar de congelar");
            Equal("Copiado.", notice.Text);
            Assert(report.Contains(@"%USERPROFILE%\AppData\settings.json") && !report.Contains(home, StringComparison.OrdinalIgnoreCase), "o relatorio que se compartilha nao leva a pasta da pessoa");
            foreach (var path in new[] { home.ToUpperInvariant() + @"\a.txt", home.Replace('\\', '/') + "/a.txt", @"C:\Users\FULANO~1\a.txt", "c:/users/Fulano de Tal/a.txt" })
                Equal("%USERPROFILE%" + path[^6..], DiagnosticsService.WithoutUserFolder(path));
            Equal(@"erro em D:\Jogos\Users.dat: não abriu", DiagnosticsService.WithoutUserFolder(@"erro em D:\Jogos\Users.dat: não abriu"), "o resto fica como e");
            string copied = page.TimingsText();
            Assert(copied.StartsWith("CPU do programa: ") && copied.Contains("média") && copied.Contains("amostras") && copied.Contains("42"), "copiar os tempos leva todas as colunas: " + copied);
            // Clicar num nome de coluna ordena, e a ordem continua valendo quando as linhas mudam.
            regions.Items.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(RegionReport.Confidence), System.ComponentModel.ListSortDirection.Descending));
            Equal("120 / 300", ((RegionReport)regions.Items[0]).Original, "ordenado pela certeza");
            page.Update(Reading(12, low, number));
            page.Refresh();
            Equal(2, regions.Items.Count, "linhas novas");
            Equal("120 / 300", ((RegionReport)regions.Items[0]).Original, "a ordem escolhida fica");
            Equal(Visibility.Collapsed, ((FrameworkElement)page.FindName("ErrorRow")).Visibility, "sem erro, a linha some");
            regions.Items.SortDescriptions.Clear();

            // Pela situacao, os motivos iguais ficam juntos; clicar de novo inverte.
            var small = number with { Id = 4, Original = "OK", Reason = "Texto curto demais", Bounds = new RectI(60, 10, 40, 20) };
            var other = number with { Id = 5, Original = "99", Bounds = new RectI(60, 300, 40, 20) };
            page.Update(Reading(12, small, number, low, other));
            page.Refresh();
            regions.UpdateLayout();
            var head = Find<System.Windows.Controls.Primitives.DataGridColumnHeader>(regions).First(h => h.Content as string == "Situação");
            Assert(regions.Columns.All(c => c.CanUserSort), "ordenar por qualquer coluna");
            // Um clique de verdade no nome da coluna, sem passar pelo mouse de quem usa o computador.
            void Sort() => typeof(System.Windows.Controls.Primitives.DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(head, null);
            string Order() { Pump(40); return string.Join("|", regions.Items.Cast<RegionReport>().Select(r => r.Original)); }
            Sort();
            Equal("昨日の夜|120 / 300|99|OK", Order(), "por situacao e motivo");
            Equal(System.ComponentModel.ListSortDirection.Ascending, regions.Columns[0].SortDirection!.Value, "a seta aparece");
            Sort();
            Equal("OK|120 / 300|99|昨日の夜", Order(), "invertido");
            regions.Items.SortDescriptions.Clear();
            regions.Columns[0].SortDirection = null;

            // Depois de entrar, quem atualiza e o relogio de 1 s.
            page.Update(Reading(7, low));
            Equal("12", Text("Blocks"), "espera o relogio");
            Pump(1300);
            Equal("7", Text("Blocks"), "o relogio atualiza a pagina a vista");
            Equal(1, regions.Items.Count, "linhas novas");

            ((CheckBox)page.FindName("Freeze")).IsChecked = true;
            page.Update(Reading(9, low, high));
            page.Refresh();
            Equal("9", Text("Blocks"), "os numeros continuam andando");
            Equal(1, regions.Items.Count, "a lista congelada nao muda");
            ((CheckBox)page.FindName("Freeze")).IsChecked = false;
            page.Refresh();
            Equal(2, regions.Items.Count, "descongelada, acompanha de novo");

            window.Hide();
            page.Update(Reading(3));
            Pump(1300);
            Equal("9", Text("Blocks"), "escondida, a pagina nao gasta nada");
            window.Close();
            bench.NoErrors();
        });
    }
}
