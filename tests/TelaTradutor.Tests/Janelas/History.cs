using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using TelaTradutor.App;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A pagina do historico. As copias vao para uma variavel: a area de transferencia e de quem usa o computador.</summary>
internal static class HistoryScenarios
{
    private static RegionReport[] Seen(int id, string original, string translation) =>
        new[] { new RegionReport(id, default, original, translation, "Exibido", null, 1, "ja") };

    public static void Run(Bench bench)
    {
        Test("historico: abrir, procurar, limpar e o estado vazio", () =>
        {
            var log = new HistoryLog();
            var page = new HistoryPage(log);
            var window = Host(page);
            window.Show();
            Pump(80);
            var list = (ListBox)page.FindName("List");
            var count = (TextBlock)page.FindName("CountLabel");
            var empty = (FrameworkElement)page.FindName("Empty");
            var title = (TextBlock)page.FindName("EmptyTitle");
            var clear = (Button)page.FindName("ClearAll");
            var copy = (Button)page.FindName("CopyAll");
            Equal(Visibility.Visible, empty.Visibility, "comeca vazio");
            Equal("NADA POR AQUI AINDA", title.Text);
            Equal("A lista some quando você fecha o programa.", count.Text, "vazio: a faixa diz ate quando a lista dura");
            Assert(!clear.IsEnabled && !copy.IsEnabled, "vazio: nada para limpar nem copiar");

            log.Add(Seen(1, "はじめから", "Novo jogo"), DateTime.Now);
            log.Add(Seen(2, "つづきから", "Continuar"), DateTime.Now);
            Pump(80);
            Equal(2, list.Items.Count);
            Equal(Visibility.Collapsed, empty.Visibility, "com textos, a lista aparece");
            Equal("2 textos nesta sessão", count.Text);
            Assert(clear.IsEnabled && copy.IsEnabled, "com textos, limpar e copiar ligam");

            // A linha escolhida mostra tudo, inclusive a hora.
            string Row() => string.Join("|", Find<TextBlock>((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0)).Select(block => new TextRange(block.ContentStart, block.ContentEnd).Text));
            string before = Row();
            Assert(before.StartsWith(DateTime.Now.ToString("HH")) && before.Contains("つづきから|Continuar"), "linha: " + before);
            list.SelectedIndex = 0;
            Pump(40);
            Equal(before, Row(), "escolher a linha nao apaga nada dela");
            list.SelectedIndex = -1;

            var search = (TextBox)page.FindName("Search");
            search.Text = "contin";
            Pump(40);
            Equal(1, list.Items.Count, "busca");
            Equal("1 de 2", count.Text);
            Equal("Limpar os 2|Copiar 1 texto", $"{clear.Content}|{copy.Content}", "com a busca, os botoes dizem quantos");
            // O trecho achado fica invertido: um pedaco do texto com fundo proprio.
            var found = Find<TextBlock>(list).SelectMany(block => block.Inlines.OfType<Run>()).Where(run => run.Background != null).Select(run => run.Text).ToList();
            Equal("Contin", string.Join("|", found), "trecho achado");
            log.Add(Seen(3, "セーブする", "Salvar"), DateTime.Now);
            Pump(40);
            Equal(1, list.Items.Count, "texto novo respeita a busca");
            search.Text = "つづき";
            Pump(40);
            Equal(1, list.Items.Count, "a busca olha tambem o original");
            search.Text = "nada disso";
            Pump(40);
            Equal(Visibility.Visible, empty.Visibility, "busca sem resultado");
            Equal("NENHUM TEXTO ENCONTRADO", title.Text);
            Assert(clear.IsEnabled && !copy.IsEnabled, "sem resultado: nada para copiar, mas ainda da para limpar");
            Equal("0 de 3|Limpar os 3|Copiar tudo", $"{count.Text}|{clear.Content}|{copy.Content}", "sem resultado");
            var pattern = (FrameworkElement)page.FindName("Pattern");
            Equal(Visibility.Collapsed, pattern.Visibility, "o desenho e so do historico vazio");

            search.Text = "";
            Pump(40);
            Equal(3, list.Items.Count, "sem busca, tudo de volta");
            Click(clear);
            Pump(40);
            Equal(Visibility.Visible, empty.Visibility, "estado vazio");
            Equal("NADA POR AQUI AINDA", title.Text);
            Equal(Visibility.Visible, pattern.Visibility, "vazio, o desenho aparece");
            window.Close();
            log.Add(Seen(4, "もういちど", "De novo"), DateTime.Now);
            Pump(40);
            bench.NoErrors();
        });

        Test("historico: copiar avisa no lugar da contagem, e o aviso de falha dura mais", () =>
        {
            var log = new HistoryLog();
            log.Add(Seen(1, "はじめから", "Novo jogo"), DateTime.Now);
            log.Add(Seen(2, "つづきから", "Continuar"), DateTime.Now);
            var page = new HistoryPage(log);
            var window = Host(page);
            var put = Notice.Put;
            string copied = "";
            Notice.Put = text => copied = text;
            try
            {
                window.Show();
                Pump(80);
                var notice = (Notice)page.FindName("Notice");
                var count = (TextBlock)page.FindName("CountLabel");
                var copy = (Button)page.FindName("CopyAll");
                Click(copy);
                Assert(copied.Contains("Novo jogo") && copied.Contains("Continuar"), "tudo copiado: " + copied);
                Equal("2 textos copiados.", notice.Text);
                Assert(notice.IsVisible && !count.IsVisible, "o aviso toma o lugar da contagem");
                Pump(2000);
                Assert(!notice.IsVisible && count.IsVisible, "depois de 1,8 s a contagem volta");
                ((TextBox)page.FindName("Search")).Text = "novo";
                Pump(40);
                Click(copy);
                Equal("1 texto copiado.", notice.Text);
                Assert(!copied.Contains("Continuar"), "copiar leva so o que a busca mostra");
                Notice.Put = _ => throw new System.Runtime.InteropServices.COMException();
                Click(copy);
                Equal("Área de transferência ocupada. Tente de novo.", notice.Text);
                Pump(2000);
                Assert(notice.IsVisible, "a falha fica 4 s");
            }
            finally
            {
                Notice.Put = put;
                window.Close();
            }
            bench.NoErrors();
        });

        Test("historico: cada idioma tem a sua letra e a lista para em 1100 px", () =>
        {
            var log = new HistoryLog();
            foreach (var (id, text, language) in new[] { (1, "骨と海", "ja"), (2, "骨头和海", "zh"), (3, "바다와 뼈", "ko"), (4, "Bone and sea", "en") })
                log.Add(new[] { new RegionReport(id, default, text, "Osso e mar", "Exibido", null, 1, language) }, DateTime.Now);
            var page = new HistoryPage(log);
            var window = Host(page);
            window.Width = 1500;
            window.Show();
            Pump(80);
            var list = (ListBox)page.FindName("List");
            string Font(string language) => Find<TextBlock>(list).First(block => Letters.GetLanguage(block) == language).FontFamily.Source;
            Assert(Font("ja").Contains("Yu Gothic UI") && Font("zh").Contains("YaHei") && Font("ko").Contains("Malgun"), $"{Font("ja")} / {Font("zh")} / {Font("ko")}");
            Equal(((System.Windows.Media.FontFamily)page.FindResource("LetraTexto")).Source, Font("en"), "o resto fica com a letra do tema");
            Equal(1100.0, Math.Round(((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0)).ActualWidth), "largura da linha");
            window.Close();
            bench.NoErrors();
        });

        Test("historico: aberto ja com textos, e ao procurar, nenhuma linha nasce escolhida", () =>
        {
            var log = new HistoryLog();
            log.Add(Seen(1, "はじめから", "Novo jogo"), DateTime.Now);
            log.Add(Seen(2, "つづきから", "Continuar"), DateTime.Now);
            var page = new HistoryPage(log);
            var window = Host(page);
            window.Show();
            Pump(80);
            var list = (ListBox)page.FindName("List");
            Equal(2, list.Items.Count);
            Equal(-1, list.SelectedIndex, "ao abrir");
            ((TextBox)page.FindName("Search")).Text = "novo";
            Pump(40);
            Equal(1, list.Items.Count, "busca");
            Equal(-1, list.SelectedIndex, "ao procurar");
            window.Close();
            bench.NoErrors();
        });
    }
}
