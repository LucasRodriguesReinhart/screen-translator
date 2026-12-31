using System.Globalization;
using System.Text;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>Leva um texto inteiro por um ou dois modelos: parte em frases, traduz cada uma e junta como estava. Com hands, varias ao mesmo tempo.</summary>
internal static class LocalText
{
    public static string Translate(string text, IReadOnlyList<MarianTranslator> route, string target, ParallelOptions? hands, CancellationToken ct)
    {
        // Quadrinhos vem todos em maiusculas, e os modelos aprenderam com texto comum: "THE KING IS DEAD" saia errado.
        int capitals = Capitals(text);
        if (capitals >= 4) text = Calm(text);
        bool spaced = target.Split('-')[0] is not ("ja" or "zh");
        var parts = Sentences.Split(English.Whole(text));
        var translated = new string[parts.Count];
        void One(int i)
        {
            var sentence = parts[i].Text;
            foreach (var model in route)
            {
                if (sentence.Length == 0) break;
                sentence = Begin(model.Translate(sentence, ct), sentence);
            }
            translated[i] = sentence;
        }
        if (hands != null && parts.Count > 1) Parallel.For(0, parts.Count, hands, One);
        else for (int i = 0; i < parts.Count; i++) One(i);

        var answer = new StringBuilder(text.Length * 2);
        for (int i = 0; i < parts.Count; i++)
        {
            answer.Append(translated[i]);
            if (i == parts.Count - 1) break;
            var gap = parts[i].Gap;
            answer.Append(gap.Contains('\n') ? gap : !spaced ? "" : gap.Length > 0 ? gap : " ");
        }
        var result = answer.ToString().Trim();
        if (spaced) result = Quotes(result, text);
        return capitals >= 2 ? result.ToUpper(CultureInfo.InvariantCulture) : result;
    }

    /// <summary>
    /// Quantas letras maiusculas tem um texto escrito todo nelas; 0 se ele nao e assim. Uma ou outra minuscula e engano do
    /// leitor de texto: "THE KlNG IS DEAD".
    /// </summary>
    internal static int Capitals(string text)
    {
        int upper = 0, lower = 0;
        foreach (char c in text)
            if (char.IsUpper(c)) upper++;
            else if (char.IsLetter(c)) lower++;
        return lower * 6 <= upper ? upper : 0;
    }

    /// <summary>Minusculas, com maiuscula no comeco das frases e no "I" do ingles.</summary>
    internal static string Calm(string text)
    {
        var letters = text.ToLowerInvariant().ToCharArray();
        bool start = true;
        for (int i = 0; i < letters.Length; i++)
        {
            char c = letters[i];
            if (char.IsLetter(c))
            {
                bool alone = c == 'i' && (i == 0 || !char.IsLetter(letters[i - 1]) && letters[i - 1] is not ('\'' or '’')) && (i + 1 == letters.Length || !char.IsLetter(letters[i + 1]));
                if (start || alone) letters[i] = char.ToUpperInvariant(c);
                start = false;
            }
            else if (c is '.' or '!' or '?' or '…' or '\n') start = true;
        }
        return new string(letters);
    }

    /// <summary>As aspas do livro continuam curvas: os modelos as vezes devolvem retas.</summary>
    internal static string Quotes(string answer, string original)
    {
        if (!answer.Contains('"') || original.AsSpan().IndexOfAny('“', '”', '‘') < 0 && answer.AsSpan().IndexOfAny('“', '”') < 0) return answer;
        var letters = answer.ToCharArray();
        bool inner = false;
        for (int i = 0; i < letters.Length; i++)
        {
            bool last = i == letters.Length - 1;
            if (letters[i] == '"') letters[i] = i == 0 || char.IsWhiteSpace(letters[i - 1]) || letters[i - 1] is '(' or '[' or '‘' || letters[i - 1] is '—' or '–' && !last && char.IsLetterOrDigit(letters[i + 1]) ? '“' : '”';
            // A fala dentro da fala: “Ele disse ‘corra' e sumiu.”
            else if (letters[i] == '‘') inner = true;
            else if (letters[i] == '\'' && inner && (last || !char.IsLetter(letters[i + 1]))) (letters[i], inner) = ('’', false);
        }
        return new string(letters);
    }

    /// <summary>A resposta comeca com maiuscula se o original comecava, ou se ele e de uma escrita que nao tem maiusculas.</summary>
    private static string Begin(string answer, string original)
    {
        int first = 0;
        while (first < answer.Length && !char.IsLetter(answer[first])) first++;
        if (first == answer.Length || !char.IsLower(answer[first])) return answer;
        foreach (char c in original)
        {
            if (!char.IsLetter(c)) continue;
            return char.IsLower(c) ? answer : answer[..first] + char.ToUpperInvariant(answer[first]) + answer[(first + 1)..];
        }
        return answer;
    }
}
