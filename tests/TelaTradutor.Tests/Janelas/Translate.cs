using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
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

        Test("traduzir: o mapa desenha um retangulo por texto e contorna os que tem legenda", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "mapa.json"));
            var (page, window) = Open(bench, service);
            window.Show();
            var map = Named<RegionMap>(page, "Map");
            int Shapes()
            {
                page.UpdateLayout();
                return VisualTreeHelper.GetDrawing(map) is { } drawing ? Count(drawing) : 0;
            }
            page.Update(RenderPreview.Live(4));
            Equal(7 + 4, Shapes(), "sete textos, quatro com legenda na tela");
            page.Update(RenderPreview.Live(4) with { State = EngineState.Paused });
            Equal(0, Shapes(), "em pausa nada e lido");
            page.Update(RenderPreview.Live(4) with { State = EngineState.Error });
            Equal(0, Shapes(), "com erro na leitura tambem nao");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Pattern").Visibility, "fica o padrao");
            window.Close();
            bench.NoErrors();
        });
    }

    private static (TranslatePage Page, Window Window) Open(Bench bench, SettingsService service)
    {
        var page = new TranslatePage(service, new SessionController(bench.App.Dispatcher, service, bench.Diagnostics), new HistoryLog());
        var window = Host(page);
        page.Measure(new Size(window.Width, window.Height));
        page.Arrange(new Rect(0, 0, window.Width, window.Height));
        return (page, window);
    }

    private static int Count(Drawing drawing) => drawing is DrawingGroup group ? group.Children.Sum(Count) : 1;
}
