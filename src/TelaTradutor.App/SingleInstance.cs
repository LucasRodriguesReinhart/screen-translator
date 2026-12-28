using System.Threading;

namespace TelaTradutor.App;

/// <summary>
/// Uma copia so do programa. A segunda avisa a primeira por um evento com nome e sai; a
/// primeira traz a janela para a frente.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _signal;
    private RegisteredWaitHandle? _wait;

    /// <summary>Falso quando ja havia uma copia aberta (ela acabou de ser avisada).</summary>
    public bool IsFirst { get; }

    public SingleInstance(string name)
    {
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool created);
        IsFirst = created;
        if (!created) _signal.Set();
    }

    /// <summary>Chama a acao (fora da linha da interface) cada vez que outra copia avisar.</summary>
    public void Listen(Action signaled) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => signaled(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _signal.Dispose();
    }
}
