using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;

namespace TelaTradutor.App.Overlay;

/// <summary>Mede o texto com a mesma fonte usada para desenhar (pixels fisicos).</summary>
public sealed class WpfTextMeasurer : ITextMeasurer
{
    private readonly bool _rightToLeft;
    public WpfTextMeasurer(string targetLanguage) => _rightToLeft = OverlayText.IsRightToLeft(targetLanguage);

    public (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool breakWords = false) =>
        OverlayText.Measure(text, fontPx, Math.Max(1, maxWidth), _rightToLeft, breakWords);
}

/// <summary>
/// A letra das legendas, para medir e para desenhar: Archivo 600 quando ela tem todos os
/// caracteres; senao a legenda inteira vai na letra do sistema. Nunca duas letras na mesma legenda.
/// </summary>
public static class OverlayText
{
    private static readonly Typeface Fallback = new(
        new FontFamily("Segoe UI, Yu Gothic UI, Microsoft YaHei UI, Malgun Gothic"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Brand = LoadBrand();
    private static readonly bool[] InBrand = new bool[char.MaxValue + 1];

    // O que esta na tela continua nela no ciclo seguinte, e o desenho usa a medida que o
    // posicionamento (na thread do motor) acabou de fazer.
    private const int Limit = 4000;
    private static readonly Dictionary<(string Text, float FontPx, int MaxWidth, bool RightToLeft, bool BreakWords), Size> Sizes = new();

    /// <param name="Settle">Quanto descer ou subir (ate meio pixel) para a linha de base cair em pixel inteiro: fora dele o pe das letras borra.</param>
    internal readonly record struct Size(int Width, int Height, double Settle);

    static OverlayText()
    {
        if (!Brand.TryGetGlyphTypeface(out var glyphs)) return;
        foreach (int code in glyphs.CharacterToGlyphMap.Keys)
            if (code < InBrand.Length) InBrand[code] = true;
        InBrand['\n'] = InBrand['\r'] = true;
    }

    /// <summary>
    /// A letra embutida e achada pelos enderecos pack:, que so existem depois da preparacao da classe
    /// Application (aqui pode nao haver nenhuma: testes, thread do motor), e so com o endereco de base
    /// a parte. Sem isso o WPF usa outra letra sem avisar.
    /// </summary>
    internal static Typeface LoadBrand()
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        return new(new FontFamily(new Uri("pack://application:,,,/"), "/TelaTradutor;component/Fonts/#Archivo SemiBold"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    }

    public static bool IsRightToLeft(string language) => language.Split('-')[0] is "ar" or "he" or "fa" or "ur";

    internal static Typeface FaceFor(string text)
    {
        foreach (char c in text)
            if (!InBrand[c]) return Fallback;
        return Brand;
    }

    /// <summary>As letras do Archivo nunca passam da propria linha; as outras podem passar.</summary>
    internal static bool StaysInLine(string text) => FaceFor(text) == Brand;

    /// <summary>Escritas com sinais empilhados (arabe, indianas, tailandes, vietnamita): a tinta passa da linha em cima ou embaixo.</summary>
    internal static bool IsTall(string text)
    {
        foreach (char c in text)
            if (c is >= '\u0600' and < '\u2000') return true;
        return false;
    }

    /// <summary>Largura e altura do texto quebrado em maxWidth; uma palavra maior que isso aparece na largura, se nao puder ser partida.</summary>
    public static (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool rightToLeft, bool breakWords = false)
    {
        var size = Inspect(text, fontPx, maxWidth, rightToLeft, breakWords);
        return (size.Width, size.Height);
    }

    internal static Size Inspect(string text, float fontPx, int maxWidth, bool rightToLeft, bool breakWords = false)
    {
        lock (Sizes)
        {
            if (Sizes.TryGetValue((text, fontPx, maxWidth, rightToLeft, breakWords), out var known)) return known;
            var ft = Create(text, fontPx, maxWidth, Brushes.White, rightToLeft);
            // Palavra maior que a largura: informa a largura real, para o layout rejeitar, e a altura
            // sem parti-la. Achar essa largura custa outra medicao; so acontece com palavra que pode
            // mesmo nao caber.
            if (!breakWords && LongestWord(text) * fontPx * 1.5 > maxWidth && Math.Ceiling(ft.MinWidth) is var word && word > maxWidth) ft.MaxTextWidth = word;
            var size = new Size((int)Math.Ceiling(ft.WidthIncludingTrailingWhitespace), (int)Math.Ceiling(ft.Height), Math.Round(ft.Baseline) - ft.Baseline);
            if (IsTall(text))
            {
                double bottom = ft.Height + ft.OverhangAfter + size.Settle;
                size = size with { Height = Math.Max(size.Height, (int)(Math.Ceiling(bottom) - Math.Floor(bottom - ft.Extent))) };
            }
            if (Sizes.Count >= Limit) Sizes.Clear();
            // Na largura que o texto ocupou, as linhas quebram nos mesmos lugares.
            if (size.Width < maxWidth) Sizes[(text, fontPx, size.Width, rightToLeft, breakWords)] = size;
            return Sizes[(text, fontPx, maxWidth, rightToLeft, breakWords)] = size;
        }
    }

    private static int LongestWord(string text)
    {
        int longest = 0, run = 0;
        foreach (char c in text) longest = Math.Max(longest, run = c is ' ' or '\n' ? 0 : run + 1);
        return longest;
    }

    public static FormattedText Create(string text, double fontPx, double maxWidth, Brush brush, bool rightToLeft)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture,
            rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, FaceFor(text), fontPx, brush, null,
            // Display encaixa cada letra na grade de pixels: nos tamanhos comuns o "e" fecha e o espaco some.
            TextFormattingMode.Ideal, 1.0)
        {
            MaxTextWidth = maxWidth,
            Trimming = TextTrimming.None,
        };
        ft.LineHeight = Math.Ceiling(fontPx * 1.22);
        return ft;
    }
}

/// <param name="Dark">Legendas que nao copiam o fundo: Escuras (Noite) em vez de Claras.</param>
/// <param name="Accent">A luz da marca, na barra das legendas abaixo do original e nas etiquetas de leitura.</param>
public readonly record struct CaptionStyle(double Opacity, bool MatchColors = true, bool RightToLeft = false, bool Dark = false,
    AccentColor Accent = AccentColor.Blue)
{
    public static CaptionStyle From(AppSettings s) =>
        new(s.BackgroundOpacity, s.MatchColors, OverlayText.IsRightToLeft(s.TargetLanguage), s.CaptionTheme == CaptionTheme.Dark, s.Accent);
}

/// <summary>
/// Camada de legendas sobre um monitor: ignora o mouse, nunca recebe foco e fica
/// fora das capturas de tela (senao o programa leria as proprias legendas).
/// Deve ser usada na thread da interface.
/// </summary>
public sealed class OverlayWindow : IDisposable
{
    private readonly LayeredWindow _window;
    private Dictionary<Caption, int[]> _pixels = new(); // pelo aspecto: ver Look
    private List<Caption> _shown = new();
    private CaptionStyle _style = new(-1);
    private RectI _bounds;

    // Legendas novas se abrem no sentido da leitura, com o corte do N.
    private const double RevealMs = 150;
    private const int RevealLimit = 12; // pagina inteira nova aparece de uma vez
    private readonly List<(int[] Pixels, RectI Box)> _opening = new();
    private double _opened;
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
    internal void Open(double progress)
    {
        bool done = progress >= 1;
        double eased = done ? 1 : 1 - Math.Pow(1 - progress, 3);
        foreach (var (pixels, box) in _opening)
            _window.Invalidate(_window.CopyCut(pixels, box, _opened, eased, _style.RightToLeft));
        _opened = eased;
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
            _pixels.Clear();
        }

        var next = captions.Where(c => !c.Box.IsEmpty).Select(c => Visible(c, style)).ToList();
        var keep = next.ToHashSet();
        var before = restyle ? new HashSet<Caption>() : _shown.ToHashSet();
        var removed = _shown.Where(c => restyle || !keep.Contains(c)).ToList();
        foreach (var c in removed)
        {
            _window.Fill(c.Box, LayeredWindow.KeyColor);
            _window.Invalidate(c.Box);
        }

        // Quem so mudou de lugar aproveita o desenho que ja tinha.
        var pixels = new Dictionary<Caption, int[]>();
        var missing = new List<Caption>();
        foreach (var look in next.Select(Look))
            if (!pixels.ContainsKey(look))
            {
                if (!_pixels.TryGetValue(look, out var known)) missing.Add(look);
                pixels[look] = known!;
            }
        var painted = CaptionPainter.Paint(missing, style);
        for (int i = 0; i < painted.Length; i++) pixels[missing[i]] = painted[i];
        _pixels = pixels;

        animate &= next.Count(c => !before.Contains(c)) <= RevealLimit;
        foreach (var c in next)
        {
            bool fresh = !before.Contains(c);
            // Recompoe tambem as que ficam por baixo de uma area que acabou de ser apagada.
            bool uncovered = removed.Any(r => r.Box.Intersects(c.Box));
            if (!fresh && !uncovered) continue;
            // Texto que so mudou no mesmo lugar troca direto: abrir de novo pareceria piscar.
            if (fresh && animate && !uncovered && !c.Badge)
            {
                _opening.Add((pixels[Look(c)], c.Box));
                continue;
            }
            _window.Copy(pixels[Look(c)], c.Box);
            _window.Invalidate(c.Box);
        }
        _shown = next;
        if (_opening.Count > 0)
        {
            _opened = 0;
            _clock.Restart();
            Open(0.12);
            _timer.Start();
        }
        if (_shown.Count > 0) _window.Show(); else _window.Hide();
    }

    /// <summary>A legenda so com o que aparece: outro bloco, ou uma cor de fundo que ninguem usa, nao e motivo para redesenhar.</summary>
    private static Caption Visible(Caption c, CaptionStyle style)
    {
        bool sampled = c.Replaces && style.MatchColors && !c.Badge;
        return c with { BlockId = 0, Source = default, Background = sampled ? c.Background : 0, Foreground = sampled ? c.Foreground : 0 };
    }

    /// <summary>O aspecto, sem o lugar.</summary>
    private static Caption Look(Caption c) => c with { Box = new RectI(0, 0, c.Box.W, c.Box.H) };

    /// <summary>Desenha uma legenda opaca e devolve os pixels 0x00RRGGBB.</summary>
    internal static int[] Rasterize(Caption c, CaptionStyle style) => CaptionPainter.Paint(new[] { c }, style)[0];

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
        }
        _window.Hide();
    }

    public void Dispose()
    {
        _timer.Stop();
        _window.Dispose();
    }
}
