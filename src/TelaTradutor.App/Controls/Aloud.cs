using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Avisos que aparecem depois de uma acao: o leitor de tela diz o texto novo sem o foco sair do lugar.</summary>
public static class Aloud
{
    /// <summary>O mesmo para um texto ligado a uma linha de lista: cada texto novo e dito.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Aloud),
        new PropertyMetadata("", (block, e) => Say((TextBlock)block, (string?)e.NewValue ?? "")));

    public static string? GetText(TextBlock block) => (string?)block.GetValue(TextProperty);
    public static void SetText(TextBlock block, string? value) => block.SetValue(TextProperty, value);

    public static void Say(TextBlock block, string text)
    {
        block.Text = text;
        AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
        if (text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
