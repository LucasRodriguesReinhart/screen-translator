namespace TelaTradutor.Core.Context.Ai;

public enum AiCount
{
    /// <summary>Pedidos que sairam.</summary>
    Asked,
    /// <summary>Legendas que mudaram na tela.</summary>
    Swapped,
    /// <summary>Falas em que a IA respondeu antes do tradutor: a legenda ja nasceu dela.</summary>
    First,
    /// <summary>Legenda rapida: das que nasceram da IA, as que ainda podiam ser corrigidas pelo tradutor.</summary>
    Draft,
    /// <summary>Rascunhos que a legenda do tradutor trocou.</summary>
    Corrected,
    /// <summary>Resposta igual a legenda, fora pontuacao e maiuscula.</summary>
    Same,
    /// <summary>Resposta boa que passou do prazo da fala, ou fala que nem chegou a vez.</summary>
    Late,
    /// <summary>Pedido cancelado: a fala saiu da tela, ou a pessoa mudou algo, antes da resposta.</summary>
    Gone,
    /// <summary>Respostas que ja estavam guardadas, sem pedido novo.</summary>
    Remembered,
}

/// <summary>Contas da IA para o Diagnostico. So numeros: nenhum texto passa por aqui. Pode ser usada de qualquer thread.</summary>
public sealed class AiNumbers
{
    private readonly int[] _counts = new int[Enum.GetValues<AiCount>().Length];
    private readonly int[] _refused = new int[Enum.GetValues<AiRejection>().Length];

    public int this[AiCount what] => Volatile.Read(ref _counts[(int)what]);
    public int this[AiRejection why] => Volatile.Read(ref _refused[(int)why]);

    public int Refused => Enum.GetValues<AiRejection>().Sum(why => this[why]);

    internal void Add(AiCount what) => Interlocked.Increment(ref _counts[(int)what]);
    internal void Add(AiRejection why) => Interlocked.Increment(ref _refused[(int)why]);

    /// <summary>Uma linha curta ("IA: 12 pedidos, 5 trocas"), ou null se ela ainda nao trabalhou.</summary>
    public string? Summary => this[AiCount.Asked] + this[AiCount.Remembered] == 0 ? null
        : $"IA: {Of(this[AiCount.Asked], "pedido", "pedidos")}, {Of(this[AiCount.Swapped] + this[AiCount.First], "troca", "trocas")}" +
          (this[AiCount.Corrected] == 0 ? "" : ", " + Of(this[AiCount.Corrected], "correção", "correções"));

    /// <summary>As contas inteiras, para o relatorio copiado; null se nao ha o que contar.</summary>
    public string? Report()
    {
        if (Summary == null && Refused == 0) return null;
        var text = $"IA: {Of(this[AiCount.Asked], "pedido", "pedidos")}; legendas trocadas {this[AiCount.Swapped]}, nascidas da IA {this[AiCount.First]}, " +
                   $"iguais à que já estava {this[AiCount.Same]}, fora do prazo {this[AiCount.Late]}, pedidos cancelados {this[AiCount.Gone]}, " +
                   $"respostas já guardadas {this[AiCount.Remembered]}";
        if (this[AiCount.Draft] > 0) text += $"{Environment.NewLine}Legenda rápida: {Of(this[AiCount.Draft], "rascunho", "rascunhos")}, {Of(this[AiCount.Corrected], "corrigido", "corrigidos")} pelo tradutor";
        var refused = Enum.GetValues<AiRejection>().Where(why => this[why] > 0).OrderByDescending(why => this[why]).Select(why => $"{Name(why)} {this[why]}").ToList();
        return refused.Count == 0 ? text : $"{text}{Environment.NewLine}IA, recusas: {string.Join(", ", refused)}";
    }

    private static string Of(int n, string one, string many) => n == 1 ? "1 " + one : $"{n} {many}";

    public static string Name(AiRejection why) => why switch
    {
        AiRejection.Timeout => "sem resposta a tempo",
        AiRejection.Unreachable => "servidor fora do ar",
        AiRejection.Http => "servidor recusou",
        AiRejection.Malformed => "resposta fora do formato",
        AiRejection.Truncated => "cortada no meio",
        AiRejection.Empty => "vazia",
        AiRejection.Echo => "repetiu o original",
        AiRejection.WrongScript => "sobrou texto do original",
        AiRejection.Runaway => "comprida demais",
        AiRejection.LostNumber => "número perdido",
        AiRejection.LostPlaceholder => "marcador perdido",
        AiRejection.LostTerm => "nome perdido",
        AiRejection.WrongGender => "artigo do gênero errado",
        AiRejection.Misread => "leitura errada conhecida",
        AiRejection.Unsupported => "idioma fora do medido",
        _ => why.ToString(),
    };
}
