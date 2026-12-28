using System.Text;
using System.Text.RegularExpressions;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Os termos e as correcoes que valem agora. Imutavel: quem muda a lista cria outra, e quem esta
/// traduzindo segue com a que tinha. Os textos recebidos sao os de TextFilters.ForTranslation.
/// </summary>
public sealed class TermSet
{
    public static readonly TermSet Empty = new(Array.Empty<Term>(), Array.Empty<Correction>());

    /// <summary>Por primeira letra, o mais longo primeiro: "ユウタロウ" antes de "ユウタ".</summary>
    private readonly Dictionary<char, List<Term>> _byStart = new();
    private readonly Dictionary<(string Target, string Text), string> _corrections = new();
    private readonly List<Term> _all;

    public TermSet(IEnumerable<Term> terms, IEnumerable<Correction> corrections)
    {
        _all = terms.ToList();
        foreach (var term in _all.OrderByDescending(t => t.Source.Length))
        {
            char start = char.ToUpperInvariant(term.Source[0]);
            if (!_byStart.TryGetValue(start, out var list)) _byStart[start] = list = new();
            list.Add(term);
        }
        foreach (var c in corrections) _corrections[(c.Target, c.Original)] = c.Translation;
    }

    public string? Corrected(string text, string target) => _corrections.GetValueOrDefault((target, text));

    /// <summary>
    /// O texto e so nome e pontuacao ("ティファ!", "クラウド、ティファ"): a traducao sai daqui, sem
    /// pedido. Enviado sozinho, "Tifa" voltou "tifa".
    /// </summary>
    public string? NamesOnly(string text) => Find(text) is { } hits && hits.IsOnlyNames ? hits.Written() : null;

    /// <summary>Os termos que aparecem no texto, sem sobreposicao; null se nenhum aparece.</summary>
    public TermHits? Find(string text)
    {
        if (_byStart.Count == 0) return null;
        List<TermHit>? hits = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (!_byStart.TryGetValue(char.ToUpperInvariant(text[i]), out var terms)) continue;
            foreach (var term in terms)
            {
                int length = term.Source.Length;
                if (string.Compare(text, i, term.Source, 0, length, StringComparison.OrdinalIgnoreCase) != 0 || !IsWhole(text, i, length)) continue;
                if (term.CommonWord && !UsedAsName(text, i, length)) continue;
                (hits ??= new()).Add(new TermHit(i, length, term));
                i += length - 1;
                break;
            }
        }
        return hits == null ? null : new TermHits(text, hits);
    }

    /// <summary>Os termos que aparecem em algum destes textos, na ordem da lista da pessoa.</summary>
    public IReadOnlyList<Term> In(IEnumerable<string> texts)
    {
        if (_all.Count == 0) return _all;
        var found = texts.SelectMany(t => Find(t)?.Terms ?? Array.Empty<Term>()).ToHashSet();
        return _all.Where(found.Contains).ToList();
    }

    /// <summary>
    /// Em letras latinas so a palavra inteira ("Ana" nao esta em "Banana"); em katakana tambem
    /// ("レン" nao esta em "フレンド"). Kanji, hiragana e coreano nao separam palavras: vale o trecho.
    /// </summary>
    private static bool IsWhole(string text, int start, int length)
    {
        int end = start + length;
        return !(start > 0 && SameWord(text[start - 1], text[start])) && !(end < text.Length && SameWord(text[end - 1], text[end]));
    }

    private static bool SameWord(char a, char b) =>
        Kana.IsKatakana(a) && Kana.IsKatakana(b) || IsSpaced(a) && IsSpaced(b);

    /// <summary>Letra ou numero de escrita que separa as palavras com espaco.</summary>
    private static bool IsSpaced(char c) => char.IsLetterOrDigit(c) && !TextGrouper.IsCjk(c) && !IsHangul(c);

    private static bool IsHangul(char c) => c is >= '가' and <= '힣';

    private static readonly string[] Honorifics =
    {
        "さん", "くん", "ちゃん", "君", "様", "さま", "殿", "先輩", "先生", "씨", "님", "小姐", "大人", "哥", "姐",
    };

    /// <summary>
    /// A palavra comum esta sendo usada como nome? Sim quando esta sozinha no texto (inclusive como
    /// rotulo de quem fala), com tratamento logo depois, chamada no comeco ou no fim da fala, ou,
    /// em letras latinas, com maiuscula no meio da frase. "晨曦照在山顶上" fala da luz da manha.
    /// </summary>
    public static bool UsedAsName(string text, int start, int length)
    {
        var before = text.AsSpan(0, start).TrimEnd();
        var after = text.AsSpan(start + length);
        if (!HasLetter(before) && !HasLetter(after)) return true;
        foreach (var honorific in Honorifics)
            if (after.TrimStart().StartsWith(honorific)) return true;
        // 아 e 야 chamam a pessoa e fecham a palavra: "하늘아, 가자", mas nao "하늘아래".
        if (after.Length > 0 && after[0] is '아' or '야' && (after.Length == 1 || !IsHangul(after[1]))) return true;
        if (!HasLetter(before) && after.Length > 0 && IsPause(after[0])) return true;
        if (!HasLetter(after) && before.Length > 0 && IsPause(before[^1])) return true;
        return char.IsUpper(text[start]) && before.Length > 0 && (char.IsLetterOrDigit(before[^1]) || before[^1] is ',' or ';');
    }

    private static bool HasLetter(ReadOnlySpan<char> text)
    {
        foreach (char c in text) if (char.IsLetterOrDigit(c)) return true;
        return false;
    }

    private static bool IsPause(char c) => ",，、.。!！?？…~～:：;；—".Contains(c);
}

public readonly record struct TermHit(int Start, int Length, Term Term);

/// <summary>
/// Os termos achados num texto e as contas em volta deles: escrever o texto que vai ao tradutor e
/// conferir a resposta. Dois achados sao iguais quando trocam as mesmas palavras pelas mesmas.
/// </summary>
public sealed class TermHits : IEquatable<TermHits>
{
    private readonly string _text;
    private readonly List<TermHit> _hits;
    private readonly List<Term> _terms;

    /// <summary>Idioma do texto, quando ele e japones, chines ou coreano: ali o termo e escrito em letras latinas. Senao null.</summary>
    public string? Asian { get; }
    /// <summary>Entra na chave do cache: mudar um termo so refaz os textos em que ele aparece.</summary>
    public string Fingerprint { get; }
    public bool IsOnlyNames { get; }
    public IReadOnlyList<Term> Terms => _terms;

    internal TermHits(string text, List<TermHit> hits)
    {
        _text = text;
        _hits = hits;
        _terms = hits.Select(h => h.Term).DistinctBy(t => t.Source, StringComparer.OrdinalIgnoreCase).ToList();
        Asian = TextFilters.GuessLanguage(text) switch { "ja" => "ja", "ko" => "ko", "zh" => "zh-CN", _ => null };
        Fingerprint = string.Join('\u0003', _terms.Select(t => t.Source + "\u0004" + t.Target));
        IsOnlyNames = !Replace(_ => "").Any(char.IsLetterOrDigit);
    }

    public bool Equals(TermHits? other) => other != null && Fingerprint == other.Fingerprint;
    public override bool Equals(object? obj) => Equals(obj as TermHits);
    public override int GetHashCode() => Fingerprint.GetHashCode();

    private string Replace(Func<Term, string> write)
    {
        var sb = new StringBuilder(_text.Length + 16);
        int at = 0;
        foreach (var hit in _hits)
        {
            sb.Append(_text, at, hit.Start - at);
            var written = write(hit.Term);
            // "HPポーション": sem o espaco viraria "HPPocao".
            if (sb.Length > 0 && written.Length > 0 && IsLatin(sb[^1]) && IsLatin(written[0])) sb.Append(' ');
            sb.Append(written);
            at = hit.Start + hit.Length;
            if (at < _text.Length && written.Length > 0 && IsLatin(written[^1]) && IsLatin(_text[at]) && Asian != null) sb.Append(' ');
        }
        return sb.Append(_text, at, _text.Length - at).ToString();
    }

    private static bool IsLatin(char c) => char.IsLetterOrDigit(c) && !TextGrouper.IsCjk(c) && c is not (>= '가' and <= '힣');

    /// <summary>O texto com cada termo ja escrito como na traducao. So com nomes, a pontuacao japonesa vira a daqui.</summary>
    public string Written()
    {
        var text = Replace(t => t.Target);
        if (!IsOnlyNames || Asian == null) return text;
        return text.Replace("、", ", ").Replace("。", ".").Replace("・", " ").Replace('「', '"').Replace('」', '"')
            .Replace('『', '"').Replace('』', '"').Replace('〜', '~').Trim();
    }

    /// <summary>O texto com um marcador no lugar de cada termo; null se ele ja tem algo parecido com um marcador.</summary>
    public string? Marked() => _text.Contains("[[") ? null : Replace(t => $"[[{_terms.IndexOf(_terms.First(x => Same(x, t)))}]]");

    private static bool Same(Term a, Term b) => a.Source.Equals(b.Source, StringComparison.OrdinalIgnoreCase);

    /// <summary>Troca os marcadores pelos termos; null se algum sumiu, sobrou ou apareceu outro.</summary>
    public string? Unmark(string translated)
    {
        var left = _terms.Select(t => _hits.Count(h => Same(h.Term, t))).ToArray();
        var sb = new StringBuilder(translated.Length + 16);
        for (int i = 0; i < translated.Length; i++)
        {
            if (translated[i] is not ('[' or ']')) { sb.Append(translated[i]); continue; }
            int end = translated.IndexOf("]]", i, StringComparison.Ordinal);
            if (end < 0 || i + 2 > end || translated[i] != '[' || translated[i + 1] != '[' ||
                !int.TryParse(translated.AsSpan(i + 2, end - i - 2).Trim(), out int n) || n < 0 || n >= _terms.Count) return null;
            left[n]--;
            sb.Append(_terms[n].Target);
            i = end + 1;
        }
        return left.All(n => n == 0) ? sb.ToString() : null;
    }

    /// <summary>
    /// Conserta o nome que voltou com outra grafia ("Yuuta" no lugar de "Yuta"). Vale para a resposta
    /// de qualquer tradutor, na hora de mostrar, sem pedir de novo.
    /// </summary>
    public string Repair(string translated)
    {
        foreach (var term in _terms)
        {
            if (Has(translated, term.Target) || term.Target.Contains(' ')) continue;
            var sound = NameSound.Key(term.Target);
            var reading = term.Source.All(Kana.IsKatakana) ? NameSound.Key(Kana.Romaji(term.Source)) : sound;
            if (sound.Length < 2) continue;
            // So letras latinas: um resto de japones colado no nome nao faz parte dele.
            translated = Regex.Replace(translated, @"\p{Lu}[\p{L}-[\p{Lo}\p{Lm}]]+", m =>
                NameSound.Key(m.Value) is var heard && (heard == sound || heard == reading) && !_terms.Any(t => t.Target == m.Value) ? term.Target : m.Value);
        }
        return translated;
    }

    /// <summary>
    /// Todos os termos estao na traducao? exact = letra por letra (fora acento e maiuscula); senao
    /// aceita a palavra flexionada: "Poções" serve para "Poção".
    /// </summary>
    public bool KeptIn(string translated, bool exact = false) =>
        _terms.All(t => Has(translated, t.Target) || !exact && HasStems(translated, t.Target));

    private static bool Has(string text, string target) => IndexOfWord(NameSound.Fold(text), NameSound.Fold(target), true);

    private static bool HasStems(string text, string target)
    {
        var folded = NameSound.Fold(text);
        return target.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(NameSound.Fold)
            .All(w => IndexOfWord(folded, w.Length < 5 ? w : w[..^2], w.Length < 5));
    }

    private static bool IndexOfWord(string text, string word, bool toEnd)
    {
        for (int i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
        {
            int end = i + word.Length;
            if ((i == 0 || !char.IsLetterOrDigit(text[i - 1])) && (!toEnd || end == text.Length || !char.IsLetterOrDigit(text[end]))) return true;
            if (i + 1 >= text.Length) break;
        }
        return false;
    }
}
