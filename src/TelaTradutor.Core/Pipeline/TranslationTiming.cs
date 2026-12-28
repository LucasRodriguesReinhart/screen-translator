namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// Marca quando as traducoes chegam: quanto cada uma esperou para aparecer, e se o pedido
/// veio depois de uma pausa longa (a conexao com o servico ja fechada, o pedido demora mais).
/// </summary>
public sealed class TranslationTiming
{
    /// <summary>O .NET fecha a conexao parada ha um minuto.</summary>
    public const long IdleMs = 60_000;

    private readonly object _gate = new();
    private long? _last, _waiting;

    /// <summary>Um lote chegou agora, depois de <paramref name="ms"/>; true se foi o primeiro pedido depois de uma pausa.</summary>
    public bool Arrived(double ms, long now)
    {
        lock (_gate)
        {
            bool idle = _last is { } last && now - ms - last > IdleMs;
            _last = now;
            _waiting ??= now;
            return idle;
        }
    }

    /// <summary>Quando chegou a traducao mais antiga ainda nao aplicada (null = nenhuma), e zera a espera.</summary>
    public long? Take()
    {
        lock (_gate)
        {
            var waiting = _waiting;
            _waiting = null;
            return waiting;
        }
    }
}
