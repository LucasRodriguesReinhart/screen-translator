using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>
/// Aviso curto na barra de uma pagina, no lugar do que fica ali: 1,8 s, ou 4 s com o quadrado do problema
/// quando nao deu certo. Numa janela estreita pode ocupar duas linhas.
/// </summary>
public sealed class Notice : DockPanel
{
    /// <summary>Onde a copia vai parar; os testes trocam, porque a area de transferencia e de quem usa o computador.</summary>
    internal static Action<string> Put { get; set; } = Clipboard.SetText;

    private readonly StateMark _mark = new() { Kind = MarkKind.Problem, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _timer = new();

    public Notice()
    {
        _text.SetResourceReference(StyleProperty, "Note");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        SetDock(_mark, Dock.Left);
        Children.Add(_mark);
        Children.Add(_text);
        Visibility = Visibility.Collapsed;
        _timer.Tick += (_, _) => Show(false);
    }

    /// <summary>O que o aviso esconde enquanto aparece.</summary>
    public UIElement? Replaces { get; set; }

    public string Text => _text.Text;

    public void Say(string text, bool problem = false)
    {
        _text.Text = text;
        _mark.Visibility = problem ? Visibility.Visible : Visibility.Collapsed;
        _timer.Interval = TimeSpan.FromSeconds(problem ? 4 : 1.8);
        Show(true);
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(_text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Copia o texto e avisa se deu certo.</summary>
    public void Copy(string text, string done = "Copiado.")
    {
        try
        {
            Put(text);
            Say(done);
        }
        catch (COMException) { Say("Área de transferência ocupada. Tente de novo.", problem: true); }
    }

    private void Show(bool on)
    {
        _timer.Stop();
        if (on) _timer.Start();
        Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (Replaces != null) Replaces.Visibility = on ? Visibility.Hidden : Visibility.Visible;
    }
}
