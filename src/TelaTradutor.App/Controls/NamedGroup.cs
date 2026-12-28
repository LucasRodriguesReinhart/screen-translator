using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Um bloco com nome para o leitor de tela: nos paineis e bordas do WPF o AutomationProperties.Name sozinho nao chega a ele.</summary>
public sealed class NamedGroup : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this);
}

/// <summary>Apresenta um elemento como grupo, com o nome dado em AutomationProperties.Name.</summary>
internal sealed class GroupPeer : FrameworkElementAutomationPeer
{
    public GroupPeer(FrameworkElement owner) : base(owner) { }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
}
