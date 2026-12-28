using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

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
    /// direita. "move" leva a diagonal para os lados (e pode ser animado). Com "rest", o outro lado dela.
    /// </summary>
    public static Geometry Edge(double width, double height, TranslateTransform move, bool rest = false)
    {
        double lean = Slope * height;
        return new RectangleGeometry(new Rect(rest ? 0 : -width - lean, 0, width + lean, height))
        {
            Transform = new TransformGroup { Children = { new SkewTransform(Angle, 0), move } },
        };
    }

    /// <summary>
    /// Fotografa como o elemento esta agora, para o corte seguinte mostrar isso do outro lado da diagonal.
    /// "before" ocupa o mesmo lugar que o elemento.
    /// </summary>
    public static void Keep(FrameworkElement element, Rectangle before)
    {
        // Duas trocas no mesmo instante (reiniciar desliga e liga): a do meio ninguem viu, vale a foto que ja ha.
        if (before.Visibility == Visibility.Visible && element.Clip is { } started && started.Bounds.Right < .5) return;
        element.Clip = null;
        element.UpdateLayout();
        if (!Motion.Enabled || element.ActualWidth <= 0 || element.ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(element);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        picture.Render(element);
        picture.Freeze();
        // Os botoes do pe ficam presos a direita: se a largura mudar, e por esse lado que os dois se alinham.
        before.Fill = new ImageBrush(picture) { Stretch = Stretch.None, AlignmentX = AlignmentX.Right };
        before.Visibility = Visibility.Visible;
    }

    public static void Reveal(FrameworkElement element, double ms = 280, IEasingFunction? ease = null, Rectangle? before = null)
    {
        // Quem acabou de mudar de conteudo ou de aparecer ainda nao tem o tamanho novo.
        element.UpdateLayout();
        double width = element.ActualWidth, height = element.ActualHeight;
        if (!Motion.Enabled || width <= 0 || height <= 0)
        {
            element.Clip = null;
            Forget(before);
            return;
        }
        // A diagonal sai de antes da borda esquerda e anda ate descobrir tudo.
        var move = new TranslateTransform(-Slope * height, 0);
        var clip = Edge(width, height, move);
        element.Clip = clip;
        if (before != null) before.Clip = Edge(width, height, move, rest: true);
        Motion.To(move, TranslateTransform.XProperty, width, ms, ease ?? Motion.Vai, done: () =>
        {
            if (element.Clip != clip) return;
            element.Clip = null;
            Forget(before);
        });
    }

    private static void Forget(Rectangle? before)
    {
        if (before == null) return;
        before.Visibility = Visibility.Collapsed;
        before.Fill = null;
    }
}
