using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;

namespace TelaTradutor.App.Overlay;

/// <summary>
/// O desenho das legendas. No lugar do original, so as letras, sobre o fundo que havia atras delas; as que ficam ao lado
/// ganham uma placa de cantos redondos que deixa passar um pouco do que ha embaixo. E o mesmo sobre a tela e na previa dos
/// Ajustes. As letras de um quadro saem todas de uma folha so, que fica guardada: abrir e ler uma folha por legenda
/// custava mais.
/// </summary>
internal static class CaptionPainter
{
    private const int SheetHeight = 1024;
    internal const int DarkPlate = 0x1C1C1E, LightPlate = 0xFFFFFF, Doubt = 0xF28C1E;
    private static readonly SolidColorBrush OnDark = Solid(0xFFFFFF), OnLight = Solid(0x0B0B0F), Muted = Solid(0xA8A8B0), MutedOnLight = Solid(0x5F5F68), DoubtMark = Solid(Doubt),
        DarkGlass = Solid(Color.FromArgb(232, 0x1C, 0x1C, 0x1E)), LightGlass = Solid(Color.FromArgb(238, 0xFF, 0xFF, 0xFF));
    [ThreadStatic] private static RenderTargetBitmap? _sheet;

    private static SolidColorBrush Solid(int rgb) => Solid(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Desenha cada legenda e devolve os pixels dela, 0x00RRGGBB.</summary>
    public static int[][] Paint(IReadOnlyList<Caption> captions, CaptionStyle style)
    {
        var result = new int[captions.Count][];
        for (int first = 0; first < captions.Count;)
        {
            int width = 0, height = 0, end = first;
            while (end < captions.Count && (end == first || height + captions[end].Box.H <= SheetHeight))
            {
                width = Math.Max(width, captions[end].Box.W);
                height += captions[end++].Box.H;
            }
            if (_sheet == null || _sheet.PixelWidth < width || _sheet.PixelHeight < height)
                _sheet = new RenderTargetBitmap(Round(Math.Max(width, _sheet?.PixelWidth ?? 0)), Round(Math.Max(height, _sheet?.PixelHeight ?? 0)), 96, 96, PixelFormats.Pbgra32);
            else _sheet.Clear();
            var visual = new DrawingVisual();
            TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
            using (var dc = visual.RenderOpen())
                for (int i = first, y = 0; i < end; y += captions[i++].Box.H)
                    Draw(dc, captions[i], style, y);
            _sheet.Render(visual);
            for (int i = first, y = 0; i < end; y += captions[i++].Box.H)
            {
                int w = captions[i].Box.W, h = captions[i].Box.H;
                result[i] = GC.AllocateUninitializedArray<int>(w * h);
                _sheet.CopyPixels(new Int32Rect(0, y, w, h), result[i], w * 4, 0);
                var open = Open(result[i], captions[i]);
                if (captions[i].Paper is { } paper) open.AddRange(Outside(result[i], paper, w));
                Compose(result[i], Ground(captions[i], style));
                AvoidKey(result[i]);
                foreach (int at in open) result[i][at] = LayeredWindow.KeyColor;
            }
            first = end;
        }
        return result;

        static int Round(int size) => (size + 255) / 256 * 256;
    }

    private static bool Sampled(Caption c, CaptionStyle style) => c.Replaces && style.MatchColors && !c.Badge;

    /// <summary>O que fica embaixo das letras: o fundo sem o original ou, sem ele, uma cor so.</summary>
    public static int[] Ground(Caption c, CaptionStyle style)
    {
        var pixels = GC.AllocateUninitializedArray<int>(c.Box.W * c.Box.H);
        if (c.Behind != null) c.Behind.Fill(pixels, c.Box.W, c.Box.H);
        else pixels.AsSpan().Fill(Sampled(c, style) ? c.Background : c.Badge ? Rgb(ThemeManager.Light(style.Accent)) : style.Dark ? DarkPlate : LightPlate);
        AvoidKey(pixels);
        return pixels;

        static int Rgb(Color color) => color.R << 16 | color.G << 8 | color.B;
    }

    /// <summary>Os pontos sem letra que ja estao assim na tela: ficam transparentes, e uma cena que se mexe continua viva entre as letras.</summary>
    private static List<int> Open(int[] drawn, Caption c)
    {
        var open = new List<int>();
        if (c.Behind is { IsDrawing: true } behind && behind.Columns == c.Box.W && behind.Rows == c.Box.H)
            for (int i = 0; i < drawn.Length; i++) if ((uint)drawn[i] >> 24 == 0 && behind.Shows(i)) open.Add(i);
        return open;
    }

    /// <summary>Num balao, os pontos sem letra fora do papel: os cantos da caixa sao o desenho em volta dele.</summary>
    private static List<int> Outside(int[] drawn, PaperShape paper, int width)
    {
        var inside = new bool[drawn.Length];
        foreach (var band in paper.Bands)
            for (int y = band.Y; y < band.Bottom; y++) inside.AsSpan(y * width + band.X, band.W).Fill(true);
        var open = new List<int>();
        for (int i = 0; i < drawn.Length; i++) if (!inside[i] && (uint)drawn[i] >> 24 == 0) open.Add(i);
        return open;
    }

    /// <summary>Poe o desenho (com transparencia) sobre o fundo.</summary>
    private static void Compose(Span<int> drawn, ReadOnlySpan<int> ground)
    {
        for (int i = 0; i < drawn.Length; i++)
        {
            uint above = (uint)drawn[i], alpha = above >> 24;
            if (alpha == 255) continue;
            uint below = (uint)ground[i];
            if (alpha == 0) { drawn[i] = (int)below; continue; }
            // Dividir por 255 arredondando, dois canais por vez.
            uint rest = 255 - alpha, sides = (below & 0xFF00FF) * rest + 0x800080, middle = (below >> 8 & 0xFF) * rest + 0x80;
            sides = sides + (sides >> 8 & 0xFF00FF) >> 8 & 0xFF00FF;
            middle = middle + (middle >> 8) >> 8;
            drawn[i] = (int)((above & 0xFFFFFF) + (sides | middle << 8));
        }
    }

    private static void Draw(DrawingContext dc, Caption c, CaptionStyle style, int top)
    {
        int w = c.Box.W, h = c.Box.H;
        var box = new Rect(0, top, w, h);
        if (c.Badge)
        {
            // Etiqueta de leitura: uma pilula acesa no canto da letra.
            dc.DrawRoundedRectangle(Solid(ThemeManager.Light(style.Accent)), null, box, h / 2.0, h / 2.0);
            var label = OverlayText.Create(c.Text, c.FontPx, Math.Max(1, w - 4), Solid(ThemeManager.Ink(style.Accent)), false);
            label.TextAlignment = TextAlignment.Center;
            dc.DrawText(label, new Point(2, top + Math.Max(0, (h - (int)Math.Ceiling(label.Height)) / 2) + Math.Round(label.Baseline) - label.Baseline));
            return;
        }
        bool sampled = Sampled(c, style);
        if (!sampled && c.Behind != null)
        {
            double round = Math.Min(10, h * 0.28);
            dc.DrawRoundedRectangle(style.Dark ? DarkGlass : LightGlass, null, box, round, round);
        }
        var fore = sampled ? Solid(c.Foreground) : style.Dark ? OnDark : OnLight;
        // Uma palavra ate 2 px mais larga que o vao cabe na margem: o LayoutEngine aceita, e ela nao pode ser partida.
        int width = Math.Max(1, w - 2 * c.Pad), weight = c.Weight;
        var size = OverlayText.Inspect(c.Text, c.FontPx, width, style.RightToLeft, weight: weight);
        // Mais larga que isso, so numa area menor que a palavra: o LayoutEngine contou com ela partida.
        bool broken = size.Width > width + 2;
        if (broken) size = OverlayText.Inspect(c.Text, c.FontPx, width, style.RightToLeft, breakWords: true, weight);
        // Com as linhas ja quebradas, uma folga dos dois lados garante que o WPF nao quebre de novo por um fio de cabelo.
        int original = c.OriginalAt, slack = 0;
        var words = c.Text;
        if (!broken && OverlayText.StaysInLine(c.Text)) (words, slack) = (OverlayText.Lines(c.Text, c.FontPx, width, weight, ref original), 8);
        var text = OverlayText.Create(words, c.FontPx, Math.Max(width, size.Width) + 2 * slack, fore, style.RightToLeft, weight);
        text.TextAlignment = c.Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.End => TextAlignment.Right, _ => TextAlignment.Left };
        double left = c.Align switch { TextAlign.Center => c.Pad - slack, TextAlign.End => c.Pad - 2 * slack, _ => c.Pad + (style.RightToLeft ? 0 : c.Shift) };
        // O original que acompanha a traducao fica apagado: o olho acha primeiro o portugues.
        if (original > 0 && !sampled) text.SetForegroundBrush(style.Dark ? Muted : MutedOnLight, original, words.Length - original);
        int height = size.Height;
        double settle = size.Settle;
        if (c.Leading > 0)
        {
            text.LineHeight = c.Leading;
            height = (int)Math.Ceiling(text.Height);
        }
        int extra = c.Leading > 0 ? c.Leading - LayoutEngine.LineOf(c.FontPx) : 0;
        if (slack > 0) settle = extra / 2 + OverlayText.BaseOf(c.Text, c.FontPx, weight) - text.Baseline;
        else if (extra > 0) settle = Math.Round(text.Baseline) - text.Baseline;
        int y = c.Top ?? Math.Max(-extra / 2, (h - height) / 2);
        // Caixa justa: a ponta de baixo das letras (nos ideogramas passa da linha) nao pode ser cortada
        // enquanto sobra folga em cima. Perguntar a tinta ao WPF mede o texto de novo: so quando pode faltar.
        if (h < height || h - height < 4 && !OverlayText.StaysInLine(c.Text) || OverlayText.IsTall(c.Text))
        {
            double bottom = text.Height + text.OverhangAfter + settle;
            int highest = (int)Math.Ceiling(text.Extent - bottom), lowest = (int)Math.Floor(h - bottom);
            y = highest <= lowest ? Math.Clamp(y, highest, lowest) : Math.Max(Math.Min(y, lowest), Math.Min(0, highest));
        }
        var at = new Point(style.RightToLeft ? w - left - text.MaxTextWidth : left, top + y + settle);
        dc.PushClip(new RectangleGeometry(box));
        if (sampled && c.Outline >= 0)
        {
            var pen = new Pen(Solid(c.Outline), Math.Max(2, c.FontPx * 0.17)) { LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, text.BuildGeometry(at));
        }
        if (sampled && c.Thicker > 0) dc.DrawGeometry(fore, new Pen(fore, c.FontPx * c.Thicker) { LineJoin = PenLineJoin.Round }, text.BuildGeometry(at));
        else dc.DrawText(text, at);
        if (c.Uncertain)
        {
            var corner = c.Paper?.Bands is [var band, ..] ? new Point(band.Right - 5, top + band.Y + 5) : new Point(w - 5, top + 5);
            dc.DrawEllipse(DoubtMark, null, corner, 2.5, 2.5);
        }
        dc.Pop();
    }

    /// <summary>Tira a transparencia; nenhum pixel da legenda pode coincidir com a cor transparente da camada.</summary>
    private static void AvoidKey(Span<int> pixels)
    {
        var wide = MemoryMarshal.Cast<int, Vector<int>>(pixels);
        var rgb = new Vector<int>(0xFFFFFF);
        var key = new Vector<int>(LayeredWindow.KeyColor);
        for (int i = 0; i < wide.Length; i++)
        {
            var color = wide[i] & rgb;
            wide[i] = System.Numerics.Vector.AndNot(color, System.Numerics.Vector.Equals(color, key));
        }
        foreach (ref int pixel in pixels[(wide.Length * Vector<int>.Count)..])
            if ((pixel &= 0xFFFFFF) == LayeredWindow.KeyColor) pixel = 0;
    }
}
