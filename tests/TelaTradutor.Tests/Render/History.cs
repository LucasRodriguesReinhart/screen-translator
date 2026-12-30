using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Data;
using TelaTradutor.App;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class HistoryRender
{
    /// <summary>Falas inventadas, da mais nova para a mais antiga, com o idioma lido e a hora.</summary>
    private static readonly (string At, string Original, string Translation, string? Language)[] Lines =
    {
        ("21:26", "Game saved", "Jogo salvo", "en"), ("21:25", "気をつけて。", "Tome cuidado.", "ja"), ("21:24", "地図を開く", "Abrir mapa", "ja"),
        ("21:23", "夜になる前に戻ろう。", "Vamos voltar antes de anoitecer.", "ja"), ("21:22", "New item obtained", "Novo item obtido", "en"),
        ("21:21", "橋が壊れている。", "A ponte está quebrada.", "ja"), ("21:20", "宿屋で休みますか？", "Quer descansar na pousada?", "ja"),
        ("21:19", "衛兵によると、城の門は三つの封印がないと開かないそうだ。", "O guarda diz que a porta do castelo só abre com os três selos.", "ja"),
        ("21:18", "Quest updated", "Missão atualizada", "en"), ("21:17", "村長に話を聞こう。", "Vamos falar com o chefe da vila.", "ja"),
        ("21:16", "鍵を見つけた。", "Encontrei a chave.", "ja"), ("21:15", "Level up", "Subiu de nível", "en"), ("21:14", "少し休もう。", "Vamos descansar um pouco.", "ja"),
        ("21:13", "誰かいるのか？", "Tem alguém aí?", "ja"), ("21:12", "やっと会えたね。", "Finalmente nos encontramos.", "ja"), ("21:12", "装備を変更する", "Trocar equipamento", "ja"),
        ("21:11", "セーブしますか？", "Deseja salvar?", "ja"), ("21:10", "这扇门锁上了。", "Esta porta está trancada.", "zh"),
        ("21:09", "Open the portal to the old tower.", "Abra o portal para a torre antiga.", "en"), ("21:08", "북쪽 숲으로 가자.", "Vamos para a floresta do norte.", "ko"),
        ("21:07", "Press any button to continue", "Aperte qualquer botão para continuar", "en"), ("21:05", "大事な話がある。", "Tenho uma coisa importante para dizer.", "ja"),
        ("21:04", "裏口の扉が開いている。", "A porta dos fundos está aberta.", "ja"),
    };

    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open(ShellRender.Game);
        window.Session.Game.Open("Jogo de teste");
        var page = Open(window);
        Pump(500);
        Focused(page, true);
        sheet.Shot("historico-3", host);

        window.Show(Live(4));
        var list = (ListBox)page.FindName("List");
        var search = (TextBox)page.FindName("Search");
        var notice = (Notice)page.FindName("Notice");
        void Shot(string name)
        {
            Pump(200);
            sheet.Shot(name, host);
        }

        // Pelo relogio de mentira das falas, e nao pela hora de agora.
        Pump(600);
        Fill(list, Lines[14..]);
        list.SelectedIndex = 3;
        Shot("historico-1");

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
        Pump(2000);

        Focused(page, false);
        Fill(list, Lines);
        list.SelectedIndex = 11;
        Pump(200);
        Layout(host);
        HiddenWindows.Find<ScrollViewer>(list).First().ScrollToVerticalOffset(320);
        notice.Say("Copiado.");
        Shot("historico-5");
        notice.Say("Área de transferência ocupada. Tente de novo.", problem: true);
        Shot("historico-8");
        notice.Say("23 textos copiados.");
        Pump(2000);

        Focused(page, true);
        search.Text = "porta";
        Field.SetRinged(search, true);
        list.SelectedIndex = 3;
        Shot("historico-2");
        Field.SetRinged(search, false);

        search.Text = "dragão";
        Shot("historico-6");

        // A menor janela permitida, com uma fala de varias linhas; e a maior, com a lista parada em 1100 px.
        var tall = Lines.Where(line => line.At != "21:19").ToList();
        for (int i = 1; i < 7; i++) tall[i] = tall[i] with { At = "21:" + (25 - i) };
        tall.Insert(1, ("21:25", "衛兵によると、城の門は三つの封印がないと開かないそうだ。北の塔と、森の奥と、湖の底にあるらしい。",
            "O guarda diz que a porta do castelo só abre com os três selos: um na torre do norte, um no fundo da floresta e um no lago.", "ja"));
        foreach (var (name, width, height) in new[] { ("historico-7", 800.0, 540.0), ("historico-grande", 1600, 724) })
        {
            (window, host) = sheet.Open(ShellRender.Game, width, height);
            page = Open(window);
            window.Show(Live(4));
            Pump(600);
            Focused(page, true);
            Fill((ListBox)page.FindName("List"), tall);
            Shot(name);
            ((Notice)page.FindName("Notice")).Say("Área de transferência ocupada. Tente de novo.", problem: true);
            Shot(name + "-aviso");
        }
    }

    private static HistoryPage Open(MainWindow window)
    {
        window.Navigate(ShellPage.History);
        return (HistoryPage)((ContentControl)window.FindName("Host")).Content;
    }

    /// <summary>Fora de uma janela aberta nao ha foco: aqui fica so o contorno que ele daria a busca.</summary>
    private static void Focused(HistoryPage page, bool on)
    {
        var search = (TextBox)page.FindName("Search");
        if (on) search.SetResourceReference(Control.BorderBrushProperty, "LuzTexto");
        else search.ClearValue(Control.BorderBrushProperty);
    }

    private static void Fill(ListBox list, IEnumerable<(string At, string Original, string Translation, string? Language)> lines)
    {
        var entries = (ObservableCollection<HistoryEntry>)((ListCollectionView)list.ItemsSource).SourceCollection;
        entries.Clear();
        foreach (var (at, original, translation, language) in lines) entries.Add(new HistoryEntry(DateTime.Today + TimeSpan.Parse(at), original, translation, language));
        Pump(60);
    }
}
