using System.Text;
using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Travas de saida: funcoes puras que decidem se a resposta da IA pode ir para a legenda. Recusa nunca piora nada
/// (fica a legenda do tempo 1); por isso cada trava so recusa o que e defeito com certeza, e os limites foram
/// calibrados nas respostas gravadas pela bancada, onde nenhuma traducao boa pode ser recusada.
/// </summary>
public static partial class OutputChecks
{
    /// <summary>Limpa a resposta (rotulo, sobras de JSON, pontuacao oriental, inicial minuscula) e passa as travas.</summary>
    public static AiReply Validate(string? reply, AiRequest request)
    {
        var target = AiLanguages.Target(request.TargetLanguage);
        if (target == null) return AiReply.Rejected(AiRejection.Unsupported);
        if (IsEmpty(reply)) return AiReply.Rejected(AiRejection.Empty);
        var context = new AiContext(request);
        var terms = request.Terms ?? [];
        string source = request.Text ?? "";
        string text = reply!.Trim();
        if (context.Speaker != null)
            text = StripSpeakerLabel(text, source, [context.Speaker, context.TargetName(context.Speaker)]);
        text = StripWrappingQuotes(StripJsonLeftovers(text, source), source);
        if (LooksLikeJson(text, source)) return AiReply.Rejected(AiRejection.Malformed);
        if (target.Script is not (AiScript.Japanese or AiScript.Chinese or AiScript.Korean)) text = NormalizePunctuation(text);
        bool portuguese = target.Code.StartsWith("pt", StringComparison.OrdinalIgnoreCase);
        if (portuguese) text = FixPortugueseSlips(text);
        text = FixLeadingCase(text, source, context.Window.Count > 0 ? context.Window[^1].Shown : null).Trim();

        if (!text.Any(char.IsLetterOrDigit)) return AiReply.Rejected(AiRejection.Empty);
        if (IsEcho(source, text)) return AiReply.Rejected(AiRejection.Echo);
        if (HasWrongScript(text, target.Script, terms.Select(t => t.Target))) return AiReply.Rejected(AiRejection.WrongScript);
        if (IsRunaway(source, text)) return AiReply.Rejected(AiRejection.Runaway);
        if (LostPlaceholder(source, text)) return AiReply.Rejected(AiRejection.LostPlaceholder);
        if (LostNumber(source, text, portuguese)) return AiReply.Rejected(AiRejection.LostNumber);
        if (LostTerm(source, text, terms)) return AiReply.Rejected(AiRejection.LostTerm);
        if (portuguese && HasWrongArticle(text, terms)) return AiReply.Rejected(AiRejection.WrongGender);
        return AiReply.Ok(text);
    }

    /// <summary>O modelo parou no limite de tokens: a fala veio cortada.</summary>
    public static bool IsTruncated(string? finishReason) => finishReason == "length";

    public static bool IsEmpty(string? text) => string.IsNullOrWhiteSpace(text);

    /// <summary>Tira o bloco de raciocinio; um bloco aberto e nao fechado leva tudo o que vem depois dele.</summary>
    public static string StripThinking(string text)
    {
        int close = text.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
        if (close >= 0) text = text[(close + "</think>".Length)..];
        int open = text.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
        return open >= 0 ? text[..open] : text;
    }

    /// <summary>
    /// A resposta e o proprio original: igual depois de tirar caixa, espacos e pontuacao, ou quase igual
    /// (ate 10% de letras trocadas numa fala de 12 letras ou mais: o modelo "corrigiu" um erro de leitura e devolveu).
    /// </summary>
    public static bool IsEcho(string source, string output)
    {
        string a = Comparable(source), b = Comparable(output);
        if (!a.Any(char.IsLetter)) return false;
        if (a == b) return true;
        int longest = Math.Max(a.Length, b.Length);
        return a.Length >= 12 && Math.Abs(a.Length - b.Length) * 10 <= longest && Distance(a, b) * 10 <= longest;
    }

    /// <summary>
    /// Sobrou escrita que nao e a da lingua de destino (kana, hangul, ideograma, cirilico...), fora os nomes que
    /// o glossario manda escrever assim.
    /// </summary>
    public static bool HasWrongScript(string output, AiScript target, IEnumerable<string>? glossaryTargets = null)
    {
        string text = output;
        foreach (var keep in (glossaryTargets ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).OrderByDescending(t => t.Length))
            text = text.Replace(keep, " ", StringComparison.OrdinalIgnoreCase);
        var own = Own(target);
        foreach (var rune in text.EnumerateRunes())
        {
            var kind = Classify(rune.Value);
            if (kind != Glyphs.None && (kind & own) == 0) return true;
        }
        return false;
    }

    /// <summary>
    /// Tamanho descontrolado: mais que 3 vezes o esperado para a origem, mais 30 letras de folga. Nas 2.400
    /// traducoes boas e respostas gravadas pela bancada, a maior chegou a 45% desse limite.
    /// </summary>
    public static bool IsRunaway(string source, string output) => Weight(output) > 3 * Weight(source) + 30;

    /// <summary>Marcador do jogo ({0}, %s, %d, &lt;tag&gt;) que estava na origem e nao voltou igual, e na mesma quantidade.</summary>
    public static bool LostPlaceholder(string source, string output)
    {
        foreach (var group in Placeholder().Matches(source).GroupBy(m => m.Value))
            if (Occurrences(output, group.Key) < group.Count()) return true;
        return false;
    }

    /// <summary>
    /// Numero da origem que nao esta na resposta. Vale escrito de outro jeito (1,000 e 1.000) e, em portugues, por
    /// extenso (3 e "tres"). Nao se cobra o que a traducao reagrupa de proposito: 10万, 3月, e o "1" de contagem.
    /// </summary>
    public static bool LostNumber(string source, string output, bool portuguese = false)
    {
        string from = Placeholder().Replace(Compatible(source), " "), to = Placeholder().Replace(Compatible(output), " ");
        var digits = new HashSet<string>();
        foreach (Match m in Numeral().Matches(to))
        {
            digits.Add(Canonical(m.Value));
            foreach (var run in m.Value.Split('.', ',')) digits.Add(Canonical(run));
        }
        HashSet<string>? words = null;
        foreach (Match m in Numeral().Matches(from))
        {
            if (IsRegrouped(from, m)) continue;
            string whole = Canonical(m.Value);
            if (digits.Contains(whole) || m.Value.Split('.', ',').All(run => digits.Contains(Canonical(run)))) continue;
            if (portuguese && whole == m.Value.TrimStart('0').PadLeft(1, '0') && long.TryParse(whole, out long value))
            {
                words ??= Word().Matches(to.ToLowerInvariant()).Select(w => w.Value).ToHashSet();
                if (SpelledOut(value, words, digits)) continue;
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// Nome do glossario que esta na fala e cuja traducao nao esta na resposta. So se cobra quando a forma mostra
    /// que e mesmo o nome: katakana, composto de 3 ou mais ideogramas, ou palavra com maiuscula no meio da frase.
    /// Hiragana, 1 ou 2 ideogramas e hangul tambem sao palavras comuns (心, 晨曦, 하늘, "hope" na prova) e ficam de fora.
    /// </summary>
    public static bool LostTerm(string source, string output, IEnumerable<AiTerm> terms)
    {
        foreach (var term in terms)
        {
            if (string.IsNullOrWhiteSpace(term.Source) || string.IsNullOrWhiteSpace(term.Target)) continue;
            if (OccursAsName(source, term.Source.Trim()) && !Says(output, term.Target.Trim())) return true;
        }
        return false;
    }

    /// <summary>
    /// Artigo do genero errado colado num nome do glossario com genero informado ("o Kokoro" para Kokoro mulher).
    /// "a Tetsu" no meio da frase fica de fora: ali "a" tambem e a preposicao ("pergunte a Tetsu").
    /// </summary>
    public static bool HasWrongArticle(string output, IEnumerable<AiTerm> terms)
    {
        foreach (var term in terms)
        {
            if (term.Gender == AiGender.None || string.IsNullOrWhiteSpace(term.Target)) continue;
            var wrong = term.Gender == AiGender.Feminine ? MasculineArticle() : FeminineArticle();
            string name = term.Target.Trim();
            for (int at = output.IndexOf(name, StringComparison.OrdinalIgnoreCase); at >= 0; at = output.IndexOf(name, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                int end = at + name.Length;
                if (end < output.Length && char.IsLetterOrDigit(output[end])) continue;
                if (wrong.Match(output[..at]) is { Success: true } m && (m.Groups[1].Value != "a" || StartsSentence(output, m.Groups[1].Index))) return true;
            }
        }
        return false;
    }

    /// <summary>Palavras que os modelos locais escreveram errado na bancada, sempre do mesmo jeito.</summary>
    public static string FixPortugueseSlips(string output)
    {
        string text = output.Replace("Do aqui", "Daqui").Replace("Àmanhã", "Amanhã").Replace("àmanhã", "amanhã");
        text = FromHere().Replace(text, "daqui");
        return Huh().Replace(text, m => m.Value[0] + "é");
    }

    /// <summary>Tira "Nome:" da frente quando o nome e o de quem fala e a fala original nao comecava assim.</summary>
    public static string StripSpeakerLabel(string output, string source, IReadOnlyList<string> names)
    {
        if (LabelEnd(source, names) > 0) return output;
        for (int round = 0; round < 2; round++)
        {
            int end = LabelEnd(output, names);
            if (end <= 0 || string.IsNullOrWhiteSpace(output[end..])) break;
            output = output[end..].TrimStart();
        }
        return output;
    }

    /// <summary>Tira a aspa e a chave que sobraram do fim do objeto JSON (ou uma aspa solta na ponta).</summary>
    public static string StripJsonLeftovers(string output, string source)
    {
        bool sourceBalanced = Occurrences(source, "\"") % 2 == 0;
        string text = output.Trim();
        while (text.Length > 0)
        {
            bool oddQuotes = sourceBalanced && Occurrences(text, "\"") % 2 == 1;
            if (text[^1] == '}' && Occurrences(text, "}") > Occurrences(text, "{")) text = text[..^1].TrimEnd();
            else if (text[^1] == '"' && oddQuotes) text = text[..^1].TrimEnd();
            else if (text[0] == '"' && oddQuotes) text = text[1..].TrimStart();
            else break;
        }
        return text;
    }

    /// <summary>A resposta ainda tem cara de objeto JSON: chaves sem par ou um objeto inteiro no lugar do texto.</summary>
    public static bool LooksLikeJson(string output, string source)
    {
        bool sourceBalanced = Occurrences(source, "{") == Occurrences(source, "}");
        if (sourceBalanced && Occurrences(output, "{") != Occurrences(output, "}")) return true;
        return !source.TrimStart().StartsWith('{') && JsonObjectStart().IsMatch(output);
    }

    /// <summary>Tira as aspas em volta da resposta inteira quando o original nao estava entre aspas.</summary>
    public static string StripWrappingQuotes(string output, string source)
    {
        string text = output.Trim(), original = source.Trim();
        if (text.Length < 3 || original.Length == 0) return text;
        const string openers = "\"“«「『", closers = "\"”»」』";
        int pair = openers.IndexOf(text[0]);
        if (pair < 0 || text[^1] != closers[pair]) return text;
        if (openers.Contains(original[0]) || closers.Contains(original[^1])) return text;
        string inside = text[1..^1];
        return inside.Contains(openers[pair]) || inside.Contains(closers[pair]) ? text : inside.Trim();
    }

    /// <summary>
    /// Pontuacao oriental e de largura cheia vira a pontuacao comum (「」 em aspas, 。 em ponto, ！ em !): o modelo
    /// as vezes copia a do original numa traducao que, fora isso, esta certa.
    /// </summary>
    public static string NormalizePunctuation(string output)
    {
        StringBuilder? sb = null;
        for (int i = 0; i < output.Length; i++)
        {
            char c = output[i];
            string? plain = c switch
            {
                '\u3000' => " ",
                '、' or '､' => ",",
                '。' or '｡' => ".",
                '「' or '『' or '｢' or '《' or '〝' => "“",
                '」' or '』' or '｣' or '》' or '〞' or '〟' => "”",
                '〈' => "‘",
                '〉' => "’",
                '【' or '〖' => "[",
                '】' or '〗' => "]",
                '〔' => "(",
                '〕' => ")",
                '〜' => "~",
                '・' or '･' => " ",
                >= '\uFF01' and <= '\uFF5E' => ((char)(c - 0xFEE0)).ToString(),
                _ => null,
            };
            if (plain == null)
            {
                sb?.Append(c);
                continue;
            }
            sb ??= new StringBuilder(output, 0, i, output.Length + 8);
            sb.Append(plain);
            // A pontuacao oriental vem colada na palavra seguinte.
            if (plain is "," or "." or "!" or "?" or ":" or ";" && i + 1 < output.Length && char.IsLetter(output[i + 1])) sb.Append(' ');
        }
        return sb?.ToString() ?? output;
    }

    /// <summary>
    /// Poe maiuscula na primeira letra quando a fala comeca uma frase: nao ha fala anterior ou ela terminou em
    /// ponto, exclamacao ou interrogacao. Continuacao de frase ("As criancas da vila..." / "foram levadas") e
    /// original que ja comeca em minuscula ficam como vieram. O Hy-MT3 escreve minuscula depois do rotulo "Nome: ".
    /// </summary>
    public static string FixLeadingCase(string output, string source, string? previousShown)
    {
        int at = 0;
        while (at < output.Length && (char.IsWhiteSpace(output[at]) || "\"'“‘«([¿¡".Contains(output[at]))) at++;
        if (at >= output.Length || !char.IsLower(output[at])) return output;
        if (source.FirstOrDefault(char.IsLetter) is var first && char.IsLower(first)) return output;
        if (previousShown != null)
        {
            string before = previousShown.TrimEnd();
            bool ended = before.EndsWith('!') || before.EndsWith('?') || (before.EndsWith('.') && !before.EndsWith(".."));
            if (!ended) return output;
        }
        return string.Concat(output.AsSpan(0, at), char.ToUpperInvariant(output[at]).ToString(), output.AsSpan(at + 1));
    }

    // ------------------------------------------------------------------ apoio

    [Flags]
    private enum Glyphs { None = 0, Kana = 1, Han = 2, Hangul = 4, Bopomofo = 8, CjkMark = 16, Cyrillic = 32, Arabic = 64, Devanagari = 128 }

    private static Glyphs Classify(int c) => c switch
    {
        0x30FB => Glyphs.CjkMark,
        0x3005 or 0x3007 => Glyphs.Han,
        >= 0x3040 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9F => Glyphs.Kana,
        >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x323AF => Glyphs.Han,
        >= 0xAC00 and <= 0xD7FF or >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F or >= 0xA960 and <= 0xA97F or >= 0xFFA0 and <= 0xFFDC => Glyphs.Hangul,
        >= 0x3100 and <= 0x312F or >= 0x31A0 and <= 0x31BF => Glyphs.Bopomofo,
        >= 0x3000 and <= 0x303F or >= 0xFF00 and <= 0xFF65 or >= 0xFFE0 and <= 0xFFEE => Glyphs.CjkMark,
        >= 0x0400 and <= 0x052F => Glyphs.Cyrillic,
        >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFC => Glyphs.Arabic,
        >= 0x0900 and <= 0x097F => Glyphs.Devanagari,
        _ => Glyphs.None,
    };

    private static Glyphs Own(AiScript script) => script switch
    {
        AiScript.Japanese => Glyphs.Kana | Glyphs.Han | Glyphs.CjkMark,
        AiScript.Chinese => Glyphs.Han | Glyphs.Bopomofo | Glyphs.CjkMark,
        AiScript.Korean => Glyphs.Hangul | Glyphs.Han | Glyphs.CjkMark,
        AiScript.Cyrillic => Glyphs.Cyrillic,
        AiScript.Arabic => Glyphs.Arabic,
        AiScript.Devanagari => Glyphs.Devanagari,
        _ => Glyphs.None,
    };

    // Tamanho em letras latinas: um ideograma rende perto de 3 letras na traducao, um kana 1,5 e uma silaba coreana 2,5.
    private static double Weight(string text)
    {
        double total = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune)) continue;
            total += Classify(rune.Value) switch { Glyphs.Han => 3, Glyphs.Kana => 1.5, Glyphs.Hangul => 2.5, _ => 1 };
        }
        return total;
    }

    private static string Compatible(string text)
    {
        try { return text.Normalize(NormalizationForm.FormKC); }
        catch (ArgumentException) { return text; }
    }

    private static string Comparable(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in Compatible(text))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static int Distance(string a, string b)
    {
        int[] previous = new int[b.Length + 1], current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(previous[j], current[j - 1]) + 1, previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal)) count++;
        return count;
    }

    private static string Canonical(string numeral)
    {
        string digits = numeral.Replace(".", "").Replace(",", "").TrimStart('0');
        return digits.Length == 0 ? "0" : digits;
    }

    private static bool IsRegrouped(string text, Match numeral)
    {
        int next = numeral.Index + numeral.Length;
        if (next >= text.Length) return false;
        if ("十百千万萬億亿兆月십백천만억조월".Contains(text[next])) return true;
        return numeral.Value == "1" && Classify(text[next]) is Glyphs.Kana or Glyphs.Han or Glyphs.Hangul;
    }

    private static readonly Dictionary<long, string[]> PortugueseNumbers = new()
    {
        [0] = ["zero"], [1] = ["um", "uma", "primeiro", "primeira"], [2] = ["dois", "duas", "segundo", "segunda", "ambos", "ambas"],
        [3] = ["três", "terceiro", "terceira"], [4] = ["quatro", "quarto", "quarta"], [5] = ["cinco", "quinto", "quinta"],
        [6] = ["seis", "sexto", "sexta"], [7] = ["sete", "sétimo", "sétima"], [8] = ["oito", "oitavo", "oitava"],
        [9] = ["nove", "nono", "nona"], [10] = ["dez", "décimo", "décima"], [11] = ["onze"], [12] = ["doze", "dúzia"],
        [13] = ["treze"], [14] = ["catorze", "quatorze"], [15] = ["quinze"], [16] = ["dezesseis"], [17] = ["dezessete"],
        [18] = ["dezoito"], [19] = ["dezenove"], [20] = ["vinte"], [30] = ["trinta"], [40] = ["quarenta"],
        [50] = ["cinquenta"], [60] = ["sessenta"], [70] = ["setenta"], [80] = ["oitenta"], [90] = ["noventa"],
        [100] = ["cem", "cento", "centena"], [200] = ["duzentos", "duzentas"], [300] = ["trezentos", "trezentas"],
        [400] = ["quatrocentos", "quatrocentas"], [500] = ["quinhentos", "quinhentas"], [600] = ["seiscentos", "seiscentas"],
        [700] = ["setecentos", "setecentas"], [800] = ["oitocentos", "oitocentas"], [900] = ["novecentos", "novecentas"],
    };

    private static bool SpelledOut(long value, HashSet<string> words, HashSet<string> digits)
    {
        bool Said(long n) => digits.Contains(n.ToString()) || SpelledOut(n, words, digits);
        if (value >= 1_000_000 && value % 1_000_000 == 0) return (words.Contains("milhão") || words.Contains("milhões")) && Said(value / 1_000_000);
        if (value >= 1000 && value % 1000 == 0) return words.Contains("mil") && (value == 1000 || Said(value / 1000));
        if (value is > 20 and < 100 && value % 10 != 0) return SpelledOut(value - value % 10, words, digits) && SpelledOut(value % 10, words, digits);
        return PortugueseNumbers.TryGetValue(value, out var forms) && forms.Any(words.Contains);
    }

    private static bool OccursAsName(string text, string name)
    {
        int letters = 0;
        bool katakana = true, han = false;
        foreach (var rune in name.EnumerateRunes())
        {
            var kind = Classify(rune.Value);
            if (kind is Glyphs.Kana or Glyphs.Han or Glyphs.Hangul) letters++;
            han |= kind == Glyphs.Han;
            katakana &= IsKatakana(rune.Value) || Rune.IsWhiteSpace(rune);
        }
        if (katakana && letters >= 2)
        {
            for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
            {
                int end = at + name.Length;
                if ((at == 0 || !IsKatakana(text[at - 1])) && (end >= text.Length || !IsKatakana(text[end]))) return true;
            }
            return false;
        }
        if (letters > 0) return han && letters >= 3 && text.Contains(name, StringComparison.Ordinal);
        if (!char.IsUpper(name[0]) && !char.IsDigit(name[0])) return false;
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            int end = at + name.Length;
            if ((at > 0 && char.IsLetterOrDigit(text[at - 1])) || (end < text.Length && char.IsLetterOrDigit(text[end]))) continue;
            // No comeco da frase a maiuscula nao prova nada ("Hope is all we have").
            if (!StartsSentence(text, at) || name.Skip(1).Any(c => char.IsUpper(c) || char.IsDigit(c))) return true;
        }
        return false;
    }

    private static bool IsKatakana(int c) => c is >= 0x30A0 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9F;

    private static bool StartsSentence(string text, int at)
    {
        int i = at - 1;
        while (i >= 0 && (char.IsWhiteSpace(text[i]) || "\"'“‘«([{¿¡—–-".Contains(text[i]))) i--;
        return i < 0 || ".!?…:;".Contains(text[i]);
    }

    // A traducao do nome pode vir flexionada (Erva-do-Luar / Ervas-do-Luar, Protetor / Protetora).
    private static bool Says(string output, string target)
    {
        if (output.Contains(target, StringComparison.OrdinalIgnoreCase)) return true;
        var said = Word().Matches(output).Select(m => m.Value).ToList();
        var wanted = Word().Matches(target).Select(m => m.Value).Where(w => w.Length >= 3).ToList();
        return wanted.Count > 0 && wanted.All(w => said.Any(s => SameWord(w, s)));
    }

    private static bool SameWord(string wanted, string said)
    {
        int stem = wanted.Length < 6 ? wanted.Length : wanted.Length - 2;
        return said.Length >= stem && said.Length <= wanted.Length + 3
            && string.Compare(wanted, 0, said, 0, stem, StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static int LabelEnd(string text, IReadOnlyList<string> names)
    {
        int start = text.Length - text.TrimStart().Length;
        foreach (var name in names)
        {
            if (name.Length == 0 || !text.AsSpan(start).StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
            int i = start + name.Length;
            while (i < text.Length && text[i] == ' ') i++;
            if (i < text.Length && text[i] is ':' or '：') return i + 1;
        }
        return 0;
    }

    [GeneratedRegex(@"\$?\{[^{}\s]{0,24}\}|%(?:[0-9]+\$)?[-+0#]?[0-9]*(?:\.[0-9]+)?l{0,2}[sdifuxXc](?![A-Za-z])|<[A-Za-z/][^<>\r\n]{0,40}>")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"[0-9]+(?:[.,][0-9]+)*")]
    private static partial Regex Numeral();

    [GeneratedRegex(@"(?<!\p{L})(o|do|no|ao|pelo|um|dum|num|esse|este|aquele|desse|deste|daquele|nesse|neste|naquele)\s+$", RegexOptions.IgnoreCase)]
    private static partial Regex MasculineArticle();

    [GeneratedRegex(@"(?<!\p{L})(a|da|na|à|pela|uma|duma|numa|essa|esta|aquela|dessa|desta|daquela|nessa|nesta|naquela)\s+$", RegexOptions.IgnoreCase)]
    private static partial Regex FeminineArticle();

    [GeneratedRegex(@"(?<!\p{L})do aqui(?!\p{L})")]
    private static partial Regex FromHere();

    [GeneratedRegex(@"(?<!\p{L})[Uu]eh?(?=\s*(?:[,.!?…~]|$))")]
    private static partial Regex Huh();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    [GeneratedRegex(@"^\s*\{\s*""[^""]*""\s*:")]
    private static partial Regex JsonObjectStart();
}
