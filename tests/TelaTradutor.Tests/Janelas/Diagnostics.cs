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
            var page = new DiagnosticsPage(bench.Diagnostics);
            var window = Host(page);
            window.Show();
            Pump(80);
            string Text(string name) => ((TextBlock)page.FindName(name)).Text;
            var regions = (DataGrid)page.FindName("Regions");

            Equal("Desligada", Text("CaptureText"), "desligado: detalhes");
            Equal("TRADUÇÃO DESLIGADA", Text("EmptyTitle"), "desligado: a tabela vazia diz o que vai aparecer");
            Brush Tone(string key) => (Brush)page.FindResource(key);
            Assert(ReferenceEquals(Tone("Tinta"), ((TextBlock)page.FindName("Displayed")).Foreground), "zerado, nenhum numero aceso");

            page.Enter();
            page.Update(Reading(12, low, high, number) with { CaptureFailures = 2, Pending = 1, Failed = 3, TranslatorError = "Google: sem conexão." });
            Equal("12", Text("Blocks"), "lidos");
            Equal("11", Text("Translated"), "traduzidos");
            Equal("11", Text("Displayed"), "na tela");
            Assert(ReferenceEquals(Tone("Luz"), ((TextBlock)page.FindName("Displayed")).Foreground), "com legenda na tela, so esse numero acende");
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
            // A linha escolhida inverte inteira: fundo de Tinta e todo o texto na cor do Fundo.
            regions.SelectedIndex = 1;
            Pump(40);
            var chosen = (DataGridRow)regions.ItemContainerGenerator.ContainerFromIndex(1);
            Assert(Find<TextBlock>(chosen).All(block => ReferenceEquals(Tone("Fundo"), block.Foreground)), "texto da linha escolhida");
            regions.SelectedIndex = -1;
            var timings = (ItemsControl)page.FindName("Timings");
            Equal(1, timings.Items.Count, "tempos por etapa");
            Equal("100 ms", Text("AxisEnd"), "o eixo vai ate a centena seguinte ao maior p95");
            // Clicar num nome de coluna ordena, e a ordem continua valendo quando as linhas mudam.
            regions.Items.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(RegionReport.Confidence), System.ComponentModel.ListSortDirection.Descending));
            Equal("120 / 300", ((RegionReport)regions.Items[0]).Original, "ordenado pela certeza");
            page.Update(Reading(12, low, number));
            page.Refresh();
            Equal(2, regions.Items.Count, "linhas novas");
            Equal("120 / 300", ((RegionReport)regions.Items[0]).Original, "a ordem escolhida fica");
            Equal(Visibility.Collapsed, ((FrameworkElement)page.FindName("ErrorRow")).Visibility, "sem erro, a linha some");
            regions.Items.SortDescriptions.Clear();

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
