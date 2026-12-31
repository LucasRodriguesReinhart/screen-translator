using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using TelaTradutor.App;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using TextBlock = System.Windows.Controls.TextBlock;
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
            Equal("Nada por aqui ainda", title.Text);
            Equal("", count.Text, "vazio: nada para contar");
            Assert(!clear.IsEnabled && !copy.IsEnabled, "vazio: nada para limpar nem copiar");

            log.Add(Seen(1, "はじめから", "Novo jogo"), DateTime.Now);
            log.Add(Seen(2, "つづきから", "Continuar"), DateTime.Now);
            Pump(80);
            Equal(2, list.Items.Count);
            Equal(Visibility.Collapsed, empty.Visibility, "com textos, a lista aparece");
            Equal("2 textos · a lista some ao fechar o programa", count.Text);
            Assert(clear.IsEnabled && copy.IsEnabled, "com textos, limpar e copiar ligam");

            // A linha escolhida mostra tudo, inclusive a hora.
            string Row() => string.Join("|", Find<TextBlock>((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0)).Select(block => new TextRange(block.ContentStart, block.ContentEnd).Text));
            string before = Row();
            Assert(before.Contains("つづきから") && before.Contains("Continuar") && before.Contains(DateTime.Now.ToString("HH")), "linha: " + before);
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
            Equal("Nenhum texto encontrado", title.Text);
            Assert(clear.IsEnabled && !copy.IsEnabled, "sem resultado: nada para copiar, mas ainda da para limpar");
            Equal("0 de 3|Limpar os 3|Copiar tudo", $"{count.Text}|{clear.Content}|{copy.Content}", "sem resultado");
            var icon = (App.Icon)page.FindName("EmptyIcon");
            Equal("buscar", icon.Kind, "sem resultado, o desenho e o da busca");

            search.Text = "";
            Pump(40);
            Equal(3, list.Items.Count, "sem busca, tudo de volta");
            Click(clear);
            Pump(40);
            Equal(Visibility.Visible, empty.Visibility, "estado vazio");
            Equal("Nada por aqui ainda", title.Text);
            Equal("tempo", icon.Kind, "vazio, o do historico");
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
                notice.Say("Traduzindo de novo…", stay: true);
                Pump(2000);
                Assert(notice.IsVisible, "o que ainda esta acontecendo fica ate o aviso seguinte");
                notice.Say("Traduzido de novo.");
                Pump(2000);
                Assert(!notice.IsVisible, "e o seguinte some no tempo dele");
            }
            finally
            {
                Notice.Put = put;
                window.Close();
            }
            bench.NoErrors();
        });

        Test("historico: cada idioma tem a sua letra, com a traducao embaixo do original", () =>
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
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
            Point At(string text) => Find<TextBlock>(row).First(block => new System.Windows.Documents.TextRange(block.ContentStart, block.ContentEnd).Text == text).TranslatePoint(default, row);
            var (above, below) = (At("Bone and sea"), At("Osso e mar"));
            Assert(above.X == below.X && above.Y < below.Y, $"original em {above}, traducao em {below}");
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

        Test("historico: corrigir na linha guarda no jogo, e remover a correcao traz a traducao de antes", () =>
        {
            var game = new GameContext();
            game.Open("Jogo de teste");
            var (log, page, window) = Open(game, _ => Task.FromResult<string?>(null));
            var list = (ListBox)page.FindName("List");
            var notice = (Notice)page.FindName("Notice");
            HistoryEntry Chosen() => (HistoryEntry)list.SelectedItem;
            TextBox Field() => Find<TextBox>(list).Single(box => box.IsVisible);

            Equal(0, Links(list).Count, "sem linha escolhida nao ha o que fazer com ela");
            list.SelectedIndex = 1;
            Pump(60);
            Equal("Corrigir|Traduzir de novo", string.Join("|", Links(list).Select(b => b.Content)));
            Click(Links(list)[0]);
            Pump(80);
            Equal("Novo jogo", Field().Text, "o campo comeca com a traducao atual");
            Field().Text = "Do zero";
            Press(Field(), Key.Escape);
            Pump(60);
            Equal("Novo jogo 0", $"{Chosen().Translation} {game.Corrections.Count}", "Esc desiste");

            Press((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1), Key.F2);
            Pump(80);
            Field().Text = "Do zero";
            // A legenda na tela pode mudar enquanto a pessoa escreve: a linha e refeita e o que ela escreveu fica.
            log.Add(Seen(2, "つづきから", "Continuar").Concat(Seen(1, "はじめから", "Recomeçar")).ToArray(), DateTime.Now, "pt-BR");
            Pump(80);
            Equal("Do zero", Field().Text, "o texto em andamento sobrevive a linha refeita");
            Press(Field(), Key.Enter);
            Pump(80);
            Equal(new Correction("はじめから", "Do zero", "pt-BR"), game.Corrections.Single(), "guardada no perfil do jogo");
            Equal("Do zero", Chosen().Translation, "a linha mostra a correcao e continua escolhida");
            Equal("Correção guardada.", notice.Text);
            Equal("Corrigir|Remover a correção", string.Join("|", Links(list).Select(b => b.Content)));
            Click(Links(list)[1]);
            Pump(60);
            Equal(0, game.Corrections.Count);
            Equal("Recomeçar", Chosen().Translation, "volta a traducao que havia");
            Equal("Correção removida.", notice.Text);

            // Sair do campo guarda; sem texto, desiste.
            Click(Links(list)[0]);
            Pump(80);
            Field().Text = "  ";
            ((TextBox)page.FindName("Search")).Focus();
            Pump(80);
            Equal("False 0", $"{page.Editing} {game.Corrections.Count}", "campo vazio: desistiu");
            Click(Links(list)[0]);
            Pump(80);
            Field().Text = "Jogo novo";
            ((TextBox)page.FindName("Search")).Focus();
            Pump(80);
            Equal("False Jogo novo", $"{page.Editing} {game.Corrections.Single().Translation}", "sair guarda");
            window.Close();
            bench.NoErrors();
        });

        Test("historico: escolher outra linha no meio da correcao guarda a primeira, e so ela", () =>
        {
            var game = new GameContext();
            game.Open("Jogo de teste");
            var (log, page, window) = Open(game, _ => Task.FromResult<string?>(null));
            var list = (ListBox)page.FindName("List");
            list.SelectedIndex = 1;
            Pump(60);
            Click(Links(list)[0]);
            Pump(80);
            Find<TextBox>(list).Single(box => box.IsVisible).Text = "Do zero";
            list.SelectedIndex = 0;
            Pump(80);
            Equal("はじめから=Do zero", string.Join("|", game.Corrections.Select(c => $"{c.Original}={c.Translation}")));
            Equal("Continuar|Do zero", string.Join("|", log.Entries.Select(e => e.Translation)));
            Assert(!page.Editing && list.SelectedIndex == 0, "a escolha nova vale");
            window.Close();
            bench.NoErrors();
        });

        Test("historico: traduzir de novo so com a traducao ligada, e diz o que aconteceu", () =>
        {
            var game = new GameContext();
            game.Open("Jogo de teste");
            var asked = new List<string>();
            Func<string?> answer = () => "Iniciar";
            var (log, page, window) = Open(game, text => { asked.Add(text); return Task.FromResult(answer()); });
            var list = (ListBox)page.FindName("List");
            var notice = (Notice)page.FindName("Notice");
            list.SelectedIndex = 1;
            Pump(60);
            Assert(!Links(list)[1].IsEnabled && Links(list)[1].ToolTip is string, "desligada: nao da, e a dica diz por que");
            page.Update(new Snapshot { State = EngineState.Running });
            Pump(40);
            Assert(Links(list)[1].ToolTip?.ToString()?.Contains("MyMemory") == true, "ligada: a dica diz a quem mais o texto pode ir");
            Pump(40);
            Assert(Links(list)[1].IsEnabled, "ligada: da");
            Click(Links(list)[1]);
            Pump(60);
            Equal("はじめから Iniciar", $"{asked.Single()} {((HistoryEntry)list.SelectedItem).Translation}");
            Equal("Traduzido de novo.", notice.Text);
            Click(Links(list)[1]);
            Pump(60);
            Equal("O tradutor deu a mesma tradução.", notice.Text);
            answer = () => throw new TranslationException("O tradutor pediu para esperar.");
            Click(Links(list)[1]);
            Pump(60);
            Equal("O tradutor pediu para esperar.", notice.Text, "o motivo pronto do tradutor");
            Equal("Iniciar", ((HistoryEntry)list.SelectedItem).Translation, "a traducao que havia fica");
            answer = () => null;
            Click(Links(list)[1]);
            Pump(60);
            Equal("O tradutor não devolveu uma tradução. Tente de novo.", notice.Text, "ligada e sem resposta");
            window.Close();
            bench.NoErrors();
        });

        Test("historico: a correcao vai para o jogo em que a fala apareceu, mesmo com outro aberto", () =>
        {
            var game = new GameContext();
            game.Open("Jogo A");
            var (log, page, window) = Open(game, _ => Task.FromResult<string?>(null));
            game.Open("Jogo B");
            log.Add([], DateTime.Now, "pt-BR", "jogo b");
            log.Add(Seen(3, "はじめから", "Começar").ToArray(), DateTime.Now, "pt-BR", "jogo b");
            var list = (ListBox)page.FindName("List");
            Equal("jogo b|jogo a|jogo a", string.Join("|", log.Entries.Select(e => e.Game)), "a mesma fala em dois jogos sao duas linhas");
            list.SelectedItem = log.Entries.Last(e => e.Original == "はじめから");
            Pump(60);
            Click(Links(list)[0]);
            Pump(80);
            Find<TextBox>(list).Single(box => box.IsVisible).Text = "Do zero";
            Press(Find<TextBox>(list).Single(box => box.IsVisible), Key.Enter);
            Pump(80);
            Equal("0 True False", $"{game.Corrections.Count} {game.IsCorrected("はじめから", "pt-BR", "jogo a")} {game.IsCorrected("はじめから", "pt-BR")}", "so o jogo A mudou");
            Equal("Começar|Continuar|Do zero", string.Join("|", log.Entries.Select(e => e.Translation)));
            Assert(Links(list).Any(b => b.Content as string == "Remover a correção"), "a linha certa oferece desfazer");
            Click(Links(list)[1]);
            Pump(60);
            Assert(!game.IsCorrected("はじめから", "pt-BR", "jogo a"), "e tira do jogo A");
            window.Close();
            bench.NoErrors();
        });
    }

    private static List<Button> Links(ListBox list) => Find<Button>(list).Where(b => b.IsVisible && b.Content is string).ToList();

    private static (HistoryLog Log, HistoryPage Page, Window Window) Open(GameContext game, Func<string, Task<string?>> translate)
    {
        var log = new HistoryLog();
        var key = game.Current?.Key;
        log.Add(Seen(1, "はじめから", "Novo jogo"), DateTime.Now, "pt-BR", key);
        log.Add(Seen(1, "はじめから", "Novo jogo").Concat(Seen(2, "つづきから", "Continuar")).ToArray(), DateTime.Now, "pt-BR", key);
        var page = new HistoryPage(log, game, translate) { Reserve = () => "MyMemory" };
        var window = Host(page);
        window.Show();
        Pump(80);
        return (log, page, window);
    }
}
