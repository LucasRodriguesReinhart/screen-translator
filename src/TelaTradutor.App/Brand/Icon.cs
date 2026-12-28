using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Desenha um icone da marca na cor do texto de quem o contem. Aceso, a parte de luz ganha
/// a cor Luz; apagado, o icone inteiro fica em uma cor.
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
        SetResourceReference(LightProperty, "Luz");
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext dc)
    {
        if (Kind is not { Length: > 0 } kind) return;
        var drawing = Icons.Get(kind);
        dc.PushGuidelineSet(drawing.Guides(Size / 24));
        dc.PushTransform(new ScaleTransform(Size / 24, Size / 24));
        dc.DrawGeometry(Foreground, null, drawing.Base);
        if (drawing.Light != null) dc.DrawGeometry(Lit ? (Brush)GetValue(LightProperty) : Foreground, null, drawing.Light);
        dc.Pop();
        dc.Pop();
    }
}
