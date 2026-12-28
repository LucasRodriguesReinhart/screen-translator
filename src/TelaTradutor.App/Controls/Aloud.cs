using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Avisos que aparecem depois de uma acao: o leitor de tela diz o texto novo sem o foco sair do lugar.</summary>
public static class Aloud
{
    public static void Say(TextBlock block, string text)
    {
        block.Text = text;
        AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
        if (text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
