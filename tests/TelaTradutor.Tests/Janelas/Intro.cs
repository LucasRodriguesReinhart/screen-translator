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
        Test("icone do programa: nove tamanhos, azul de cantos redondos com o a branco e o til laranja", () =>
        {
            using var stream = Application.GetResourceStream(new Uri("/TelaTradutor;component/app.ico", UriKind.Relative)).Stream;
            var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            Equal("16 20 24 32 40 48 64 128 256", string.Join(" ", frames.Select(f => f.PixelWidth).Order()), "tamanhos");
            foreach (var frame in frames)
            {
                int size = frame.PixelWidth;
                var pixels = new int[size * size];
                new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
                Color At(double x, double y) => pixels[(int)(y * size) * size + (int)(x * size)] is var p ? Color.FromArgb((byte)(p >> 24), (byte)(p >> 16), (byte)(p >> 8), (byte)p) : default;
                Assert(At(0, 0).A < 40, $"{size}: canto redondo");
                Assert(At(.5, .06) is { A: 255, R: < 90, B: > 200 }, $"{size}: azul em cima");
                double[] Rows(Func<Color, bool> like, double from, double to) => Enumerable.Range(0, 100).Where(y => Enumerable.Range((int)(from * 100), (int)((to - from) * 100)).Any(x => like(At(x / 100.0, y / 100.0)))).Select(y => y / 100.0).ToArray();
                var tilde = Rows(c => c is { R: > 220, G: > 90 and < 190, B: < 120 }, .2, .8);
                var letter = Rows(c => c is { R: > 225, G: > 225, B: > 235 }, .2, .8);
                Assert(tilde.Length > 0 && letter.Length > 30, $"{size}: o a branco e o til laranja");
                Assert(tilde.Average() < letter.Average() - .2, $"{size}: o til fica em cima da letra");
            }
        });

        Test("abertura: nas cores da empresa em qualquer cor do programa, branca no tema claro e escura no escuro", () =>
        {
            foreach (var (theme, ground, ink) in new[] { (AppTheme.Light, "#FFFFFFFF", "#FF05081A"), (AppTheme.Dark, "#FF05081A", "#FFFFFFFF") })
            {
                ThemeManager.Apply(theme, AccentColor.Coral);
                var (window, root, intro) = Covered(1.8);
                try
                {
                    // Com a marca inteira na tela so existem tres cores: o fundo, o desenho e a luz do N.
                    intro.Seek(1.79);
                    root.UpdateLayout();
                    var shot = new RenderTargetBitmap(940, 600, 96, 96, PixelFormats.Pbgra32);
                    shot.Render(intro);
                    var pixels = new int[940 * 600];
                    shot.CopyPixels(pixels, 940 * 4, 0);
                    var most = pixels.GroupBy(p => p).OrderByDescending(g => g.Count()).Take(3).Select(g => "#" + g.Key.ToString("X8")).ToList();
                    Equal(ground, most[0], theme + ": fundo");
                    Assert(most.Contains(ink) && most.Contains("#FF2A4DFF"), theme + ": " + string.Join(" ", most));
                }
                finally
                {
                    window.Close();
                    ThemeManager.Apply(AppTheme.Light, AccentColor.Blue);
                }
            }
            bench.NoErrors();
        });

        Test("abertura: 1,8 s na primeira vez, 1,0 s depois, e nunca quando ha motivo para nao aparecer", () =>
        {
            double? Length(Action<AppSettings>? prepare = null, bool motion = true, bool called = false)
            {
                var settings = new AppSettings();
                prepare?.Invoke(settings);
                return IntroLayer.Length(settings, motion, called);
            }
            Equal<double?>(1.8, Length(), "primeira vez");
            Equal<double?>(1.0, Length(s => s.IntroSeen = true), "ja vista");
            Equal<double?>(null, Length(s => s.ShowIntro = false), "desligada nos Ajustes");
            Equal<double?>(null, Length(motion: false), "animacoes reduzidas, no programa ou no Windows");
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
            Assert(!intro.HasAnimatedProperties && !intro.Played, "nao toca");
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
