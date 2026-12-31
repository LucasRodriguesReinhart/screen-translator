using System.Text;
using TelaTradutor.Core.Context;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Text;

public enum BlockState
{
    Recognized,   // lido, aguardando decisao ou envio
    Translating,
    Translated,   // com traducao (a exibicao e decidida pelo layout)
    Failed,       // o servico de traducao falhou; sera tentado de novo
    Rejected,     // nao sera traduzido; o motivo fica em Reason
}

/// <summary>Frase ou bloco de texto na tela, com identificador estavel.</summary>
public sealed class TextBlock
{
    private static long _nextId;

    public long Id { get; } = Interlocked.Increment(ref _nextId);
    public required RectI Bounds { get; set; }
    public required List<OcrLine> Lines { get; set; }
    public required string Text { get; set; }
    public required float Confidence { get; set; }
    public bool Vertical { get; set; }
    public int LineHeight { get; set; }
    /// <summary>Escrito inclinado, como um grito de quadrinho.</summary>
    public bool Leans => !Vertical && Lines.Count > 0 && Lines.All(l => l.Leans);

    public BlockState State { get; set; } = BlockState.Recognized;
    public string? Reason { get; set; }
    public string? Translation { get; set; }
    /// <summary>A traducao sem a leitura entre parenteses: e com ela que se compara e e ela que vai para a conversa.</summary>
    public string? Plain { get; set; }
    public string? SourceLanguage { get; set; }
    /// <summary>O nome no rotulo acima desta fala, sem moldura; null se nao ha rotulo. Ver SpeakerLabels.</summary>
    public string? Speaker { get; set; }
    /// <summary>Este trecho e o rotulo com o nome de quem fala.</summary>
    public bool IsLabel { get; set; }
    /// <summary>A traducao pode ter mudado (termo novo, correcao): a legenda atual fica ate a nova chegar.</summary>
    public bool Recheck { get; set; }
    /// <summary>Legenda rapida: a legenda e da IA e o tradutor ainda nao respondeu. Ele diz a lingua, e a resposta fica guardada.</summary>
    public bool AwaitsTranslator { get; set; }
    /// <summary>Legenda rapida: o comeco deste texto ja estava na tela, e as letras do fim chegaram depois. Ver TypingGate.Continues.</summary>
    public bool Typed { get; set; }
    /// <summary>
    /// A legenda do comeco deste texto, que fica ate sair a do texto inteiro, em vez de sumir: a fala que o jogo parou no meio (na
    /// legenda rapida) ou o paragrafo que a rolagem acabou de mostrar todo.
    /// </summary>
    public string? Held { get; set; }
    public long HeldAt { get; set; }
    /// <summary>Mudou algo nele ou ao lado dele, e ele esta sendo lido de novo: ate la, nenhuma traducao nova aparece nele.</summary>
    public bool Rereading { get; set; }
    /// <summary>O que o layout escreve para este trecho, ou null.</summary>
    public string? Caption => State == BlockState.Translated ? Translation : State == BlockState.Rejected ? null : Held;
    /// <summary>Legenda rapida: e alguem falando, ainda que sem ponto final. Ver SpokenLine.</summary>
    public bool Spoken { get; set; }
    public bool Uncertain { get; set; }
    /// <summary>Letra solta (casa de grade, tecla): mostra a leitura, nao vai ao tradutor.</summary>
    public bool ReadingOnly { get; set; }

    /// <summary>Ultima vez que ganhou letras (0 = nao esta sendo digitado). Ver TypingGate.</summary>
    public long GrewAt { get; set; }
    public long GrowingSince { get; set; }

    /// <summary>Miniatura dos pixels, para perceber quando o original muda.</summary>
    public byte[] Thumbprint { get; set; } = Array.Empty<byte>();
    /// <summary>Cores amostradas ao redor do texto (0xRRGGBB).</summary>
    public int Background { get; set; } = 0x101214;
    public int Foreground { get; set; } = 0xFFFFFF;
    /// <summary>Contorno das letras, peso delas e o fundo liso em volta. Ver TextLook.</summary>
    public int Outline { get; set; } = -1;
    public int Weight { get; set; } = 600;
    /// <summary>A letra dos quadrinhos, se a pagina e um (TextLook.Comic, TextLook.Shout); ou a de livro, o peso mais TextLook.Serif; 0 = a comum.</summary>
    public int Face { get; set; }
    /// <summary>O tamanho da letra e a largura das hastes, medidos na tinta; 0 = nao se sabe.</summary>
    public float Letter { get; set; }
    public float Stem { get; set; }
    /// <summary>Os tracos deitados das letras em partes das hastes (TextLook.Contrast); 0 = nao se sabe.</summary>
    public float Contrast { get; set; }
    public RectI Room { get; set; }
    /// <summary>O balao em que o texto esta; null = nenhum, ou escrita em pe.</summary>
    public Layout.Balloon? Balloon { get; set; }
    public int Inset { get; set; }
    /// <summary>O fundo sem as letras, para a ultima caixa em que a traducao foi escrita.</summary>
    public (RectI Box, bool Paper, Layout.Backdrop Colors)? Behind { get; set; }

    public TextBlock Clone() => (TextBlock)MemberwiseClone();

    /// <summary>A pagina rolou, e o trecho foi junto, "down" pontos para baixo.</summary>
    public void Move(int down, List<OcrLine> lines)
    {
        Bounds = Bounds.Offset(0, down);
        Room = Room.Offset(0, down);
        Lines = lines;
        Balloon = lines.Select(l => l.Balloon).FirstOrDefault(b => b != null);
        if (Behind is { } known) Behind = (known.Box.Offset(0, down), known.Paper, known.Colors);
    }
}

/// <summary>Junta linhas da mesma frase ou paragrafo sem fundir itens independentes.</summary>
public static partial class TextGrouper
{
    /// <summary>"12", "1.2K": uma contagem, e nao o fim de uma frase.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^\d[\d.,]*\s?(?:[KkMm]|mil|mi)?$")]
    private static partial System.Text.RegularExpressions.Regex Tally();

    public static bool IsCjk(char c) =>
        c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '鿿' or >= '豈' and <= '﫿' or >= '＀' and <= '￯' or >= '　' and <= '〿';

    /// <summary>
    /// Olha na imagem o que as linhas sozinhas nao dizem: em que balao cada uma esta e o tamanho da letra dela. O balao e visto de novo
    /// a cada leitura; a letra, uma vez por linha.
    /// </summary>
    public static void Look(PixelBuffer frame, IReadOnlyList<OcrLine> lines)
    {
        var found = Layout.Balloon.Find(frame, lines.Select(l => l.Bounds).ToList());
        for (int i = 0; i < lines.Count; i++) lines[i].Balloon = lines[i].Vertical || lines[i].GridCell ? null : found[i];
        Measure(frame, lines);
    }

    /// <summary>O tamanho da letra das linhas que ainda nao foram medidas.</summary>
    public static void Measure(PixelBuffer frame, IReadOnlyList<OcrLine> lines)
    {
        foreach (var line in lines)
        {
            if (line.Letter > 0 || line.Vertical || line.GridCell || line.Text.Length < 2 || line.Text.Any(IsCjk)) continue;
            var (seen, at) = line.Leans ? (frame.Straighten([line.Box], out var rows), rows[0]) : (frame, line.Bounds);
            line.Letter = Layout.TextLook.Of(seen, at, [], at.H, texts: [line.Text]).Letter;
        }
    }

    /// <param name="apart">Duas linhas em linguas diferentes, que nao sao do mesmo texto por mais perto que estejam.</param>
    public static List<TextBlock> Group(IReadOnlyList<OcrLine> lines, SpeakerLabels? labels = null, Func<OcrLine, OcrLine, bool>? apart = null)
    {
        lines = WithoutReadings(lines, labels);
        // Casas de grade de letras: cada uma e um trecho proprio, nunca unido aos vizinhos.
        var cells = lines.Where(l => l.GridCell && l.Text.Length > 0).ToList();
        lines = lines.Where(l => !l.GridCell).ToList();
        var horizontal = MergeFragments(lines.Where(l => !l.Vertical && l.Text.Length > 0).ToList());
        var blocks = new List<List<OcrLine>>();
        foreach (var line in horizontal.OrderBy(l => l.Bounds.Y).ThenBy(l => l.Bounds.X))
        {
            var target = blocks.LastOrDefault(b => Continues(b, line, labels) && !(b[^1].Balloon == null && apart?.Invoke(b[^1], line) == true));
            if (target != null) target.Add(line);
            else blocks.Add(new List<OcrLine> { line });
        }

        JoinSentences(blocks, labels, apart);
        var result = blocks.Select(b => Build(b, false)).ToList();
        result.AddRange(GroupColumns(lines.Where(l => l.Vertical && l.Text.Length > 0).ToList()));
        foreach (var cell in cells)
        {
            var block = Build(new List<OcrLine> { cell }, false);
            block.ReadingOnly = true;
            result.Add(block);
        }
        // Uma unica letra kana solta (botao, tecla) tambem nao tem traducao: so leitura.
        foreach (var block in result)
            if (block.Text.Trim() is { Length: 1 } single && Kana.IsKana(single[0])) block.ReadingOnly = true;
        return result.OrderBy(b => b.Bounds.Y).ThenBy(b => b.Bounds.X).ToList();
    }

    /// <summary>
    /// Tira a leitura em cima do kanji (furigana): linha pequena so de kana, encostada em cima de uma
    /// linha mais alta com kanji e dentro da largura dela. Uma fala curta em kana acima de outra
    /// maior nao cumpre as tres medidas ao mesmo tempo e fica.
    ///
    /// No comeco da linha a mesma posicao serve ao nome de quem fala (ユイ em letra pequena): ali so sai
    /// a leitura em hiragana e com metade da altura, como as leituras sao feitas. Na duvida a linha fica:
    /// uma legenda a mais incomoda menos que um nome que some.
    /// </summary>
    private static IReadOnlyList<OcrLine> WithoutReadings(IReadOnlyList<OcrLine> lines, SpeakerLabels? labels)
    {
        bool CouldBeName(OcrLine small, RectI main) => Math.Abs(small.Bounds.X - main.X) <= main.H / 2 &&
            (small.Bounds.H > main.H * 0.52 || small.Text.Any(Kana.IsKatakana));

        bool IsReading(OcrLine small)
        {
            if (small.Vertical || small.GridCell || small.Text.Length == 0 || !small.Text.All(c => Kana.IsKanaOrMark(c) || c == ' ')) return false;
            if (labels != null && labels.IsKnown(small.Text)) return false;
            var s = small.Bounds;
            return lines.Any(main => main != small && !main.Vertical && !main.GridCell && s.H <= main.Bounds.H * 0.6 &&
                main.Bounds.Y - s.Bottom <= main.Bounds.H * 0.4 && main.Bounds.Y - s.Bottom >= -main.Bounds.H * 0.35 &&
                Math.Min(s.Right, main.Bounds.Right) - Math.Max(s.X, main.Bounds.X) >= s.W * 0.7 && !CouldBeName(small, main.Bounds) &&
                main.Text.Any(c => c is >= '一' and <= '鿿' or '々'));
        }
        return lines.Any(IsReading) ? lines.Where(l => !IsReading(l)).ToList() : lines;
    }

    /// <summary>Pedacos da mesma linha separados por um vao pequeno.</summary>
    private static List<OcrLine> MergeFragments(List<OcrLine> lines)
    {
        var sorted = lines.OrderBy(l => l.Bounds.X).ToList();
        var merged = new List<OcrLine>();
        foreach (var line in sorted)
        {
            int index = merged.FindIndex(m =>
            {
                var a = m.Bounds; var b = line.Bounds;
                int h = Math.Min(a.H, b.H);
                int gap = b.X - a.Right;
                return m.Balloon == line.Balloon && gap < h * 0.45 && gap > -h
                    && Math.Abs(a.CenterY - b.CenterY) < h * 0.35
                    && Math.Max(a.H, b.H) < h * 1.35;
            });
            if (index < 0) { merged.Add(line); continue; }
            var left = merged[index];
            var union = left.Bounds.Union(line.Bounds);
            merged[index] = new OcrLine
            {
                Bounds = union,
                Box = RotatedBox.FromRect(union),
                Text = Join(left.Text, line.Text),
                Confidence = Math.Min(left.Confidence, line.Confidence),
                DetectionScore = Math.Min(left.DetectionScore, line.DetectionScore),
                Script = left.Script,
                Balloon = left.Balloon,
                Letter = left.Text.Length >= line.Text.Length ? left.Letter : line.Letter,
            };
        }
        return merged;
    }

    /// <summary>A unica lista de "termina a frase": a espera de digitacao (TypingGate) parte dela.</summary>
    public static bool EndsSentence(string s)
    {
        s = s.TrimEnd('"', '\'', ')', ']', '」', '』', '）', ' ');
        return s.Length > 0 && ".!?:;。！？：；".Contains(s[^1]);
    }

    private static readonly HashSet<string> Leaning = new(("the a an to of and or with from my your their our its into than because de del la el los las le les des du un une et und der den dem di il che do da dos das um uma que").Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>A linha para numa palavra que pede outra ("asked her to"): a frase segue na de baixo, por mais que ela comece em maiuscula.</summary>
    internal static bool LeansOn(string text) => text.LastIndexOf(' ') is >= 0 and var at && Leaning.Contains(text[(at + 1)..]);

    /// <summary>
    /// Une linhas curtas empilhadas que formam uma unica frase (falas de dialogo,
    /// balao). Traduzir "明日は" e "雨が降るから" separados da "Amanha" e "Porque
    /// esta chovendo"; juntos, sai a frase certa. So une quando o trecho de cima nao
    /// termina a frase e o de baixo termina (ou continua em minuscula) - itens de
    /// menu, sem pontuacao, continuam separados, e o rotulo de quem fala tambem.
    /// </summary>
    private static void JoinSentences(List<List<OcrLine>> blocks, SpeakerLabels? labels, Func<OcrLine, OcrLine, bool>? apart)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            blocks.Sort((a, b) => a[0].Bounds.Y.CompareTo(b[0].Bounds.Y));
            for (int i = 0; i < blocks.Count && !changed; i++)
            {
                for (int j = 0; j < blocks.Count && !changed; j++)
                {
                    if (i == j || !Stacked(blocks[i], blocks[j])) continue;
                    var upper = string.Concat(blocks[i].Select(l => l.Text)).TrimEnd();
                    var lower = string.Concat(blocks[j].Select(l => l.Text)).TrimStart();
                    if (upper.Length == 0 || lower.Length == 0 || EndsSentence(upper) || TextFilters.IsByline(upper) || TextFilters.IsByline(lower)) continue;
                    bool lowerEnds = EndsSentence(lower);
                    bool lowercaseContinues = char.IsLower(lower[0]) && (char.IsLetter(upper[^1]) || upper[^1] == ',');
                    if (!lowerEnds && !lowercaseContinues) continue;
                    if (blocks[i].Count == 1 && SpeakerLabels.Separates(upper, lower, labels)) continue;
                    if (apart?.Invoke(blocks[i][^1], blocks[j][0]) == true) continue;
                    blocks[i].AddRange(blocks[j]);
                    blocks.RemoveAt(j);
                    changed = true;
                }
            }
        }
    }

    /// <summary>O bloco b esta logo abaixo de a, com a mesma altura de letra e alinhado.</summary>
    private static bool Stacked(List<OcrLine> a, List<OcrLine> b)
    {
        var last = a[^1].Bounds;
        var first = b[0].Bounds;
        int h = Math.Min(a[^1].Tall, b[0].Tall);
        if (Math.Max(a[^1].Tall, b[0].Tall) > h * 1.3 || Parted(a[^1], b[0]) || Ratio(a[^1], b[0]) > (Math.Abs(last.X - first.X) <= h * 0.3 && !LeansOn(a[^1].Text) ? 1.18f : 1.3f)) return false;
        int gap = first.Y - last.Bottom;
        if (gap > h * 0.7 || gap < -h * 0.3) return false;
        bool left = Math.Abs(last.X - first.X) <= h * 1.2;
        bool center = Math.Abs(last.CenterX - first.CenterX) <= h * 1.2;
        return left || center;
    }

    /// <summary>Quanto a letra de uma linha e maior que a da outra; 1 se nao se mediu.</summary>
    private static float Ratio(OcrLine a, OcrLine b) => a.Letter > 0 && b.Letter > 0 ? Math.Max(a.Letter, b.Letter) / Math.Min(a.Letter, b.Letter) : 1;

    /// <summary>Cada uma num balao: sao duas falas, por mais perto que estejam.</summary>
    private static bool Parted(OcrLine a, OcrLine b) => a.Balloon != null && b.Balloon != null && a.Balloon != b.Balloon;

    private static bool Continues(List<OcrLine> block, OcrLine line, SpeakerLabels? labels)
    {
        var above = block[^1];
        var last = above.Bounds;
        var b = line.Bounds;
        if (Parted(above, line) || TextFilters.IsByline(above.Text) || TextFilters.IsByline(line.Text)) return false;
        if (above.Leans && line.Leans) return Follows(above, line);
        // O numero de curtidas embaixo de uma postagem, ao lado do desenho dele.
        if (Tally().IsMatch(line.Text) && Math.Abs(last.X - b.X) > b.H * 0.3 && Math.Abs(last.CenterX - b.CenterX) > b.H) return false;
        // Uma linha curta torta em 2 graus ja tem a caixa reta bem mais alta que a letra.
        int h = Math.Min(above.Tall, line.Tall), tall = Math.Max(above.Tall, line.Tall), gap = b.Y - last.Bottom;
        float sizes = Ratio(above, line);
        bool starts = Math.Abs(last.X - b.X) <= h * 0.3, capital = line.Text.FirstOrDefault(c => !char.IsWhiteSpace(c)) is var first && char.IsUpper(first) && !LeansOn(above.Text);
        // No mesmo balao, uma linha no meio da outra: e uma fala so, com quantas frases tiver.
        if (above.Balloon != null && above.Balloon == line.Balloon && tall <= h * 1.8 && sizes <= 1.6 && gap <= h && gap >= -h * 0.5 &&
            Math.Abs(last.CenterX - b.CenterX) <= h * 0.9 && !(starts && capital && sizes > 1.12 && line.Balloon!.Fill > .9f) &&
            (line.Balloon!.Round || !block[^1].Text.Any(IsCjk)) && !(block.Count == 1 && SpeakerLabels.Separates(above.Text, line.Text, labels))) return true;
        if (tall > h * 1.3) return false;
        if (gap > h * 0.65 || gap < -h * 0.5) return false;
        // O titulo e o texto embaixo dele: a letra muda, e a frase comeca.
        if (capital && starts && sizes > 1.18) return false;
        // Itens de menu e botoes empilhados sao curtos: nao se juntam.
        int widest = block.Max(l => l.Bounds.W);
        // Em japones/chines cada letra ocupa ~1 altura: um item de menu de 7 letras
        // ja tem 7 alturas. Paragrafo de verdade tem linhas bem mais largas.
        bool cjk = block[^1].Text.Any(IsCjk) || line.Text.Any(IsCjk);
        if (widest < h * (cjk ? 12 : 7)) return false;
        // Frase encerrada no fim da linha: separar nunca muda o sentido, e evita
        // fundir avisos independentes numa legenda enorme. So no meio de um paragrafo, com linhas
        // cheias e no mesmo passo, a frase seguinte continua nele.
        if (EndsSentence(above.Text) && !(block.Count > 1 && starts && sizes <= 1.12 && !cjk && last.W >= widest * 0.85 && !EndsSentence(block[^2].Text)
            && line.Text.TrimStart('"', '“', '\'', '‘') is { Length: > 0 } next && char.IsLetter(next[0])
            && Math.Abs(b.CenterY - last.CenterY - (last.CenterY - block[^2].Bounds.CenterY)) <= h * 0.2 && line.Text.IndexOf(':') is not (> 0 and < 22))) return false;
        // Linha curta seguida de maiuscula: quebra intencional, nao continuacao.
        if (line.Text.Length > 0 && char.IsUpper(line.Text[0]) && last.W < widest * 0.9 && !LeansOn(above.Text)) return false;
        if (last.W < widest * 0.6) return false;
        bool left = Math.Abs(last.X - b.X) <= h * 1.2;
        bool center = Math.Abs(last.CenterX - b.CenterX) <= h * 1.2;
        return left || center;
    }

    /// <summary>
    /// Duas linhas inclinadas igual, uma embaixo da outra na direcao delas. As caixas retas em volta se cruzam, entao a conta e feita
    /// com a pagina virada. Escrita assim e um grito ou um letreiro, nunca um menu: nao importa a largura nem a pontuacao.
    /// </summary>
    private static bool Follows(OcrLine above, OcrLine line)
    {
        var (a, b) = (above.Box, line.Box);
        if (Math.Abs(a.Angle - b.Angle) > 0.07f || Math.Max(a.Height, b.Height) > Math.Min(a.Height, b.Height) * 1.45f) return false;
        float angle = (a.Angle + b.Angle) / 2, x = b.Cx - a.Cx, y = b.Cy - a.Cy;
        float along = x * MathF.Cos(angle) + y * MathF.Sin(angle), across = y * MathF.Cos(angle) - x * MathF.Sin(angle);
        float h = (a.Height + b.Height) / 2;
        return across > h * 0.5f && across < h * 1.8f && Math.Abs(along) < Math.Max(a.Width, b.Width) / 2;
    }

    private static IEnumerable<TextBlock> GroupColumns(List<OcrLine> columns)
    {
        // Escrita vertical se le da direita para a esquerda.
        var groups = new List<List<OcrLine>>();
        foreach (var column in columns.OrderByDescending(c => c.Bounds.CenterX))
        {
            var group = groups.LastOrDefault(g =>
            {
                var last = g[^1].Bounds; var c = column.Bounds;
                int w = Math.Min(last.W, c.W);
                return Math.Max(last.W, c.W) <= w * 1.35
                    && last.X - c.Right <= w * 0.9 && last.X - c.Right > -w * 0.5
                    && Math.Abs(last.Y - c.Y) <= w * 1.6;
            });
            if (group != null) group.Add(column);
            else groups.Add(new List<OcrLine> { column });
        }
        return groups.Select(g => Build(g, true));
    }

    private static TextBlock Build(List<OcrLine> lines, bool vertical)
    {
        var bounds = lines.Aggregate(default(RectI), (a, l) => a.Union(l.Bounds));
        var text = lines.Select(l => l.Text).Aggregate(Join);
        return new TextBlock
        {
            Bounds = bounds,
            Lines = lines.ToList(),
            Text = text,
            Confidence = lines.Sum(l => l.Confidence * Math.Max(1, l.Text.Length)) / lines.Sum(l => Math.Max(1, l.Text.Length)),
            Vertical = vertical,
            LineHeight = (int)lines.Average(l => vertical ? l.Bounds.W : l.Tall),
            Balloon = vertical ? null : lines.Select(l => l.Balloon).FirstOrDefault(b => b != null),
        };
    }

    public static string Join(string a, string b)
    {
        if (a.Length == 0) return b;
        if (b.Length == 0) return a;
        if (IsCjk(a[^1]) || IsCjk(b[0])) return a + b;
        // Palavra hifenizada na quebra de linha.
        if (a.Length > 1 && a[^1] == '-' && char.IsLower(a[^2]) && char.IsLower(b[0])) return a[..^1] + b;
        // Num balao em maiusculas tambem ("I OVER-" "SLEPT"), menos quem gagueja ("W-" "WAIT").
        if (a.Length > 2 && a[^1] == '-' && char.IsUpper(a[^2]) && char.IsLetter(a[^3]) && char.IsUpper(b[0])) return a[..^1] + b;
        return new StringBuilder(a).Append(' ').Append(b).ToString();
    }
}

public static partial class TextFilters
{
    /// <summary>"3:47 A.M."</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^\d{1,2}(?:[:.]\d{2})?\s?[ap]\.?\s?m[.,]?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Clock();

    /// <summary>"manhwalivre.net/ler/cap-12", inteiro ou partido pelo leitor de texto; "r/livros", "@ana".</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?:(?:https?://)?[\p{L}\d-]+(?:\.[\p{L}\d-]+)*\.(?:com|net|org|br|io|app|co|me|tv|gg|xyz|info|dev|site|online|to|cc|pt|uk|us|edu|gov)(?:[/:?#]\s?\S*(?: ?/\S*)*(?: \S{1,3})?)?|[ru]/\s?[\p{L}\d_-]+|[@#][\p{L}\d_.-]+)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Address();

    /// <summary>"Nora Bell @norabell · 2h", "u/ana 3h": quem escreveu a postagem e ha quanto tempo.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?:([\p{L}\d][^@!?]{0,38}?)(?: |(?=@)))?(?:@|[ru]/)[\p{L}\d_.-]{2,30}(?: ?_\w{1,15})?(\s?[·•.|-]?\s?(?:\d{1,3}\s?(?:s|sec|m|min|h|hr|hrs|d|w|wk|mo|y|yr)|now|agora))?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Signed();

    /// <summary>A linha de quem escreveu uma postagem: nomes nao se traduzem, e ela nao faz parte do texto embaixo. "Obrigada @ana" e texto.</summary>
    public static bool IsByline(string text)
    {
        if (!text.Contains('@') && !text.Contains('/')) return false;
        var found = Signed().Match(text.Trim());
        if (!found.Success) return false;
        var name = found.Groups[1].Value;
        return name.Length == 0 || found.Groups[2].Length > 0 || name.Contains(' ') && name.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => !char.IsLower(w[0]));
    }

    /// <summary>Motivo para nao traduzir, ou null. Nada e descartado em silencio.</summary>
    public static string? RejectReason(TextBlock block, float minConfidence)
    {
        var text = block.Text.Trim();
        // Casas de grade ja passaram por votacao e mascara de kana: exigencia menor.
        if (block.ReadingOnly) minConfidence = Math.Min(minConfidence, 0.4f);
        // Letra solta fora de grade com leitura mediana costuma ser um icone (seta, botao).
        if (block.ReadingOnly && !block.Lines.Any(l => l.GridCell) && block.Confidence < 0.92f)
            return "Letra solta pouco confiável (pode ser um ícone)";
        if (block.Confidence < minConfidence) return $"Leitura pouco confiável ({block.Confidence:P0})";
        int letters = 0, cjk = 0, hangulKana = 0;
        foreach (var c in text)
        {
            if (char.IsLetter(c)) letters++;
            if (c is >= '一' and <= '鿿') cjk++;
            if (c is >= '぀' and <= 'ヿ' or >= '가' and <= '힣') hangulKana++;
        }
        if (letters == 0) return "Somente números ou símbolos";
        if (letters == 2 && Clock().IsMatch(text)) return "Número ou medida";
        if (letters == 1 && cjk + hangulKana == 0) return text.Any(char.IsDigit) ? "Número ou medida" : "Uma única letra";
        if (text.Length < 400 && !text.Contains(' ') &&
            (text.StartsWith("http", StringComparison.OrdinalIgnoreCase) || text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ||
             text.Contains("://") || (text.Contains('@') && text.Contains('.'))))
            return "Endereço de site ou e-mail";
        if (text.Length < 400 && (Address().IsMatch(text) || IsByline(text))) return "Endereço de site ou perfil";
        return null;
    }

    /// <summary>Leitura de uma letra solta ou de uma palavra curta em kana.</summary>
    public static string Reading(string text)
    {
        var t = text.Trim();
        return t.Length == 1 ? Kana.ReadSymbol(t[0]) : Kana.Romaji(t);
    }

    /// <summary>Um unico caractere ou leitura mediana: a traducao pode ser ambigua.</summary>
    public static bool IsUncertain(TextBlock block) =>
        !block.ReadingOnly && (block.Confidence < 0.75f || block.Text.Count(char.IsLetter) == 1);

    /// <summary>
    /// Pontos logo antes e logo depois de uma palavra curta. Com uma janela do programa em
    /// algum deles, o que se leu e so o pedaco que sobrou ("する" de "セーブする") e a traducao
    /// sairia errada. Frase comprida fica de fora: vale mais traduzir o que da para ver.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> CutProbes(TextBlock block)
    {
        var b = block.Bounds;
        var (length, size) = block.Vertical ? (b.H, b.W) : (b.W, b.H);
        if (block.Lines.Count != 1 || length > size * 10) return Array.Empty<(int, int)>();
        int gap = Math.Max(4, size / 3);
        return block.Vertical
            ? new[] { (b.CenterX, b.Y - gap), (b.CenterX, b.Bottom + gap) }
            : new[] { (b.X - gap, b.CenterY), (b.Right + gap, b.CenterY) };
    }

    /// <summary>Texto TODO EM MAIUSCULAS, que ForTranslation passa para caixa de frase.</summary>
    public static bool IsCapitals(string text)
    {
        int upper = 0;
        foreach (var c in text)
        {
            if (char.IsUpper(c)) upper++;
            else if (char.IsLower(c)) return false;
        }
        return upper >= 4;
    }

    /// <summary>
    /// Texto TODO EM MAIUSCULAS (comum em jogos) costuma voltar sem traducao:
    /// envia em caixa de frase.
    /// </summary>
    public static string ForTranslation(string text)
    {
        text = CleanForTranslation(text);
        return IsCapitals(text) ? LocalText.Calm(text) : text;
    }

    private const string Openers = "「『（(【［[〈《“‘";
    private const string Closers = "」』）)】］]〉》”’";

    /// <summary>
    /// Limpa o que o OCR deixa e atrapalha o tradutor: letras de largura dupla (ＨＰ,
    /// ｶﾅ), espacos soltos entre letras japonesas e parenteses ou aspas sem par nas
    /// pontas ("『づぶ"). Nao muda o sentido do texto.
    /// </summary>
    public static string CleanForTranslation(string text)
    {
        var t = text.Normalize(System.Text.NormalizationForm.FormKC).Trim();
        // Espaco entre duas letras japonesas/chinesas nao existe na escrita real.
        var sb = new StringBuilder(t.Length);
        for (int i = 0; i < t.Length; i++)
        {
            if (t[i] == ' ' && i > 0 && i + 1 < t.Length && TextGrouper.IsCjk(t[i - 1]) && TextGrouper.IsCjk(t[i + 1])) continue;
            sb.Append(t[i]);
        }
        t = sb.ToString();
        // Abre sem fechar no inicio, ou fecha sem abrir no fim. As aspas dos livros ficam: a fala que segue no outro paragrafo
        // abre de novo sem ter fechado, e o OCR le uma de um jeito e a outra de outro (“...").
        bool Loose(char c) => c is not ('“' or '”' or '‘' or '’') || t.Any(TextGrouper.IsCjk);
        bool changed = true;
        while (changed && t.Length > 1)
        {
            changed = false;
            int open = Openers.IndexOf(t[0]);
            if (open >= 0 && t.IndexOf(Closers[open]) < 0 && Loose(t[0])) { t = t[1..].TrimStart(); changed = true; continue; }
            int close = Closers.IndexOf(t[^1]);
            if (close >= 0 && t.IndexOf(Openers[close]) < 0 && Loose(t[^1])) { t = t[..^1].TrimEnd(); changed = true; }
        }
        return t.Length == 0 ? text : t;
    }

    /// <summary>Palpite local pelo sistema de escrita; null quando nao da para saber.</summary>
    public static string? GuessLanguage(string text)
    {
        int kana = 0, hangul = 0, han = 0, cyrillic = 0, arabic = 0, latin = 0, thai = 0, greek = 0;
        foreach (var c in text)
        {
            if (c is >= '぀' and <= 'ヿ') kana++;
            else if (c is >= '가' and <= '힣') hangul++;
            else if (c is >= '一' and <= '鿿') han++;
            else if (c is >= 'Ѐ' and <= 'ӿ') cyrillic++;
            else if (c is >= '؀' and <= 'ۿ') arabic++;
            else if (c is >= '฀' and <= '๿') thai++;
            else if (c is >= 'Ͱ' and <= 'Ͽ') greek++;
            else if (char.IsLetter(c)) latin++;
        }
        if (kana > 0) return "ja";
        if (hangul > 0) return "ko";
        if (han > latin && han > 0) return "zh";
        if (cyrillic > latin) return "ru";
        if (arabic > latin) return "ar";
        if (thai > latin) return "th";
        if (greek > latin) return "el";
        return null;
    }
}
