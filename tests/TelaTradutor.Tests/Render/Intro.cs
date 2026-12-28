using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>A abertura: oito instantes do movimento da marca (nos 1,8 s da primeira vez) e tres do corte que revela a janela.</summary>
internal static class IntroRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open();
        Pump(500);
        var intro = window.Cover(IntroLayer.First);
        int number = 0;
        void At(double seconds, string? name = null)
        {
            intro.Seek(seconds);
            sheet.Shot(name ?? "abertura-" + ++number, host);
        }
        foreach (double seconds in new[] { 0.1, 0.3, 0.6, 0.8, 1.0, 1.3, 1.6, 1.8 }) At(seconds);
        // Os instantes em que o corte andou 25%, 50% e 80% do caminho.
        foreach (double part in new[] { 0.25, 0.5, 0.8 }) At(IntroLayer.First + IntroLayer.Reveal * When(part));

        // O N segue a luz escolhida.
        ThemeManager.Apply(sheet.Theme, AccentColor.Coral);
        At(1.8, "abertura-coral");
        ThemeManager.Apply(sheet.Theme, AccentColor.Blue);

        if (sheet.Theme == AppTheme.Light) Measure(intro, host);
        intro.Finish();

        // O meio do caminho de Ligar (principal-22): o botao e o titulo a meio corte e a linha acesa no pe.
        window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
        Layout(host);
        Halfway((FrameworkElement)window.FindName("Power"));
        Halfway((FrameworkElement)((FrameworkElement)((ContentControl)window.FindName("Host")).Content).FindName("TitleText"));
        Motion.Set((TranslateTransform)window.FindName("SparkShift"), TranslateTransform.XProperty, (host.Width - 160) / 2);
        sheet.Shot("ligar-meio", host);
        window.Show(Snapshot.Idle(EngineState.Off, ""));
        Pump(400);
    }

    private static void Halfway(FrameworkElement element)
    {
        if (element.Clip is not { } clip) return; // animacoes desligadas no Windows
        Motion.Set((TranslateTransform)((TransformGroup)clip.Transform).Children[1], TranslateTransform.XProperty, (element.ActualWidth - Cut.Slope * element.ActualHeight) / 2);
    }

    /// <summary>Em que fracao do tempo a curva do corte chega a esta fracao do caminho.</summary>
    private static double When(double part)
    {
        double low = 0, high = 1;
        for (int i = 0; i < 40; i++)
        {
            double middle = (low + high) / 2;
            if (Motion.Vai.Ease(middle) < part) low = middle; else high = middle;
        }
        return low;
    }

    /// <summary>
    /// Quanto custa um quadro, a 60 por segundo do comeco ao fim: a parte da linha da interface (a conta e as
    /// formas) e o desenho inteiro da camada feito pelo processador. Na tela quem pinta e a placa de video.
    /// </summary>
    private static void Measure(IntroLayer intro, FrameworkElement host)
    {
        var bitmap = new RenderTargetBitmap((int)host.Width, (int)host.Height, 96, 96, PixelFormats.Pbgra32);
        var build = new List<double>();
        var paint = new List<double>();
        for (int round = 0; round < 4; round++)
            for (double t = 0; t < IntroLayer.First + IntroLayer.Reveal; t += 1 / 60.0)
            {
                long start = Stopwatch.GetTimestamp();
                intro.Seek(t);
                host.UpdateLayout();
                double built = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                bitmap.Render(intro);
                if (round == 0) continue; // aquecimento
                build.Add(built);
                paint.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds - built);
            }
        static string Line(List<double> list)
        {
            list.Sort();
            return $"mediana {list[list.Count / 2]:F2} ms, p95 {list[(int)(list.Count * .95)]:F2} ms, pior {list[^1]:F2} ms";
        }
        Console.WriteLine($"abertura, {build.Count} quadros: interface {Line(build)}; pintura pelo processador {Line(paint)}");
    }
}
