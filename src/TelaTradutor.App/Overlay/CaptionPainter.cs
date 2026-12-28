using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;

namespace TelaTradutor.App.Overlay;

/// <summary>
/// O desenho das legendas: retangulos cheios de canto vivo, nos tons da marca ou nos do jogo.
/// E o mesmo sobre a tela e na previa dos Ajustes. As legendas novas de um quadro saem todas
/// de uma folha so, que fica guardada: abrir e ler uma folha por legenda custava mais.
/// </summary>
internal static class CaptionPainter
{
    private const int SheetHeight = 1024;
    private static readonly SolidColorBrush Night = Solid(0x05081A), Muted = Solid(0xA9AFC8), MutedNight = Solid(0x555C79), Doubt = Solid(0xC97A00);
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
            // O fundo de cada legenda e opaco: nao e preciso limpar o que a folha tinha.
            if (_sheet == null || _sheet.PixelWidth < width || _sheet.PixelHeight < height)
                _sheet = new RenderTargetBitmap(Round(Math.Max(width, _sheet?.PixelWidth ?? 0)), Round(Math.Max(height, _sheet?.PixelHeight ?? 0)), 96, 96, PixelFormats.Pbgra32);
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
                AvoidKey(result[i]);
            }
            first = end;
        }
        return result;

        static int Round(int size) => (size + 255) / 256 * 256;
    }

    private static void Draw(DrawingContext dc, Caption c, CaptionStyle style, int top)
    {
        int w = c.Box.W, h = c.Box.H;
        var box = new Rect(0, top, w, h);
        if (c.Badge)
        {
            // Etiqueta de leitura: a unica celula acesa.
            dc.DrawRectangle(Solid(ThemeManager.Light(style.Accent)), null, box);
            var label = OverlayText.Create(c.Text, c.FontPx, Math.Max(1, w - 4), Solid(ThemeManager.Ink(style.Accent)), false);
            label.TextAlignment = TextAlignment.Center;
            var measured = OverlayText.Inspect(c.Text, c.FontPx, Math.Max(1, w - 4), false);
            dc.DrawText(label, new Point(2, top + Math.Max(0, (h - measured.Height) / 2) + measured.Settle));
            return;
        }
        bool sampled = c.Replaces && style.MatchColors;
        var back = sampled ? Solid(c.Background) : style.Dark ? Night : Brushes.White;
        var fore = sampled ? Solid(c.Foreground) : style.Dark ? Brushes.White : Night;
        dc.DrawRectangle(back, null, box);
        // Abaixo do original: a barra acesa em cima, na altura que o LayoutEngine reservou para ela.
        int bar = c.Replaces ? 0 : Math.Min(Caption.BarHeight, h);
        if (bar > 0) dc.DrawRectangle(Solid(ThemeManager.Light(style.Accent)), null, new Rect(0, top, w, bar));
        if (c.Uncertain) dc.DrawRectangle(Doubt, null, new Rect(w - 4, top + bar, 4, 4));
        // Uma palavra ate 2 px mais larga que o vao cabe na margem: o LayoutEngine aceita, e ela nao pode ser partida.
        int width = Math.Max(1, w - 8);
        var size = OverlayText.Inspect(c.Text, c.FontPx, width, style.RightToLeft);
        // Mais larga que isso, so numa area menor que a palavra: o LayoutEngine contou com ela partida.
        if (size.Width > width + 2) size = OverlayText.Inspect(c.Text, c.FontPx, width, style.RightToLeft, breakWords: true);
        var text = OverlayText.Create(c.Text, c.FontPx, Math.Max(width, size.Width), fore, style.RightToLeft);
        // O original que acompanha a traducao fica apagado: o olho acha primeiro o portugues.
        if (c.OriginalAt > 0 && !sampled) text.SetForegroundBrush(style.Dark ? Muted : MutedNight, c.OriginalAt, c.Text.Length - c.OriginalAt);
        int room = h - bar, y = Math.Max(0, (room - size.Height) / 2);
        // Caixa justa: a ponta de baixo das letras (nos ideogramas passa da linha) nao pode ser cortada
        // enquanto sobra folga em cima. Perguntar a tinta ao WPF mede o texto de novo: so quando pode faltar.
        if (room < size.Height || room - size.Height < 4 && !OverlayText.StaysInLine(c.Text) || OverlayText.IsTall(c.Text))
        {
            double bottom = text.Height + text.OverhangAfter + size.Settle;
            int highest = (int)Math.Ceiling(text.Extent - bottom), lowest = (int)Math.Floor(room - bottom);
            y = highest <= lowest ? Math.Clamp(y, highest, lowest) : Math.Max(Math.Min(y, lowest), Math.Min(0, highest));
        }
        double x = style.RightToLeft ? w - 4 - text.MaxTextWidth : 4;
        dc.PushClip(new RectangleGeometry(new Rect(0, top + bar, w, room)));
        dc.DrawText(text, new Point(x, top + bar + y + size.Settle));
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
