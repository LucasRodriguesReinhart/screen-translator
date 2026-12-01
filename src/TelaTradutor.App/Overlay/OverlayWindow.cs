using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;

namespace TelaTradutor.App.Overlay;

/// <summary>Mede o texto com a mesma fonte usada para desenhar (pixels fisicos).</summary>
public sealed class WpfTextMeasurer : ITextMeasurer
{
    private readonly bool _rightToLeft;
    public WpfTextMeasurer(string targetLanguage) => _rightToLeft = OverlayText.IsRightToLeft(targetLanguage);

    public (int Width, int Height) Measure(string text, float fontPx, int maxWidth)
    {
        var ft = OverlayText.Create(text, fontPx, Math.Max(1, maxWidth), Brushes.White, _rightToLeft);
        // Palavra maior que a largura: informa a largura real para o layout rejeitar.
        return ((int)Math.Ceiling(Math.Max(ft.WidthIncludingTrailingWhitespace, ft.MinWidth)), (int)Math.Ceiling(ft.Height));
    }
}

public static class OverlayText
{
    private static readonly Typeface Face = new(
        new FontFamily("Segoe UI, Yu Gothic UI, Microsoft YaHei UI, Malgun Gothic"),
        FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);

    public static bool IsRightToLeft(string language) => language.Split('-')[0] is "ar" or "he" or "fa" or "ur";

    public static FormattedText Create(string text, double fontPx, double maxWidth, Brush brush, bool rightToLeft)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture,
            rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Face, fontPx, brush, null,
            TextFormattingMode.Display, 1.0)
        {
            MaxTextWidth = maxWidth,
            Trimming = TextTrimming.None,
        };
        ft.LineHeight = Math.Ceiling(fontPx * 1.22);
        return ft;
    }
}

/// <summary>
/// Camada de legendas sobre um monitor: ignora o mouse, nunca recebe foco e fica
/// fora das capturas de tela (senao o programa leria as proprias legendas).
/// Deve ser usada na thread da interface.
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private readonly LayeredWindow _window;
    private readonly Dictionary<Caption, int[]> _rendered = new();
    private List<Caption> _shown = new();
    private (double Opacity, bool Match, bool Rtl) _style = (-1, false, false);
    private RectI _bounds;

    public bool ExcludedFromCapture => _window.ExcludedFromCapture;
    public IntPtr Handle => _window.Handle;

    public OverlayWindow(bool excludeFromCapture = true) => _window = new LayeredWindow(excludeFromCapture);

    public void Cover(RectI monitorBounds)
    {
        if (monitorBounds != _bounds)
        {
            _shown = new();
            _rendered.Clear();
        }
        _bounds = monitorBounds;
        _window.SetBounds(monitorBounds);
    }

    /// <summary>Redesenha somente as legendas que mudaram, para nao piscar nem gastar CPU.</summary>
    public void Render(IReadOnlyList<Caption> captions, double opacity, bool matchColors, string targetLanguage)
    {
        var style = (opacity, matchColors, OverlayText.IsRightToLeft(targetLanguage));
        bool restyle = style != _style;
        _style = style;
        if (restyle)
        {
            _window.SetOpacity(opacity);
            _rendered.Clear();
        }

        var keep = captions.ToHashSet();
        var removed = _shown.Where(c => restyle || !keep.Contains(c)).ToList();
        foreach (var c in removed)
        {
            _window.Fill(c.Box, LayeredWindow.KeyColor);
            _window.Invalidate(c.Box);
            _rendered.Remove(c);
        }
        foreach (var c in captions)
        {
            if (c.Box.IsEmpty) continue;
            bool fresh = !_rendered.TryGetValue(c, out var pixels);
            if (fresh) _rendered[c] = pixels = Rasterize(c, matchColors, style.Item3);
            // Recompoe tambem as que ficam por baixo de uma area que acabou de ser apagada.
            if (!fresh && !removed.Any(r => r.Box.Intersects(c.Box))) continue;
            _window.Copy(pixels!, c.Box);
            _window.Invalidate(c.Box);
        }
        _shown = captions.ToList();
        if (_shown.Count > 0) _window.Show(); else _window.Hide();
    }

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Desenha uma legenda opaca e devolve os pixels 0x00RRGGBB.</summary>
    private static int[] Rasterize(Caption c, bool matchColors, bool rightToLeft)
    {
        int w = c.Box.W, h = c.Box.H;
        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var dc = visual.RenderOpen())
        {
            bool sampled = c.Replaces && matchColors;
            if (c.Badge)
            {
                // Selo de leitura: laranja com letra branca.
                dc.DrawRectangle(Frozen(Color.FromRgb(0xD9, 0x77, 0x57)), null, new Rect(0, 0, w, h));
                var label = OverlayText.Create(c.Text, c.FontPx, Math.Max(1, w - 4), Brushes.White, false);
                label.TextAlignment = TextAlignment.Center;
                dc.DrawText(label, new Point(2, Math.Max(0, Math.Floor((h - label.Height) / 2))));
                goto done;
            }
            // Legendas no tema do programa: creme, texto escuro e a barra laranja.
            var back = sampled ? Rgb(c.Background) : Color.FromRgb(0xFA, 0xF9, 0xF5);
            var fore = sampled ? Rgb(c.Foreground) : Color.FromRgb(0x1F, 0x1E, 0x1B);
            dc.DrawRectangle(Frozen(back), null, new Rect(0, 0, w, h));
            if (!c.Replaces)
                dc.DrawRectangle(Frozen(Color.FromRgb(0xD9, 0x77, 0x57)), null, new Rect(0, 0, 3, h));
            if (c.Uncertain)
                dc.DrawRectangle(Frozen(Color.FromRgb(0xC9, 0x8A, 0x1B)), null, new Rect(w - 4, 0, 4, 4));
            var text = OverlayText.Create(c.Text, c.FontPx, Math.Max(1, w - 8), Frozen(fore), rightToLeft);
            double y = Math.Max(0, Math.Floor((h - text.Height) / 2));
            double x = rightToLeft ? w - 4 - text.MaxTextWidth : 4;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
            dc.DrawText(text, new Point(x, y));
            dc.Pop();
        done:;
        }
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new int[w * h];
        bitmap.CopyPixels(pixels, w * 4, 0);
        for (int i = 0; i < pixels.Length; i++)
        {
            int rgb = pixels[i] & 0xFFFFFF;
            // Nenhum pixel da legenda pode coincidir com a cor transparente.
            pixels[i] = rgb == LayeredWindow.KeyColor ? 0 : rgb;
        }
        return pixels;
    }

    public void ClearNow()
    {
        if (_shown.Count > 0)
        {
            foreach (var c in _shown)
            {
                _window.Fill(c.Box, LayeredWindow.KeyColor);
                _window.Invalidate(c.Box);
            }
            _shown = new();
            _rendered.Clear();
        }
        _window.Hide();
    }

    public void Dispose() => _window.Dispose();
}
