using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Desenha um icone na cor do texto de quem o contem. Aceso, ganha a cor escolhida pela pessoa.
/// </summary>
public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(Icon),
        new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LitProperty = DependencyProperty.Register(nameof(Lit), typeof(bool), typeof(Icon),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LightProperty = DependencyProperty.Register("Light", typeof(Brush), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Icone de um botao: o modelo do botao desenha o que for pedido aqui.</summary>
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached("Glyph", typeof(string), typeof(Icon));
    public static readonly DependencyProperty GlyphSizeProperty = DependencyProperty.RegisterAttached("GlyphSize", typeof(double), typeof(Icon), new PropertyMetadata(20.0));

    public static string? GetGlyph(DependencyObject o) => (string?)o.GetValue(GlyphProperty);
    public static void SetGlyph(DependencyObject o, string? value) => o.SetValue(GlyphProperty, value);
    public static double GetGlyphSize(DependencyObject o) => (double)o.GetValue(GlyphSizeProperty);
    public static void SetGlyphSize(DependencyObject o, double value) => o.SetValue(GlyphSizeProperty, value);

    public string? Kind { get => (string?)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    /// <summary>Lado em pixels: 16 (botoes da janela, tabelas), 20 (menu, botoes, campos) ou 24.</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public bool Lit { get => (bool)GetValue(LitProperty); set => SetValue(LitProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public Icon()
    {
        IsHitTestVisible = false;
        SetResourceReference(LightProperty, "LuzTexto");
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext dc)
    {
        if (Kind is not { Length: > 0 } kind) return;
        var drawing = Icons.Get(kind);
        var ink = Lit ? (Brush)GetValue(LightProperty) : Foreground;
        dc.PushTransform(new ScaleTransform(Size / 24, Size / 24));
        if (drawing.Stroke != null)
        {
            // O traco nao afina na mesma medida que o icone: num de 16 ele sumiria.
            var pen = new Pen(ink, Math.Max(1.75, 30 / Size)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, drawing.Stroke);
        }
        if (drawing.Fill != null) dc.DrawGeometry(ink, null, drawing.Fill);
        dc.Pop();
    }
}
