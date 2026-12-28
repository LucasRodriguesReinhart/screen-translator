using System.Windows.Controls;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>Nomes e contexto: por enquanto so o lugar da pagina, com o titulo e uma frase.</summary>
public partial class ContextPage : UserControl, IShellPage
{
    public ContextPage() => InitializeComponent();

    public void Enter() { }

    public void Update(Snapshot snapshot) { }
}
