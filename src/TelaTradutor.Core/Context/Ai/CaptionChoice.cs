using System.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// A legenda da IA e a do tradutor para a mesma fala: qual fica. Decidido por medida (192 falas inventadas, dois juizes
/// de IA por fala): a do tradutor nunca troca a da IA que ja apareceu. Nas falas comuns trocar deixava o mesmo numero de
/// legendas boas e mexia na tela; nas que dependem da conversa, estragava a maioria.
/// </summary>
public static class CaptionChoice
{
    /// <summary>
    /// A legenda da IA vai para a tela? translatorShown: a do tradutor chegou primeiro. Ai so vale troca-la numa fala com
    /// contexto (fala anterior, ou o genero de quem fala), que e onde a IA sabe o que ele nao sabe.
    /// </summary>
    public static bool AiEnters(bool translatorShown, bool hadContext) => !translatorShown || hadContext;

    /// <summary>Iguais fora pontuacao, espaco e caixa: trocar "salvar" por "Salvar." nao vale o piscar.</summary>
    public static bool SameLetters(string a, string b) => Letters(a) == Letters(b);

    private static string Letters(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
