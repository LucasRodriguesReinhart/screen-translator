using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TelaTradutor.App;

/// <summary>
/// O corte do N como transicao: o conteudo aparece por tras de uma diagonal que desce para
/// a direita (dx/dy = 0,768, a inclinacao do N) e varre da esquerda para a direita.
/// </summary>
public static class Cut
{
    public const double Slope = 0.768;
    private static readonly double Angle = Math.Atan(Slope) * 180 / Math.PI;

    /// <summary>
    /// Recorte cuja borda direita e a diagonal do N: em y = 0 ela fica em x = 0 e desce para a
    /// direita. "move" leva a diagonal para os lados (e pode ser animado).
    /// </summary>
    public static Geometry Edge(double width, double height, TranslateTransform move)
    {
        double lean = Slope * height;
        return new RectangleGeometry(new Rect(-width - lean, 0, width + lean, height))
        {
            Transform = new TransformGroup { Children = { new SkewTransform(Angle, 0), move } },
        };
    }

    public static void Reveal(FrameworkElement element, double ms = 280, IEasingFunction? ease = null)
    {
        // Quem acabou de mudar de conteudo ou de aparecer ainda nao tem o tamanho novo.
        element.UpdateLayout();
        double width = element.ActualWidth, height = element.ActualHeight;
        if (!Motion.Enabled || width <= 0 || height <= 0)
        {
            element.Clip = null;
            return;
        }
        // A diagonal sai de antes da borda esquerda e anda ate descobrir tudo.
        var move = new TranslateTransform(-Slope * height, 0);
        var clip = Edge(width, height, move);
        element.Clip = clip;
        Motion.To(move, TranslateTransform.XProperty, width, ms, ease ?? Motion.Vai, done: () =>
        {
            if (element.Clip == clip) element.Clip = null;
        });
    }
}
