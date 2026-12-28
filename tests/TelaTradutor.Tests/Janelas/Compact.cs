using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TelaTradutor.App;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A barra compacta, usada por cima do jogo.</summary>
internal static class CompactScenarios
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    public static void Run(Bench bench)
    {
        Test("barra compacta: nao rouba o foco e acompanha o estado", () =>
        {
            // So cria a janela (sem mostrar): visivel, ela voltaria para dentro do monitor.
            var bar = new CompactWindow(new[] { -30000.0, -30000.0 });
            var handle = new WindowInteropHelper(bar).EnsureHandle();
            Assert(handle != IntPtr.Zero, "janela");
            // WS_EX_NOACTIVATE: clicar nela nao tira o foco do jogo.
            Assert(((long)GetWindowLongPtr(handle, -20) & 0x08000000) != 0, "a barra nao pode receber o foco");
            Assert(bar.Topmost && !bar.ShowActivated, "fica por cima e abre sem tomar o foco");

            var word = (TextBlock)bar.FindName("StateText");
            var mark = (StateMark)bar.FindName("Mark");
            var power = (Button)bar.FindName("PowerButton");
            var hide = (Button)bar.FindName("HideButton");
            string Tip(string name) => bar.FindName(name) is KeyTip tip ? tip.Text : ((TextBlock)bar.FindName(name)).Text;
            // Em cada modo: a palavra, o quadrado e o que o botao de ligar faz. No modo Busy as legendas estao escondidas.
            var expected = new Dictionary<MainWindow.VisualMode, (string Word, MarkKind Mark, string Power)>
            {
                [MainWindow.VisualMode.Off] = ("Desligado", MarkKind.Off, "Ligar"),
                [MainWindow.VisualMode.Starting] = ("Preparando", MarkKind.Off, "Cancelar"),
                [MainWindow.VisualMode.On] = ("Ao vivo", MarkKind.Live, "Desligar"),
                [MainWindow.VisualMode.Busy] = ("Escondidas", MarkKind.Live, "Desligar"),
                [MainWindow.VisualMode.Paused] = ("Em pausa", MarkKind.Attention, "Desligar"),
                [MainWindow.VisualMode.Problem] = ("Com problema", MarkKind.Problem, "Desligar"),
            };
            foreach (var mode in Enum.GetValues<MainWindow.VisualMode>())
            {
                bool on = mode != MainWindow.VisualMode.Off, hidden = mode == MainWindow.VisualMode.Busy;
                bar.Update(new MainWindow.Reading(mode, on, mode == MainWindow.VisualMode.Problem), "titulo", "mensagem inteira", hidden);
                Equal(expected[mode].Word, word.Text, mode.ToString());
                Equal(expected[mode].Mark, mark.Kind, "quadrado em " + mode);
                Equal("titulo|mensagem inteira", Tip("TipTitle") + "|" + Tip("TipMessage"), "a dica da palavra traz o titulo e a mensagem inteiros");
                Equal(!on ? "jogar 20" : mode == MainWindow.VisualMode.Starting ? "fechar 16" : "pausar 20", Icon.GetGlyph(power) + " " + Icon.GetGlyphSize(power), "botao de ligar em " + mode);
                Equal(!on, Field.GetLit(power), "so o Ligar acende, em " + mode);
                Equal(expected[mode].Power, Tip("PowerTip"), "dica do botao de ligar em " + mode);
                Equal(hidden ? "olho-cortado" : "olho", Icon.GetGlyph(hide), "botao das legendas em " + mode);
                Equal(mode is not (MainWindow.VisualMode.Off or MainWindow.VisualMode.Starting), hide.IsEnabled, "sem legendas nao ha o que esconder, em " + mode);
                Equal(hidden, Field.GetMarked(hide), "legendas escondidas marcam o botao, em " + mode);
                Equal(hidden ? "Mostrar as legendas" : "Esconder as legendas", Tip("HideTip"), "dica das legendas em " + mode);
            }
            // O motor nao ligou, ou parou de ler com a sessao aberta: o botao volta a ser o de ligar, aceso.
            foreach (bool on in new[] { false, true })
            {
                bar.Update(new MainWindow.Reading(MainWindow.VisualMode.Problem, on, false), "Algo deu errado", "", false);
                Equal("Com problema", word.Text);
                Equal("jogar|Tentar de novo", Icon.GetGlyph(power) + "|" + Tip("PowerTip"), "falhou, sessao aberta: " + on);
                Assert(Field.GetLit(power), "falhou: o botao acende, sessao aberta: " + on);
            }
            Equal(Visibility.Collapsed, ((TextBlock)bar.FindName("TipMessage")).Visibility, "sem mensagem, a dica so tem o titulo");
            var plate = (FrameworkElement)bar.FindName("Root");
            Equal("336 x 44", plate.Width + " x " + plate.Height, "largura fixa: os botoes nao andam quando a palavra muda");
            Equal("44x44|44x44|44x44", string.Join("|", Find<Button>((DependencyObject)bar.Content).Select(b => b.Width + "x" + b.Height)), "alvos inteiros");
            Equal("Abrir a janela", Tip("ExpandTip"));
            Assert(((KeyTip)bar.FindName("PowerTip")).Works && ((KeyTip)bar.FindName("ExpandTip")).Works, "as dicas trazem as teclas");
            int clicks = 0;
            bar.PowerClicked += () => clicks++;
            bar.CaptionsClicked += () => clicks += 10;
            bar.ExpandClicked += () => clicks += 100;
            foreach (var button in Find<Button>((DependencyObject)bar.Content)) Click(button);
            Equal(111, clicks, "os tres botoes avisam a janela principal");
            Pump(60);
            bar.Close();
            bench.NoErrors();
        });

        Test("barra compacta: descansa a 55%, menos em pausa e com problema, e acorda quando o estado muda", () =>
        {
            var bar = new CompactWindow(new[] { -30000.0, -30000.0 });
            var plate = (FrameworkElement)bar.FindName("Root");
            void Say(MainWindow.VisualMode mode) => bar.Update(new MainWindow.Reading(mode, true, mode == MainWindow.VisualMode.Problem), "titulo", "", false);
            Say(MainWindow.VisualMode.On);
            Pump(4600);
            Equal(0.55, Math.Round(plate.Opacity, 2), "4 s sem o mouse");
            Say(MainWindow.VisualMode.Busy);
            Pump(200);
            Equal(0.55, Math.Round(plate.Opacity, 2), "um texto novo nao e mudanca de estado");
            Say(MainWindow.VisualMode.Paused);
            Pump(4600);
            Equal(1.0, plate.Opacity, "em pausa ela volta e fica");
            Say(MainWindow.VisualMode.Problem);
            Pump(4600);
            Equal(1.0, plate.Opacity, "com problema tambem");
            bar.Close();
            bench.NoErrors();
        });

        Test("barra compacta: a dica nao mostra um atalho que outro programa tomou", () =>
        {
            var bar = new CompactWindow(new[] { -30000.0, -30000.0 }, new[] { "Ctrl+Alt+H" });
            Equal("True|False|True", string.Join("|", new[] { "PowerTip", "HideTip", "ExpandTip" }.Select(name => ((KeyTip)bar.FindName(name)).Works)));
            bar.Close();
        });

        Test("barra compacta: a posicao salva fora dos monitores volta para dentro", () =>
        {
            var screens = new Rect(-1920, 0, 3840, 1080);
            string Placed(double x, double y) => FormattableString.Invariant($"{CompactWindow.Inside(new Rect(x, y, 336, 44), screens)}");
            Equal("-1500,300", Placed(-1500, 300), "num monitor a esquerda do principal ela fica onde estava");
            Equal("1584,12", Placed(3000, 12), "o monitor da direita foi desligado");
            Equal("-1920,0", Placed(-5000, -90), "acima e a esquerda de tudo");
            Equal("0,1036", Placed(0, 4000), "abaixo de tudo");
            Equal("0,0", FormattableString.Invariant($"{CompactWindow.Inside(new Rect(50, 50, 336, 44), new Rect(0, 0, 200, 30))}"), "sem lugar, vale o canto de cima a esquerda");
            Equal(0.55, CompactWindow.RestOpacity, "em repouso ela continua visivel");
        });
    }
}
