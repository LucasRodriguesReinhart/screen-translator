using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Layout;

/// <summary>Onde a traducao aparece. No lugar do original e o padrao: e a leitura mais confortavel.</summary>
public enum DisplayMode { Replace, Below, Auto }

public interface ITextMeasurer
{
    /// <summary>
    /// Tamanho do texto quebrado em no maximo maxWidth pixels. Uma palavra maior que isso aparece
    /// na largura, inteira, a nao ser que breakWords deixe parti-la.
    /// </summary>
    (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool breakWords = false);
}

public sealed record LayoutOptions
{
    public DisplayMode Mode { get; init; } = DisplayMode.Replace;
    public float FontScale { get; init; } = 1f;
    /// <summary>0 = automatico (segue a altura do original).</summary>
    public float FixedFontPx { get; init; }
    public double DpiScale { get; init; } = 1;
    public float MinFontPx { get; init; } = 10;
    public float MaxFontPx { get; init; } = 40;
    public bool ShowOriginal { get; init; }
}

/// <summary>Onde e como desenhar uma traducao.</summary>
/// <param name="OriginalAt">Onde comeca, no texto, o original mostrado junto da traducao (0 = nao tem).</param>
public sealed record Caption(long BlockId, RectI Box, string Text, float FontPx, bool Replaces, RectI Source,
    int Background, int Foreground, bool Uncertain, bool Badge = false, int OriginalAt = 0)
{
    /// <summary>Altura da barra acesa em cima das legendas que ficam fora do original.</summary>
    public const int BarHeight = 3;
}

public sealed record LayoutResult(List<Caption> Captions, Dictionary<long, string> NotShown);

/// <summary>
/// Posiciona cada traducao junto do seu original, sem sobrepor legendas e sem
/// limite de quantidade. O que nao couber com leitura e relatado, nunca some calado.
/// </summary>
public static class LayoutEngine
{
    private const int PadX = 4, PadY = 1;
    private const float MinReadingPx = 12;
    private const string NoRoom = "Sem espaço para uma legenda legível";
    /// <summary>Preso a ultima palavra: nunca cai sozinho na linha de baixo.</summary>
    private const string DoubtMark = "\u00A0(?)";

    public static LayoutResult Arrange(RectI screen, IReadOnlyList<TextBlock> blocks, ITextMeasurer measurer, LayoutOptions options)
    {
        var result = Place(screen, blocks, measurer, options, new HashSet<long>());
        // Em telas densas, repete dando prioridade a quem ficou sem lugar.
        var first = new HashSet<long>();
        for (int attempt = 0; attempt < 2 && result.NotShown.Count > 0; attempt++)
        {
            first.UnionWith(result.NotShown.Keys);
            var retry = Place(screen, blocks, measurer, options, first);
            if (retry.NotShown.Count >= result.NotShown.Count) break;
            result = retry;
        }
        return result;
    }

    private static LayoutResult Place(RectI screen, IReadOnlyList<TextBlock> blocks, ITextMeasurer measurer, LayoutOptions options,
        HashSet<long> priority)
    {
        var captions = new List<Caption>();
        var notShown = new Dictionary<long, string>();
        // Leitura rejeitada por baixa confianca e ruido (foto, textura): pode ficar
        // sob uma legenda. Numeros e textos legiveis continuam protegidos.
        var sources = blocks.Where(b => !IsNoise(b)).Select(b => (b.Id, b.Bounds)).ToList();
        var placed = new List<RectI>();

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
            caption = null;
            var full = options with { MinFontPx = BaseFont(block, options) / (float)options.DpiScale };
            if (ReadingAt(block) is > 0 and var at)
            {
                if (block.Uncertain) caption = Find(block, translation, full, DoubtMark, extra: true);
                caption ??= Find(block, translation, options with { MinFontPx = Math.Max(MinReadingPx, options.MinFontPx) }, "", extra: true);
                translation = translation[..at];
            }
            if (block.Uncertain) caption ??= Find(block, translation, full, DoubtMark, extra: true);
            caption ??= Find(block, translation, options, "", extra: false);
            if (caption == null) notShown[block.Id] = NoRoom;
            else { captions.Add(caption); placed.Add(caption.Box); }
        }
        return new LayoutResult(captions, notShown);

        Caption? Find(TextBlock block, string translation, LayoutOptions options, string mark, bool extra)
        {
            bool both = options.ShowOriginal && options.Mode != DisplayMode.Below;
            var text = (both ? translation + "\n" + block.Text : translation) + mark;

            float font = BaseFont(block, options);
            Caption? caption = null;
            if (options.Mode == DisplayMode.Below)
            {
                caption = Below(block, text, font, screen, sources, placed, measurer, options, strict: false);
                if (!extra) caption ??= Replace(block, text, font, screen, placed, sources, measurer, options, extra);
            }
            else
            {
                // Automatico: abaixo so quando cabe bem sem cobrir nada; senao no lugar.
                if (options.Mode == DisplayMode.Auto && !block.Vertical)
                    caption = Below(block, text, font, screen, sources, placed, measurer, options, strict: true);
                caption ??= Replace(block, text, font, screen, placed, sources, measurer, options, extra);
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

    private static float BaseFont(TextBlock block, LayoutOptions o)
    {
        float size = o.FixedFontPx > 0 ? o.FixedFontPx * (float)o.DpiScale : block.LineHeight * 0.68f;
        float min = o.MinFontPx * (float)o.DpiScale, max = o.MaxFontPx * (float)o.DpiScale;
        return Math.Clamp(size * o.FontScale, min, Math.Max(min, max));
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
            var (w, h) = measurer.Measure(text, size, Math.Min(widest, screen.W) - 2 * PadX);
            w += 2 * PadX; h += 2 * PadY + Caption.BarHeight;
            if (w > screen.W) continue; // palavra maior que a area: so com letra menor
            // Alinhado a esquerda, centralizado e, por fim, acima do original.
            var candidates = new List<RectI>
            {
                new(src.X - PadX, src.Bottom + 1, w, h),
                new(src.CenterX - w / 2, src.Bottom + 1, w, h),
                new(src.Right - w + PadX, src.Bottom + 1, w, h),
            };
            if (!strict)
            {
                candidates.Add(new RectI(src.X - PadX, src.Y - h - 1, w, h));
                candidates.Add(new RectI(src.CenterX - w / 2, src.Y - h - 1, w, h));
            }
            foreach (var candidate in candidates)
            {
                var box = Clamp(candidate, screen);
                if (box.Intersects(src)) continue;
                if (!Free(box, placed) || CoversOtherText(box, block.Id, sources)) continue;
                return new Caption(block.Id, box, text, size, false, src, block.Background, block.Foreground, block.Uncertain);
            }
        }
        return null;
    }

    private static Caption? Replace(TextBlock block, string text, float font, RectI screen,
        List<RectI> placed, List<(long Id, RectI Bounds)> sources, ITextMeasurer measurer, LayoutOptions o, bool extra)
    {
        var src = block.Bounds.Inflate(2, 1).Intersect(screen);
        float min = o.MinFontPx * (float)o.DpiScale;

        // 1) Dentro da area do original e 2) crescendo o minimo necessario para o espaco livre ao redor, sempre com
        //    a maior letra que couber. Quem pediu letra maior (ou de tamanho fixo) quer a letra: a caixa cresce
        //    antes de ela encolher, sem encostar nos outros textos, que precisam do lugar deles. No tamanho de
        //    sempre, ou se nem assim ela ganha nada, a legenda so passa do original quando nao ha outro jeito.
        float usual = Math.Max(min, font / Math.Max(1, o.FontScale));
        float inside = block.Vertical ? Math.Max(min, src.W * 0.55f) : font;
        var caption = o.FontScale > 1 || o.FixedFontPx > 0
            ? Largest(font, min, size => (size <= inside ? Inside(size) : null) ?? Around(size, apart: true)) : null;
        if (caption == null || caption.FontPx < usual * 0.85f)
        {
            var plain = Largest(Math.Min(usual, inside), min, Inside) ?? Largest(Math.Max(min, usual * 0.85f), min, size => Around(size, apart: false));
            if (caption == null || plain?.FontPx > caption.FontPx) caption = plain;
        }
        if (caption != null || extra) return caption;

        Caption? Inside(float size)
        {
            var (w, h) = measurer.Measure(text, size, Math.Max(8, src.W - 2 * PadX));
            if (w + 2 * PadX > src.W + 2 || h > src.H + 2) return null;
            // Ate 2 px mais alto que o original ainda vale, mas a caixa acompanha: sem isso cortaria a ponta das letras.
            int over = Math.Max(0, h - src.H);
            var box = Clamp(new RectI(src.X, src.Y - over / 2, src.W, src.H + over), screen);
            return box.H >= h && Free(box, placed) && (over == 0 || !CoversOtherText(box, block.Id, sources)) ? Make(box, size) : null;
        }

        Caption? Around(float size, bool apart)
        {
            foreach (var width in new[] { src.W, (int)(src.W * 1.35), Math.Max(src.W, (int)(220 * o.DpiScale)), Math.Max(src.W, (int)(340 * o.DpiScale)) })
            {
                var (w, h) = measurer.Measure(text, size, Math.Max(8, Math.Min(width, screen.W) - 2 * PadX));
                int bw = Math.Max(src.W, w + 2 * PadX), bh = Math.Max(src.H, h + 2 * PadY);
                if (bw > screen.W || bh > screen.H) continue; // sairia cortada
                if (extra)
                {
                    // Com a leitura ou a marca, a caixa so cresce para a direita.
                    var wider = new RectI(src.X, src.Y, bw, bh);
                    if (bh == src.H && screen.Contains(wider) && Fits(wider)) return Make(wider, size);
                    continue;
                }
                // Crescimento para baixo/direita, para cima, e centralizado.
                foreach (var candidate in new[]
                {
                    new RectI(src.X, src.Y, bw, bh),
                    new RectI(src.CenterX - bw / 2, src.Y, bw, bh),
                    new RectI(src.X, src.Bottom - bh, bw, bh),
                    new RectI(src.Right - bw, src.Y, bw, bh),
                    new RectI(src.CenterX - bw / 2, src.CenterY - bh / 2, bw, bh),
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
        bool breakWords = measurer.Measure(text, small, room).Width > room;
        foreach (bool cover in new[] { true, false })
        foreach (float size in new[] { min, small })
        {
            RectI best = default;
            long bestCost = long.MaxValue;
            foreach (var width in new[] { src.W, (int)(110 * o.DpiScale), (int)(170 * o.DpiScale), (int)(260 * o.DpiScale) })
            {
                var (mw, mh) = measurer.Measure(text, size, breakWords ? room : Math.Max(8, Math.Min(width, screen.W) - 2 * PadX), breakWords);
                int lw = mw + 2 * PadX, lh = mh + 2 * PadY + (cover ? 0 : Caption.BarHeight);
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
            if (bestCost != long.MaxValue) return Make(best, size) with { Replaces = cover };
        }
        return null;

        Caption Make(RectI box, float size) =>
            new(block.Id, box, text, size, true, block.Bounds, block.Background, block.Foreground, block.Uncertain);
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
    private static Caption? Largest(float from, float to, Func<float, Caption?> place)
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
