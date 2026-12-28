using System.Windows;
using System.Windows.Threading;

namespace TelaTradutor.Tests;

/// <summary>
/// Aplicacao dos testes: so os estilos do programa. Nunca usar App.App aqui: o WPF chama
/// OnStartup sozinho no primeiro ciclo da fila, e isso abre a janela real, com as
/// configuracoes reais, na tela de quem esta usando o computador.
/// </summary>
public static class QuietApp
{
    public static Application Start()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // A paleta vem primeiro, como em App.xaml: e a posicao que o ThemeManager troca.
        foreach (var name in new[] { "Palette.Dia", "Theme" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"/TelaTradutor;component/Brand/{name}.xaml", UriKind.Relative) });
        return app;
    }

    /// <summary>Deixa animacoes e layout andarem, e para tudo se algo aparecer na tela.</summary>
    public static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
        if (Application.Current is not { } app) return; // ja encerrou
        foreach (Window window in app.Windows)
            if (window.IsVisible && window.Left > -10000)
            {
                Console.WriteLine($"PARADO: a janela '{window.Title}' apareceu na tela durante um teste.");
                Environment.Exit(2);
            }
    }
}
