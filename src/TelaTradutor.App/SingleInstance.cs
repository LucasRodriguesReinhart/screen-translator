using System.Threading;

namespace TelaTradutor.App;

/// <summary>
/// Uma copia so do programa. A segunda avisa a primeira por um evento com nome e sai; a
/// primeira traz a janela para a frente ou, se ja esta fechando, abre de novo no fim.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _signal;
    private readonly Mutex? _older;
    private RegisteredWaitHandle? _wait;

    /// <summary>Falso quando ja havia uma copia aberta (ela acabou de ser avisada).</summary>
    public bool IsFirst { get; }

    /// <summary>Uma versao anterior, que so conhece o nome dela, esta aberta.</summary>
    public bool OlderIsOpen { get; }

    /// <summary>"older" e o nome que as versoes anteriores reservam: fica reservado aqui tambem, para elas nao abrirem por cima desta.</summary>
    public SingleInstance(string name, string? older = null)
    {
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool created);
        IsFirst = created;
        if (!created) _signal.Set();
        else if (older != null)
        {
            _older = new Mutex(false, older, out bool free);
            OlderIsOpen = !free;
        }
    }

    /// <summary>Chama a acao (fora da linha da interface) cada vez que outra copia avisar.</summary>
    public void Listen(Action signaled) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => signaled(), null, Timeout.Infinite, executeOnlyOnce: false);

    /// <summary>A primeira copia comecou a fechar: daqui em diante os avisos ficam guardados para CalledAgain.</summary>
    public void StopListening()
    {
        _wait?.Unregister(null);
        _wait = null;
    }

    /// <summary>Outra copia avisou (e saiu) depois de StopListening: a pessoa quer o programa aberto.</summary>
    public bool CalledAgain() => _signal.WaitOne(0);

    public void Dispose()
    {
        StopListening();
        _older?.Dispose();
        _signal.Dispose();
    }
}
