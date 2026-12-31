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
    /// <summary>Pelo que a fala diz (Corrected.Key): o leitor pode trocar um ponto ou a quebra de linha de uma vez para outra.</summary>
    private readonly Dictionary<(string Target, string Key), Correction> _corrections = new();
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
        foreach (var c in corrections)
        {
            _corrections[(c.Target, TelaTradutor.Core.Corrected.Key(c.Original))] = c;
            ShowsJapanese |= WordEdges.HasKana(c.Original);
        }
        ShowsJapanese |= _byStart.Values.Any(list => list.Any(t => WordEdges.HasKana(t.Source)));
    }

    /// <summary>Ha kana na lista: o jogo e japones, e texto so de kanji nele tambem.</summary>
    public bool ShowsJapanese { get; }

    /// <summary>A traducao que a pessoa escreveu para este texto: do jeito dela, ou em maiusculas onde a mesma fala aparece assim.</summary>
    public string? Corrected(string text, string target) =>
        _corrections.Count == 0 || _corrections.GetValueOrDefault((target, TelaTradutor.Core.Corrected.Key(text))) is not { } found ? null
        : found.Original == text ? found.Translation : TelaTradutor.Core.Corrected.Fit(found.Translation, text);

    /// <summary>
    /// O texto e so nome e pontuacao ("ティファ!", "クラウド、ティファ"): a traducao sai daqui, sem
    /// pedido. Enviado sozinho, "Tifa" voltou "tifa".
    /// </summary>
    public string? NamesOnly(string text) => Find(text) is { } hits && hits.IsOnlyNames ? hits.Written() : null;

    /// <summary>
    /// Os termos que aparecem no texto, sem sobreposicao; null se nenhum aparece. capitals = na tela ele
    /// esta todo em maiusculas, e a caixa das letras aqui nao diz nada.
    /// </summary>
    public TermHits? Find(string text, bool capitals = false)
    {
        if (_byStart.Count == 0) return null;
        List<TermHit>? hits = null;
        int lastEnd = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (!_byStart.TryGetValue(char.ToUpperInvariant(text[i]), out var terms)) continue;
            foreach (var term in terms)
            {
                int length = term.Source.Length;
                if (!IsAt(text, i, term) || !WordEdges.IsWhole(text, i, length, lastEnd == i, end => StartsAt(text, end))) continue;
                if (!capitals && IsOrdinaryWord(text, i, term)) continue;
                if (term.CommonWord && !UsedAsName(text, i, length)) continue;
                (hits ??= new()).Add(new TermHit(i, length, term));
                i += length - 1;
                lastEnd = i + 1;
                break;
            }
        }
        return hits == null ? null : new TermHits(text, hits);
    }

    private static bool IsAt(string text, int at, Term term) =>
        string.Compare(text, at, term.Source, 0, term.Source.Length, StringComparison.OrdinalIgnoreCase) == 0;

    private bool StartsAt(string text, int at) =>
        _byStart.TryGetValue(char.ToUpperInvariant(text[at]), out var terms) && terms.Any(t => IsAt(text, at, t));

    /// <summary>Os termos que aparecem em algum destes textos, na ordem da lista da pessoa. inCapitals: ver Find.</summary>
    public IReadOnlyList<Term> In(IEnumerable<string> texts, Func<string, bool> inCapitals)
    {
        if (_all.Count == 0) return _all;
        var found = texts.SelectMany(t => Find(t, inCapitals(t))?.Terms ?? Array.Empty<Term>()).ToHashSet();
        return _all.Where(found.Contains).ToList();
    }

    /// <summary>
    /// "The sun rose" com o nome Rose na lista: em minuscula, numa frase que usa maiusculas, e a palavra
    /// comum. Frase toda em minusculas nao separa uma coisa da outra, e o nome vale.
    /// </summary>
    private static bool IsOrdinaryWord(string text, int at, Term term) =>
        char.IsUpper(term.Source[0]) && char.IsLower(text[at]) && text.Any(char.IsUpper);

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
        foreach (var honorific in WordEdges.Honorifics)
            if (after.TrimStart().StartsWith(honorific)) return true;
        // 아 e 야 chamam a pessoa e fecham a palavra: "하늘아, 가자", mas nao "하늘아래".
        if (after.Length > 0 && after[0] is '아' or '야' && (after.Length == 1 || !WordEdges.IsHangul(after[1]))) return true;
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

    private static readonly Regex Marker = new(@"\[\[\s*(\d{1,3})\s*\]\]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Troca os marcadores pelos termos; null se algum sumiu, sobrou ou apareceu outro. Colchete que ja
    /// era do texto ("[E] Falar com...") passa; um a mais ou a menos e marcador quebrado.
    /// </summary>
    public string? Unmark(string translated)
    {
        var left = _terms.Select(t => _hits.Count(h => Same(h.Term, t))).ToArray();
        bool unknown = false;
        var rest = Marker.Replace(translated, m =>
        {
            int n = int.Parse(m.Groups[1].Value);
            if (n >= left.Length) unknown = true;
            else left[n]--;
            return "";
        });
        return unknown || left.Any(n => n != 0) || !HasOwnBrackets(rest) ? null : Fill(translated);
    }

    /// <summary>Sem poder perguntar de novo: aceita marcador a mais ou a menos, mas nunca mostra um. null se nao da.</summary>
    public string? Salvage(string translated)
    {
        var filled = Fill(translated);
        return HasOwnBrackets(filled) ? filled : null;
    }

    private string Fill(string translated) =>
        Marker.Replace(translated, m => int.Parse(m.Groups[1].Value) is var n && n < _terms.Count ? _terms[n].Target : m.Value);

    private bool HasOwnBrackets(string translated)
    {
        var own = Replace(_ => "");
        return translated.Count(c => c == '[') == own.Count(c => c == '[') && translated.Count(c => c == ']') == own.Count(c => c == ']');
    }

    /// <summary>
    /// Poe a grafia escolhida no nome que voltou com outra ("Yuuta" ou "YUTA" no lugar de "Yuta"). Vale
    /// para a resposta de qualquer tradutor, na hora de mostrar, sem pedir de novo.
    /// </summary>
    public string Repair(string translated)
    {
        foreach (var term in _terms)
            translated = NameSpelling.Repair(translated, term.Target, term.Source.All(Kana.IsKatakana) ? Kana.Romaji(term.Source) : null,
                word => _terms.Any(t => t != term && t.Target == word));
        return translated;
    }

    /// <summary>
    /// Todos os termos estao na traducao? exact = letra por letra (fora acento e maiuscula); senao
    /// aceita a palavra flexionada: "Poções" serve para "Poção".
    /// </summary>
    public bool KeptIn(string translated, bool exact = false) =>
        _terms.All(t => NameSpelling.Contains(translated, t.Target) || !exact && NameSpelling.ContainsInflected(translated, t.Target));

    /// <summary>Algum termo tem algarismo: os numeros da frase deixam de ser so valores que mudam.</summary>
    public bool HaveDigits => _terms.Any(t => t.Source.Any(char.IsDigit) || t.Target.Any(char.IsDigit));
}
