using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App;
using TelaTradutor.Core;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A abertura: quando aparece, a conta do movimento da marca, como e pulada e o que sobra dela (nada).</summary>
internal static class IntroScenarios
{
    /// <summary>
    /// A conta do video da marca (marca.md, secao 8) feita fora do programa, em segundos dos 1,8:
    /// topo da haste do L, fim do pe, os tres trechos do N e o nome.
    /// </summary>
    private static readonly double[][] Brand =
    {
        new[] { 0.1, 114.0463, 33, 0, 0, 0, 0 },
        new[] { 0.3, 13.6934, 33, 0, 0, 0, 0 },
        new[] { 0.6, 0, 113.6818, 0, 0, 0, 0 },
        new[] { 0.8, 0, 120, 0.1675, 0, 0, 0 },
        new[] { 1.0, 0, 120, 1, 0.8095, 0, 0 },
        new[] { 1.2, 0, 120, 1, 1, 0.9578, 0.0697 },
        new[] { 1.3, 0, 120, 1, 1, 1, 0.5295 },
        new[] { 1.6, 0, 120, 1, 1, 1, 0.9939 },
        new[] { 1.8, 0, 120, 1, 1, 1, 1 },
    };

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr w, IntPtr l);

    private static double Area(Geometry geometry) => geometry.GetArea(1e-4, ToleranceType.Absolute);

    private static double Outside(Geometry part, Geometry whole) =>
        Area(Geometry.Combine(part, whole, GeometryCombineMode.Exclude, null, 1e-4, ToleranceType.Absolute));

    /// <summary>Uma janela longe dos monitores com um conteudo qualquer, coberta pela abertura.</summary>
    private static (Window Window, Grid Root, IntroLayer Intro) Covered(double motion)
    {
        var root = new Grid { Children = { new Button { Content = "embaixo" } } };
        var window = Away(new Window { Content = root, Width = 940, Height = 600, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize });
        var intro = new IntroLayer(window, root, motion);
        window.Show();
        Pump(60);
        return (window, root, intro);
    }

    private static KeyEventArgs Press(Window window, Key key)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        window.RaiseEvent(press);
        return press;
    }

    private static void Gone(Grid root, IntroLayer intro, string why)
    {
        Assert(!root.Children.Contains(intro) && VisualTreeHelper.GetParent(intro) == null, why + ": a camada saiu da janela");
        Assert(!intro.HasAnimatedProperties, why + ": nenhum relogio andando");
    }

    public static void Run(Bench bench)
    {
        Test("icone do programa: nove tamanhos, com o L branco e o N aceso em pixel inteiro sobre Noite", () =>
        {
            using var stream = Application.GetResourceStream(new Uri("/TelaTradutor;component/app.ico", UriKind.Relative)).Stream;
            var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            Equal("16 20 24 32 40 48 64 128 256", string.Join(" ", frames.Select(f => f.PixelWidth).Order()), "tamanhos");
            foreach (var frame in frames)
            {
                int size = frame.PixelWidth, side = size switch { 16 => 16, 20 => 16, 24 => 20, 32 => 28, 40 => 32, 48 => 40, 64 => 54, _ => size * 5 / 8 };
                var pixels = new int[size * size];
                new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
                int At(int x, int y) => pixels[((size - side) / 2 + y) * size + (size - side) / 2 + x] & 0xFFFFFF;
                // Na primeira linha: a haste do L, o N logo em seguida e, na ponta, a outra haste dele. Sem meio-tom na borda.
                int stem = Enumerable.Range(0, side).TakeWhile(x => At(x, 0) == 0xFFFFFF).Count();
                Assert(Math.Abs(stem - side * (side <= 32 ? 30 : 33) / 120.0) <= .5, $"{size}: haste do L de {stem}");
                Assert(At(stem, 0) == 0x2A4DFF && At(side - 1, 0) == 0x2A4DFF, $"{size}: N encostado no L");
                int foot = Enumerable.Range(0, side).TakeWhile(y => At(side - 1, side - 1 - y) == 0xFFFFFF).Count();
                Assert(Math.Abs(foot - side * (side <= 32 ? 30 : 31) / 120.0) <= .5 && At(side - 1, side - 1 - foot) == 0x2A4DFF, $"{size}: pe do L de {foot}");
                if (size > side) Assert((pixels[0] & 0xFFFFFF) == 0x05081A, $"{size}: quadrado Noite");
            }
        });

        Test("abertura: 1,8 s na primeira vez, 1,0 s depois, e nunca quando ha motivo para nao aparecer", () =>
        {
            double? Length(Action<AppSettings>? prepare = null, bool motion = true, WindowState state = WindowState.Normal, bool called = false)
            {
                var settings = new AppSettings();
                prepare?.Invoke(settings);
                return IntroLayer.Length(settings, motion, state, called);
            }
            Equal<double?>(1.8, Length(), "primeira vez");
            Equal<double?>(1.0, Length(s => s.IntroSeen = true), "ja vista");
            Equal<double?>(1.8, Length(state: WindowState.Maximized), "maximizada");
            Equal<double?>(null, Length(s => s.ShowIntro = false), "desligada nos Ajustes");
            Equal<double?>(null, Length(motion: false), "animacoes reduzidas, no programa ou no Windows");
            Equal<double?>(null, Length(state: WindowState.Minimized), "nasce minimizada");
            Equal<double?>(null, Length(called: true), "aberta de novo por outra copia");
        });

        Test("abertura: a conta do movimento e a do video da marca", () =>
        {
            foreach (var row in Brand)
            {
                var frame = IntroFrame.At(row[0] / 1.8);
                var values = new[] { frame.Top, frame.Foot, frame.Left, frame.Diagonal, frame.Right, frame.Name };
                for (int i = 0; i < values.Length; i++)
                    Assert(Math.Abs(values[i] - row[i + 1]) < 1e-3, $"{row[0]} s, valor {i}: {values[i]}, na marca {row[i + 1]}");
                Assert(Outside(frame.L(), Logo.SymbolL) < .01 && Outside(frame.N(), Logo.SymbolN) < .01, $"{row[0]} s: nada passa do contorno do logo");
            }
            var end = IntroFrame.At(1);
            Assert(Outside(Logo.SymbolL, end.L()) < .01, "no fim o L e o do logo");
            // A inclinacao arredondada da conta (0,742) deixa fora 0,17 dos 5 mil da area do N: um pixel na janela.
            Assert(Outside(Logo.SymbolN, end.N()) < .3, "no fim o N e o do logo");
            Assert(Outside(Logo.BlockStudios, IntroLayer.NameClip(1)) < .1, "no fim o nome esta inteiro");
            Assert(IntroLayer.NameClip(0).FillContains(Logo.BlockStudios) == false && Outside(Logo.BlockStudios, IntroLayer.NameClip(0)) > Area(Logo.BlockStudios) - 5, "no comeco nao ha nome");
        });

        Test("abertura: o corte mostra a janela a esquerda da diagonal, que ja aceita o mouse, com o bloco uma haste adiante", () =>
        {
            var (window, root, intro) = Covered(1.0);
            try
            {
                bool Covers(double x, double y) => ReferenceEquals(root.InputHitTest(new Point(x, y)), intro);
                intro.Seek(0.5);
                foreach (var (x, y) in new[] { (5.0, 5.0), (930, 20), (470, 300), (5, 595) }) Assert(Covers(x, y), $"coberta em {x}, {y}");
                foreach (double u in new[] { 0.35, 0.5, 0.6 })
                {
                    intro.Seek(1 + 0.5 * u);
                    Pump(30);
                    double edge = (940 + 0.768 * 600) * Motion.Vai.Ease(u) - 0.768 * 600;
                    foreach (double y in new[] { 20.0, 300, 580 })
                    {
                        double x = edge + 0.768 * y;
                        if (x is > 4 and < 936) Assert(!Covers(x - 3, y) && Covers(x + 3, y), $"a borda no avanco {u}, em y = {y}");
                    }
                }
            }
            finally { window.Close(); }
            bench.NoErrors();
        });

        Test("abertura: toca sozinha ate o fim e se tira da janela", () =>
        {
            var (window, root, intro) = Covered(0.3);
            try
            {
                int finished = 0;
                intro.Finished += () => finished++;
                intro.Play();
                Pump(150);
                Assert(root.Children.Contains(intro) && intro.HasAnimatedProperties, "andando");
                Pump(1200);
                Gone(root, intro, "fim");
                Equal(1, finished, "avisos de fim");
                intro.Play();
                Assert(!intro.HasAnimatedProperties, "depois do fim nao volta a tocar");
                Assert(!Press(window, Key.Enter).Handled, "a tecla volta a ser da janela");
            }
            finally { window.Close(); }
            bench.NoErrors();
        });

        Test("abertura: a janela que o Windows abre minimizada nao guarda a abertura para depois", () =>
        {
            var root = new Grid();
            var window = Away(new Window { Content = root });
            var intro = new IntroLayer(window, root, 1.0);
            // A janela nao chega a aparecer: so recebe o aviso do Windows.
            SendMessageW(new WindowInteropHelper(window).EnsureHandle(), 0x0005, 1, IntPtr.Zero);
            Equal(WindowState.Minimized, window.WindowState);
            Gone(root, intro, "minimizada");
            intro.Play();
            Assert(!intro.HasAnimatedProperties, "nao toca");
            window.Close();
        });

        Test("abertura: clique, tecla e esconder a janela pulam na hora", () =>
        {
            foreach (var (why, act) in new (string, Action<Window, IntroLayer>)[]
            {
                ("clique", (_, intro) => intro.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent })),
                ("tecla", (window, _) => Assert(Press(window, Key.Enter).Handled, "a tecla que pula nao aperta nada embaixo")),
                ("tecla durante o corte", (window, intro) => { intro.Seek(1.2); Assert(!Press(window, Key.Tab).Handled, "a janela ja aparece: a tecla e dela"); }),
                ("esconder", (window, _) => window.Hide()),
            })
            {
                var (window, root, intro) = Covered(1.0);
                try
                {
                    int finished = 0;
                    intro.Finished += () => finished++;
                    intro.Play();
                    Pump(80);
                    act(window, intro);
                    Gone(root, intro, why);
                    Pump(60);
                    Equal(1, finished, why + ": avisos de fim");
                }
                finally { window.Close(); }
            }
            bench.NoErrors();
        });
    }
}
