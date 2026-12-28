using System.Windows;
using System.Windows.Threading;
using TelaTradutor.Core;

namespace TelaTradutor.App;

public partial class App : Application
{
    /// <summary>Passado a propria copia que se abre de novo ao fechar, porque outra chamou nesse meio tempo.</summary>
    private const string CalledArgument = "--chamado";

    private SingleInstance? _single;
    private DiagnosticsService? _diagnostics;
    private bool _errorShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Segunda copia: a primeira ja foi avisada e vem para a frente.
        _single = new SingleInstance(@"Local\TelaTradutor.8", older: @"Local\TelaTradutor.6");
        if (!_single.IsFirst)
        {
            Shutdown();
            return;
        }
        // As versoes 6 e 7 usam as mesmas preferencias, os mesmos atalhos e a mesma placa de video.
        if (_single.OlderIsOpen)
        {
            MessageBox.Show("Uma versão anterior do TelaTradutor está aberta. Feche-a e abra esta de novo.", "TelaTradutor", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _diagnostics = new DiagnosticsService();
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) _diagnostics.Log("Erro fatal", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _diagnostics.Log("Erro em tarefa de fundo", args.Exception);
            args.SetObserved();
        };

        OwnWindows.Watch();
        var settings = new SettingsService();
        void Report() { if (settings.LoadError is { } problem) _diagnostics.Log(problem); }
        Report();
        settings.Saved += Report;
        var window = new MainWindow(settings, _diagnostics, called: e.Args.Contains(CalledArgument));
        MainWindow = window;
        // Fechar leva alguns segundos com a janela ja escondida: quem abre o programa nesse meio tempo nao fica sem ele.
        window.Closing += (_, _) => _single.StopListening();
        window.Show();
        _single.Listen(() => Dispatcher.BeginInvoke(window.BringToFront));
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _diagnostics?.Log("Erro na interface", e.Exception);
        e.Handled = true;
        if (_errorShown) return;
        _errorShown = true;
        var details = _diagnostics is { ToDisk: true } ? $"Detalhes em:\n{_diagnostics.LogPath}"
            : "Os detalhes estão em Diagnóstico > Registro até você fechar o programa.";
        MessageBox.Show($"Ocorreu um erro: {e.Exception.Message}\n\n{details}",
            "TelaTradutor", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        bool again = _single is { IsFirst: true, OlderIsOpen: false } single && single.CalledAgain();
        _single?.Dispose();
        if (again && Environment.ProcessPath is { } path) System.Diagnostics.Process.Start(path, CalledArgument)?.Dispose();
        base.OnExit(e);
    }
}
