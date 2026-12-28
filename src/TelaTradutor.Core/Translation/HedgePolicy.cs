namespace TelaTradutor.Core.Translation;

/// <summary>
/// Decide quando um pedido lento ganha uma segunda tentativa em paralelo, por outra conexao: e
/// para o pedido que ficou parado na rede, enquanto a fala espera sem legenda. Os limites existem
/// para nao pesar num servico gratuito: so acima do corte, poucas por minuto, e nenhuma depois
/// que o servico acusou limite de uso.
/// </summary>
public sealed class HedgePolicy
{
    public const int FloorMs = 400, CeilingMs = 5000, PerMinute = 4;
    /// <summary>Corte enquanto ainda nao ha tempos suficientes para calcular: acima do que uma frase nova costuma levar.</summary>
    public const int StartMs = 3500;
    /// <summary>
    /// Frase nova leva de 1 a 3 s so no servidor, e pedir de novo o que ele ainda esta traduzindo
    /// nao adianta a resposta: o corte fica bem acima do que os pedidos vem levando. Nos 144
    /// pedidos reais do experimento, cortar no proprio percentil 95 daria segunda tentativa a 11
    /// pedidos normais; com esta margem, a nenhum.
    /// </summary>
    private const double Margin = 1.5;
    private const int Window = 32, MinSamples = 8;

    private readonly Func<long> _clock;
    private readonly object _gate = new();
    private readonly double[] _recent = new double[Window];
    private readonly Queue<long> _extras = new();
    private int _count, _next;
    private bool _limited;

    public HedgePolicy(Func<long>? clock = null) => _clock = clock ?? (() => Environment.TickCount64);

    /// <summary>A partir de quantos ms o pedido conta como parado: uma vez e meia o percentil 95 dos ultimos, nunca abaixo de 400.</summary>
    public int CutoffMs
    {
        get
        {
            lock (_gate)
            {
                if (_count < MinSamples) return StartMs;
                var sorted = _recent.AsSpan(0, _count).ToArray();
                Array.Sort(sorted);
                return (int)Math.Clamp(Margin * DiagnosticsService.Percentile(sorted, 0.95), FloorMs, CeilingMs);
            }
        }
    }

    public void Record(double ms)
    {
        lock (_gate)
        {
            _recent[_next] = ms;
            _next = (_next + 1) % Window;
            if (_count < Window) _count++;
        }
    }

    /// <summary>O servico acusou limite de uso: daqui em diante nenhum pedido a mais.</summary>
    public void NoteLimit()
    {
        lock (_gate) _limited = true;
    }

    /// <summary>Gasta uma tentativa extra, se ainda couber no teto do ultimo minuto.</summary>
    public bool TryTake()
    {
        lock (_gate)
        {
            if (_limited) return false;
            long now = _clock();
            while (_extras.Count > 0 && now - _extras.Peek() >= 60_000) _extras.Dequeue();
            if (_extras.Count >= PerMinute) return false;
            _extras.Enqueue(now);
            return true;
        }
    }
}
