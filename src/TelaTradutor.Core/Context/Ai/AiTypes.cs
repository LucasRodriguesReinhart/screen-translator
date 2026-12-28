namespace TelaTradutor.Core.Context.Ai;

public enum AiGender { None, Masculine, Feminine }

/// <summary>
/// Fala anterior da mesma conversa: quem falou, o original e o que foi MOSTRADO na legenda. Shown vazio = ainda sem
/// legenda; essa fala e as de antes dela ficam fora do pedido (nunca ponha o original no lugar).
/// </summary>
public sealed record AiTurn(string? Speaker, string Source, string Shown);

/// <summary>Nome ou termo do glossario do jogo, com o genero quando a pessoa informou.</summary>
public sealed record AiTerm(string Source, string Target, AiGender Gender = AiGender.None);

/// <summary>
/// O que a segunda etapa sabe sobre uma fala. As linguas sao os codigos do programa ("ja", "en", "zh-CN", "pt-BR");
/// origem desconhecida pode vir vazia ou "auto". FirstCaption = a legenda que ja esta na tela para esta fala, se houver:
/// nao entra no pedido, so diz se a troca comeca com maiuscula.
/// </summary>
public sealed record AiRequest(
    string SourceLanguage,
    string TargetLanguage,
    string Text,
    string? Speaker,
    IReadOnlyList<AiTurn> Previous,
    IReadOnlyList<AiTerm> Terms,
    string? Game,
    string? FirstCaption = null);

/// <summary>
/// Por que a resposta da IA nao serve. Em qualquer motivo diferente de None, quem chama fica com a legenda
/// do tempo 1. De Timeout a Malformed a falha e do servidor; de Truncated a Misread a resposta veio e nao presta;
/// em Unsupported o pedido nem foi feito, e em Canceled quem chamou desistiu.
/// </summary>
public enum AiRejection
{
    None,
    Timeout,
    Unreachable,
    Http,
    Malformed,
    Truncated,
    Empty,
    Echo,
    WrongScript,
    Runaway,
    LostNumber,
    LostPlaceholder,
    LostTerm,
    WrongGender,
    Misread,
    Unsupported,
    Canceled,
}

/// <summary>Texto lido da resposta, ja limpo, ou o motivo da recusa.</summary>
public readonly record struct AiReply(string? Text, AiRejection Rejection)
{
    public bool Accepted => Rejection == AiRejection.None && Text != null;

    public static AiReply Ok(string text) => new(text, AiRejection.None);

    public static AiReply Rejected(AiRejection why) => new(null, why);
}

/// <summary>
/// Resultado de um pedido: o texto (so quando Rejection e None), o tempo gasto e a contagem de tokens. HttpStatus e
/// RetryAfter so vem com o motivo Http (429 = limite do servico da pessoa: esperar, nunca insistir).
/// </summary>
public sealed record AiResult(string? Text, AiRejection Rejection, TimeSpan Elapsed, int PromptTokens = 0, int CompletionTokens = 0)
{
    public bool Accepted => Rejection == AiRejection.None && Text != null;
    public int HttpStatus { get; init; }
    public TimeSpan? RetryAfter { get; init; }
}

/// <summary>
/// Segunda etapa da traducao. Falha esperada (tempo, servidor fora do ar, resposta ruim, cancelamento) volta
/// como valor em AiResult.Rejection; nenhuma delas sai como excecao.
/// </summary>
public interface IContextTranslator
{
    Task<AiResult> TranslateAsync(AiRequest request, CancellationToken ct = default);
}
