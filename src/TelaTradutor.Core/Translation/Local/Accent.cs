namespace TelaTradutor.Core.Translation.Local;

/// <summary>O que ha de errado com uma palavra da resposta para quem vai le-la.</summary>
internal enum Fault
{
    None,
    /// <summary>O verbo esta na pessoa errada: com o sujeito dito antes dele, sai na certa.</summary>
    Person,
    /// <summary>A palavra nao serve: escolher outra.</summary>
    Word,
}

/// <summary>O jeito de falar de quem le, quando o modelo mistura mais de um (o portugues do Brasil com o de Portugal).</summary>
internal abstract class Accent
{
    /// <summary>Pontos que um pedaco de palavra perde na escolha. O pedaco vem como no vocabulario, com a marca de espaco.</summary>
    public abstract float Cost(string piece);
    /// <param name="before">A palavra anterior, ou vazio.</param>
    public abstract Fault Judge(string word, string before);
    /// <summary>O sujeito que corrige <see cref="Fault.Person"/>.</summary>
    public abstract string Subject { get; }
    /// <summary>Palavras que ficam entre o sujeito e o verbo ("voce [ja nao me] ligou").</summary>
    public abstract bool ComesAfterSubject(string word);
    /// <summary>Ultimo acerto, no texto pronto.</summary>
    /// <summary>O ingles manda nao fazer: na resposta nao ha sujeito a por.</summary>
    public virtual bool Forbids(string english) => false;
    public virtual bool IsForbidding(string answer) => false;

    public abstract string Fix(string text, string english = "");
    /// <summary>Frases curtas que sozinhas nao dizem o sentido ("Save", "HUH?"); null = traduzir.</summary>
    public abstract string? Phrase(string english);

    public static Accent? For(string target) => target.Equals("pt-BR", StringComparison.OrdinalIgnoreCase) || target.Equals("pt", StringComparison.OrdinalIgnoreCase) ? Brazilian.Instance : null;
}
