namespace TelaTradutor.Core.Ocr;

/// <summary>
/// Quais formatos de entrada de um modelo merecem caminho rapido na placa de video.
///
/// No DirectML uma sessao so guarda compilado o primeiro formato que rodou (o "assento");
/// qualquer outro e recompilado a cada execucao, 40 a 100 ms a mais. Ha dois remedios: uma
/// sessao propria por formato, que so roda ele (cada uma com a sua copia dos pesos na
/// memoria de video), e recriar a sessao geral para o assento ser outro. Esta classe so faz a
/// conta de quem e mais usado; quem cria e destroi sessoes e o <see cref="OnnxModel"/>.
/// </summary>
public sealed class ShapePlan
{
    public enum Job { None, AddOwn, Reseat, Drop }

    /// <summary>O que fazer com a tela calma: no maximo uma coisa por vez.</summary>
    public readonly record struct Decision(Job Job, int[]? Shape = null, int[]? Evict = null);

    private sealed class Tally(int[] shape)
    {
        public readonly int[] Shape = shape;
        public int Uses;
    }

    /// <summary>Menos usos que isto e acaso, nao habito.</summary>
    public const int MinUses = 3;
    /// <summary>A cada tantos usos contados, todos caem pela metade: vale o habito recente.</summary>
    private const int AgeEvery = 64;
    /// <summary>
    /// Ate tantas linhas vao uma a uma pelo caminho rapido; acima disso o lote, mesmo
    /// recompilado, sai mais barato (medido, linhas de 320 px: 4 custam 68 ms contra 73 do
    /// lote; 8 custam 135 contra 90).
    /// </summary>
    public const int FewLines = 4;
    /// <summary>
    /// Folga de memoria de video (MB) que tem de sobrar depois de criar uma sessao: o jogo vem
    /// primeiro. E bem maior que uma sessao propria, entao a que saiu por falta de memoria nao
    /// volta logo em seguida.
    /// </summary>
    public const int ReserveMb = 1024;

    /// <summary>
    /// Memoria de video (MB) que uma sessao com este formato ocupa, por cima. Medido nos modelos
    /// medios: linha de 160 px 91, de 960 px 153, lote 8x160 155; faixa 1920x256 369, tela
    /// 1920x1088 1272.
    /// </summary>
    public static int CostMb(int[] shape) => 160 + (int)(Volume(shape) / 3 * 600 / 1_000_000);

    /// <summary>
    /// Folga para criar uma sessao com este formato. Vale tambem ao recriar a sessao geral: a
    /// velha so sai depois que a nova rodou, e por um instante as duas ocupam a placa.
    /// </summary>
    public static int NeedMb(int[] shape) => ReserveMb + CostMb(shape);

    /// <summary>
    /// Tempo sem lote grande para a sessao geral ser recriada e devolver a reserva. Folgado:
    /// cada recriacao e meio segundo de trabalho em segundo plano, e a reserva so cabe no
    /// limite de memoria por pouco.
    /// </summary>
    public const int TrimAfterMs = 15000;

    /// <summary>Espera depois da primeira falha de um formato; dobra a cada outra seguida. Falta de memoria passa: um jogo ou a IA carregando.</summary>
    public const long RetryAfterMs = 5 * 60_000;

    private readonly Dictionary<long, Tally> _own = new(), _wanted = new(), _slow = new();
    /// <summary>Formatos cuja sessao falhou: ate quando nao se tenta de novo, e por quanto tempo foi a espera.</summary>
    private readonly Dictionary<long, (long Until, long Wait)> _failed = new();
    private readonly int _slots;
    private int[]? _seat;
    /// <summary>O primeiro assento, o formato pequeno do aquecimento.</summary>
    private int[]? _first;
    private int _seatUses, _counted;
    /// <summary>
    /// Tamanho da entrada do primeiro assento. Entrada maior que ela (e que nao seja o
    /// assento) e um lote grande: faz a reserva de memoria da sessao geral crescer (medido
    /// no reconhecedor medio: de 164 para ate 261 MB de memoria de video).
    /// </summary>
    private long _normal;
    /// <summary>Quando a sessao geral de agora rodou o ultimo lote grande.</summary>
    private long? _bulkAt;

    /// <param name="slots">Quantas sessoes proprias cabem na memoria (0 = nenhuma).</param>
    public ShapePlan(int slots) => _slots = slots;

    /// <summary>Para o diagnostico: o assento da sessao geral e os formatos com sessao propria.</summary>
    public string Describe() => $"geral {Name(_seat)}"
        + (_own.Count == 0 ? "" : "; próprias " + string.Join(" ", _own.Values.Select(t => Name(t.Shape)).Order()))
        + (_failed.Count == 0 ? "" : $"; {_failed.Count} sem caminho rápido por falha");

    private static string Name(int[]? shape) => shape == null ? "-" : $"{shape[0]}x{shape[^1]}x{shape[^2]}";

    public static long Key(ReadOnlySpan<int> shape)
    {
        long key = 17;
        foreach (int d in shape) key = key * 65537 + d;
        return key;
    }

    private static long Volume(int[] shape)
    {
        long v = 1;
        foreach (int d in shape) v *= d;
        return v;
    }

    private bool IsSeat(int[] shape) => _seat != null && _seat.AsSpan().SequenceEqual(shape);

    private void Count(Dictionary<long, Tally> where, int[] shape, int uses)
    {
        long key = Key(shape);
        if (!where.TryGetValue(key, out var tally)) where[key] = tally = new Tally((int[])shape.Clone());
        tally.Uses += uses;
        Age(uses);
    }

    private void Age(int uses)
    {
        if ((_counted += uses) < AgeEvery) return;
        _counted = 0;
        _seatUses /= 2;
        foreach (var group in new[] { _own, _wanted, _slow })
            foreach (var tally in group.Values) tally.Uses /= 2;
    }

    /// <summary>
    /// Estas linhas, todas com o formato <paramref name="shape"/> (uma linha), devem rodar
    /// uma a uma? Sim quando sao poucas e o formato tem sessao propria ou e o assento da
    /// sessao geral. Se nao ha caminho rapido, fica anotado o pedido de sessao propria, a nao
    /// ser que o formato seja grande demais para ter uma (<paramref name="mayOwn"/>).
    /// </summary>
    public bool OneByOne(int[] shape, int lines, bool mayOwn = true)
    {
        if (lines > FewLines) return false;
        long key = Key(shape);
        if (_own.TryGetValue(key, out var own))
        {
            own.Uses += lines;
            Age(lines);
            return true;
        }
        if (IsSeat(shape)) return true;
        if (mayOwn && _slots > 0) Count(_wanted, shape, lines);
        return false;
    }

    /// <summary>Conta uma execucao na sessao geral; devolve true se ela foi fora do assento (lenta).</summary>
    public bool RanGeneral(int[] shape, long now)
    {
        if (_seat == null)
        {
            _first = _seat = (int[])shape.Clone();
            _normal = Volume(shape);
        }
        else if (!IsSeat(shape) && Volume(shape) > _normal) _bulkAt = now;
        if (IsSeat(shape))
        {
            _seatUses++;
            Age(1);
            return false;
        }
        Count(_slow, shape, 1);
        return true;
    }

    private Tally? Coldest => _own.Values.MinBy(t => t.Uses);

    /// <summary>Ha sessao propria a devolver se faltar memoria.</summary>
    public bool HasOwn => _own.Count > 0;

    /// <summary>
    /// Passou do orcamento: o conjunto encolhe, uma sessao por vez, da menos usada em diante. Nao
    /// depende de tela calma.
    /// </summary>
    /// <param name="freeMb">Quanto falta para o orcamento de memoria de video; negativo = passou dele.</param>
    public Decision Excess(long freeMb) => freeMb < 0 && Coldest is { } coldest ? new Decision(Job.Drop, Evict: coldest.Shape) : default;

    /// <summary>Ha o que devolver com a traducao desligada ha um tempo.</summary>
    public bool HasSpare => HasOwn || _bulkAt != null || BigSeat;

    /// <summary>O assento e ele mesmo um lote grande (no detector, a tela cheia mais lida que as faixas): a reserva dele nao sai sem trocar de assento.</summary>
    private bool BigSeat => _seat != null && Volume(_seat) > _normal;

    /// <summary>
    /// Traducao desligada ha um tempo: devolve as sessoes proprias e depois a reserva que a sessao
    /// geral fez para os lotes grandes (no detector, a da tela cheia).
    /// </summary>
    public Decision Rest(long now, long freeMb)
    {
        if (Coldest is { } coldest) return new Decision(Job.Drop, Evict: coldest.Shape);
        if (!BigSeat) return Trim(freeMb);
        return MayTry(_first!, now) && freeMb >= CostMb(_first!) ? new Decision(Job.Reseat, _first) : default;
    }

    /// <summary>Recriar a sessao geral no mesmo assento, para ela perder a reserva dos lotes grandes. Termina com mais folga do que comecou: basta a nova caber.</summary>
    private Decision Trim(long freeMb) => _bulkAt != null && _seat != null && freeMb >= CostMb(_seat) ? new Decision(Job.Reseat, _seat) : default;

    /// <param name="freeMb">Quanto falta para o orcamento de memoria de video; negativo = passou dele.</param>
    public Decision Next(long now, long freeMb)
    {
        if (Excess(freeMb) is { Job: Job.Drop } excess) return excess;
        var coldest = Coldest;
        // 1) Sessao propria para o formato mais pedido; cheio, so troca se o novo
        //    for bem mais usado que o menos usado (senao ficaria trocando a toda hora).
        if (_wanted.Values.Where(t => freeMb >= NeedMb(t.Shape) && MayTry(t.Shape, now)).MaxBy(t => t.Uses) is { Uses: >= MinUses } wanted)
        {
            if (_own.Count < _slots) return new Decision(Job.AddOwn, wanted.Shape);
            if (coldest != null && wanted.Uses > 2 * coldest.Uses + MinUses)
                return new Decision(Job.AddOwn, wanted.Shape, coldest.Shape);
        }
        // 2) O formato lento mais usado passa a ser o assento da sessao geral. Onde ha sessoes
        //    proprias so vale o de uma linha, que serve a qualquer leitura de poucas linhas; um
        //    lote no assento so serviria aos lotes daquele tamanho exato.
        var slow = _slow.Values.Where(t => (_slots == 0 || t.Shape[0] == 1) && MayTry(t.Shape, now)).MaxBy(t => t.Uses);
        if (slow is { Uses: >= MinUses } && slow.Uses > 2 * _seatUses && freeMb >= NeedMb(slow.Shape)) return new Decision(Job.Reseat, slow.Shape);
        // 3) A sessao geral rodou lotes grandes (a leitura de uma tela cheia de texto) e a
        //    reserva de memoria deles nao encolhe sozinha: recria-la devolve. So onde ha
        //    sessoes proprias, que e essa devolucao que paga a memoria delas.
        return _slots > 0 && _bulkAt is { } at && now - at >= TrimAfterMs ? Trim(freeMb) : default;
    }

    private bool MayTry(int[] shape, long now) => !_failed.TryGetValue(Key(shape), out var failure) || now >= failure.Until;

    public void Added(int[] shape)
    {
        _failed.Remove(Key(shape));
        // Entra com os pedidos que a trouxeram: sem isso, a recem-criada seria a primeira a sair.
        _wanted.Remove(Key(shape), out var wanted);
        _own[Key(shape)] = new Tally((int[])shape.Clone()) { Uses = wanted?.Uses ?? 0 };
        // As linhas soltas dessa largura deixam de passar pela sessao geral.
        _slow.Remove(Key(shape));
    }

    /// <param name="wanted">Saiu so para devolver memoria: continua pedida, e volta quando houver folga, sem esperar novos pedidos.</param>
    public void Removed(int[] shape, bool wanted = false)
    {
        if (_own.Remove(Key(shape), out var tally) && wanted) _wanted[Key(shape)] = tally;
    }

    public void Reseated(int[] shape)
    {
        // O novo assento entra com os usos que o trouxeram: zerado, perderia o lugar para o
        // segundo colocado logo em seguida. (Recriada no mesmo assento, a conta nao muda.)
        // O que volta sem pedidos entra zerado: o formato que saiu retoma o lugar se for usado de novo.
        if (_slow.Remove(Key(shape), out var tally)) _seatUses = tally.Uses;
        else if (!IsSeat(shape)) _seatUses = 0;
        _failed.Remove(Key(shape));
        _wanted.Remove(Key(shape));
        _seat = (int[])shape.Clone();
        _bulkAt = null;
    }

    /// <summary>
    /// A sessao deste formato nao pode ser criada, ou falhou ao rodar (memoria de video
    /// curta, por exemplo): ele segue pela sessao geral e so se tenta de novo depois de um tempo.
    /// </summary>
    public void Failed(int[] shape, long now)
    {
        long key = Key(shape);
        long wait = _failed.TryGetValue(key, out var before) ? before.Wait * 2 : RetryAfterMs;
        _failed[key] = (now + wait, wait);
        _own.Remove(key);
        _wanted.Remove(key);
        _slow.Remove(key);
        if (IsSeat(shape)) _bulkAt = null;
    }
}
