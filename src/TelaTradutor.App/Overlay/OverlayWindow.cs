using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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

/// <param name="Dark">Legendas que nao copiam o fundo: escuras em vez de creme.</param>
public readonly record struct CaptionStyle(double Opacity, bool MatchColors = true, bool RightToLeft = false, bool Dark = false)
{
    public static CaptionStyle From(AppSettings s) =>
        new(s.BackgroundOpacity, s.MatchColors, OverlayText.IsRightToLeft(s.TargetLanguage), s.CaptionTheme == CaptionTheme.Dark);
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
    private CaptionStyle _style = new(-1);
    private RectI _bounds;

    // Legendas novas se abrem da esquerda para a direita, no sentido da leitura.
    private const double RevealMs = 150;
    private const int RevealLimit = 12; // pagina inteira nova aparece de uma vez
    private readonly List<(int[] Pixels, RectI Box)> _opening = new();
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };

    public bool ExcludedFromCapture => _window.ExcludedFromCapture;
    public IntPtr Handle => _window.Handle;
    internal int PixelAt(int x, int y) => _window.PixelAt(x, y);

    public OverlayWindow(bool excludeFromCapture = true)
    {
        _window = new LayeredWindow(excludeFromCapture);
        _timer.Tick += (_, _) => Open(_clock.Elapsed.TotalMilliseconds / RevealMs);
    }

    /// <summary>Avanca a abertura das legendas novas (1 = completas).</summary>
    private void Open(double progress)
    {
        bool done = progress >= 1;
        double eased = done ? 1 : 1 - Math.Pow(1 - progress, 3);
        foreach (var (pixels, box) in _opening)
        {
            var part = box with { W = Math.Max(1, (int)Math.Ceiling(box.W * eased)) };
            if (_style.RightToLeft) part = part with { X = box.Right - part.W };
            _window.Copy(pixels, box, part);
            _window.Invalidate(part);
        }
        if (!done) return;
        _opening.Clear();
        _timer.Stop();
    }

    public void Cover(RectI monitorBounds)
    {
        if (monitorBounds != _bounds)
        {
            _opening.Clear();
            _shown = new();
            _rendered.Clear();
        }
        _bounds = monitorBounds;
        _window.SetBounds(monitorBounds);
    }

    /// <summary>Redesenha somente as legendas que mudaram, para nao piscar nem gastar CPU.</summary>
    public void Render(IReadOnlyList<Caption> captions, CaptionStyle style, bool animate = false)
    {
        if (_opening.Count > 0) Open(1);
        bool restyle = style != _style;
        _style = style;
        if (restyle)
        {
            _window.SetOpacity(style.Opacity);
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
        animate &= captions.Count(c => !_rendered.ContainsKey(c)) <= RevealLimit;
        foreach (var c in captions)
        {
            if (c.Box.IsEmpty) continue;
            bool fresh = !_rendered.TryGetValue(c, out var pixels);
            if (fresh) _rendered[c] = pixels = Rasterize(c, style);
            // Recompoe tambem as que ficam por baixo de uma area que acabou de ser apagada.
            bool uncovered = removed.Any(r => r.Box.Intersects(c.Box));
            if (!fresh && !uncovered) continue;
            // Texto que so mudou no mesmo lugar troca direto: abrir de novo pareceria piscar.
            if (fresh && animate && !uncovered && !c.Badge)
            {
                _opening.Add((pixels!, c.Box));
                continue;
            }
            _window.Copy(pixels!, c.Box);
            _window.Invalidate(c.Box);
        }
        _shown = captions.ToList();
        if (_opening.Count > 0)
        {
            _clock.Restart();
            Open(0.12);
            _timer.Start();
        }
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
    internal static int[] Rasterize(Caption c, CaptionStyle style)
    {
        int w = c.Box.W, h = c.Box.H;
        bool rightToLeft = style.RightToLeft;
        var visual = new DrawingVisual();
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var dc = visual.RenderOpen())
        {
            bool sampled = c.Replaces && style.MatchColors;
            if (c.Badge)
            {
                // Selo de leitura: laranja com letra branca.
                dc.DrawRectangle(Frozen(Color.FromRgb(0xD9, 0x77, 0x57)), null, new Rect(0, 0, w, h));
                var label = OverlayText.Create(c.Text, c.FontPx, Math.Max(1, w - 4), Brushes.White, false);
                label.TextAlignment = TextAlignment.Center;
                dc.DrawText(label, new Point(2, Math.Max(0, Math.Floor((h - label.Height) / 2))));
                goto done;
            }
            // Legendas no tema do programa: creme (ou quase preto) e a barra laranja.
            var back = sampled ? Rgb(c.Background) : style.Dark ? Color.FromRgb(0x22, 0x1E, 0x1A) : Color.FromRgb(0xFB, 0xFA, 0xF7);
            var fore = sampled ? Rgb(c.Foreground) : style.Dark ? Color.FromRgb(0xF6, 0xF1, 0xE9) : Color.FromRgb(0x1F, 0x1E, 0x1B);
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
        if (!c.Replaces && !c.Badge && w > 12 && h > 12) RoundCorners(pixels, w, h);
        return pixels;
    }

    // Quantos pixels cortar em cada linha do canto (curva de 5 px).
    private static readonly int[] Corner = { 4, 2, 1, 1 };

    private static void RoundCorners(int[] pixels, int w, int h)
    {
        for (int y = 0; y < Corner.Length; y++)
            for (int x = 0; x < Corner[y]; x++)
                foreach (int row in new[] { y, h - 1 - y })
                    pixels[row * w + x] = pixels[row * w + w - 1 - x] = LayeredWindow.KeyColor;
    }

    public void ClearNow()
    {
        _opening.Clear();
        _timer.Stop();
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

    public void Dispose()
    {
        _timer.Stop();
        _window.Dispose();
    }
}
