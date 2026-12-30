using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>O que fica fora da janela: marcar regiao e as janelas soltas do programa (listas, dicas, menus).</summary>
internal static class OutsideScenarios
{
    /// <summary>Um seletor que nunca vira janela, sobre um monitor inventado.</summary>
    private static (RegionSelectorWindow Selector, List<bool> Done) Selector(RectI monitor, double scale)
    {
        var selector = new RegionSelectorWindow(new MonitorInfo(@"\\.\DISPLAY2", monitor, false, scale));
        var done = new List<bool>();
        selector.Done = done.Add;
        RenderPreview.Layout(RenderPreview.Detach(selector, monitor.W / scale, monitor.H / scale));
        return (selector, done);
    }

    private static string Label(RegionSelectorWindow selector) =>
        Find<TextBlock>((DependencyObject)selector.Content).Single(t => t.Text.Contains('×') || t.Text.StartsWith("Arraste mais")).Text;

    public static void Run(Bench bench)
    {
        Test("marcar regiao: pixels fisicos do monitor, com qualquer escala e origem", () =>
        {
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                var (selector, done) = Selector(new RectI(-2560, 200, 2560, 1440), scale);
                // Do canto de baixo a direita para o de cima a esquerda: a ordem nao importa.
                selector.Press(new Point(840 / scale, 560 / scale));
                selector.Drag(new Point(400 / scale, 300 / scale));
                selector.Drag(new Point(200 / scale, 200 / scale));
                Equal("640 × 360", Label(selector), $"etiqueta a {scale:P0}");
                Equal(0, done.Count, "nada decidido antes de soltar");
                selector.Release(new Point(200 / scale, 200 / scale));
                Equal(new RectI(200, 200, 640, 360), selector.Selection!.Value, $"regiao a {scale:P0}");
                Assert(done.SequenceEqual(new[] { true }), "encerra uma vez");
            }
        });

        Test("marcar regiao: menos de 64 px nao marca nada e deixa tentar de novo", () =>
        {
            var (selector, done) = Selector(new RectI(0, 0, 1920, 1080), 1);
            selector.Drag(new Point(500, 500));
            selector.Release(new Point(500, 500));
            selector.Press(new Point(100, 100));
            selector.Drag(new Point(163, 400));
            Equal("Arraste mais um pouco", Label(selector));
            var plate = (Border)Find<TextBlock>((DependencyObject)selector.Content).Single(t => t.Text.StartsWith("Arraste mais")).Parent;
            Equal(((SolidColorBrush)bench.App.FindResource("Placa")).Color, ((SolidColorBrush)plate.Background).Color, "etiqueta apagada");
            selector.Release(new Point(163, 400));
            Assert(selector.Selection == null && done.Count == 0 && plate.Visibility == Visibility.Collapsed, "volta ao comeco");
            selector.Press(new Point(100, 100));
            selector.Drag(new Point(164, 164));
            Equal(((SolidColorBrush)bench.App.FindResource("Luz")).Color, ((SolidColorBrush)plate.Background).Color, "etiqueta acesa quando serve");
            selector.Release(new Point(164, 164));
            Equal(new RectI(100, 100, 64, 64), selector.Selection!.Value);
        });

        Test("marcar regiao: nao passa das bordas e chega ao ultimo pixel", () =>
        {
            var (selector, _) = Selector(new RectI(1920, 0, 1920, 1080), 1.5);
            selector.Press(new Point(-20, 300));
            selector.Release(new Point(1919 / 1.5, 5000));
            Equal(new RectI(0, 450, 1920, 630), selector.Selection!.Value);
        });

        Test("marcar regiao: contorno e cantoneiras por fora, em pixels inteiros, e por dentro na borda da tela", () =>
        {
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75 })
            {
                var area = new RectI(200, 100, 640, 360);
                var frame = RegionSelectorWindow.Frame(area, 1920, 1080, scale);
                Rect Pixels(Rect r) => new(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale);
                int thick = (int)Math.Round(4 * scale);
                var bounds = Pixels(frame.Bounds);
                Assert(Math.Abs(bounds.X - (200 - thick)) < 0.01 && Math.Abs(bounds.Right - (840 + thick)) < 0.01, $"limites a {scale:P0}: {bounds}");
                bool White(double x, double y) => frame.FillContains(new Point((x + 0.5) / scale, (y + 0.5) / scale));
                Assert(!White(200, 100) && !White(839, 459) && !White(500, 100), "dentro da area nada e desenhado");
                Assert(White(500, 99) && White(199, 99) && White(200 - thick, 100 - thick) && !White(500, 100 - thick), "contorno fino e canto grosso");
            }
            var full = RegionSelectorWindow.Frame(new RectI(0, 0, 1920, 1080), 1920, 1080, 1);
            Assert(full.Bounds == new Rect(0, 0, 1920, 1080), "na tela inteira o contorno continua a vista: " + full.Bounds);
        });

        Test("janelas do programa: listas, dicas e menus tambem contam, e deixam de contar ao fechar", () =>
        {
            OwnWindows.Watch();
            int Counted() => DesktopInfo.OwnWindows().Count(w => w.Bounds.X == -30000 && w.Bounds.Y == -30000);
            Equal(0, Counted(), "antes");
            var window = Away(new Window { Width = 200, Height = 100, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize });
            window.Show();
            Pump(60);
            Equal(1, Counted(), "janela");
            window.Close();
            Equal(0, Counted(), "janela fechada");

            // O conteudo de cada uma numa janela do Windows igual a que o WPF cria, longe dos monitores: aberta de
            // verdade, ela seria empurrada para dentro da tela. O aviso de abertura e dado aqui.
            void Check(FrameworkElement content, Action opened)
            {
                const int visiblePopup = unchecked((int)0x90000000), noActivateToolWindow = 0x08000080;
                using (new HwndSource(new HwndSourceParameters("lista", 200, 100)
                       { PositionX = -30000, PositionY = -30000, WindowStyle = visiblePopup, ExtendedWindowStyle = noActivateToolWindow }) { RootVisual = content })
                {
                    opened();
                    opened();
                    Equal(1, Counted(), content.GetType().Name);
                }
                Equal(0, Counted(), content.GetType().Name + " fechada");
            }
            var tip = new ToolTip { Content = "Dica" };
            Check(tip, () => tip.RaiseEvent(new RoutedEventArgs(ToolTip.OpenedEvent)));
            var menu = new ContextMenu { Items = { new MenuItem { Header = "Copiar" } } };
            Check(menu, () => menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent)));

            var box = new ComboBox { Style = (Style)bench.App.FindResource(typeof(ComboBox)) };
            box.ApplyTemplate();
            var popup = (System.Windows.Controls.Primitives.Popup)box.Template.FindName("PART_Popup", box);
            Assert(OwnWindows.GetCounted(popup), "a lista suspensa do tema avisa quando abre");
            bench.NoErrors();
        });
    }
}
