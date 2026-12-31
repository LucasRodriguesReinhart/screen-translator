using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// O desenho da previa enquanto nada e lido: uma pagina com linhas de texto. Preparando, as linhas ganham a cor
/// uma a uma, do jeito que a traducao toma o lugar do original.
/// </summary>
public sealed class Sketch : FrameworkElement
{
    // Cada paragrafo: a largura de cada linha, em partes da largura do texto.
    private static readonly double[][] Paragraphs = { new[] { .46 }, new[] { 1.0, .94, .98, .62 }, new[] { .97, 1.0, .4 } };
    private const int Lines = 8;
    private const double Period = 2.2;

    private static readonly DependencyProperty DimProperty = Drawn<Brush?>("Dim", null);
    private static readonly DependencyProperty LightProperty = Drawn<Brush?>("Light", null);
    private static readonly DependencyProperty SheetProperty = Drawn<Brush?>("Sheet", null);
    private static readonly DependencyProperty TimeProperty = Drawn("Time", 0.0);

    private bool _walking;

    public Sketch()
    {
        SetResourceReference(DimProperty, "Padrao");
        SetResourceReference(LightProperty, "Luz");
        SetResourceReference(SheetProperty, "Fundo");
        ClipToBounds = true;
        IsHitTestVisible = false;
        // Nada roda escondido.
        IsVisibleChanged += (_, _) => Run();
    }

    private static DependencyProperty Drawn<T>(string name, T initial) => DependencyProperty.Register(name, typeof(T), typeof(Sketch),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>As linhas ganham a cor em roda (com as animacoes desligadas, a primeira metade fica acesa).</summary>
    public bool Walking
    {
        get => _walking;
        set
        {
            if (value == _walking) return;
            _walking = value;
            Run();
            InvalidateVisual();
        }
    }

    private void Run()
    {
        if (_walking && IsVisible && Motion.Enabled)
            BeginAnimation(TimeProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromSeconds(Period)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        else BeginAnimation(TimeProperty, null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        // A folha sai por baixo do quadro, como uma pagina aberta mais comprida que ele.
        double unit = height / 10.5, page = Math.Min(width * .62, height * 1.05), left = (width - page) / 2, top = unit * 1.2;
        dc.DrawRoundedRectangle((Brush)GetValue(SheetProperty), null, new Rect(left, top, page, height), unit * .7, unit * .7);
        double inset = page * .11, text = page - 2 * inset, y = top + unit * 1.35, bar = unit * .46;
        var (dim, light) = ((Brush)GetValue(DimProperty), (Brush)GetValue(LightProperty));
        // O tempo corre pelas linhas; no ultimo quarto elas voltam todas ao cinza.
        double time = (double)GetValue(TimeProperty), reach = !_walking ? 0 : Motion.Enabled ? time / .7 * Lines : Lines / 2, fade = time > .82 ? Math.Max(0, 1 - (time - .82) / .14) : 1;
        int line = 0;
        foreach (var paragraph in Paragraphs)
        {
            foreach (double share in paragraph)
            {
                var full = new Rect(left + inset, y, text * share, bar);
                dc.DrawRoundedRectangle(dim, null, full, bar / 2, bar / 2);
                double done = Math.Clamp(reach - line, 0, 1);
                if (done > 0)
                {
                    dc.PushOpacity(fade);
                    dc.DrawRoundedRectangle(light, null, new Rect(full.X, full.Y, Math.Max(bar, full.Width * done), bar), bar / 2, bar / 2);
                    dc.Pop();
                }
                line++;
                y += unit;
            }
            y += unit * .55;
        }
    }
}
