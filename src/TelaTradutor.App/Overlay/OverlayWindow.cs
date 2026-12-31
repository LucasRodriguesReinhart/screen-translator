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

    public (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool breakWords = false, int weight = 600) =>
        OverlayText.Measure(text, fontPx, Math.Max(1, maxWidth), _rightToLeft, breakWords, weight);
}

/// <summary>
/// A letra das legendas, para medir e para desenhar: Inter, no peso do original, a de livro (TextLook.Serif) ou a dos quadrinhos (TextLook.Comic e
/// TextLook.Shout), quando ela tem todos os caracteres; senao a legenda inteira vai na letra do sistema. Nunca duas letras na mesma legenda.
/// </summary>
public static class OverlayText
{
    private static readonly Typeface[] Fallback = Faces(weight => new(
        new FontFamily("Segoe UI, Yu Gothic UI, Microsoft YaHei UI, Malgun Gothic"),
        FontStyles.Normal, FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal));
    private static readonly Typeface[] Brand = Faces(LoadBrand);
    private static readonly Typeface[] Drawn = [Load("Comic Neue", 700), Load("Bangers", 400), LoadBook(400), LoadBook(700)];
    private static readonly bool[] InBrand = Covered(Brand[1]);
    private static readonly bool[][] InDrawn = [.. Drawn.Select(Covered)];

    private static Typeface[] Faces(Func<int, Typeface> load) => [load(400), load(600), load(700)];
    private static Typeface Pick(Typeface[] faces, int weight) => faces[weight < 500 ? 0 : weight < 650 ? 1 : 2];
    private static int Slot(int weight) => weight >= TextLook.Shout ? 4 : weight >= TextLook.Comic ? 3 : (weight & TextLook.Serif) != 0 ? weight < 550 ? 5 : 6 : weight < 500 ? 0 : weight < 650 ? 1 : 2;

    // O que esta na tela continua nela no ciclo seguinte, e o desenho usa a medida que o
    // posicionamento (na thread do motor) acabou de fazer.
    private const int Limit = 4000;
    private static readonly Dictionary<(string Text, float FontPx, int MaxWidth, bool RightToLeft, bool BreakWords, int Weight), Size> Sizes = new();

    // A largura de cada palavra, medida uma vez so em cada peso: nas outras letras ela cresce na mesma proporcao. Quebrar
    // as linhas vira uma conta, em vez de uma composicao de texto do WPF para cada tamanho e largura que se tenta.
    private const int Reference = 64;
    private static readonly Dictionary<string, double>[] Words = [new(), new(), new(), new(), new(), new(), new()];

    /// <param name="Settle">Quanto descer ou subir (ate meio pixel) para a linha de base cair em pixel inteiro: fora dele o pe das letras borra.</param>
    internal readonly record struct Size(int Width, int Height, double Settle);

    private static bool[] Covered(Typeface face)
    {
        var covered = new bool[char.MaxValue + 1];
        if (!face.TryGetGlyphTypeface(out var glyphs)) return covered;
        foreach (int code in glyphs.CharacterToGlyphMap.Keys)
            if (code < covered.Length) covered[code] = true;
        covered['\n'] = covered['\r'] = true;
        return covered;
    }

    /// <summary>
    /// A letra embutida e achada pelos enderecos pack:, que so existem depois da preparacao da classe
    /// Application (aqui pode nao haver nenhuma: testes, thread do motor), e so com o endereco de base
    /// a parte. Sem isso o WPF usa outra letra sem avisar.
    /// </summary>
    internal static Typeface LoadBrand(int weight = 600) => Load("Inter", weight);
    internal static Typeface LoadBook(int weight) => Load("Noto Serif", weight, "FontsLivro");

    private static Typeface Load(string family, int weight, string folder = "Fonts")
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        return new(new FontFamily(new Uri("pack://application:,,,/"), $"/TelaTradutor;component/{folder}/#{family}"),
            FontStyles.Normal, FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal);
    }

    public static bool IsRightToLeft(string language) => language.Split('-')[0] is "ar" or "he" or "fa" or "ur";

    private static bool Embedded(string text) => Has(InBrand, text);

    private static bool Has(bool[] covered, string text)
    {
        foreach (char c in text)
            if (!covered[c]) return false;
        return true;
    }

    /// <summary>A letra pedida, ou a comum se a de livro ou a dos quadrinhos (em negrito) nao tem algum caractere do texto.</summary>
    private static int Known(string text, int weight) => Slot(weight) < 3 || Has(InDrawn[Slot(weight) - 3], text) ? weight : weight < TextLook.Comic ? weight - TextLook.Serif : 700;

    internal static Typeface FaceFor(string text, int weight = 600) =>
        Slot(weight = Known(text, weight)) >= 3 ? Drawn[Slot(weight) - 3] : Pick(Embedded(text) ? Brand : Fallback, weight);

    /// <summary>As letras latinas da Inter nunca passam da propria linha; as de outra letra, e as com dois sinais (vietnamita), podem passar.</summary>
    internal static bool StaysInLine(string text) => Embedded(text) && !IsTall(text);

    private static double WidthOf(ReadOnlySpan<char> word, int weight)
    {
        var known = Words[Slot(weight)].GetAlternateLookup<ReadOnlySpan<char>>();
        if (known.TryGetValue(word, out double width)) return width;
        width = Create(word.ToString(), Reference, 0, Brushes.White, false, weight).WidthIncludingTrailingWhitespace / Reference;
        if (known.Dictionary.Count >= Limit * 4) known.Dictionary.Clear();
        known[word] = width;
        return width;
    }

    /// <summary>
    /// Quebra o texto nas linhas que cabem em <paramref name="maxWidth"/>: nos espacos e depois de hifen ou travessao entre
    /// letras. Uma palavra maior que isso fica sozinha na linha dela, inteira.
    /// </summary>
    /// <param name="mark">Um lugar no texto; na volta, o mesmo lugar no texto quebrado.</param>
    /// <param name="wrapped">Recebe o texto com as quebras; null = so medir.</param>
    private static (double Width, int Lines) Wrap(string text, float fontPx, double maxWidth, int weight, System.Text.StringBuilder? wrapped, ref int mark)
    {
        double limit = maxWidth / fontPx, space = WidthOf(" ", weight), line = 0, widest = 0;
        int lines = 1, moved = mark;
        bool empty = true;
        for (int i = 0; i < text.Length;)
        {
            int gap = i;
            while (i < text.Length && text[i] == ' ') i++;
            int spaces = i - gap;
            if (i == text.Length) break;
            if (text[i] == '\n')
            {
                if (i++ == mark) moved = wrapped?.Length ?? 0;
                wrapped?.Append('\n');
                (line, empty) = (0, true);
                lines++;
                continue;
            }
            int start = i;
            while (i < text.Length && text[i] is not (' ' or '\n'))
                if (text[i++] is '-' or '–' or '—' && i - 2 >= start && char.IsLetter(text[i - 2]) && i < text.Length && char.IsLetter(text[i])) break;
            double width = WidthOf(text.AsSpan(start, i - start), weight), before = spaces * space;
            if (!empty && line + before + width > limit)
            {
                wrapped?.Append('\n');
                (line, before) = (0, 0);
                lines++;
            }
            else wrapped?.Append(' ', spaces);
            if (start == mark) moved = wrapped?.Length ?? 0;
            wrapped?.Append(text, start, i - start);
            line += before + width;
            empty = false;
            widest = Math.Max(widest, line);
        }
        mark = moved;
        return (widest * fontPx, lines);
    }

    /// <summary>
    /// A altura da linha de base dentro de uma linha da letra embutida, em pixel inteiro (fora dele o pe das letras borra) e com lugar
    /// para o acento das maiusculas em cima e para a perna do g embaixo.
    /// </summary>
    internal static double BaseOf(string text, double fontPx, int weight = 600)
    {
        // Do meio da linha ate a base, o acento e a perna: as medidas de cada letra.
        var (half, accent, leg) = Slot(Known(text, weight)) switch { 3 => (0.325, 0.89, 0.21), 4 => (0.351, 0.995, 0.17), 5 or 6 => (0.357, 0.935, 0.24), _ => (0.364, 0.95, 0.217) };
        double line = LayoutEngine.LineOf(fontPx), top = accent * fontPx, bottom = line - leg * fontPx;
        double middle = Math.Round(line / 2 + half * fontPx);
        return middle >= top && middle <= bottom ? middle : Math.Ceiling(top) <= bottom ? Math.Ceiling(top) : Math.Round((top + bottom) / 2);
    }

    /// <summary>O texto com as linhas ja quebradas como a medida as contou.</summary>
    internal static string Lines(string text, float fontPx, int maxWidth, int weight, ref int mark)
    {
        weight = Known(text, weight);
        var wrapped = new System.Text.StringBuilder(text.Length + 8);
        lock (Sizes) Wrap(text, fontPx, maxWidth + 0.01, weight, wrapped, ref mark);
        return wrapped.ToString();
    }

    /// <summary>Escritas com sinais empilhados (arabe, indianas, tailandes, vietnamita): a tinta passa da linha em cima ou embaixo.</summary>
    internal static bool IsTall(string text)
    {
        foreach (char c in text)
            if (c is >= '\u0600' and < '\u2000') return true;
        return false;
    }

    /// <summary>Largura e altura do texto quebrado em maxWidth; uma palavra maior que isso aparece na largura, se nao puder ser partida.</summary>
    public static (int Width, int Height) Measure(string text, float fontPx, int maxWidth, bool rightToLeft, bool breakWords = false, int weight = 600)
    {
        var size = Inspect(text, fontPx, maxWidth, rightToLeft, breakWords, weight);
        return (size.Width, size.Height);
    }

    internal static Size Inspect(string text, float fontPx, int maxWidth, bool rightToLeft, bool breakWords = false, int weight = 600)
    {
        weight = Known(text, weight);
        lock (Sizes)
        {
            if (Sizes.TryGetValue((text, fontPx, maxWidth, rightToLeft, breakWords, weight), out var known)) return known;
            if (Sizes.Count >= Limit) Sizes.Clear();
            if (!breakWords && StaysInLine(text))
            {
                int mark = -1;
                var (width, lines) = Wrap(text, fontPx, maxWidth + 0.01, weight, null, ref mark);
                return Sizes[(text, fontPx, maxWidth, rightToLeft, breakWords, weight)] = new((int)Math.Ceiling(width - 0.01), lines * LayoutEngine.LineOf(fontPx), 0);
            }
            var ft = Create(text, fontPx, maxWidth, Brushes.White, rightToLeft, weight);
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
            // Na largura que o texto ocupou, as linhas quebram nos mesmos lugares.
            if (size.Width < maxWidth) Sizes[(text, fontPx, size.Width, rightToLeft, breakWords, weight)] = size;
            return Sizes[(text, fontPx, maxWidth, rightToLeft, breakWords, weight)] = size;
        }
    }

    /// <summary>
    /// Abre as letras e o compositor de texto do WPF antes da primeira legenda: a frio, isso sozinho segurava a primeira traducao por mais de meio segundo.
    /// </summary>
    public static void WarmUp(string targetLanguage)
    {
        bool rightToLeft = IsRightToLeft(targetLanguage);
        foreach (int weight in (int[])[400, 600, 700, TextLook.Comic, TextLook.Shout, 400 | TextLook.Serif, 700 | TextLook.Serif])
            Inspect("Uma página, não duas.", 24, 160, rightToLeft, breakWords: true, weight);
    }

    private static int LongestWord(string text)
    {
        int longest = 0, run = 0;
        foreach (char c in text) longest = Math.Max(longest, run = c is ' ' or '\n' ? 0 : run + 1);
        return longest;
    }

    public static FormattedText Create(string text, double fontPx, double maxWidth, Brush brush, bool rightToLeft, int weight = 600)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture,
            rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, FaceFor(text, weight), fontPx, brush, null,
            // Display encaixa cada letra na grade de pixels: nos tamanhos comuns o "e" fecha e o espaco some.
            TextFormattingMode.Ideal, 1.0)
        {
            MaxTextWidth = maxWidth,
            Trimming = TextTrimming.None,
        };
        ft.LineHeight = LayoutEngine.LineOf(fontPx);
        return ft;
    }
}

/// <param name="Dark">Legendas que nao copiam o fundo: Escuras em vez de Claras.</param>
/// <param name="Accent">A cor de destaque, nas etiquetas de leitura.</param>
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

    // O original se apaga e a traducao aparece no lugar dele, sem tranco.
    private const double RevealMs = 170;
    private const int RevealLimit = 12; // pagina inteira nova aparece de uma vez
    private readonly List<(int[] From, int[] To, RectI Box, bool Through)> _opening = new();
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
        foreach (var (from, to, box, through) in _opening)
        {
            if (done) _window.Copy(to, box, through);
            else _window.CopyMix(from, to, box, eased, through);
            _window.Invalidate(box);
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
        // E nao se abre de novo: numa pagina que rola, a legenda so anda.
        var standing = _pixels;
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
            if (fresh && animate && !uncovered && !c.Badge && !standing.ContainsKey(Look(c)))
            {
                _opening.Add((CaptionPainter.Ground(c, style), pixels[Look(c)], c.Box, c.Paper != null));
                continue;
            }
            _window.Copy(pixels[Look(c)], c.Box, through: c.Paper != null);
            _window.Invalidate(c.Box);
        }
        _shown = next;
        if (_opening.Count > 0)
        {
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
        return c with
        {
            BlockId = 0, Source = default, Foreground = sampled ? c.Foreground : 0, Outline = sampled ? c.Outline : -1,
            Background = sampled && c.Behind == null ? c.Background : 0,
        };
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
