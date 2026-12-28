using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>A janela inteira na pagina Traduzir, em cada estado.</summary>
internal static class ShellRender
{
    /// <summary>As falas dos esbocos, da mais antiga para a mais nova.</summary>
    private static readonly (string Original, string Translation)[] Lines =
        { ("セーブしますか？", "Deseja salvar?"), ("装備を変更する", "Trocar equipamento"), ("やっと会えたね。", "Finalmente nos encontramos.") };

    private static readonly RectI Desk = new(0, 0, 2760, 1720);

    /// <summary>A cena do mapa nos esbocos: tres textos, com "shown" deles com a legenda na tela.</summary>
    private static Snapshot Scene(int shown = 3, int line = 2, bool failed = false) => Live(4) with
    {
        Monitor = new MonitorInfo(@"\\.\DISPLAY1", Desk, true, 1), Blocks = 3, Translated = 3, Displayed = shown,
        Regions = new (RectI At, (string Original, string Translation) Text)[]
        {
            (new(220, 1140, 1820, 360), Lines[line]), (new(220, 910, 550, 150), ("ユキ", "")), (new(1930, 170, 610, 210), ("300", "")),
        }.Select((t, i) => new RegionReport(i + 1, t.At, t.Text.Original, t.Text.Translation.Length > 0 ? t.Text.Translation : null,
            i < shown ? "Exibido" : failed ? "Falhou" : "Não exibido", null, 1, "ja")).ToArray(),
    };

    /// <summary>As falas chegam uma depois da outra e ficam so elas nas ultimas falas.</summary>
    private static void Play(MainWindow window, int from = 1, int shown = 3)
    {
        for (int line = from; line < Lines.Length; line++)
        {
            window.Show(Scene(shown, line));
            Pump(60);
        }
        Pump(1000);
    }

    private static TranslatePage Page(MainWindow window) => (TranslatePage)((ContentControl)window.FindName("Host")).Content;

    /// <summary>
    /// Uma lista suspensa como se estivesse aberta. Aberta de verdade ela seria uma janela na tela de quem
    /// roda isto: o conteudo dela sai do popup e vai para cima da pagina, no lugar em que abriria.
    /// </summary>
    private static void Unfold(MainWindow window, FrameworkElement host, string name, bool up, int highlighted)
    {
        var box = (ComboBox)Page(window).FindName(name);
        var popup = (Popup)box.Template.FindName("PART_Popup", box);
        var list = (FrameworkElement)popup.Child;
        popup.Child = null;
        list.Width = box.ActualWidth;
        // Solta da lista, ela perde a letra que herdava.
        System.Windows.Documents.TextElement.SetFontSize(list, box.FontSize);
        var root = (Grid)window.FindName("Root");
        var layer = new Canvas { Children = { list } };
        Grid.SetColumnSpan(layer, 2);
        Grid.SetRowSpan(layer, 2);
        root.Children.Add(layer);
        Draw(host);
        var at = box.TranslatePoint(new Point(0, 0), root);
        Canvas.SetLeft(list, at.X);
        Canvas.SetTop(list, up ? at.Y - list.ActualHeight + 2 : at.Y + box.ActualHeight - 2);
        box.SetResourceReference(Control.BorderBrushProperty, "Tinta");
        var arrow = (App.Icon)box.Template.FindName("Arrow", box);
        arrow.Kind = "v-cima";
        arrow.SetResourceReference(Control.ForegroundProperty, "Tinta");
        ((ComboBoxItem)box.ItemContainerGenerator.ContainerFromIndex(highlighted)).SetValue(ComponentRender.Highlighted, true);
    }

    public static void Run(Sheet sheet)
    {
        // Os monitores e as janelas dos esbocos, e nao os de quem roda isto.
        TranslatePage.Monitors = () => new() { new(@"\\.\DISPLAY1", new RectI(0, 0, 1920, 1080), true, 1) };
        TranslatePage.Windows = () => new()
        {
            new(1, "Jogo de teste", "jogodeteste"), new(2, "Outro jogo de teste com um título comprido", "outrojogo"), new(3, "Bloco de notas de exemplo", "notas"),
        };
        try { States(sheet); }
        finally { (TranslatePage.Monitors, TranslatePage.Windows) = (DesktopInfo.Monitors, DesktopInfo.Windows); }
    }

    private static List<MonitorInfo> Two() => new()
    {
        new(@"\\.\DISPLAY1", new RectI(0, 0, 1920, 1080), true, 1), new(@"\\.\DISPLAY2", new RectI(1920, 0, 2560, 1440), false, 1.25),
    };

    private static void States(Sheet sheet)
    {
        void Shot(int number, FrameworkElement host) => sheet.Shot("principal-" + number, host);

        // 1 (9 na Noite): desligado.
        var (window, host) = sheet.Open();
        Pump(500);
        Shot(1, host);

        window.AskConsent();
        Pump(600);
        Shot(6, host);
        window.CloseConsent(false);

        // 12 (13 na Noite): o motor nao ligou.
        window.Show(Snapshot.Idle(EngineState.Error, "Não foi possível iniciar: o modelo de leitura não abriu."));
        Pump(600);
        Shot(12, host);
        window.Show(Snapshot.Idle(EngineState.Off, ""));

        // Outra luz: tudo o que acende troca junto (a Azul e a das outras imagens).
        foreach (var accent in Enum.GetValues<AccentColor>().Where(a => a != AccentColor.Blue))
        {
            ThemeManager.Apply(sheet.Theme, accent);
            Pump(500);
            sheet.Shot(accent == AccentColor.Coral ? "principal-8" : "luz-" + accent.ToString().ToLowerInvariant(), host);
        }
        ThemeManager.Apply(sheet.Theme, AccentColor.Blue);

        // 22: o meio do corte ao ligar.
        window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
        Draw(host);
        foreach (var moving in new[] { (FrameworkElement)Page(window).FindName("TitleText"), (FrameworkElement)window.FindName("Power"), (FrameworkElement)window.FindName("PowerBefore") })
            if (moving.Clip?.Transform is TransformGroup group) Motion.Set((TranslateTransform)group.Children[1], TranslateTransform.XProperty, (moving.ActualWidth - Cut.Slope * moving.ActualHeight) / 2);
        Motion.Set((TranslateTransform)window.FindName("SparkShift"), TranslateTransform.XProperty, 390);
        Shot(22, host);

        // Ao vivo, lendo uma janela de jogo do japones para o portugues.
        var (live, liveHost) = sheet.Open(Game);
        Play(live);
        Shot(2, liveHost);

        live.Show(Scene() with { State = EngineState.Paused, Message = "Pausado: janela sensível em foco (Banco)." });
        Pump(600);
        Shot(11, liveHost);

        live.Show(Scene(0, failed: true) with { Translator = ServiceHealth.Offline, TranslatorError = "Tradutor Exemplo: sem conexão. Verifique a internet." });
        Pump(600);
        Shot(5, liveHost);

        live.Show(Scene());
        ((Button)live.FindName("Captions")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        live.Show(Scene());
        // A linha acesa do pe corre de novo: aqui nao ha sessao, e o botao passou pelo estado desligado.
        Pump(1000);
        Shot(10, liveHost);

        // Lendo ha mais de 5 s sem achar nada.
        var (silent, silentHost) = sheet.Open(Game);
        var nothing = Scene() with { Regions = Array.Empty<RegionReport>(), Blocks = 0, Displayed = 0, Translated = 0, Translator = ServiceHealth.Unknown };
        silent.Show(nothing);
        Pump(5400);
        // Fora de uma janela a pagina nunca esta visivel, e escondida ela so muda com o proximo estado.
        silent.Show(nothing);
        Pump(60);
        Shot(17, silentHost);

        // A menor janela permitida, ao vivo: o aperto maior para os textos.
        var (small, smallHost) = sheet.Open(Game, 800, 540);
        Play(small, shown: 2);
        Shot(7, smallHost);

        var (large, largeHost) = sheet.Open(Game, 1280, 800);
        Play(large, from: 0);
        Shot(21, largeHost);

        // A pergunta na menor janela, com o texto mais comprido: DeepL, a reserva dele e o servidor proprio de IA.
        var (ask, askHost) = sheet.Open(s => (s.Provider, s.ContextAi, s.ContextAiBaseUrl) = (ProviderKind.DeepL, ContextAiMode.Custom, "http://127.0.0.1:8080"), 800, 540);
        ask.AskConsent();
        Pump(600);
        Shot(23, askHost);

        // A janela lembrada foi fechada e nenhuma foi escolhida ainda.
        foreach (var (number, width, height) in new[] { (15, 940.0, 600.0), (19, 800, 540) })
        {
            var (choosing, choosingHost) = sheet.Open(s => (s.WindowTitle, s.WindowProcess) = ("Jogo antigo", "jogoantigo"), width, height);
            // O motor ja saberia que este modo ainda nao vale; aqui a pagina so mostra as janelas.
            HiddenWindows.Find<RadioButton>((Segmented)Page(choosing).FindName("ModeBox")).ElementAt((int)CaptureMode.Window).IsChecked = true;
            Pump(400);
            Unfold(choosing, choosingHost, "WindowBox", up: false, highlighted: 0);
            Shot(number, choosingHost);
        }

        var (languages, languagesHost) = sheet.Open();
        Pump(400);
        Unfold(languages, languagesHost, "SourceBox", up: true, highlighted: 1);
        Shot(18, languagesHost);

        TranslatePage.Monitors = Two;
        var (starting, startingHost) = sheet.Open(s => (s.MonitorDevice, s.SourceLanguage) = (@"\\.\DISPLAY2", "ja"));
        starting.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
        Pump(600);
        Shot(3, startingHost);

        // 4 (e 20): uma regiao marcada, desligado, com falas da vez anterior.
        var (marked, markedHost) = sheet.Open(s => (s.CaptureMode, s.MonitorDevice, s.Region) = (CaptureMode.Region, @"\\.\DISPLAY2", new[] { 320, 180, 640, 360 }));
        Play(marked);
        marked.Show(Snapshot.Idle(EngineState.Off, ""));
        Pump(600);
        Shot(4, markedHost);

        var (_, missingHost) = sheet.Open(s => s.CaptureMode = CaptureMode.Region);
        Pump(500);
        Shot(16, missingHost);
    }

    internal static void Game(AppSettings s) =>
        (s.CaptureMode, s.WindowTitle, s.WindowProcess, s.SourceLanguage) = (CaptureMode.Window, "Jogo de teste", "jogodeteste", "ja");

    /// <summary>As falas chegam uma depois da outra, como no jogo.</summary>
    internal static void Talk(MainWindow window)
    {
        for (int line = 0; line < Dialogue.Length; line++)
        {
            window.Show(Live(line));
            Pump(60);
        }
    }
}
