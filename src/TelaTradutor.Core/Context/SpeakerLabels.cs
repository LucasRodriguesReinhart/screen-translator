using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// A plaquinha com o nome acima da fala. Colada na frase, o nome vira o sujeito dela: "王女" sobre
/// "一人でここまで来ました。" saiu "A princesa veio aqui sozinha". Reconhecida, ela fica como trecho
/// proprio e a fala sabe quem fala. Usada so pela thread do ciclo; cada jogo tem a sua (GameContext.Labels).
/// </summary>
public sealed class SpeakerLabels
{
    private const string Quotes = "「『“\"«", ClosingQuotes = "」』”\"»";
    private const int MaxLearned = 200;

    private readonly Func<string, bool> _isKnownName;
    private readonly HashSet<string> _learned = new(StringComparer.Ordinal);
    /// <summary>Por linha de cima, onde ela estava e a ultima fala vista embaixo.</summary>
    private readonly Dictionary<string, (RectI Place, string Body)> _seen = new(StringComparer.Ordinal);

    public SpeakerLabels(Func<string, bool>? isKnownName = null) => _isKnownName = isKnownName ?? (_ => false);

    /// <summary>Agrupa as linhas em trechos, com os rotulos separados e as falas com quem fala.</summary>
    public List<TextBlock> Group(IReadOnlyList<OcrLine> lines, Func<OcrLine, OcrLine, bool>? apart = null)
    {
        var blocks = TextGrouper.Group(lines, this, apart);
        // O rotulo aprendido agora ja vale para esta mesma leitura.
        if (Learn(blocks)) blocks = TextGrouper.Group(lines, this, apart);
        Attach(blocks);
        return blocks;
    }

    /// <summary>A linha de cima e um rotulo, e nao o comeco da frase de baixo?</summary>
    public static bool Separates(string upper, string lower, SpeakerLabels? labels) =>
        IsBracketed(upper) ||
        IsOnlyQuotation(lower) && LooksLikeLabel(upper, strict: true) ||
        labels != null && labels.IsKnown(upper);

    /// <summary>
    /// So a fala entre aspas (ou ainda sem a aspa de fechar). Texto depois dela, como em "「行こう」と彼は
    /// 言った。", e narracao, e a linha de cima e o comeco dela.
    /// </summary>
    private static bool IsOnlyQuotation(string text)
    {
        int open = text.Length == 0 ? -1 : Quotes.IndexOf(text[0]);
        if (open < 0) return false;
        int end = text.IndexOf(ClosingQuotes[open], 1);
        return end < 0 || !text.Skip(end + 1).Any(char.IsLetterOrDigit) || IsOnlyQuotation(text[(end + 1)..].TrimStart());
    }

    /// <summary>Abrem uma frase antes de uma citacao, ou se repetem no comeco de falas: nunca sao o nome de alguem.</summary>
    private static readonly HashSet<string> Openings = new((
        "そして すると しかし だが でも また それで そこで だから だけど けど けれど けれども それから そのとき ところが ところで やがて さらに つまり なぜなら もし たとえば " +
        "いつも とても だって なのに それなのに では じゃあ さて ふと とつぜん いきなり " +
        "Then Suddenly But And So However Meanwhile Finally Now Later Well Yes No If When While Because Maybe Perhaps Still Also Or").Split(' '), StringComparer.Ordinal);

    private static readonly HashSet<string> Pronouns = new("I We You He She They It This That There Do Does Did Is Are Was Were What Why How Where Who Can Could Will Would Please Let".Split(' '), StringComparer.Ordinal);

    /// <summary>Rotulo ja aprendido, ou nome que esta no perfil ou foi aprendido.</summary>
    public bool IsKnown(string text) => _learned.Contains(text) || LooksLikeLabel(text, strict: false) && _isKnownName(TextFilters.CleanForTranslation(NameIn(text)));

    private static bool IsBracketed(string text) =>
        text.Length is > 2 and <= 26 && "【［[〈《".IndexOf(text[0]) is >= 0 and var i && "】］]〉》"[i] == text[^1] && text.Any(char.IsLetter);

    /// <summary>O nome sem a moldura: "【ユウタ】" e "Yuta:" sao Yuta.</summary>
    public static string NameIn(string label) => (IsBracketed(label) ? label[1..^1] : label.TrimEnd(':', '：')).Trim();

    /// <summary>
    /// Curta, sem pontuacao de frase nem virgula. strict (sem nenhuma outra prova alem da aspa
    /// embaixo) recusa narracao: "He said" e "彼は静かに言った" antes de uma citacao sao comeco de frase.
    /// </summary>
    private static bool LooksLikeLabel(string text, bool strict)
    {
        var name = NameIn(text);
        if (name.Length == 0 || !name.Any(char.IsLetter) || Openings.Contains(name) || name.IndexOfAny(new[] { ',', '、', '，', '…', '"' }) >= 0 || TextGrouper.EndsSentence(name)) return false;
        if (!name.Any(TextGrouper.IsCjk))
        {
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return name.Length <= 24 && words.Length <= 3 && (words.Length == 1 || !Pronouns.Contains(words[0]) && !Openings.Contains(words[0])) &&
                (!strict || words.All(w => !char.IsLower(w[0])));
        }
        if (name.Length > 12) return false;
        int kanji = name.Count(c => c is >= '一' and <= '鿿'), hiragana = name.Count(c => c is >= 'ぁ' and <= 'ゖ');
        if (!strict) return true;
        // Nome em hiragana pode acabar em と ou た (はると, ひなた); em は, が, を e に, nao.
        return kanji == 0 ? !"はがをに".Contains(name[^1]) && !name.EndsWith("っと") : hiragana < 3 && !"はがをにともでてった".Contains(name[^1]);
    }

    /// <summary>
    /// Serve de prova de que a linha de cima e um rotulo? Frase que quebra em caixa estreita repete a
    /// primeira linha ("I want to" / "go home with you."), mas ali o resto continua em minuscula.
    /// </summary>
    private static bool CouldBeSpeaker(string upper, string body) =>
        LooksLikeLabel(upper, strict: upper.Any(TextGrouper.IsCjk)) && !char.IsLower(body[0]);

    /// <summary>
    /// A mesma primeira linha, no mesmo lugar, sobre duas falas sem relacao entre si: e um rotulo.
    /// Fala que so cresceu nao conta: uma frase digitada em duas linhas ensinaria a propria primeira linha.
    /// </summary>
    private bool Learn(List<TextBlock> blocks)
    {
        bool learned = false;
        foreach (var block in blocks)
        {
            if (block.Vertical || block.ReadingOnly) continue;
            var first = block.Lines[0];
            string body;
            if (block.Lines.Count > 1) body = block.Lines.Skip(1).Select(l => l.Text).Aggregate(TextGrouper.Join);
            else if (Below(block, blocks) is { } under) body = under.Text;
            else continue;
            if (body.Length == 0) continue;
            if (_learned.Contains(first.Text))
            {
                // Ensinado por engano: esta frase comeca nele e segue em minuscula.
                if (char.IsLower(body[0])) learned |= _learned.Remove(first.Text);
                continue;
            }
            if (body.Length < 3 || !CouldBeSpeaker(first.Text, body)) continue;
            if (_seen.TryGetValue(first.Text, out var last) && Near(last.Place, first.Bounds) && Unrelated(last.Body, body))
            {
                if (LooksLikeSpeech(last.Body))
                {
                    if (_learned.Count >= MaxLearned) _learned.Clear();
                    _learned.Add(first.Text);
                    _seen.Remove(first.Text);
                    learned = true;
                    continue;
                }
            }
            if (_seen.Count >= MaxLearned) _seen.Clear();
            _seen[first.Text] = (first.Bounds, body);
        }
        return learned;
    }

    private static bool Near(RectI a, RectI b) => Math.Abs(a.X - b.X) <= a.H && Math.Abs(a.Y - b.Y) <= a.H;

    /// <summary>Lista de itens que rola embaixo de um titulo fixo tambem troca de texto, mas nao fala.</summary>
    private static bool LooksLikeSpeech(string text) =>
        TextGrouper.EndsSentence(text) || text.TrimEnd('」', '』', '"', '”').EndsWith('…') || text.Length >= (text.Any(TextGrouper.IsCjk) ? 14 : 30);

    private static bool Unrelated(string a, string b)
    {
        int same = 0, shorter = Math.Min(a.Length, b.Length);
        while (same < shorter && a[same] == b[same]) same++;
        return shorter >= 3 && same * 2 < shorter;
    }

    /// <summary>O trecho logo abaixo do rotulo, ou null.</summary>
    private static TextBlock? Below(TextBlock label, List<TextBlock> blocks)
    {
        var a = label.Bounds;
        return blocks.Where(b => b != label && !b.Vertical && !b.ReadingOnly &&
                b.Bounds.Y - a.Bottom >= -label.LineHeight / 3 && b.Bounds.Y - a.Bottom <= Math.Max(label.LineHeight, b.LineHeight) * 3 / 2 &&
                b.Bounds.X < a.Right && a.X < b.Bounds.Right && a.X - b.Bounds.X <= b.LineHeight * 4)
            .MinBy(b => b.Bounds.Y);
    }

    private void Attach(List<TextBlock> blocks)
    {
        foreach (var label in blocks)
        {
            if (label.Lines.Count != 1 || label.Vertical || label.ReadingOnly || Below(label, blocks) is not { } body) continue;
            var text = label.Text.Trim();
            if (!Separates(text, body.Text.TrimStart(), this)) continue;
            label.IsLabel = true;
            // A segunda frase da mesma fala e outro trecho, na linha seguinte: e a mesma pessoa.
            for (var part = body; part != null && part.Speaker == null; part = Next(part, blocks)) part.Speaker = NameIn(text);
        }
        foreach (var label in blocks) if (label.IsLabel) label.Speaker = null;
    }

    private static TextBlock? Next(TextBlock above, List<TextBlock> blocks)
    {
        int h = above.LineHeight;
        return blocks.FirstOrDefault(b => b != above && !b.Vertical && Math.Abs(b.Bounds.X - above.Bounds.X) <= h * 1.2 &&
            b.Bounds.Y - above.Bounds.Bottom >= -h / 3 && b.Bounds.Y - above.Bounds.Bottom <= h);
    }
}
