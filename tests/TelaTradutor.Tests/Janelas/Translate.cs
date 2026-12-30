using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A pagina Traduzir sozinha: as escolhas, a lista de janelas fechada sem escolher e o mapa do que e lido.</summary>
internal static class TranslateScenarios
{
    private static T Named<T>(FrameworkElement page, string name) => (T)page.FindName(name);

    public static void Run(Bench bench)
    {
        Test("traduzir: os idiomas escolhidos valem na hora e ficam gravados", () =>
        {
            var file = Path.Combine(bench.Temp, "idiomas.json");
            var service = new SettingsService(file);
            var (page, window) = Open(bench, service);
            window.Show();
            Pump(80);
            Named<ComboBox>(page, "SourceBox").SelectedItem = LangOption.Sources.First(l => l.Code == "ko");
            Named<ComboBox>(page, "TargetBox").SelectedItem = LangOption.Targets.First(l => l.Code == "es");
            Equal("ko > es", service.Current.SourceLanguage + " > " + service.Current.TargetLanguage, "em uso");
            var stored = new SettingsService(file).Current;
            Equal("ko > es", stored.SourceLanguage + " > " + stored.TargetLanguage, "no arquivo");
            window.Close();
            bench.NoErrors();
        });

        Test("traduzir: as medidas da pagina nas tres larguras, e nada anda quando o modo muda", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "medidas.json"));
            var (page, window) = Open(bench, service);
            // O tamanho e da pagina, e nao da janela: o Windows nao deixa uma janela passar do monitor.
            (page.HorizontalAlignment, page.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
            window.Show();
            // Largura e altura da janela inteira; escolha do modo, onde comeca a previa, tamanho dela e titulo.
            foreach (var (width, height, expected) in new[] { (980.0, 660.0, "343|383|347x184|33"), (800, 540, "310|350|200x106|28"), (1280, 800, "400|440|590x313|33") })
            {
                (page.Width, page.Height) = (width - MainWindow.Side, height - 92);
                Pump(60);
                var preview = Named<FrameworkElement>(page, "Frame");
                Equal(expected, FormattableString.Invariant($"{Named<FrameworkElement>(page, "ModeBox").ActualWidth}|{preview.TranslatePoint(new Point(0, 0), page).X}|{preview.ActualWidth}x{preview.ActualHeight}|{Named<TextBlock>(page, "TitleText").FontSize}"), "janela de " + width);
                var places = new List<string>();
                foreach (var mode in new[] { CaptureMode.Monitor, CaptureMode.Region })
                {
                    service.Current.CaptureMode = mode;
                    page.Enter();
                    page.Update(Snapshot.Idle(EngineState.Off, ""));
                    page.UpdateLayout();
                    places.Add(string.Join("|", new[] { "TitleText", "Sentence", "ModeBox", "SourceBox", "TargetBox" }.Select(name => Named<FrameworkElement>(page, name).TranslatePoint(new Point(0, 0), page).Y)));
                }
                Equal(places[0], places[1], "nada anda, janela de " + width);
                var (source, target) = (Named<ComboBox>(page, "SourceBox"), Named<ComboBox>(page, "TargetBox"));
                Equal(51.0, target.TranslatePoint(new Point(0, 0), source).Y, "um idioma embaixo do outro, com a divisoria no meio");
            }
            service.Current.CaptureMode = CaptureMode.Monitor;
            window.Close();
            bench.NoErrors();
        });

        Test("traduzir: a regiao sem area marcada vale como modo e pede a area no lugar do Ligar", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "area.json"));
            var (page, window) = Open(bench, service);
            bool Accent() => ReferenceEquals(Named<Button>(page, "RegionButton").Style, Application.Current.FindResource("MainButton"));
            Find<RadioButton>(Named<Segmented>(page, "ModeBox")).ElementAt((int)CaptureMode.Region).IsChecked = true;
            Pump(40);
            Equal(CaptureMode.Region, service.Current.CaptureMode, "o modo fica gravado");
            Equal("Nenhuma área|Marcar a área|Marque a área para começar.", Named<TextBlock>(page, "RegionText").Text + "|" + Named<Button>(page, "RegionButton").Content + "|" + Named<TextBlock>(page, "PreviewText").Text);
            Equal("Traduzir a região", Named<TextBlock>(page, "TitleText").Text);
            Assert(Accent(), "o botao que resolve e o que acende");
            service.Current.Region = new[] { 10, 20, 640, 360 };
            page.Enter();
            Equal("640 × 360 px|Marcar de novo", Named<TextBlock>(page, "RegionText").Text + "|" + Named<Button>(page, "RegionButton").Content);
            Equal(Visibility.Visible, Named<TextBlock>(page, "RegionMonitor").Visibility, "com o monitor dela");
            Assert(!Accent(), "marcada, o botao apaga");
            window.Close();
            bench.NoErrors();
        });

        Test("traduzir: a janela lembrada que esta fechada continua na lista, marcada como fechada", () =>
        {
            TranslatePage.Windows = () => new() { new(1, "Jogo de teste", "jogodeteste") };
            TranslatePage.Monitors = () => new() { new(@"\\.\DISPLAY1", new RectI(0, 0, 1920, 1080), true, 1), new(@"\\.\DISPLAY2", new RectI(1920, 0, 2560, 1440), false, 1.25) };
            try
            {
                var service = new SettingsService(Path.Combine(bench.Temp, "fechada.json"));
                (service.Current.WindowTitle, service.Current.WindowProcess, service.Current.MonitorDevice) = ("Jogo antigo", "jogoantigo", @"\\.\DISPLAY2");
                var (page, window) = Open(bench, service);
                Equal("Monitor 1 · 1920 × 1080|Monitor 2 · 2560 × 1440 · 125%", string.Join("|", Named<ComboBox>(page, "MonitorBox").Items.Cast<object>()), "dois monitores: a lista");
                Equal("Monitor 2 · 2560 × 1440 · 125%", Named<ComboBox>(page, "MonitorBox").SelectedItem.ToString());
                var list = Named<ComboBox>(page, "WindowBox");
                Find<RadioButton>(Named<Segmented>(page, "ModeBox")).ElementAt((int)CaptureMode.Window).IsChecked = true;
                Equal("Jogo de teste [jogodeteste]|Jogo antigo [jogoantigo] (fechada)", string.Join("|", list.Items.Cast<object>()));
                Assert(list.SelectedItem == null, "de outro modo, nenhuma esta escolhida");
                Equal("Traduzir a janela", Named<TextBlock>(page, "TitleText").Text, "o titulo acompanha o que se escolhe");
                page.OnWindowsClosed(null, EventArgs.Empty);
                Equal("Traduzir a tela", Named<TextBlock>(page, "TitleText").Text, "fechou sem escolher");
                service.Current.CaptureMode = CaptureMode.Window;
                page.Enter();
                Equal("Jogo antigo [jogoantigo] (fechada)", list.SelectedItem!.ToString(), "no modo janela, ela e a escolhida");
                page.UpdateLayout();
                Equal("(fechada)|Jogo antigo [jogoantigo]", string.Join("|", Find<TextBlock>(list).Where(t => t.Visibility == Visibility.Visible && t.Text.Length > 0).Select(t => t.Text)), "o campo mostra o nome e que ela esta fechada");
                window.Close();
                bench.NoErrors();
            }
            finally { (TranslatePage.Windows, TranslatePage.Monitors) = (DesktopInfo.Windows, DesktopInfo.Monitors); }
        });

        Test("traduzir: a pagina so mostra como aberta a janela que o motor acha, e escolher de novo grava o titulo de agora", () =>
        {
            var open = new List<WindowInfo> { new(1, "Emulador 59 fps", "emulador"), new(2, "Emulador: depurador", "emulador") };
            TranslatePage.Windows = () => open.ToList();
            // A regra do motor: o titulo guardado ou, com outro, a unica do programa.
            TranslatePage.FindWindow = (process, title) => open.FirstOrDefault(w => w.Title == title) ?? (open.Count == 1 ? open[0] : null);
            try
            {
                var service = new SettingsService(Path.Combine(bench.Temp, "duas.json"));
                (service.Current.CaptureMode, service.Current.WindowTitle, service.Current.WindowProcess) = (CaptureMode.Window, "Emulador 60 fps", "emulador");
                var (page, window) = Open(bench, service);
                var list = Named<ComboBox>(page, "WindowBox");
                Equal("Emulador 60 fps [emulador] (fechada)", list.SelectedItem?.ToString(), "duas do programa e nenhuma com o titulo: o motor nao acha");
                list.SelectedIndex = 0;
                Equal("Emulador 59 fps", service.Current.WindowTitle, "escolher grava o titulo de agora");
                page.Enter();
                Equal("Emulador 59 fps [emulador]", list.SelectedItem?.ToString());
                open.RemoveAt(1);
                open[0] = open[0] with { Title = "Emulador 58 fps" };
                page.Enter();
                Equal("Emulador 58 fps [emulador]", list.SelectedItem?.ToString(), "uma so: e ela, com qualquer titulo");
                window.Close();
                bench.NoErrors();
            }
            finally { (TranslatePage.Windows, TranslatePage.FindWindow) = (DesktopInfo.Windows, DesktopInfo.Find); }
        });

        Test("traduzir: 5 s lendo sem achar texto mudam a frase, ate o primeiro texto", () =>
        {
            var (page, window) = Open(bench, new SettingsService(Path.Combine(bench.Temp, "vazio.json")));
            window.Show();
            string Sentence() => Named<TextBlock>(page, "Sentence").Text;
            var found = RenderPreview.Live(4);
            var nothing = found with { Regions = Array.Empty<RegionReport>(), Blocks = 0, Displayed = 0 };
            const string usual = "Cada texto que aparecer é trocado pela tradução.";
            page.Update(nothing);
            Equal(usual + "|Nenhum texto agora", Sentence() + "|" + Named<TextBlock>(page, "PreviewText").Text, "acabou de comecar");
            Pump(5300);
            Equal("Nenhum texto achado ainda. Confira se ele está à vista. Se é um jogo em tela cheia, use o modo janela sem bordas.", Sentence());
            TranslatePage.Protected = _ => true;
            page.Update(nothing with { });
            Equal("Este programa não deixa a tela dele ser lida. Se der, abra a mesma página no navegador.", Sentence(), "a janela que cobre a area proibe a captura");
            TranslatePage.Protected = DesktopInfo.Protected;
            page.Update(found);
            Equal(usual, Sentence(), "achou");
            page.Update(nothing);
            Pump(5300);
            Equal(usual, Sentence(), "o texto saiu da tela: ja se sabe que a leitura funciona");
            window.Close();
            bench.NoErrors();
        });

        Test("traduzir: os erros do motor dizem o que nao deu certo", () =>
        {
            Equal("Não foi possível iniciar: o modelo não abriu.", TranslatePage.Failure("Não foi possível iniciar: o modelo não abriu."));
            Equal("Falha ao ler a tela: acesso negado.", TranslatePage.Failure("Falha ao ler a tela: acesso negado."));
            Equal("Não foi possível iniciar: o Windows não permitiu.", TranslatePage.Failure("O Windows não permitiu."), "so a causa");
            Equal("Não foi possível iniciar: GPU ocupada.", TranslatePage.Failure("GPU ocupada."), "a sigla fica como e");
        });

        Test("traduzir: as ultimas falas aparecem inteiras, ao menos duas na janela padrao e mais numa alta", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "falas.json"));
            var history = new HistoryLog();
            for (int i = 0; i < 6; i++) history.Add(new[] { new RegionReport(i, new RectI(0, 0, 10, 10), "台詞" + i, "Fala número " + i, "Exibido", null, 1, "ja") }, DateTime.Now);
            var (page, window) = Open(bench, service, history);
            (window.Width, window.Height) = (980 - MainWindow.Side, 660 - 92);
            window.Show();
            var lines = Named<FitPanel>(page, "Lines");
            int Whole() => lines.Children.Cast<FrameworkElement>().Count(line => LayoutInformation.GetLayoutSlot(line).Height > 0);
            Pump(60);
            Assert(Whole() >= 2, "na janela padrao: " + Whole());
            window.Height = 900;
            Pump(60);
            Assert(Whole() >= 4, "numa janela alta cabem mais");
            var original = Find<TextBlock>(lines).First();
            Equal("ja", original.Language.IetfLanguageTag, "o original leva o idioma dele");
            Assert(original.FontFamily.Source.Contains("Yu Gothic UI"), "e a letra japonesa");
            window.Close();
            bench.NoErrors();
        });

        Test("traduzir: fechar a lista de janelas sem escolher devolve o modo que continua valendo", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "modos.json"));
            service.Current.Region = new[] { 10, 20, 640, 360 };
            // Sem mostrar a pagina: carregada, ela abriria a lista de janelas, e listas abertas aparecem no monitor.
            var (page, window) = Open(bench, service);
            var modes = Named<Segmented>(page, "ModeBox");
            foreach (var mode in new[] { CaptureMode.Monitor, CaptureMode.Region })
            {
                service.Current.CaptureMode = mode;
                page.Enter();
                Equal((int)mode, modes.Selected, "modo em uso");
                Find<RadioButton>(modes).ElementAt((int)CaptureMode.Window).IsChecked = true;
                Pump(40);
                Equal((int)CaptureMode.Window, modes.Selected, "a lista de janelas esta a vista");
                Equal(mode, service.Current.CaptureMode, "nada muda ate uma janela ser escolhida");
                page.OnWindowsClosed(null, EventArgs.Empty);
                Equal((int)mode, modes.Selected, "fechou sem escolher");
                Equal(mode, service.Current.CaptureMode);
            }
            window.Close();
            bench.NoErrors();
        });

        Test("traduzir: o mapa desenha um retangulo por texto e da cor aos que tem legenda", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "mapa.json"));
            var session = new SessionController(bench.App.Dispatcher, service, bench.Diagnostics);
            var (page, window) = Open(bench, service, session: session);
            window.Show();
            var map = Named<RegionMap>(page, "Map");
            int Shapes()
            {
                page.UpdateLayout();
                return VisualTreeHelper.GetDrawing(map) is { } drawing ? Count(drawing) : 0;
            }
            int Lit() => VisualTreeHelper.GetDrawing(map) is { } drawing ? Count(drawing, (Brush)Application.Current.FindResource("Luz")) : 0;
            page.Update(RenderPreview.Live(4));
            Equal(7, Shapes(), "sete textos");
            Equal(4, Lit(), "quatro com legenda na tela");
            Equal("11 de 12 textos na tela", Named<TextBlock>(page, "PreviewText").Text);
            session.CaptionsHidden = true;
            page.Update(RenderPreview.Live(4));
            Equal("7 0", $"{Shapes()} {Lit()}", "escondidas, nenhuma legenda esta na tela");
            Equal("0 de 12 textos na tela", Named<TextBlock>(page, "PreviewText").Text);
            session.CaptionsHidden = false;
            page.Update(RenderPreview.Live(4) with { State = EngineState.Paused });
            Equal(0, Shapes(), "em pausa nada e lido");
            page.Update(RenderPreview.Live(4) with { State = EngineState.Error });
            Equal(0, Shapes(), "com erro na leitura tambem nao");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Pattern").Visibility, "fica o padrao");
            window.Close();
            bench.NoErrors();
        });
    }

    private static (TranslatePage Page, Window Window) Open(Bench bench, SettingsService service, HistoryLog? history = null, SessionController? session = null)
    {
        session ??= new SessionController(bench.App.Dispatcher, service, bench.Diagnostics);
        var page = new TranslatePage(service, session, history ?? new HistoryLog());
        // Como a janela faz: uma escolha nova mostra o estado de novo.
        page.Changed += () => page.Update(session.Current);
        var window = Host(page);
        page.Measure(new Size(window.Width, window.Height));
        page.Arrange(new Rect(0, 0, window.Width, window.Height));
        return (page, window);
    }

    /// <summary>Quantas formas o desenho tem; com fill, so as dessa cor.</summary>
    private static int Count(Drawing drawing, Brush? fill = null) => drawing is DrawingGroup group ? group.Children.Sum(child => Count(child, fill))
        : fill == null || ReferenceEquals((drawing as GeometryDrawing)?.Brush, fill) ? 1 : 0;
}
