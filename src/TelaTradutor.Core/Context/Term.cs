namespace TelaTradutor.Core.Context;

public enum Gender { None, Masculine, Feminine }

/// <summary>
/// Um nome ou termo do jogo: como aparece na tela e como a pessoa quer ver na traducao.
/// </summary>
public sealed record Term(string Source, string Target, Gender Gender = Gender.None)
{
    /// <summary>
    /// A palavra tambem existe fora do nome (Hikari tambem e luz): so vale como nome quando a fala
    /// a usa claramente assim. Ver TermSet.UsedAsName.
    /// </summary>
    public bool CommonWord { get; init; }
}

/// <summary>Traducao que a pessoa corrigiu: vale para este texto, neste idioma, acima de qualquer tradutor.</summary>
public sealed record Correction(string Original, string Translation, string Target);

/// <summary>Jogo cujo perfil esta em uso. Key identifica o arquivo; Name e o nome do processo, para mostrar.</summary>
public sealed record GameInfo(string Key, string Name);

/// <summary>Por que uma palavra parece nome: e quem fala, vem com tratamento (さん, くん...) ou so se repete.</summary>
public enum SuggestionOrigin { Speaker, Honorific, Repeated }

/// <summary>
/// Palavra que parece nome. InUse = a grafia proposta ja vale nesta sessao (aprendida sozinha);
/// senao e so uma sugestao, e nada muda enquanto a pessoa nao aceitar.
/// </summary>
public sealed record Suggestion(string Source, string Proposal, int Seen, SuggestionOrigin Origin, bool InUse);
