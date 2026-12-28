using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// O corte do N como transicao: o conteudo aparece por tras de uma diagonal que desce para
/// a direita (dx/dy = 0,768, a inclinacao do N) e varre da esquerda para a direita.
/// </summary>
public static class Cut
{
    public const double Slope = 0.768;
    private static readonly double Angle = Math.Atan(Slope) * 180 / Math.PI;

    public static void Reveal(FrameworkElement element, double ms = 280)
    {
        // Quem acabou de mudar de conteudo ou de aparecer ainda nao tem o tamanho novo.
        element.UpdateLayout();
        double width = element.ActualWidth, height = element.ActualHeight, lean = Slope * height;
        if (!Motion.Enabled || width <= 0 || height <= 0)
        {
            element.Clip = null;
            return;
        }
        // Um retangulo inclinado cuja borda direita e o corte; ele anda ate cobrir tudo.
        var move = new TranslateTransform(-lean, 0);
        var clip = new RectangleGeometry(new Rect(-width - lean, 0, width + lean, height))
        {
            Transform = new TransformGroup { Children = { new SkewTransform(Angle, 0), move } },
        };
        element.Clip = clip;
        Motion.To(move, TranslateTransform.XProperty, width, ms, Motion.Vai, done: () =>
        {
            if (element.Clip == clip) element.Clip = null;
        });
    }
}
