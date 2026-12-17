using System.Threading;
using System.Windows;
using System.Windows.Threading;
using TelaTradutor.Core;

namespace TelaTradutor.App;

public partial class App : Application
{
    private Mutex? _single;
    private DiagnosticsService? _diagnostics;
    private bool _errorShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _single = new Mutex(true, @"Local\TelaTradutor.6", out bool first);
        if (!first)
        {
            MessageBox.Show("O TelaTradutor já está aberto.", "TelaTradutor", MessageBoxButton.OK, MessageBoxImage.Information);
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

        // As janelas do programa nao contam como mudanca de tela (as animacoes dele fariam
        // o leitor trabalhar a toa).
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is not Window window) return;
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            TelaTradutor.Core.Capture.DesktopInfo.RegisterOwn(handle);
            window.Closed += (_, _) => TelaTradutor.Core.Capture.DesktopInfo.UnregisterOwn(handle);
        }));

        var settings = new SettingsService();
        if (settings.LoadError != null) _diagnostics.Log(settings.LoadError);
        MainWindow = new MainWindow(settings, _diagnostics);
        MainWindow.Show();
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _diagnostics?.Log("Erro na interface", e.Exception);
        e.Handled = true;
        if (_errorShown) return;
        _errorShown = true;
        MessageBox.Show($"Ocorreu um erro: {e.Exception.Message}\n\nDetalhes em:\n{_diagnostics?.LogPath}",
            "TelaTradutor", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _single?.Dispose();
        base.OnExit(e);
    }
}
