using System.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Legenda rapida: a da IA ja esta na tela e a do tradutor acabou de chegar. Uma pergunta so, uma vez por fala: ela troca?
/// Funcao pura, para a regra ser medida e testada fora do programa.
/// </summary>
public static class CaptionChoice
{
    /// <summary>Contado da primeira legenda: depois disso a pessoa ja leu, e trocar atrapalha mais do que ajuda.</summary>
    public const int LimitMs = 2500;

    /// <summary>
    /// True = entra a legenda do tradutor. Regra provisoria, a espera da medida: sem contexto a do tradutor ganha; com
    /// contexto (fala anterior, ou o genero de quem fala) fica a da IA, que e quem sabe se e ele ou ela.
    /// original ainda nao pesa na escolha: a medida e que vai dizer se pesa.
    /// </summary>
    public static bool TranslatorReplaces(string ai, string translator, string original, bool hadContext, long elapsedMs) =>
        elapsedMs <= LimitMs && !hadContext && !SameLetters(ai, translator);

    /// <summary>Iguais fora pontuacao, espaco e caixa: trocar "salvar" por "Salvar." nao vale o piscar.</summary>
    public static bool SameLetters(string a, string b) => Letters(a) == Letters(b);

    private static string Letters(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
