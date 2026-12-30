using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TelaTradutor.Core;
using TelaTradutor.Tests.Janelas;

namespace TelaTradutor.Tests;

/// <summary>
/// Abre as janelas de verdade longe de qualquer monitor, sem foco e fora da barra de
/// tarefas: exercita o ciclo de vida real (molduras, eventos, fechar) sem aparecer para
/// quem esta usando o computador. Uso: --janelas. Aqui ficam a lista e o que os cenarios
/// dividem; cada area tem o seu arquivo em Janelas/.
/// </summary>
public static class HiddenWindows
{
    /// <summary>O que os cenarios dividem: a aplicacao de teste, uma pasta temporaria e os erros que escaparam.</summary>
    public sealed class Bench
    {
        private readonly List<string> _errors = new();

        public Application App { get; }
        public string Temp { get; }
        public DiagnosticsService Diagnostics { get; }

        public Bench(Application app, string temp)
        {
            App = app;
            Temp = temp;
            Diagnostics = new DiagnosticsService(temp);
            app.DispatcherUnhandledException += (_, e) => { _errors.Add(e.Exception.ToString()); e.Handled = true; };
        }

        public void NoErrors()
        {
            if (_errors.Count == 0) return;
            var all = string.Join("\n", _errors);
            _errors.Clear();
            throw new Exception(all);
        }
    }

    public static T Away<T>(T window) where T : Window
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -30000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        return window;
    }

    /// <summary>Uma pagina sozinha numa janela do tamanho do vazio, longe dos monitores.</summary>
    public static Window Host(FrameworkElement page) => Away(new Window
    {
        Content = page, Width = 728, Height = 496, WindowStyle = WindowStyle.None, Style = (Style)Application.Current.FindResource("BrandWindow"),
    });

    public static void Pump(int milliseconds) => QuietApp.Pump(milliseconds);

    public static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var inner in Find<T>(child)) yield return inner;
        }
    }

    public static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>Clica numa secao que abre, como a pessoa.</summary>
    public static void Open(ToggleButton section, bool open)
    {
        section.IsChecked = open;
        Click(section);
    }

    /// <summary>Escreve no campo e sai dele. Sem foco de verdade (a janela nunca o toma), o teste avisa a saida.</summary>
    public static void TypeAndLeave(TextBox field, string text)
    {
        field.Text = text;
        Leave(field);
    }

    public static void Leave(UIElement field) =>
        field.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, field, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });

    /// <summary>Aperta uma tecla num elemento, primeiro na ida (Preview) e depois na volta.</summary>
    public static void Press(UIElement element, Key key)
    {
        var source = PresentationSource.FromVisual(element) ?? new NoSource();
        foreach (var route in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = route };
            element.RaiseEvent(args);
            if (args.Handled) return;
        }
    }

    /// <summary>A origem de uma tecla quando a pagina esta sendo so desenhada, sem janela nenhuma.</summary>
    private sealed class NoSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }

    public static void Run()
    {
        var temp = Path.Combine(Path.GetTempPath(), "tt-janelas-" + Guid.NewGuid());
        Directory.CreateDirectory(temp);
        var bench = new Bench(QuietApp.Start(), temp);
        BrandScenarios.Run(bench);
        ComponentScenarios.Run(bench);
        IntroScenarios.Run(bench);
        TermsScenarios.Run(bench);
        SettingsScenarios.Run(bench);
        HistoryScenarios.Run(bench);
        ReaderScenarios.Run(bench);
        ContextScenarios.Run(bench);
        DiagnosticsScenarios.Run(bench);
        CompactScenarios.Run(bench);
        TranslateScenarios.Run(bench);
        OutsideScenarios.Run(bench);
        // Por ultimo: fechar a janela principal encerra a aplicacao.
        ShellScenarios.Run(bench);
        try { Directory.Delete(temp, true); } catch (IOException) { }
    }
}
