namespace TelaTradutor.Core.Ocr;

/// <summary>
/// Com o mesmo modelo na placa de video e no processador, quem le a proxima: a placa, com um prazo, ou, se ela anda mais
/// lenta que o processador, ele. Os tempos sao por milhao de pontos, porque as faixas lidas mudam de tamanho.
/// </summary>
public sealed class SparePace
{
    /// <summary>De quanto em quanto tempo a placa que ficou para tras corre junto com o processador, para ver se ja melhorou.</summary>
    public const int ProbeMs = 4000;
    /// <summary>O prazo minimo: menos que isto e o vaivem normal de uma execucao.</summary>
    public const int LeastMs = 30;
    private readonly object _gate = new();
    private double _card, _spare;
    private long _probeAt;

    private static double Size(int[] shape) => shape[^1] * (double)shape[^2] / 1e6;

    /// <summary>A media das ordens de grandeza: uma travada de 3 s conta na hora, e tres execucoes boas bastam para ela ser esquecida.</summary>
    private static double Mix(double known, double now) => known == 0 ? now : Math.Sqrt(known * Math.Max(now, 0.01));

    public void Card(double ms, int[] shape) { lock (_gate) _card = Mix(_card, ms / Size(shape)); }

    public void Spare(double ms, int[] shape) { lock (_gate) _spare = Mix(_spare, ms / Size(shape)); }

    /// <summary>A placa de video anda mais lenta que o processador.</summary>
    public bool Behind { get { lock (_gate) return _spare > 0 && _card > _spare; } }

    /// <summary>A placa de video deve rodar este formato agora? <paramref name="wait"/> = quantos ms esperar por ela; 0 = so medir, sem esperar.</summary>
    public bool Ask(int[] shape, long now, out int wait)
    {
        lock (_gate)
        {
            double size = Size(shape);
            wait = 0;
            if (_spare == 0) { wait = Timeout.Infinite; return true; }
            if (_card > _spare)
            {
                if (now < _probeAt) return false;
                _probeAt = now + ProbeMs;
                return true;
            }
            // Nunca mais que o processador levaria: na pior das vezes, a leitura sai no dobro do tempo dele.
            wait = (int)Math.Max(LeastMs, Math.Min(_spare * size, _card == 0 ? double.MaxValue : _card * size * 2 + LeastMs));
            return true;
        }
    }

    public override string ToString() { lock (_gate) return $"placa {_card:F0} ms, processador {_spare:F0} ms por milhão de pontos"; }
}
