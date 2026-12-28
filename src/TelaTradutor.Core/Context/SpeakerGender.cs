using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Fala de uma mulher em portugues: "Estou cansado" vira "Estou cansada". O japones e o ingles nao
/// dizem o genero de quem fala, e o tradutor escolhe o masculino. A troca e feita na hora de mostrar:
/// o cache guarda a traducao como veio. So mexe na palavra que descreve quem fala; na duvida, nada.
/// </summary>
public static class SpeakerGender
{
    private const string Adverbs = "(?:muito|tão|bem|mais|meio|um pouco|quase|já|ainda|realmente|completamente|totalmente|super|bastante|mesmo|aqui|agora|também)";
    private const string First = "(?:estou|sou|fui|fiquei|ando|estive|serei|estarei|ficarei|tô|me sinto|sinto-me)";
    /// <summary>Formas que servem para "eu" e para "ele": so contam com o "eu" escrito.</summary>
    private const string Either = "(?:estava|era|ficava|estaria|seria|ficaria)";

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    /// <summary>Depois do adjetivo nao pode vir um substantivo: "Sou velho amigo" viraria "velha amigo".</summary>
    private const string NoNoun = @"(?!\s+(?!(?:quando|como|disso|nisso|tudo|muito|tanto|mesmo|desde)\b)\p{L}{3,}(?:o|ão|or)\b)";

    /// <summary>So o agradecimento: "Ele se sentiu obrigado" nao e de quem fala.</summary>
    private static readonly Regex Thanks = new(@"(?<=(?:^|[.!?,;:…""“”«»()\[\]—-])\s*(?:muito\s+)?)obrigado\b(?!\s+a\s)", Options);
    private static readonly Regex AfterFirst = new($@"\b({First}(?:\s+não)?(?:\s+{Adverbs}){{0,2}}\s+)(\p{{L}}+o)\b{NoNoun}", Options);
    private static readonly Regex AfterEither = new($@"\b(eu(?:\s+(?:não|também|já|ainda))?\s+{Either}(?:\s+{Adverbs}){{0,2}}\s+)(\p{{L}}+o)\b{NoNoun}", Options);
    private static readonly Regex Myself = new(@"\b(eu\s+)(mesmo|próprio)\b(?!\s+(?:assim|que|se|quando)\b)", Options);
    private static readonly Regex Alone = new(@"\bsozinho\b", Options);
    private static readonly Regex FirstVerb = new(@"\b(?:eu|\p{L}{2,}ei|vim|fui|estou|vou|moro|vivo|consigo|posso|preciso|quero)\b", Options);
    private static readonly Regex Others = new(@"\b(?:ele|ela|você|vocês|deix\p{L}+|encontr\p{L}+|vi)\b|\b(?:o|um|meu|seu|teu|esse|este|aquele|do|no|ao)\s+\p{L}+\s+sozinho\b", Options);

    /// <summary>
    /// Terminam em -o e nao descrevem quem fala: adverbios, pronomes, e substantivos (trocar so a
    /// palavra deixaria "um amiga").
    /// </summary>
    private static readonly HashSet<string> Never = new((
        "como isso isto aquilo quando tudo pouco tanto quanto muito outro todo lado tempo caminho medo sono trabalho momento mundo lugar " +
        "aluno amigo irmão filho menino médico cedo logo dentro perto junto direto rápido sério mesmo próprio certo contigo comigo consigo longo sexto quinto " +
        "quarto terceiro segundo primeiro último baixo alto acordo inimigo soldado mago cavaleiro guerreiro feiticeiro cachorro gato humano " +
        "homem garoto rapaz marido esposo noivo namorado tio avô primo sobrinho neto padrinho herdeiro príncipe rei dono criado empregado " +
        "funcionário secretário engenheiro advogado cozinheiro ferreiro carpinteiro prisioneiro estrangeiro brasileiro companheiro parceiro " +
        "conselheiro mensageiro bandido ladrão monstro demônio anjo espírito fantasma robô membro novato velho candidato político músico " +
        "artesão discípulo escravo servo sargento piloto aventureiro bruxo pirata nervo motivo assunto exemplo perigo problema fogo vento corpo " +
        "sangue ferro ouro aberto feito dito posto escrito").Split(' '), StringComparer.OrdinalIgnoreCase);

    public static string Feminine(string text)
    {
        text = Thanks.Replace(text, ToA);
        text = AfterFirst.Replace(text, Flip);
        text = AfterEither.Replace(text, Flip);
        text = Myself.Replace(text, ToA);
        // "sozinho" costuma vir longe do verbo ("Cheguei ate aqui sozinho"): olha a frase inteira.
        return Regex.Replace(text, @"[^.!?…]+", sentence =>
            Alone.IsMatch(sentence.Value) && FirstVerb.IsMatch(sentence.Value) && !Others.IsMatch(sentence.Value)
                ? Alone.Replace(sentence.Value, ToA)
                : sentence.Value);
    }

    private static string ToA(Match m) => m.Value[..^1] + (m.Value[^1] == 'O' ? 'A' : 'a');

    private static string Flip(Match m)
    {
        var word = m.Groups[2].Value;
        if (word.Length < 4 || Never.Contains(word) || word.EndsWith("ndo", StringComparison.OrdinalIgnoreCase)) return m.Value;
        return m.Groups[1].Value + word[..^1] + (word[^1] == 'O' ? 'A' : 'a');
    }
}
