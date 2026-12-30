using System.Globalization;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Layout;

/// <summary>Onde a traducao aparece. No lugar do original e o padrao: e a leitura mais confortavel.</summary>
public enum DisplayMode { Replace, Below, Auto }

public interface ITextMeasurer
{
    /// <summary>
    /// Tamanho do texto quebrado em no maximo maxWidth pixels. Uma palavra maior que isso aparece
    /// na largura, inteira, a nao ser que breakWords deixe parti-la.
    /// </summary>
    (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool breakWords = false, int weight = 600);
}

/// <summary>De que lado as linhas do texto se alinham. Comeco = o lado em que a leitura comeca.</summary>
public enum TextAlign { Start, Center, End }

public sealed record LayoutOptions
{
    public DisplayMode Mode { get; init; } = DisplayMode.Replace;
    public float FontScale { get; init; } = 1f;
    /// <summary>0 = automatico (segue a altura do original).</summary>
    public float FixedFontPx { get; init; }
    public double DpiScale { get; init; } = 1;
    public float MinFontPx { get; init; } = 10;
    public float MaxFontPx { get; init; } = 96;
    public bool ShowOriginal { get; init; }
    /// <summary>A traducao no lugar do original copia o peso das letras dele.</summary>
    public bool MatchLook { get; init; } = true;
}

/// <summary>Onde e como desenhar uma traducao.</summary>
/// <param name="OriginalAt">Onde comeca, no texto, o original mostrado junto da traducao (0 = nao tem).</param>
public sealed record Caption(long BlockId, RectI Box, string Text, float FontPx, bool Replaces, RectI Source,
    int Background, int Foreground, bool Uncertain, bool Badge = false, int OriginalAt = 0)
{
    /// <summary>Espaco de cada lado, entre a borda da caixa e o texto.</summary>
    public int Pad { get; init; } = LayoutEngine.PadX;
    public TextAlign Align { get; init; }
    /// <summary>Quanto andar para o lado (alem de Pad) para comecar onde o original comeca.</summary>
    public int Shift { get; init; }
    /// <summary>400, 600 ou 700; ou a letra dos quadrinhos, TextLook.Comic e TextLook.Shout.</summary>
    public int Weight { get; init; } = 600;
    /// <summary>Altura de cada linha, quando segue o passo das linhas do original (0 = a da propria letra).</summary>
    public int Leading { get; init; }
    /// <summary>Onde comeca a primeira linha, para ficar na altura da primeira do original (null = o texto no meio da caixa).</summary>
    public int? Top { get; init; }
    /// <summary>Cor do contorno das letras (-1 = nao tem).</summary>
    public int Outline { get; init; } = -1;
    /// <summary>Quanto engrossar as letras, em partes do tamanho delas. Ver TextLook.Thicker.</summary>
    public float Thicker { get; init; }
    /// <summary>O que ha atras da caixa sem as letras do original (null = so a cor de fundo).</summary>
    public Backdrop? Behind { get; init; }
    /// <summary>Dentro de um balao, o papel que ela cobre (null = a caixa toda). As linhas do texto ja vem quebradas.</summary>
    public PaperShape? Paper { get; init; }
}

public sealed record LayoutResult(List<Caption> Captions, Dictionary<long, string> NotShown);

/// <summary>
/// Posiciona cada traducao junto do seu original, sem sobrepor legendas e sem
/// limite de quantidade. O que nao couber com leitura e relatado, nunca some calado.
/// </summary>
public static class LayoutEngine
{
    internal const int PadX = 4;
    private const int PadY = 1;
    /// <summary>Folga nas legendas que ficam fora do original: elas tem um fundo proprio, de cantos redondos.</summary>
    private const int PlateX = 8, PlateY = 3;
    private const float MinReadingPx = 12;
    private const string NoRoom = "Sem espaço para uma legenda legível";
    /// <summary>Preso a ultima palavra: nunca cai sozinho na linha de baixo.</summary>
    private const string DoubtMark = "\u00A0(?)";

    /// <summary>Altura de uma linha nesta letra. O desenho usa a mesma.</summary>
    public static int LineOf(double fontPx) => (int)Math.Ceiling(fontPx * 1.22);

    public static LayoutResult Arrange(RectI screen, IReadOnlyList<TextBlock> blocks, ITextMeasurer measurer, LayoutOptions options)
    {
        var even = new Dictionary<long, float>();
        Agree(blocks);
        TextLook.Draw(blocks);
        TextLook.Book(blocks);
        var result = Place(screen, blocks, measurer, options, new HashSet<long>(), even);
        // Em telas densas, repete dando prioridade a quem ficou sem lugar.
        var first = new HashSet<long>();
        for (int attempt = 0; attempt < 2 && result.NotShown.Count > 0; attempt++)
        {
            first.UnionWith(result.NotShown.Keys);
            var retry = Place(screen, blocks, measurer, options, first, even);
            if (retry.NotShown.Count >= result.NotShown.Count) break;
            result = retry;
        }
        // Paragrafos e itens que tinham letras do mesmo tamanho continuam assim: um texto que muda de letra a cada
        // paragrafo cansa mais do que um com a letra um pouco menor.
        if (Even(blocks, result, even, options))
        {
            var level = Place(screen, blocks, measurer, options, first, even);
            if (level.NotShown.Count <= result.NotShown.Count) result = level;
        }
        return result;
    }

    /// <summary>
    /// A maior letra de cada trecho, para os de letra parecida no original sairem iguais: a do que ficou menor, sem
    /// encolher os outros mais que um decimo por causa de um vizinho apertado.
    /// </summary>
    private static bool Even(IReadOnlyList<TextBlock> blocks, LayoutResult result, Dictionary<long, float> limits, LayoutOptions options)
    {
        var byId = blocks.ToDictionary(b => b.Id);
        var heights = blocks.ToDictionary(b => b.Id, b => b.ReadingOnly ? 0 : LetterOf(b, options));
        // Titulo em negrito e texto corrido sao letras diferentes, ainda que do mesmo tamanho.
        var captions = result.Captions.Where(c => c.Replaces && heights.GetValueOrDefault(c.BlockId) > 0).OrderBy(c => c.Weight >= 500).ThenBy(c => heights[c.BlockId]).ToList();
        for (int from = 0, to; from < captions.Count; from = to)
        {
            to = from + 1;
            while (to < captions.Count && captions[to].Weight >= 500 == captions[from].Weight >= 500 && heights[captions[to].BlockId] <= heights[captions[from].BlockId] * 1.15 + 1) to++;
            if (to - from < 2) continue;
            var same = captions.GetRange(from, to - from);
            float largest = same.Max(c => c.FontPx);
            // Num texto corrido, uma linha solta, medida um pouco maior, nao diz quanto as outras podem encolher: vale a letra de quase
            // todo ele. Nos baloes cada fala tem o seu espaco, e fica do tamanho que cabe.
            if (same.All(c => c.Weight < 500 && byId[c.BlockId].Balloon == null))
            {
                int written = same.Sum(c => c.Text.Length), counted = 0;
                largest = Math.Min(largest, same.Select(c => (Letter: BaseFont(byId[c.BlockId], options), c.Text.Length)).OrderBy(c => c.Letter).First(c => (counted += c.Length) * 2 >= written).Letter);
            }
            float limit = same.Select(c => c.FontPx).Where(s => s >= largest * 0.9f).Min();
            for (int i = from; i < to; i++)
                if (captions[i].FontPx > limit * 1.005f) limits[captions[i].BlockId] = limit;
        }
        return limits.Count > 0;
    }

    /// <summary>
    /// O peso das letras de um trecho curto se mede mal, e numa pagina quase tudo tem a mesma letra: quem se parece com o texto
    /// corrido em volta fica com o peso dele, em vez de um paragrafo sair em negrito e o seguinte nao.
    /// </summary>
    private static void Agree(IReadOnlyList<TextBlock> blocks)
    {
        var prose = blocks.Where(b => b.Stem > 0 && b.Letter > 0 && b.Bounds.W * Math.Max(1, b.Lines.Count) > b.LineHeight * TextLook.Prose).ToList();
        if (prose.Count == 0) return;
        // A letra e a haste do texto comum da pagina: a maior parte das linhas.
        float letter = Usual(b => b.Letter), stem = Usual(b => b.Stem);
        var common = prose.Where(p => Math.Abs(p.Stem - stem) < stem * 0.1f).ToList();
        foreach (var block in blocks)
        {
            if (block.Stem <= 0 || block.Letter <= 0) continue;
            // Um aviso em seminegrito no meio do texto, como "[Missao secreta]" num romance: a haste muda pouco, mas a cor tambem muda.
            if (block.Outline < 0 && block.Letter > letter * 0.85f && block.Stem > stem * 1.15f && common.TrueForAll(p => Apart(p.Foreground, block.Foreground) >= 36))
            {
                block.Weight = Math.Max(600, TextLook.Heft(block.Stem, prose: false));
                continue;
            }
            // Um titulo de varias linhas, ou um destaque, nao e texto corrido, por mais comprido que seja.
            if (block.Outline < 0 && (block.Letter > letter * 1.25f || block.Letter > letter * 0.95f && block.Stem > stem * 1.3f))
            {
                block.Weight = TextLook.Heft(block.Stem, prose: false);
                continue;
            }
            var stems = prose.Where(p => Math.Max(p.Letter, block.Letter) < Math.Min(p.Letter, block.Letter) * 1.2f && Math.Abs(p.Stem - block.Stem) < 0.026f && Near(p.Foreground, block.Foreground))
                .Select(p => p.Stem).Order().ToList();
            if (stems.Count > 0) block.Weight = TextLook.Heft(stems[stems.Count / 2], prose: true);
        }

        float Usual(Func<TextBlock, float> of)
        {
            var all = prose.SelectMany(b => Enumerable.Repeat(of(b), Math.Max(1, b.Lines.Count))).Order().ToList();
            return all[all.Count / 2];
        }
        static int Apart(int a, int b) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255));
        static bool Near(int a, int b) => Apart(a, b) < 120;
    }

    private static LayoutResult Place(RectI screen, IReadOnlyList<TextBlock> blocks, ITextMeasurer measurer, LayoutOptions options,
        HashSet<long> priority, Dictionary<long, float> limits)
    {
        var captions = new List<Caption>();
        var notShown = new Dictionary<long, string>();
        // Leitura rejeitada por baixa confianca e ruido (foto, textura): pode ficar
        // sob uma legenda. Numeros e textos legiveis continuam protegidos.
        var sources = blocks.Where(b => !IsNoise(b)).Select(b => (b.Id, b.Bounds)).ToList();
        var placed = new List<RectI>();
        var letters = new Lettering(measurer);

        // Marcado como traduzido mas sem texto: aparece no diagnostico, nunca some calado.
        foreach (var empty in blocks.Where(b => b.State == BlockState.Translated && string.IsNullOrWhiteSpace(b.Translation)))
            notShown[empty.Id] = "Tradução vazia";

        // Selos de leitura primeiro: sao pequenos e ficam dentro da propria casa.
        var translated = blocks.Where(b => !string.IsNullOrWhiteSpace(b.Caption))
            .OrderByDescending(b => b.ReadingOnly)
            .ThenByDescending(b => priority.Contains(b.Id)).ThenBy(b => b.Bounds.Y).ThenBy(b => b.Bounds.X).ToList();

        foreach (var block in translated)
        {
            if (!block.Bounds.Intersects(screen)) { notShown[block.Id] = "Fora da área visível"; continue; }
            Caption? caption;
            if (block.ReadingOnly)
            {
                caption = Badge(block, screen, placed, measurer, options);
                if (caption == null) notShown[block.Id] = NoRoom;
                else { captions.Add(caption); placed.Add(caption.Box); }
                continue;
            }

            // A leitura entre parenteses e a marca de duvida ajudam, mas nao espremem a traducao: sem lugar para
            // elas na altura do original (a leitura em letra legivel, a marca na de sempre), so a traducao e
            // colocada. A duvida continua marcada no canto da legenda.
            var translation = block.Caption!;
            // O tradutor recebe "GAME OVER" em caixa de frase; no lugar do original, a resposta volta para as maiusculas dele.
            if (options.Mode != DisplayMode.Below && LocalText.Capitals(block.Text) >= 2) translation = translation.ToUpper(CultureInfo.InvariantCulture);
            caption = null;
            float limit = limits.GetValueOrDefault(block.Id, float.MaxValue), usual = Math.Min(BaseFont(block, options), limit);
            var align = AlignOf(block, blocks, screen);
            if (options.MatchLook && options.Mode != DisplayMode.Below && !options.ShowOriginal && Lettering.Applies(block, Rows(block), align))
            {
                float own = (options.FixedFontPx > 0 ? options.FixedFontPx * (float)options.DpiScale : LetterOf(block, options)) * options.FontScale * TextLook.Growth(block.Face);
                caption = letters.Write(block, translation, blocks, screen, own, options.MinFontPx * (float)options.DpiScale, limit, WeightOf(block, options));
                if (caption != null) { captions.Add(caption); placed.Add(caption.Box); continue; }
            }
            var full = options with { MinFontPx = usual / (float)options.DpiScale };
            if (ReadingAt(block) is > 0 and var at)
            {
                if (block.Uncertain) caption = Find(block, translation, usual, align, full, DoubtMark, extra: true);
                caption ??= Find(block, translation, usual, align, options with { MinFontPx = Math.Max(MinReadingPx, options.MinFontPx) }, "", extra: true);
                translation = translation[..at];
            }
            if (block.Uncertain) caption ??= Find(block, translation, usual, align, full, DoubtMark, extra: true);
            caption ??= Find(block, translation, usual, align, options, "", extra: false);
            if (caption == null) notShown[block.Id] = NoRoom;
            else { captions.Add(caption); placed.Add(caption.Box); }
        }
        return new LayoutResult(captions, notShown);

        Caption? Find(TextBlock block, string translation, float usual, TextAlign align, LayoutOptions options, string mark, bool extra)
        {
            bool both = options.ShowOriginal && options.Mode != DisplayMode.Below;
            var text = (both ? translation + "\n" + block.Text : translation) + mark;

            float font = Math.Max(options.MinFontPx * (float)options.DpiScale, usual);
            Caption? caption = null;
            if (options.Mode == DisplayMode.Below)
            {
                caption = Below(block, text, font, screen, sources, placed, measurer, options, strict: false);
                if (!extra) caption ??= Replace(block, text, font, align, screen, placed, sources, measurer, options, extra, limits.ContainsKey(block.Id));
            }
            else
            {
                // Automatico: abaixo so quando cabe bem sem cobrir nada; senao no lugar.
                if (options.Mode == DisplayMode.Auto && !block.Vertical)
                    caption = Below(block, text, font, screen, sources, placed, measurer, options, strict: true);
                caption ??= Replace(block, text, font, align, screen, placed, sources, measurer, options, extra, limits.ContainsKey(block.Id));
                if (!extra) caption ??= Below(block, text, font, screen, sources, placed, measurer, options, strict: false);
            }
            return both && caption != null ? caption with { OriginalAt = translation.Length + 1 } : caption;
        }
    }

    /// <summary>Onde comeca, na traducao, a leitura entre parenteses de uma palavra em kana (0 = nao tem).</summary>
    private static int ReadingAt(TextBlock block)
    {
        if (!Kana.IsShortKanaWord(block.Text)) return 0;
        var reading = $" ({Kana.Romaji(block.Text.Trim())})";
        return block.Caption!.EndsWith(reading, StringComparison.Ordinal) ? block.Caption.Length - reading.Length : 0;
    }

    /// <summary>
    /// Leitura de uma letra solta: selo pequeno no canto de baixo da casa, deixando a
    /// letra original a vista (como a legenda de uma tecla).
    /// </summary>
    private static Caption? Badge(TextBlock block, RectI screen, List<RectI> placed, ITextMeasurer measurer, LayoutOptions o)
    {
        var src = block.Bounds;
        float min = Math.Max(9f, o.MinFontPx * 0.9f) * (float)o.DpiScale;
        float size = Math.Clamp(Math.Min(src.W, src.H) * 0.3f * o.FontScale, min, 18f * (float)o.DpiScale);
        foreach (float font in new[] { size, size * 0.85f, min })
        {
            var (w, h) = measurer.Measure(block.Translation!, font, 1000);
            w += 6; h += 2;
            foreach (var candidate in new[]
            {
                new RectI(src.Right - w, src.Bottom - h, w, h),
                new RectI(src.CenterX - w / 2, src.Bottom - h, w, h),
                new RectI(src.Right - w, src.Y, w, h),
            })
            {
                var box = Clamp(candidate, screen);
                if (Free(box, placed))
                    return new Caption(block.Id, box, block.Translation!, font, true, src, block.Background, block.Foreground, false, Badge: true);
            }
        }
        return null;
    }

    public const string LowConfidencePrefix = "Leitura pouco";

    private static bool IsNoise(TextBlock b) =>
        b.State == BlockState.Rejected && b.Reason?.StartsWith(LowConfidencePrefix, StringComparison.Ordinal) == true;

    /// <summary>O tamanho da letra do original.</summary>
    private static float LetterOf(TextBlock block, LayoutOptions o) => o.MatchLook ? TextLook.LetterOf(block) : block.LineHeight * 0.68f;

    private static float BaseFont(TextBlock block, LayoutOptions o)
    {
        float size = o.FixedFontPx > 0 ? o.FixedFontPx * (float)o.DpiScale : LetterOf(block, o);
        // Letra com contorno e titulo de capa ou grito de quadrinho: grande de verdade, e nao uma medida errada.
        float min = o.MinFontPx * (float)o.DpiScale, max = o.MaxFontPx * (float)o.DpiScale * (o.MatchLook && block.Outline >= 0 ? 3 : 1);
        return Math.Clamp(size * o.FontScale * (o.MatchLook ? TextLook.Growth(block.Face) : 1), min, Math.Max(min, max));
    }

    private static int WeightOf(TextBlock block, LayoutOptions o) => !o.MatchLook ? 600 : block.Face > 0 ? block.Face : block.Weight;

    /// <summary>As linhas do original como aparecem na tela: pedacos lado a lado contam como uma.</summary>
    private static List<RectI> Rows(TextBlock block)
    {
        var rows = new List<RectI>();
        foreach (var line in block.Lines.Select(l => l.Bounds).OrderBy(b => b.CenterY))
            if (rows.Count > 0 && Math.Abs(rows[^1].CenterY - line.CenterY) < Math.Min(rows[^1].H, line.H) / 2) rows[^1] = rows[^1].Union(line);
            else rows.Add(line);
        if (rows.Count == 0) rows.Add(block.Bounds);
        return rows;
    }

    /// <summary>
    /// Como o original esta alinhado. Varias linhas dizem por si; uma linha so se compara com os textos de cima e de
    /// baixo, com o meio da tela e com o fundo em volta dela (um botao, um balao).
    /// </summary>
    private static TextAlign AlignOf(TextBlock block, IReadOnlyList<TextBlock> all, RectI screen)
    {
        if (block.Vertical || block.Leans) return TextAlign.Center;
        double h = Math.Max(1, block.LineHeight);
        var rows = Rows(block);
        if (rows.Count > 1)
        {
            double Spread(Func<RectI, double> at)
            {
                var places = rows.Select(at).OrderBy(x => x).ToList();
                return places.Average(x => Math.Abs(x - places[places.Count / 2]));
            }
            double left = Spread(r => r.X), middle = Spread(r => r.X + r.W / 2.0), right = Spread(r => r.Right);
            if (middle + 0.1 * h < left && middle <= right) return TextAlign.Center;
            // Num quadrinho so nao vai ao meio o que comeca mesmo na margem, e acaba em lugares diferentes.
            if (block.Face >= TextLook.Comic && (left > 0.15 * h || right < 0.5 * h)) return TextAlign.Center;
            // Linhas da mesma largura nao dizem nada: vale o balao em volta delas, se nao e um paragrafo na margem dos outros.
            if (left < 0.5 * h && middle < 0.5 * h && block.Bounds.W < 14 * h && Framed() && !all.Any(o => o != block && Math.Abs(o.Bounds.X - block.Bounds.X) < 0.35 * h)) return TextAlign.Center;
            return right + 0.25 * h < left ? TextAlign.End : TextAlign.Start;
        }
        var own = block.Bounds;
        bool comic = block.Face >= TextLook.Comic;
        int starts = 0, centers = 0, ends = 0;
        foreach (var other in all)
        {
            var b = other.Bounds;
            if (other == block || other.Vertical || Math.Max(b.Y - own.Bottom, own.Y - b.Bottom) > 3 * h || b.Y < own.Bottom && b.Bottom > own.Y) continue;
            if (other.LineHeight > h * 1.6 || other.LineHeight * 1.6 < h) continue;
            bool centered = Math.Abs(b.CenterX - own.CenterX) < 0.35 * h;
            // Da mesma largura, comeca e acaba junto com o outro: num quadrinho isso e estar no meio, e no resto, na margem.
            if (Math.Abs(b.X - own.X) < 0.35 * h && !(comic && centered)) starts++;
            else if (centered) centers++;
            else if (Math.Abs(b.Right - own.Right) < 0.35 * h) ends++;
        }
        if (starts > 0) return TextAlign.Start;
        if (centers > 0) return TextAlign.Center;
        if (ends > 1) return TextAlign.End;
        if (own.W < screen.W * 0.8 && Math.Abs(own.CenterX - screen.CenterX) < 0.5 * h) return TextAlign.Center;
        return comic || Framed() ? TextAlign.Center : TextAlign.Start;

        // O mesmo tanto de fundo liso dos dois lados, e com fim: o meio de um botao ou de um balao.
        bool Framed()
        {
            var text = block.Bounds;
            int before = text.X - block.Room.X, after = block.Room.Right - text.Right, most = Math.Max(block.LineHeight * 3, text.W / 2) - 1;
            return before > 2 && after > 2 && before < most && after < most && Math.Abs(before - after) <= Math.Max(3, 0.3 * h);
        }
    }

    private static bool Free(RectI box, List<RectI> placed) => !placed.Any(p => p.Intersects(box));

    private static bool CoversOtherText(RectI box, long own, List<(long Id, RectI Bounds)> sources) =>
        sources.Any(s => s.Id != own && s.Bounds.Intersect(box).Area > Math.Min(s.Bounds.Area, box.Area) * 0.08);

    private static Caption? Below(TextBlock block, string text, float font, RectI screen,
        List<(long Id, RectI Bounds)> sources, List<RectI> placed, ITextMeasurer measurer, LayoutOptions o, bool strict)
    {
        var src = block.Bounds;
        float min = o.MinFontPx * (float)o.DpiScale;
        int widest = Math.Max(src.W, (int)(260 * o.DpiScale));
        foreach (float size in Sizes(Math.Min(font, strict ? font : font * 0.95f), strict ? Math.Max(min, font * 0.85f) : min))
        {
            var (w, h) = measurer.Measure(text, size, Math.Min(widest, screen.W) - 2 * PlateX);
            w += 2 * PlateX; h += 2 * PlateY;
            if (w > screen.W) continue; // palavra maior que a area: so com letra menor
            // Alinhado a esquerda, centralizado e, por fim, acima do original.
            var candidates = new List<RectI>
            {
                new(src.X - PlateX, src.Bottom + 2, w, h),
                new(src.CenterX - w / 2, src.Bottom + 2, w, h),
                new(src.Right - w + PlateX, src.Bottom + 2, w, h),
            };
            if (!strict)
            {
                candidates.Add(new RectI(src.X - PlateX, src.Y - h - 2, w, h));
                candidates.Add(new RectI(src.CenterX - w / 2, src.Y - h - 2, w, h));
            }
            foreach (var candidate in candidates)
            {
                var box = Clamp(candidate, screen);
                if (box.Intersects(src)) continue;
                if (!Free(box, placed) || CoversOtherText(box, block.Id, sources)) continue;
                return new Caption(block.Id, box, text, size, false, src, block.Background, block.Foreground, block.Uncertain) { Pad = PlateX };
            }
        }
        return null;
    }

    private static Caption? Replace(TextBlock block, string text, float font, TextAlign align, RectI screen,
        List<RectI> placed, List<(long Id, RectI Bounds)> sources, ITextMeasurer measurer, LayoutOptions o, bool extra, bool level)
    {
        // Letra grande tem borda suave maior: a caixa passa um pouco mais do original, se nao encostar em ninguem.
        // Com placa propria ela passa mais dos lados, para as letras nao encostarem na borda.
        var src = block.Bounds.Inflate(Math.Max(o.MatchLook ? 2 : 6, block.LineHeight * 2 / 25), Math.Max(o.MatchLook ? 1 : 2, block.LineHeight / 20));
        if (sources.Any(s => s.Id != block.Id && s.Bounds.Intersects(src)) || !Free(src, placed)) src = block.Bounds.Inflate(2, 1);
        src = src.Intersect(screen);
        float min = o.MinFontPx * (float)o.DpiScale;
        int weight = WeightOf(block, o);
        var rows = Rows(block);
        // De uma linha do original ate a seguinte.
        float pitch = rows.Count > 1 && !block.Vertical ? (rows[^1].CenterY - rows[0].CenterY) / (rows.Count - 1f) : 0;
        // Ha fundo liso, com fim, dos quatro lados: um botao, um balao, uma placa.
        // Uma etiqueta justa so tem folga dos lados.
        bool framed = block.Room.X < src.X && block.Room.Y <= src.Y && block.Room.Right > src.Right && block.Room.Bottom >= src.Bottom;

        // As letras tem um respiro proprio dos lados; o original comeca na tinta, que o leitor de texto deixa um pouco para dentro.
        bool seen = block.Inset > 0 || o.MatchLook && block.Letter > 0;
        int StartAt(float size) => (int)Math.Round(block.Bounds.X + block.Inset - (seen ? 0.06f * size : 0));
        int Side(float size) => Math.Max(Rim(size), align == TextAlign.Start && seen ? Math.Clamp(StartAt(size) - src.X, PadX, Math.Max(PadX, Math.Min(block.LineHeight / 2, src.W / 8))) : PadX);
        // O contorno passa da letra para fora, e a de grito e inclinada: a ponta de cima sai da largura dela.
        int Rim(float size) => (int)MathF.Ceiling(size * ((block.Outline >= 0 ? 0.09f : 0) + (block.Face == TextLook.Shout ? 0.14f : 0)));

        // 1) Dentro da area do original e 2) crescendo o minimo necessario para o espaco livre ao redor, sempre com
        //    a maior letra que couber. Quem pediu letra maior (ou de tamanho fixo) quer a letra: a caixa cresce
        //    antes de ela encolher, sem encostar nos outros textos, que precisam do lugar deles. No tamanho de
        //    sempre, ou se nem assim ela ganha nada, a legenda so passa do original quando nao ha outro jeito.
        //    Antes de encolher muito, ela usa o fundo liso em volta (o resto do balao, do botao, da pagina).
        float usual = Math.Max(min, font / Math.Max(1, o.FontScale));
        // Antes de a letra encolher demais, a caixa cobre tambem o desenho em volta, se nao houver outro texto nele.
        float little = Math.Max(min, usual * 0.85f);
        float inside = block.Vertical ? Math.Max(min, src.W * 0.55f) : font;
        var caption = o.FontScale > 1 || o.FixedFontPx > 0
            ? Largest(font, min, size => Inside(size) ?? Within(size) ?? Around(size, apart: true)) : null;
        if (caption == null || caption.FontPx < usual * 0.85f)
        {
            // Num paragrafo, a letra um pouco menor incomoda menos que uma linha mais comprida que as dos vizinhos.
            float near = Math.Max(min, usual * (level ? 0.995f : 0.94f));
            Caption? plain = null;
            if (pitch > 0)
            {
                // Num paragrafo, a letra e o passo das linhas continuam os mesmos: uma linha a mais usa o espaco que ha ate o
                // seguinte. So sem esse espaco as linhas se juntam um pouco.
                plain = Largest(usual, near, size => Inside(size) is { } c && Math.Max(c.Leading, LineOf(size)) >= pitch * 0.97f ? c : null) ?? Largest(usual, near, size => Taller(size, same: true));
            }
            else if (framed && !block.Vertical && block.Bounds.H < block.LineHeight * 1.8)
            {
                // Num botao ou numa placa, uma linha so com a letra um pouco menor fica melhor que duas apertadas.
                plain = Largest(usual, Math.Max(min, usual * 0.72f), size => Within(size, one: true));
                if (plain != null && Largest(usual, little, size => Inside(size) ?? Within(size)) is { } more && plain.FontPx < more.FontPx * 0.82f) plain = more;
            }
            plain ??= Largest(usual, near, Inside)
                // Duas ou tres palavras que eram uma linha so continuam numa linha so, por cima do desenho ao lado: uma palavra em cada
                // linha nao parece mais o mesmo texto.
                ?? (rows.Count == 1 && !framed && !block.Vertical && !extra && text.Count(c => c == ' ') is 1 or 2 ? Largest(usual, little, size => Within(size, one: true) ?? Around(size, apart: true, one: true)) : null)
                ?? (pitch > 0 ? Largest(usual, Math.Max(min, usual * 0.92f), size => Taller(size, same: false)) : null)
                ?? (rows.Count > 2 && !level ? Largest(usual, Math.Max(min, usual * 0.88f), Inside) : null)
                ?? Largest(usual, little, size => Inside(size) ?? Within(size))
                // Um botao, um balao, uma placa: passar da borda chama mais atencao que uma letra menor.
                ?? (framed ? Largest(little, Math.Max(min * 0.85f, usual * 0.54f), size => Within(size)) : null)
                // Uma palavra bem mais comprida que o original inteiro, em letra grande, atravessaria a tela: antes disso ela encolhe.
                ?? (extra ? null : Largest(usual, Math.Max(min * 1.3f, usual * 0.7f), size => Inside(size) ?? Within(size) ?? Around(size, apart: true, most: 1.35f)))
                ?? Largest(usual, min, size => Inside(size) ?? Within(size) ?? (extra ? null : Around(size, apart: true)))
                ?? Largest(little, min, size => Around(size, apart: false));
            if (caption == null || plain?.FontPx > caption.FontPx) caption = plain;
        }
        if (caption != null || extra) return caption;

        // O fundo liso em volta, com uma margem ate a borda dele se ele tem uma.
        RectI? RoomFor(float size)
        {
            if (extra || block.Room.IsEmpty) return null;
            int edge = framed ? (int)(size * 0.2f) : 0;
            var room = block.Room.Intersect(screen).Inflate(-edge, -edge).Union(src);
            return room == src ? null : room;
        }

        // Na largura do original, mais alta: com o passo das linhas dele (same) ou com o maior que couber.
        Caption? Taller(float size, bool same)
        {
            if (RoomFor(size) is not { } room) return null;
            var (w, h) = measurer.Measure(text, size, Math.Max(8, src.W - 2 * Side(size)), weight: weight);
            if (w + 2 * Side(size) > src.W + 2) return null;
            int count = (int)Math.Round(h / (double)LineOf(size));
            int least = Math.Max(src.H, h + 2 * PadY), most = Math.Max(least, src.H + (int)Math.Round((count - rows.Count) * pitch));
            foreach (int high in same ? new[] { most } : new[] { (least + most) / 2, least })
            {
                if (high > room.H || align != TextAlign.Center && src.Y + high > room.Bottom) continue;
                var box = Clamp(new RectI(src.X, align == TextAlign.Center ? src.CenterY - high / 2 : src.Y, src.W, high), room);
                // Entre um paragrafo e outro sobra espaco para se ver que sao dois.
                int gap = (int)(size * (high == least ? 0.35f : 0.75f));
                if (box.Contains(src) && Free(box, placed) && !sources.Any(s => s.Id != block.Id && s.Bounds.Inflate(2, gap).Intersects(box))) return Make(box, size);
            }
            return null;
        }

        // one: numa linha so.
        Caption? Within(float size, bool one = false)
        {
            if (RoomFor(size) is not { } room) return null;
            // O que era uma linha so continua numa linha so, se couber; o resto alarga o minimo.
            foreach (var (width, single) in new[] { (room.W, true), (src.W, false), (src.W * 6 / 5, false), (src.W * 3 / 2, false), (room.W, false) })
            {
                if (width > room.W || single && rows.Count > 1 || one && !single) continue;
                var (w, h) = measurer.Measure(text, size, Math.Max(8, width - 2 * Side(size)), weight: weight);
                if (single && h > LineOf(size)) continue;
                int bw = Math.Max(src.W, w + 2 * Side(size)), bh = Math.Max(src.H, h + 2 * PadY);
                if (bw > room.W || bh > room.H) continue;
                // Quem comeca numa margem continua nela, e deixa do outro lado o mesmo tanto livre: antes de sair dela, a letra encolhe um pouco.
                if (align == TextAlign.Start && size > little && src.X + bw > Math.Min(room.Right, screen.Right - Math.Min(src.X - screen.X, (int)size))) continue;
                int x = align switch { TextAlign.Center => src.CenterX - bw / 2, TextAlign.End => src.Right - bw, _ => src.X };
                int y = align == TextAlign.Start && rows.Count > 1 ? src.Y : src.CenterY - bh / 2;
                var box = Clamp(new RectI(x, y, bw, bh), room);
                if (box.Contains(src) && Free(box, placed) && !sources.Any(s => s.Id != block.Id && s.Bounds.Inflate(2, 1).Intersects(box))) return Make(box, size);
            }
            return null;
        }

        Caption? Inside(float size)
        {
            if (size > inside) return null;
            var (w, h) = measurer.Measure(text, size, Math.Max(8, src.W - 2 * Side(size)), weight: weight);
            if (w + 2 * Side(size) > src.W + 2 || h > src.H + 2) return null;
            // Ate 2 px mais alto que o original ainda vale, mas a caixa acompanha: sem isso cortaria a ponta das letras.
            int over = Math.Max(0, h - src.H);
            var box = Clamp(new RectI(src.X, src.Y - over / 2, src.W, src.H + over), screen);
            return box.H >= h && Free(box, placed) && (over == 0 || !CoversOtherText(box, block.Id, sources)) ? Make(box, size) : null;
        }

        // most: ate quantas vezes a largura do original.
        Caption? Around(float size, bool apart, bool one = false, float most = float.MaxValue)
        {
            // O que era uma linha so continua numa linha so, se ela nao fica muito mais comprida.
            foreach (var (width, single) in new[] { (src.W * 8 / 5, true), (src.W, false), ((int)(src.W * 1.35), false), (Math.Max(src.W, (int)(220 * o.DpiScale)), false), (Math.Max(src.W, (int)(340 * o.DpiScale)), false) })
            {
                if (single && (rows.Count > 1 || block.Vertical) || one && !single) continue;
                var (w, h) = measurer.Measure(text, size, Math.Max(8, Math.Min(width, screen.W) - 2 * Side(size)), weight: weight);
                if (single && h > LineOf(size)) continue;
                int bw = Math.Max(src.W, w + 2 * Side(size)), bh = Math.Max(src.H, h + 2 * PadY);
                if (bw > screen.W || bh > screen.H || bw > src.W * most && h > LineOf(size)) continue; // sairia cortada
                if (extra)
                {
                    // Com a leitura ou a marca, a caixa so cresce para a direita.
                    var wider = new RectI(src.X, src.Y, bw, bh);
                    if (bh == src.H && screen.Contains(wider) && Fits(wider)) return Make(wider, size);
                    continue;
                }
                // Crescimento para baixo/direita, para cima, e centralizado.
                var middle = new RectI(src.CenterX - bw / 2, src.CenterY - bh / 2, bw, bh);
                var end = new RectI(src.Right - bw, src.Y, bw, bh);
                foreach (var candidate in new[]
                {
                    align switch { TextAlign.Center => middle, TextAlign.End => end, _ => new RectI(src.X, src.Y, bw, bh) },
                    new RectI(src.X, src.Y, bw, bh),
                    new RectI(src.CenterX - bw / 2, src.Y, bw, bh),
                    new RectI(src.X, src.Bottom - bh, bw, bh),
                    end,
                    middle,
                })
                {
                    var box = Clamp(candidate, screen);
                    if (Fits(box)) return Make(box, size);
                }
            }
            return null;

            bool Fits(RectI box) => Free(box, placed) &&
                !(apart ? sources.Any(s => s.Id != block.Id && s.Bounds.Inflate(2, 1).Intersects(box)) : CoversOtherText(box, block.Id, sources));
        }

        // 3) Ultimo recurso para telas densas: varias larguras, fonte um pouco menor e muitas
        //    posicoes. Pode cobrir texto sem traducao ao redor, nunca outra legenda; escolhe a que
        //    menos cobre outros textos. Primeiro por cima do original inteiro; so sem lugar assim,
        //    encostada nele, com a barra das que ficam fora: pela metade, sobraria texto dos lados.
        float small = Math.Max(8f * (float)o.DpiScale, min * 0.85f);
        int room = Math.Max(8, screen.W - 2 * PadX);
        // Nem na menor letra a palavra mais longa cabe na area: ai, e so ai, ela e partida.
        bool breakWords = measurer.Measure(text, small, room, weight: weight).Width > room;
        foreach (bool cover in new[] { true, false })
        foreach (float size in new[] { min, small })
        {
            RectI best = default;
            long bestCost = long.MaxValue;
            foreach (var width in new[] { src.W, (int)(110 * o.DpiScale), (int)(170 * o.DpiScale), (int)(260 * o.DpiScale) })
            {
                int pad = cover ? PadX : PlateX;
                var (mw, mh) = measurer.Measure(text, size, breakWords ? screen.W - 2 * pad : Math.Max(8, Math.Min(width, screen.W) - 2 * pad), breakWords, cover ? weight : 600);
                int lw = mw + 2 * pad, lh = mh + 2 * (cover ? PadY : PlateY);
                if (cover) (lw, lh) = (Math.Max(lw, src.W), Math.Max(lh, src.H));
                if (lw > screen.W || lh > screen.H) continue;
                foreach (int x in Slots(src.X, src.W, lw))
                foreach (int y in Slots(src.Y, src.H, lh))
                {
                    var box = Clamp(new RectI(x, y, lw, lh), screen);
                    if (cover ? !box.Contains(src) : box.Intersects(block.Bounds) || !Touches(box, block.Bounds)) continue;
                    if (!Free(box, placed)) continue;
                    // Custo: area de outros textos coberta, depois distancia ao original.
                    long cost = sources.Where(other => other.Id != block.Id).Sum(other => other.Bounds.Intersect(box).Area) * 4
                                + Math.Abs(box.CenterX - src.CenterX) + Math.Abs(box.CenterY - src.CenterY);
                    if (cost < bestCost) { bestCost = cost; best = box; }
                }
                if (breakWords) break;
            }
            if (bestCost == long.MaxValue) continue;
            return cover ? Make(best, size) : new(block.Id, best, text, size, false, block.Bounds, block.Background, block.Foreground, block.Uncertain) { Pad = PlateX };
        }
        return null;

        Caption Make(RectI box, float size)
        {
            // As linhas da traducao na altura das linhas do original, enquanto couberem.
            int line = LineOf(size), leading = line, shift = 0, pad = Side(size);
            int? top = null;
            var (wide, tall) = measurer.Measure(text, size, Math.Max(8, box.W - 2 * pad), weight: weight);
            // Centralizado, as linhas saem parecidas entre si, em vez de uma palavra sozinha na ultima.
            if (align == TextAlign.Center && tall > line * 3 / 2 && wide <= box.W - 2 * pad)
            {
                int narrow = wide / 2, enough = wide;
                while (enough - narrow > 2)
                {
                    int middle = (narrow + enough) / 2;
                    var (w, h) = measurer.Measure(text, size, middle, weight: weight);
                    if (w <= middle && h <= tall) enough = middle; else narrow = middle;
                }
                pad = (box.W - enough) / 2;
            }
            if (align == TextAlign.Start && (seen || !o.MatchLook)) shift = Math.Clamp(StartAt(size) - box.X - pad, 1 - pad, Math.Max(0, box.W - 2 * pad - wide));
            if (rows.Count > 1 && !block.Vertical)
            {
                int count = (int)Math.Round(tall / (double)line);
                if (count > 1) leading = Math.Clamp(Math.Min((int)Math.Round(pitch), (box.H - line) / (count - 1)), line, line * 2);
                // O espaco de sobra em cima da primeira linha e embaixo da ultima pode ficar fora da caixa.
                int spare = (leading - line) / 2, last = box.H - count * leading + spare;
                if (align != TextAlign.Center && last >= -spare) top = Math.Clamp(rows[0].CenterY - leading / 2 - box.Y, -spare, last);
            }
            return new(block.Id, box, text, size, true, block.Bounds, block.Background, block.Foreground, block.Uncertain)
            {
                Align = align, Pad = pad, Shift = shift, Weight = weight, Outline = o.MatchLook ? block.Outline : -1, Thicker = o.MatchLook ? TextLook.Thicker(weight, block.Stem) : 0, Leading = leading > line ? leading : 0, Top = top,
            };
        }
    }

    /// <summary>Inicios possiveis num eixo: antes, alinhado, intermediarios e depois do original.</summary>
    private static IEnumerable<int> Slots(int start, int length, int size)
    {
        int slack = size - length;
        yield return start;
        yield return start - slack;
        yield return start - slack / 2;
        yield return start - slack / 4;
        yield return start - slack * 3 / 4;
        yield return start + length + 1;
        yield return start - size - 1;
    }

    /// <summary>A legenda encosta (ate 3 px) no texto original.</summary>
    private static bool Touches(RectI box, RectI source) => box.Inflate(4, 4).Intersects(source);

    /// <summary>
    /// A legenda com a maior letra, de <paramref name="from"/> ate <paramref name="to"/>, em que ha lugar. Desce em
    /// degraus e afina entre o que coube e o de cima: so com os degraus, que comecam no tamanho pedido, pedir uma letra
    /// maior podia dar uma menor.
    /// </summary>
    internal static Caption? Largest(float from, float to, Func<float, Caption?> place)
    {
        float tooBig = 0;
        foreach (float size in Sizes(from, to))
        {
            if (place(size) is not { } best) { tooBig = size; continue; }
            for (float fits = size; tooBig - fits > 0.5f;)
            {
                float middle = (fits + tooBig) / 2;
                if (place(middle) is { } larger) (best, fits) = (larger, middle);
                else tooBig = middle;
            }
            return best;
        }
        return null;
    }

    private static IEnumerable<float> Sizes(float from, float to)
    {
        float size = from;
        while (size > to)
        {
            yield return size;
            size *= 0.9f;
        }
        yield return to;
    }

    private static RectI Clamp(RectI box, RectI screen)
    {
        int w = Math.Min(box.W, screen.W), h = Math.Min(box.H, screen.H);
        int x = Math.Clamp(box.X, screen.X, screen.Right - w);
        int y = Math.Clamp(box.Y, screen.Y, screen.Bottom - h);
        return new RectI(x, y, w, h);
    }
}
