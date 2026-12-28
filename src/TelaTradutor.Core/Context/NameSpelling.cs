using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Reconhece um nome na traducao e poe a grafia escolhida. Duas perguntas diferentes: "Yūta" e "yuta"
/// sao Yuta; "Não" nao e Nao, "Será" nao e Sera e "Sala" nao e Sara, embora soem igual. Na duvida a
/// palavra fica como veio, e quem chama pede de novo com marcador.
/// </summary>
internal static class NameSpelling
{
    /// <summary>Uma palavra em letras latinas. Resto de japones colado nela nao faz parte.</summary>
    private static readonly Regex Word = new(@"(?<![\p{L}-[\p{Lo}\p{Lm}]])[\p{L}-[\p{Lo}\p{Lm}]]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Palavras portuguesas curtas que, sem acento ou pelo som, podem passar por nome. Sem acentos.
    /// </summary>
    private static readonly HashSet<string> Portuguese = new((
        "nao sim sera sela cera sala serra saia seja sei seu sua sao sem sob sol so se si ser cem cena ceu cao cai caia cara cada calma caro carro casa caso cala cale " +
        "bela bem bom boa bola bala bela vela vele vem ver vera vez via vida vila viu vai vale vara vou voz lua rua ruim ela ele era eram eles elas esta este essa esse " +
        "isso aquela alma arma ali ala lado lei le leia leva leve levo lenda linda lindo lio li la lhe lira lula luta luz re rei rola rosa roda risa rir rio ria ri reza rara raro rapida " +
        "mar mal mala mais mas mana mano mara maca mata mato me meu minha mira mora morra morre moro muro mundo mesa mel maria marca mina " +
        "fala fale falo fara faca faz fez fiz fica fique fera feira fila foi fora forca cobra coisa cor cora como com coma come corre curo cura cola calor karma " +
        "tira tire tiro tia tio tem tens tenha teu tua tudo toda todo tara tela tema tora toma tome tao tal que quem quer quando qual quer qui " +
        "hora hoje homem ha havia ja jogo jura para pare paro pera pele pega pegue perto pira por porra porta pos pode pude pura puro " +
        "nada nem nela nele neto nova novo nos nossa no na dela dele dali da de do dai deu dor dura duro dama dia diga digo deve " +
        "ai ainda aqui agora acho acha assim ate alto alta alem ama amo amor ano ao as anda ande aba ave aia aura amada " +
        "ir ira iria isto ilha um uma uns use usa uva eu ei em entao erra erro ergue eis eita ouro ou onde oi ola olha olhe outra outro ora " +
        "gosto gera guerra guia grita bata bate beba bebe beira bica bico busca bruxa ruina rede raio rota roupa rumo rainha rapaz risada " +
        "maga mago mae pai pao pe paz luva lobo lago larga larva leao leitura leste lote louca louco sinta siga sinto saiba sorte sina seta sete seis suba suma sinal").Split(' '), StringComparer.Ordinal);

    /// <summary>Sem acento e em minuscula, letra por letra (o tamanho nao muda).</summary>
    private static string Fold(string text)
    {
        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            chars[i] = chars[i] < 128 || WordEdges.IsHangul(chars[i]) ? char.ToLowerInvariant(chars[i])
                : char.ToLowerInvariant(chars[i].ToString().Normalize(NormalizationForm.FormD)[0]);
        return new string(chars);
    }

    private static bool HasPortugueseAccent(string text) => text.AsSpan().IndexOfAny("áâãàéêíóôõúçÁÂÃÀÉÊÍÓÔÕÚÇ") >= 0;

    /// <summary>
    /// Mesmas letras, mas outra palavra: o acento que o nome nao tem ("Não" e Nao) ou a palavra comum
    /// em minuscula ("uma rosa" e Rosa). So nos nomes curtos; "Mônica" continua sendo Monica.
    /// </summary>
    private static bool IsOtherWord(string word, string name) => name.Length <= 5 &&
        (HasPortugueseAccent(word) && !HasPortugueseAccent(name) ||
         char.IsLower(word[0]) && char.IsUpper(name[0]) && Portuguese.Contains(Fold(word)));

    /// <summary>O nome esta no texto como palavra inteira, a menos de acento e maiuscula.</summary>
    public static bool Contains(string text, string name)
    {
        text = text.Normalize();
        string folded = Fold(text), wanted = Fold(name);
        for (int i = folded.IndexOf(wanted, StringComparison.Ordinal); i >= 0 && i < folded.Length; i = i + 1 < folded.Length ? folded.IndexOf(wanted, i + 1, StringComparison.Ordinal) : -1)
        {
            int end = i + wanted.Length;
            if ((i == 0 || !char.IsLetterOrDigit(folded[i - 1])) && (end == folded.Length || !char.IsLetterOrDigit(folded[end])) &&
                !IsOtherWord(text[i..end], name)) return true;
        }
        return false;
    }

    /// <summary>Como Contains, e aceita a palavra flexionada: "Lâminas Lunares" serve para "Lâmina Lunar".</summary>
    public static bool ContainsInflected(string text, string name)
    {
        var words = Word.Matches(text.Normalize()).Select(m => Fold(m.Value)).ToList();
        return name.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(part =>
        {
            if (part.Length < 5) return Contains(text, part);
            var stem = Fold(part);
            // Plural, ou a ultima letra trocada. So o comeco igual nao basta: "Sei" e o comeco de Seira.
            return words.Any(w => w.Length >= stem.Length && w.Length <= stem.Length + 3 && w.StartsWith(stem[..^2], StringComparison.Ordinal) &&
                                  (w[^1] == 's' || w.Length == stem.Length && w.StartsWith(stem[..^1], StringComparison.Ordinal)));
        });
    }

    /// <summary>Poe a grafia escolhida em cada vez que o nome aparece. reading = como ele soa em japones, ou null.</summary>
    public static string Repair(string text, string name, string? reading, Func<string, bool> isAnotherName)
    {
        if (name.Contains(' ')) return text;
        text = text.Normalize();
        var folded = Fold(name);
        bool present = false;
        text = Word.Replace(text, m =>
        {
            if (m.Length != name.Length || Fold(m.Value) != folded || IsOtherWord(m.Value, name) || m.Value != name && isAnotherName(m.Value)) return m.Value;
            present = true;
            // Termo escrito em minuscula no comeco da frase continua com a maiuscula de la.
            return char.IsUpper(m.Value[0]) && char.IsLower(name[0]) ? char.ToUpper(name[0], CultureInfo.InvariantCulture) + name[1..] : name;
        });
        var sound = NameSound.Key(name);
        if (present || sound.Length < 2) return text;
        var heardAs = reading == null ? sound : NameSound.Key(reading);
        return Word.Replace(text, m => IsVariant(text, m, name, reading, sound, heardAs) && !isAnotherName(m.Value) ? name : m.Value);
    }

    /// <summary>
    /// Outra transliteracao do mesmo nome (Yuuta, Len, Elsa). Com maiuscula no meio da frase, a palavra
    /// ja e um nome. No comeco dela toda palavra tem maiuscula: ali so conta a que nao tem cara de
    /// portugues (vogal dobrada, k, w ou y).
    /// </summary>
    private static bool IsVariant(string text, Match m, string name, string? reading, string sound, string heardAs)
    {
        var word = m.Value;
        if (!char.IsUpper(word[0]) || NameSound.Key(word) is var key && key != sound && key != heardAs) return false;
        var folded = Fold(word);
        if (Portuguese.Contains(folded) || HasPortugueseAccent(word) && !HasPortugueseAccent(name)) return false;
        if (NameSound.Distance(folded, Fold(name)) > 2 && (reading == null || NameSound.Distance(folded, reading) > 2)) return false;
        return !StartsSentence(text, m.Index) || folded.AsSpan().IndexOfAny("kwy") >= 0 ||
               !folded.Contains("rr") && !folded.Contains("ss") && Squash(folded) == Squash(Fold(name));
    }

    private static bool StartsSentence(string text, int at)
    {
        while (at > 0 && !char.IsLetterOrDigit(text[at - 1]) && text[at - 1] is ' ' or '"' or '“' or '«' or '(' or '[' or '\'' or '「' or '『') at--;
        return at == 0 || !char.IsLetterOrDigit(text[at - 1]) && text[at - 1] != ',';
    }

    /// <summary>Vogal longa e letra dobrada contam como uma: "yuuta" e "yuta".</summary>
    private static string Squash(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (char c in word.Replace("ou", "o")) if (sb.Length == 0 || sb[^1] != c) sb.Append(c);
        return sb.ToString();
    }
}
