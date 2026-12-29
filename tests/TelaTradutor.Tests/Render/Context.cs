using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Context.Ai;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>Nomes e contexto: os numeros sao os dos esbocos; os estados que eles nao tem levam nome.</summary>
internal static class ContextRender
{
    private const long Total = 1_379_632_072;

    private static readonly (string Source, string Target, Gender Who)[] Names =
    {
        ("港町", "Cidade Portuária", Gender.None), ("竜の牙", "Presa do Dragão", Gender.None), ("レン", "Ren", Gender.Masculine), ("月の神殿", "Templo da Lua", Gender.None),
        ("サクヤ", "Sakuya", Gender.Feminine), ("魔導書", "Grimório", Gender.None), ("北の塔", "Torre do Norte", Gender.None), ("シオン", "Shion", Gender.None),
        ("Old Tower", "Torre Antiga", Gender.None), ("ギルド", "Guilda", Gender.None), ("王都", "Capital Real", Gender.None), ("ヒカリ", "Hikari", Gender.Feminine),
        ("ハルキ", "Haruki", Gender.Masculine), ("アリア", "Ária", Gender.Feminine),
    };

    /// <summary>A janela aberta na pagina, com o jogo de teste e os nomes pedidos.</summary>
    private static (MainWindow Window, Border Host, ContextPage Page, FakeAi Ai) Open(Sheet sheet, bool on, AiView view, string? game = "Jogo de teste", int names = 14, double width = 940, double height = 600, string own = "")
    {
        var ai = new FakeAi { View = view };
        var (window, host) = sheet.Open(s => { s.ContextAiBaseUrl = own; s.UseContextAi(on); }, width, height, ai);
        var context = window.Session.Game;
        if (game != null)
        {
            context.Open(game);
            // Os perfis ficam na pasta dos desenhos: cada imagem comeca do que ela mesma guarda.
            foreach (var term in context.Terms) context.RemoveTerm(term.Source);
            foreach (var (source, target, who) in Names.TakeLast(names)) context.SaveTerm(new Term(source, target, who));
        }
        window.Navigate(ShellPage.Context);
        Pump(400);
        Layout(host);
        return (window, host, (ContextPage)((ContentControl)window.FindName("Host")).Content, ai);
    }

    private static void Scroll(ContextPage page, Border host, double share)
    {
        var scroller = (ScrollViewer)page.FindName("Scroller");
        // As linhas perto do fim se desenham ao chegar la, e so entao a altura e a final.
        for (int i = 0; i < 3; i++)
        {
            scroller.ScrollToVerticalOffset(share * scroller.ScrollableHeight);
            Layout(host);
            Pump(60);
        }
    }

    private static void Suggest(GameContext game)
    {
        foreach (var (word, answer, times) in new[] { ("ユウタ", "Yuta", 7), ("ミレラ", "Mirella", 5), ("サクラバ", "Sakuraba", 4) })
        {
            for (int i = 0; i < times; i++) game.Observe($"{word}さん、{i}番の部屋へ行ってください。", speaker: false);
            game.Answer(word, answer);
        }
    }

    public static void Run(Sheet sheet)
    {
        var ready = new AiView(AiPhase.Ready, TypicalMs: 412);
        var (window, host, page, ai) = Open(sheet, true, ready);
        ai.SetGameNote("RPG de fantasia; a protagonista é Ária");
        ai.View = ready with { TypicalMs = 414 };
        window.Show(Live(4));
        Pump(900);
        sheet.Shot("contexto-1", host);
        window.Session.Game.Forget();
        Suggest(window.Session.Game);
        Pump(200);
        Scroll(page, host, 1);
        sheet.Shot("contexto-4", host);

        // Editando um nome, um repetido na linha de adicionar e um removido.
        Scroll(page, host, 0.38);
        HiddenWindows.Click(HiddenWindows.Find<Button>(page).First(b => b.Tag as string == "source" && b.DataContext is TermRow { Source: "ヒカリ" }));
        ((TextBox)page.FindName("NewSource")).Text = "アリア";
        ((TextBox)page.FindName("NewTarget")).Text = "Aria";
        HiddenWindows.Click(HiddenWindows.Find<Button>(page).First(b => b.ToolTip as string == "Remover" && b.DataContext is TermRow { Source: "Old Tower" }));
        Pump(200);
        Layout(host);
        ((CheckBox)HiddenWindows.Find<CheckBox>(page).Single(c => c.Content as string == "Também é palavra comum")).IsChecked = true;
        sheet.Shot("contexto-5", host);

        var off = Open(sheet, false, new AiView(AiPhase.Off, DoneBytes: 0, TotalBytes: Total), names: 0);
        Pump(300);
        sheet.Shot("contexto-2", off.Host);
        Scroll(off.Page, off.Host, 1);
        sheet.Shot("contexto-2-fim", off.Host);

        var missing = Open(sheet, true, new AiView(AiPhase.NotInstalled));
        ((TextBox)missing.Page.FindName("NewSource")).Text = "ミレラ";
        ((TextBox)missing.Page.FindName("NewTarget")).Text = "Mirela";
        Pump(300);
        sheet.Shot("contexto-6", missing.Host);

        var loading = Open(sheet, true, new AiView(AiPhase.Downloading, DoneBytes: 412_000_000, TotalBytes: Total));
        Pump(300);
        sheet.Shot("contexto-7", loading.Host);

        var none = Open(sheet, true, ready, game: null);
        Pump(300);
        sheet.Shot("contexto-10", none.Host);

        var small = Open(sheet, true, ready, width: 800, height: 540);
        small.Window.Show(Live(4));
        Pump(900);
        Scroll(small.Page, small.Host, 0.2);
        sheet.Shot("contexto-11", small.Host);

        // Nomes compridos e a lista de perfis.
        var wide = Open(sheet, true, ready, game: "Um jogo com o nome bem comprido para ver onde ele quebra - edição definitiva", names: 3, width: 800, height: 540);
        wide.Window.Session.Game.SaveTerm(new Term("アレクサンドリア・フォン・ヴァイセンベルク三世陛下", "Sua Majestade Alexandria von Weissenberg, Terceira do Norte", Gender.Feminine));
        wide.Page.Enter();
        Pump(200);
        Scroll(wide.Page, wide.Host, 0);
        sheet.Shot("contexto-compridos", wide.Host);
        Scroll(wide.Page, wide.Host, 1);
        sheet.Shot("contexto-compridos-fim", wide.Host);

        // O perfil deste jogo nao grava (uma pasta ocupa o nome do arquivo) e uma sugestao em correcao ficou vazia.
        Directory.CreateDirectory(Path.Combine(sheet.Temp, "perfis", "sem disco.json.tmp"));
        var stuck = Open(sheet, true, ready, game: "Sem disco", names: 2);
        Suggest(stuck.Window.Session.Game);
        Pump(200);
        Layout(stuck.Host);
        HiddenWindows.Click(HiddenWindows.Find<Button>(stuck.Page).First(b => b.Cursor == System.Windows.Input.Cursors.IBeam && b.DataContext is SuggestionRow { Source: "ミレラ" }));
        Pump(100);
        HiddenWindows.Find<TextBox>(stuck.Page).Single(f => f.DataContext is SuggestionRow).Text = "";
        HiddenWindows.Click(HiddenWindows.Find<Button>(stuck.Page).First(b => b.Content as string == "Guardar" && b.DataContext is SuggestionRow { Source: "ミレラ" }));
        Pump(200);
        Layout(stuck.Host);
        sheet.Shot("contexto-sem-disco", stuck.Host);
        Scroll(stuck.Page, stuck.Host, 1);
        sheet.Shot("contexto-sem-disco-fim", stuck.Host);

        // Mais alta, para a legenda rapida e os nomes caberem na mesma imagem: e a do README.
        var tall = Open(sheet, true, ready with { TypicalMs = 414 }, height: 720);
        tall.Window.Show(Live(4));
        Pump(900);
        sheet.Shot("contexto-alta", tall.Host);

        States(sheet);
    }

    /// <summary>A folha dos estados da IA: a mesma placa, na largura da coluna.</summary>
    private static void States(Sheet sheet)
    {
        var stack = new StackPanel { Margin = new Thickness(32, 24, 32, 24) };
        void Add(string name, AiView view, bool on = true, bool missing = false, Action<AiBlock, FakeAi>? then = null)
        {
            var label = new TextBlock { Text = name, Margin = new Thickness(0, 10, 0, 6) };
            label.SetResourceReference(FrameworkElement.StyleProperty, "Support");
            stack.Children.Add(label);
            var ai = new FakeAi { View = view, Sample = new AiSample("Ária, falando com o irmão", "疲れた。もう帰りたい。", "Estou cansado. Quero ir para casa.", "Estou cansada. Quero ir para casa.", 412) };
            var block = new AiBlock { SettleTime = TimeSpan.Zero };
            stack.Children.Add(block);
            var settings = new AppSettings { ContextAiBaseUrl = view.Custom ? "http://127.0.0.1:8080" : "", ContextAiModelName = "modelo", OnlineConsent = !missing };
            settings.UseContextAi(on);
            block.Show(ai, settings);
            then?.Invoke(block, ai);
        }
        void Press(AiBlock block, string name) => HiddenWindows.Click((Button)block.FindName(name));
        var ready = new AiView(AiPhase.Ready, TypicalMs: 412);
        Add("Não instalada, com a chave ligada", new(AiPhase.NotInstalled));
        Add("Baixando", new(AiPhase.Downloading, DoneBytes: 412_000_000, TotalBytes: Total));
        Add("Conferindo", new(AiPhase.Verifying));
        Add("Arquivo que não confere", new(AiPhase.Damaged));
        Add("Pronta", ready);
        Add("Depois de Testar", ready, then: (b, _) => Press(b, "Act"));
        Add("Carregando", new(AiPhase.Loading));
        Add("Em espera", new(AiPhase.WaitingMemory));
        Add("Com problema", new(AiPhase.Failed));
        Add("Par de idiomas que não vale", new(AiPhase.PairUnsupported));
        Add("Instalada, tradução desligada", new(AiPhase.Idle));
        Add("Placa ocupada", new(AiPhase.Busy));
        Add("Remover: a pergunta", ready, then: (b, _) => Press(b, "Link"));
        Add("Arquivos que não servem", new(AiPhase.NotInstalled), then: (b, ai) =>
        {
            ai.Problem = "Os arquivos da IA não estão nesta pasta.";
            b.PickFolder = () => "C:/pasta";
            Press(b, "Link");
        });
        Add("Instalada, com a chave desligada", new(AiPhase.Off, DoneBytes: Total, TotalBytes: Total), on: false);
        Add("Servidor próprio", ready with { Custom = true });
        Add("Servidor próprio sem permissão", new(AiPhase.Failed, "Permita o envio dos textos em Ajustes para usar um servidor próprio.", Custom: true), missing: true);
        Add("Instalação que parou no meio", new(AiPhase.NotInstalled, "A ligação caiu. O que já veio ficou guardado: tente de novo para continuar."));
        Add("Teste que não deu certo", new(AiPhase.Idle, "Falta memória de vídeo livre para a IA agora."));
        Add("Cancelar: a pergunta", new(AiPhase.Downloading, DoneBytes: 912_000_000, TotalBytes: Total), then: (b, _) => Press(b, "Act"));
        var paper = new Border { Child = stack };
        paper.SetResourceReference(Border.BackgroundProperty, "Fundo");
        var window = new Window { Content = paper, Style = (Style)Application.Current.FindResource("BrandWindow") };
        var host = Detach(window, 724, 2480);
        Pump(300);
        Layout(host);
        sheet.Shot("contexto-8", host);
    }
}
