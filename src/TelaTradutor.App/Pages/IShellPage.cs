using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

public enum ShellPage { Translate, Reader, History, Context, Settings, Diagnostics }

/// <summary>Uma pagina do vazio da janela. A janela cria cada uma na primeira visita e a guarda.</summary>
public interface IShellPage
{
    /// <summary>A pagina ficou visivel (primeira vez ou de volta).</summary>
    void Enter();

    /// <summary>Estado novo da sessao; so e chamado com a pagina visivel (e uma vez ao entrar).</summary>
    void Update(Snapshot snapshot);

    /// <summary>A pagina tem um botao ou uma barra acesa: so uma coisa acende por vista, e o Ligar do pe perde a luz.</summary>
    bool Lit => false;
}
