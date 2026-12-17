using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.App;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Abre as janelas de verdade longe de qualquer monitor, sem foco e fora da barra de
/// tarefas: exercita o ciclo de vida real (molduras, eventos, fechar) sem aparecer para
/// quem esta usando o computador. Uso: --janelas
/// </summary>
public static class HiddenWindows
{
    private static T Away<T>(T window) where T : Window
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -30000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        return window;
    }

    private static void Pump(int milliseconds) => QuietApp.Pump(milliseconds);

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var inner in Find<T>(child)) yield return inner;
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    public static void Run()
    {
        var app = QuietApp.Start();
        var errors = new List<string>();
        app.DispatcherUnhandledException += (_, e) => { errors.Add(e.Exception.ToString()); e.Handled = true; };
        var temp = Path.Combine(Path.GetTempPath(), "tt-janelas-" + Guid.NewGuid());
        Directory.CreateDirectory(temp);
        var diagnostics = new DiagnosticsService(temp);
        void NoErrors() { if (errors.Count > 0) { var all = string.Join("\n", errors); errors.Clear(); throw new Exception(all); } }

        Test("configuracoes: abrir e salvar sem mexer mantem tudo igual", () =>
        {
            var path = Path.Combine(temp, "a.json");
            var service = new SettingsService(path);
            var s = service.Current;
            (s.Theme, s.CaptionTheme, s.ReduceMotion, s.Display) = (AppTheme.Dark, CaptionTheme.Dark, false, DisplayMode.Below);
            (s.IntervalMs, s.Device, s.OnlineConsent, s.MinFontSize, s.FontScale) = (100, ComputeDevice.Gpu, true, 9, 1.25f);
            (s.AnimateCaptions, s.WaitForTyping, s.RememberTranslations, s.ShowReading) = (false, false, true, false);
            s.ExcludedProcesses = new() { "KeePass", "Banco" };
            service.Save();
            var before = JsonSerializer.Serialize(service.Current);
            var window = Away(new SettingsWindow(service));
            window.ContentRendered += (_, _) =>
            {
                for (int i = 0; i < 6; i++) { window.OpenPage(i, animate: true); Pump(60); }
                Click(Find<Button>(window).First(b => b.IsDefault));
            };
            Equal(true, window.ShowDialog());
            Equal(before, JsonSerializer.Serialize(new SettingsService(path).Current));
            NoErrors();
        });

        Test("configuracoes: padroes nao mudam o que foi salvo ate clicar em Salvar", () =>
        {
            var service = new SettingsService(Path.Combine(temp, "a.json"));
            var before = JsonSerializer.Serialize(service.Current);
            var window = Away(new SettingsWindow(service));
            window.ContentRendered += (_, _) =>
            {
                Click(Find<Button>(window).First(b => b.Content as string == "Restaurar padrões"));
                Pump(60);
                Equal(0, ((Segmented)window.FindName("ThemeBox")).Selected, "tema");
                window.Close();
            };
            Assert(window.ShowDialog() != true, "fechou sem salvar");
            Equal(before, JsonSerializer.Serialize(service.Current));
            NoErrors();
        });

        Test("historico e diagnostico: abrir, procurar, limpar e fechar", () =>
        {
            var log = new HistoryLog();
            log.Add(new[]
            {
                new RegionReport(1, default, "はじめから", "Novo jogo", "Exibido", null, 1, "ja"),
                new RegionReport(2, default, "つづきから", "Continuar", "Exibido", null, 1, "ja"),
            }, DateTime.Now);
            var history = Away(new HistoryWindow(log));
            history.Show();
            Pump(80);
            var list = (ListBox)history.FindName("List");
            Equal(2, list.Items.Count);
            ((TextBox)history.FindName("Search")).Text = "contin";
            Pump(40);
            Equal(1, list.Items.Count, "busca");
            log.Add(new[] { new RegionReport(3, default, "セーブする", "Salvar", "Exibido", null, 1, "ja") }, DateTime.Now);
            Pump(40);
            Equal(1, list.Items.Count, "texto novo respeita a busca");
            Click((Button)history.FindName("ClearAll"));
            Pump(40);
            Equal(Visibility.Visible, ((FrameworkElement)history.FindName("Empty")).Visibility, "estado vazio");
            history.Close();
            log.Add(new[] { new RegionReport(4, default, "もういちど", "De novo", "Exibido", null, 1, "ja") }, DateTime.Now);

            var window = Away(new DiagnosticsWindow(diagnostics));
            window.Show();
            window.Update(Snapshot.Idle(EngineState.Running, "ok"));
            Pump(80);
            window.Close();
            NoErrors();
        });

        Test("barra compacta: nao rouba o foco e acompanha o estado", () =>
        {
            // So cria a janela (sem mostrar): visivel, ela voltaria para dentro do monitor.
            var bar = new CompactWindow(new[] { -30000.0, -30000.0 });
            var handle = new WindowInteropHelper(bar).EnsureHandle();
            Assert(handle != IntPtr.Zero, "janela");
            foreach (var mode in Enum.GetValues<MainWindow.VisualMode>()) bar.Update(mode, "titulo", "mensagem", mode == MainWindow.VisualMode.Busy);
            Pump(60);
            bar.Close();
            NoErrors();
        });

        Test("janela principal: abrir, perguntar, trocar o tema e encerrar", () =>
        {
            var service = new SettingsService(Path.Combine(temp, "b.json"));
            bool ended = false;
            var window = Away(new MainWindow(service, diagnostics));
            app.Exit += (_, _) => ended = true;
            window.Show();
            Pump(400);
            var answer = window.AskConsent();
            Pump(200);
            window.CloseConsent(false);
            Equal(false, answer.GetAwaiter().GetResult());
            ThemeManager.Apply(AppTheme.Dark);
            window.SetLively(true);
            Pump(200);
            NoErrors();
            window.Close();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!ended && watch.ElapsedMilliseconds < 8000 && !app.Dispatcher.HasShutdownStarted) Pump(50);
            NoErrors();
            Assert(app.Dispatcher.HasShutdownStarted || ended, "o programa nao encerrou");
            Console.WriteLine($"       encerrou em {watch.ElapsedMilliseconds} ms");
        });
        try { Directory.Delete(temp, true); } catch (IOException) { }
    }
}
