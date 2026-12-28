using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TelaTradutor.App;

/// <summary>
/// Aviso curto na barra de uma pagina, no lugar do que fica ali: 1,8 s; uma frase inteira, 4 s; e o quadrado
/// do problema, tambem 4 s, quando nao deu certo. Pode ocupar duas linhas; o que nao couber fica na dica.
/// O leitor de tela diz os avisos sem o foco sair do lugar, estes e os escritos noutro texto (Announce e Live).
/// </summary>
public sealed class Notice : DockPanel
{
    /// <summary>Onde a copia vai parar; os testes trocam, porque a area de transferencia e de quem usa o computador.</summary>
    internal static Action<string> Put { get; set; } = Clipboard.SetText;

    private readonly StateMark _mark = new() { Kind = MarkKind.Problem, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, MaxHeight = 44, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DispatcherTimer _timer = new();

    public Notice()
    {
        _text.SetResourceReference(StyleProperty, "Note");
        SetDock(_mark, Dock.Left);
        Children.Add(_mark);
        Children.Add(_text);
        Visibility = Visibility.Collapsed;
        _timer.Tick += (_, _) => Show(false);
    }

    /// <summary>O que o aviso esconde enquanto aparece.</summary>
    public UIElement? Replaces { get; set; }

    public string Text => _text.Text;

    /// <summary>"stay": algo ainda esta acontecendo, e o aviso fica ate o seguinte.</summary>
    public void Say(string text, bool problem = false, bool stay = false)
    {
        _text.ToolTip = text;
        _mark.Visibility = problem ? Visibility.Visible : Visibility.Collapsed;
        _timer.Interval = TimeSpan.FromSeconds(problem || text.Length > 30 ? 4 : 1.8);
        Show(true);
        if (stay) _timer.Stop();
        Announce(_text, text);
    }

    /// <summary>Escreve um aviso num texto da pagina e o faz ser dito.</summary>
    public static void Announce(TextBlock block, string text)
    {
        block.Text = text;
        AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
        if (text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>O mesmo para um texto ligado a uma linha de lista: cada texto novo e dito.</summary>
    public static readonly DependencyProperty LiveProperty = DependencyProperty.RegisterAttached("Live", typeof(string), typeof(Notice),
        new PropertyMetadata("", (block, e) => Announce((TextBlock)block, (string?)e.NewValue ?? "")));

    public static string? GetLive(TextBlock block) => (string?)block.GetValue(LiveProperty);
    public static void SetLive(TextBlock block, string? value) => block.SetValue(LiveProperty, value);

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
