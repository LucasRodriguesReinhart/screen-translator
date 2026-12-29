using System.Buffers;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// O que as palavras de um texto em letras latinas dizem sem perguntar a ninguem: se ele e ingles, e se e alguem falando.
/// Vale so o que e certo; na duvida a resposta e nao, e quem decide e o tradutor.
/// </summary>
public static class EnglishWords
{
    /// <summary>Palavras comuns do ingles que nao existem em portugues, espanhol, frances, italiano nem alemao.</summary>
    private static readonly HashSet<string> OnlyEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "you", "your", "are", "they", "them", "their", "she", "my", "this", "that", "these", "those", "there", "with", "from", "have", "been",
        "were", "would", "could", "should", "what", "where", "when", "who", "why", "how", "which", "never", "always", "know", "think", "want", "need",
        "going", "back", "away", "before", "about", "because", "something", "nothing", "everything", "someone", "nobody", "here", "just", "only",
    };

    /// <summary>Quem fala e com quem: menu quase nunca tem. "your" fica de fora ("Check your items").</summary>
    private static readonly HashSet<string> People = new(StringComparer.OrdinalIgnoreCase)
    {
        "i", "you", "he", "she", "we", "they", "me", "him", "us", "them", "my", "his", "our", "it's", "that's", "he's", "she's", "there's", "let's", "who's", "where's",
    };

    /// <summary>Palavras comuns do portugues, do espanhol, do frances e do italiano que nao existem em ingles.</summary>
    private static readonly HashSet<string> NotEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        "que", "de", "da", "dos", "das", "em", "um", "uma", "uns", "umas", "por", "para", "pra", "com", "sem", "mas", "ou", "se", "eu", "ele", "ela", "eles", "elas", "isso", "isto",
        "meu", "minha", "seu", "sua", "nosso", "nossa", "gente", "onde", "quando", "como", "quem", "aqui", "ali", "agora", "muito", "mais", "foi", "ser", "estou", "vai", "vamos",
        "tem", "tenho", "quero", "pode", "nada", "tudo", "el", "los", "las", "una", "y", "pero", "donde", "esta", "le", "la", "les", "des", "du", "je", "tu", "il", "et", "est", "pas", "che", "di", "sono",
    };

    /// <summary>Com uma destas, duas palavras e um ponto de exclamacao sao o jogo comemorando.</summary>
    private static readonly HashSet<string> Scores = new(StringComparer.OrdinalIgnoreCase)
    {
        "level", "record", "complete", "completed", "clear", "cleared", "game", "quest", "mission", "stage", "round", "wave", "bonus", "combo", "score", "saved", "unlocked", "obtained",
        "acquired", "achievement", "trophy", "item", "new", "critical", "hit", "kill", "victory", "defeat", "perfect", "ready", "time", "loading", "health", "ammo", "inventory",
    };

    private static readonly HashSet<string> Small = new() { "a", "an", "the", "of", "to", "in", "on", "at", "for", "from", "with", "and", "or", "by" };
    private static readonly string[] Contractions = { "n't", "'re", "'ll", "'ve", "'m" };
    private static readonly SearchValues<char> Edges = SearchValues.Create("\"'“”‘’()[]…,.!?;:-–—");

    public static IReadOnlyList<string> Split(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Trim(w).Replace('’', '\'')).Where(w => w.Any(char.IsLetter)).ToList();

    private static string Trim(string word)
    {
        int start = word.AsSpan().IndexOfAnyExcept(Edges), end = word.AsSpan().LastIndexOfAnyExcept(Edges);
        return start < 0 ? "" : word[start..(end + 1)];
    }

    private static bool IsContraction(string word) => Contractions.Any(c => word.EndsWith(c, StringComparison.OrdinalIgnoreCase));

    /// <summary>E ingles com certeza? Uma letra acentuada ja deixa a duvida.</summary>
    public static bool IsEnglish(string text) =>
        text.All(c => !char.IsLetter(c) || char.IsAscii(c)) && Split(text).Any(w => OnlyEnglish.Contains(w) || IsContraction(w));

    /// <summary>
    /// Pode ser ingles, se a conversa e em ingles? Uma letra acentuada ou uma palavra de outra lingua dizem que nao: a tela
    /// de um jogo em ingles tambem tem texto ja em portugues (o bate-papo, por exemplo), e esse nao se traduz.
    /// </summary>
    public static bool MayBeEnglish(string text) => text.All(c => !char.IsLetter(c) || char.IsAscii(c)) && !Split(text).Any(NotEnglish.Contains);

    /// <summary>"Look out!", "Hurry up!": duas palavras gritadas, que nao sao titulo nem placar ("Level up!").</summary>
    public static bool IsShout(string text, IReadOnlyList<string> words) =>
        words.Count == 2 && text[^1] is '!' or '?' && !IsTitle(words) && !TextFilters.IsCapitals(text) && !words.Any(Scores.Contains);

    /// <summary>"Return to Title": so as palavrinhas ficam em minuscula, como em botao e titulo. "Where is Neina?" e frase.</summary>
    public static bool IsTitle(IReadOnlyList<string> words) => words.All(w => !char.IsLower(w[0]) || Small.Contains(w));

    /// <summary>Alguem fala de alguem: tem pronome ou contracao.</summary>
    public static bool HasPeople(IReadOnlyList<string> words) => words.Any(w => People.Contains(w) || IsContraction(w));

    /// <summary>Frase sem ponto final que e alguem falando: quatro palavras ou mais, escritas como frase, com pronome ou contracao.</summary>
    public static bool IsSpoken(IReadOnlyList<string> words) =>
        words.Count >= 4 && !IsTitle(words) && HasPeople(words);
}
