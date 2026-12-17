using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TelaTradutor.App;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.Tests;

/// <summary>
/// Desenha as janelas em imagens sem nunca mostra-las na tela (nada aparece para quem esta
/// usando o computador). Uso: --render pasta [filme] - com "filme", grava tambem os quadros
/// da animacao de ligar e desligar em pasta/filme.
/// </summary>
public static class RenderPreview
{
    private static string _folder = "";

    public static int Run(string folder, bool film)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        QuietApp.Start();
        var temp = Path.Combine(Path.GetTempPath(), "tt-render-" + Guid.NewGuid());
        Directory.CreateDirectory(temp);
        try
        {
            if (film) Film(temp);
            else
                foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark }) Everything(temp, theme);
        }
        finally { Directory.Delete(temp, true); }
        return 0;
    }

    private static Snapshot Running(string original, string translation, int blocks = 12) => new()
    {
        State = EngineState.Running, Message = "Cada texto que aparecer ganha uma legenda.", Blocks = blocks, Translated = blocks - 1, Displayed = blocks - 1,
        CaptureStatus = "DXGI Desktop Duplication", Device = "GPU (DirectML), modelo preciso", TranslatorName = "Google (gratuito, não oficial)",
        Translator = ServiceHealth.Online,
        Regions = new[]
        {
            new RegionReport(1, new RectI(60, 600, 700, 40), original, translation, "Exibido", null, 0.98f, "ja"),
            new RegionReport(2, new RectI(60, 60, 90, 30), "はじめから", "Novo jogo", "Exibido", null, 0.97f, "ja"),
            new RegionReport(3, new RectI(60, 100, 90, 30), "120 / 300", null, "Rejeitado", "Só números", 0.99f, null),
        },
    };

    private static (MainWindow Window, Border Host) MainView(string temp, AppTheme theme)
    {
        var settings = new SettingsService(Path.Combine(temp, theme + ".json"));
        settings.Current.Theme = theme;
        settings.Current.OnlineConsent = true;
        settings.Save();
        var window = new MainWindow(settings, new DiagnosticsService(temp));
        var host = Detach(window, 420, 690);
        // O relogio das animacoes so anda depois que algo foi desenhado.
        for (int i = 0; i < 3; i++) { Draw(host); Pump(40); }
        return (window, host);
    }

    private static void Everything(string temp, AppTheme theme)
    {
        string prefix = theme == AppTheme.Dark ? "escuro-" : "";
        var (window, host) = MainView(temp, theme);
        void Shot(string name, FrameworkElement? element = null) => Save(element ?? host, Path.Combine(_folder, prefix + name + ".png"));
        Layout(host);
        window.SetLively(true);
        Pump(900);
        Shot("1-desligado");

        window.AskConsent();
        Pump(500);
        Shot("2-permissao");
        window.CloseConsent(false);
        Pump(300);

        window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
        Pump(700);
        Shot("3-preparando");
        var on = Running("昨日の夜、あの森で不思議な光を見たんだ。", "Ontem à noite, vi uma luz estranha naquela floresta.");
        window.Show(on);
        foreach (int ms in new[] { 130, 260, 420 })
        {
            Pump(ms == 130 ? 130 : 110);
            Shot($"4-ligando-{ms}");
        }
        Pump(900);
        Shot("5-ligado");
        window.Show(on with { State = EngineState.Paused, Message = "Janela sensível aberta. A tradução volta quando ela sair da frente." });
        Pump(700);
        Shot("6-pausa");
        window.Show(on with { Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão. Verifique a internet." });
        Pump(700);
        Shot("7-problema");

        var settings = new SettingsService(Path.Combine(temp, theme + ".json"));
        var config = new SettingsWindow(settings);
        var configHost = Detach(config, 760, 620);
        for (int i = 0; i < 6; i++)
        {
            config.OpenPage(i, animate: false);
            ((Segmented)config.FindName("Nav")).Selected = i;
            Layout(configHost);
            Pump(350);
            Shot($"8-config-{i + 1}", configHost);
        }

        var log = new HistoryLog();
        var empty = Detach(new HistoryWindow(log), 470, 620);
        Layout(empty);
        Pump(300);
        Shot("9-historico-vazio", empty);
        foreach (var (o, t) in new[]
        {
            ("はじめから", "Novo jogo"), ("I've been waiting for you.", "Eu estava esperando por você."),
            ("昨日の夜、あの森で不思議な光を見たんだ。", "Ontem à noite, vi uma luz estranha naquela floresta."),
            ("もちろん行くよ。でも、夜の森は危ないから気をつけないと。", "Claro que vou. Mas a floresta à noite é perigosa, precisamos tomar cuidado."),
            ("鍵を手に入れた！", "Você conseguiu a chave!"),
        })
            log.Add(new[] { new RegionReport(1, default, o, t, "Exibido", null, 1, "ja") }, new DateTime(2026, 12, 16, 22, 41, 0).AddMinutes(log.Entries.Count));
        var history = Detach(new HistoryWindow(log), 470, 620);
        Layout(history);
        Pump(300);
        Shot("9-historico", history);

        var diagnostics = new DiagnosticsWindow(new DiagnosticsService(temp));
        diagnostics.Update(on);
        var diagnosticsHost = Detach(diagnostics, 940, 640);
        Layout(diagnosticsHost);
        Pump(200);
        Shot("10-diagnostico", diagnosticsHost);

        var compact = new CompactWindow(null);
        var bar = Detach(compact, 272, 84, transparent: true);
        Layout(bar);
        compact.Update(MainWindow.VisualMode.Off, "Pronto para traduzir", "", false);
        Pump(500);
        Shot("11-compacto-desligado", bar);
        compact.Update(MainWindow.VisualMode.On, "Traduzindo a tela", "", false);
        Pump(900);
        Shot("11-compacto-ligado", bar);
        compact.Update(MainWindow.VisualMode.Problem, "Tradutor fora do ar", "", false);
        Pump(900);
        Shot("11-compacto-problema", bar);

        var selector = new RegionSelectorWindow(new Core.Capture.MonitorInfo(@"\\.\DISPLAY1", new RectI(0, 0, 1280, 720), true, 1));
        var region = Detach(selector, 1280, 720, transparent: true);
        Layout(region);
        Pump(200);
        Shot("12-regiao", region);
    }

    /// <summary>Quadros da animacao principal, cada um com o instante real no nome (ms).</summary>
    private static void Film(string temp)
    {
        var (window, host) = MainView(temp, AppTheme.Light);
        Layout(host);
        window.SetLively(true);
        var folder = Path.Combine(_folder, "filme");
        Directory.CreateDirectory(folder);
        var frames = new List<(int Ms, BitmapSource Image)>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Record(int until)
        {
            while (clock.ElapsedMilliseconds < until)
            {
                Pump(12);
                frames.Add(((int)clock.ElapsedMilliseconds, Draw(host)));
            }
        }
        Pump(300);
        clock.Restart();
        window.Enter();
        Record(1500);
        window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
        Record(2500);
        window.Show(Running("昨日の夜、あの森で不思議な光を見たんだ。", "Ontem à noite, vi uma luz estranha naquela floresta."));
        Record(4300);
        window.Show(Running("本当に？私も一緒に行っていい？", "Sério? Posso ir com você?", 9) with { State = EngineState.Processing });
        Record(5900);
        window.Show(Running("もちろん行くよ。", "Claro que vou.", 9));
        Record(7200);
        window.Show(Snapshot.Idle(EngineState.Off, ""));
        Record(9000);
        foreach (var (ms, image) in frames) Encode(image, Path.Combine(folder, $"{ms:00000}.png"));
        Console.WriteLine($"{frames.Count} quadros");
    }

    /// <summary>Tira o conteudo da janela (que nunca e mostrada) para desenhar em memoria.</summary>
    private static Border Detach(Window window, double width, double height, bool transparent = false)
    {
        var root = (FrameworkElement)window.Content;
        // Os nomes do XAML continuam valendo: as animacoes usam as referencias diretas.
        window.Content = null;
        var host = new Border { Child = root, Width = width, Height = height };
        if (!transparent)
        {
            host.SetResourceReference(Border.BackgroundProperty, "Bg");
            host.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            host.BorderThickness = new Thickness(1);
        }
        host.SetResourceReference(TextElement.ForegroundProperty, "Text");
        host.SetValue(TextElement.FontFamilyProperty, window.FontFamily);
        host.SetValue(TextElement.FontSizeProperty, 13.0);
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
        host.UseLayoutRounding = true;
        foreach (var resource in window.Resources.Keys) host.Resources[resource] = window.Resources[resource];
        return host;
    }

    private static void Pump(int milliseconds) => QuietApp.Pump(milliseconds);

    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(element.Width, element.Height));
        element.Arrange(new Rect(0, 0, element.Width, element.Height));
        element.UpdateLayout();
    }

    private static BitmapSource Draw(FrameworkElement element)
    {
        Layout(element);
        var bitmap = new RenderTargetBitmap((int)element.Width, (int)element.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        bitmap.Freeze();
        return bitmap;
    }

    private static void Save(FrameworkElement element, string path) => Encode(Draw(element), path);

    private static void Encode(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
