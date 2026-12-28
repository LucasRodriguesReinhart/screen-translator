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
            string Tip(string name) => ((TextBlock)bar.FindName(name)).Text;
            // Em cada modo: a palavra, o quadrado e o que o botao de ligar faz. No modo Busy as legendas estao escondidas.
            var expected = new Dictionary<MainWindow.VisualMode, (string Word, MarkKind Mark, string Power)>
            {
                [MainWindow.VisualMode.Off] = ("Desligado", MarkKind.Off, "Ligar"),
                [MainWindow.VisualMode.Starting] = ("Preparando", MarkKind.Starting, "Cancelar"),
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
                Equal(on ? "pausar" : "jogar", Icon.GetGlyph(power), "botao de ligar em " + mode);
                Equal(!on, Field.GetLit(power), "so o Ligar acende, em " + mode);
                Equal(expected[mode].Power, Tip("PowerTip"), "dica do botao de ligar em " + mode);
                Equal(hidden ? "olho-cortado" : "olho", Icon.GetGlyph(hide), "botao das legendas em " + mode);
                Equal(hidden, Field.GetMarked(hide), "legendas escondidas marcam o botao, em " + mode);
                Equal(hidden ? "Mostrar as legendas" : "Esconder as legendas", Tip("HideTip"), "dica das legendas em " + mode);
            }
            // O motor nao ligou: o botao volta a ser o de ligar, aceso.
            bar.Update(new MainWindow.Reading(MainWindow.VisualMode.Problem, false, false), "Algo deu errado", "", false);
            Equal("Com problema", word.Text);
            Equal("jogar|Tentar de novo", Icon.GetGlyph(power) + "|" + Tip("PowerTip"), "falhou ao ligar");
            Assert(Field.GetLit(power), "falhou ao ligar: o botao acende");
            Equal(Visibility.Collapsed, ((TextBlock)bar.FindName("TipMessage")).Visibility, "sem mensagem, a dica so tem o titulo");
            var plate = (FrameworkElement)bar.FindName("Root");
            Equal("336 x 44", plate.Width + " x " + plate.Height, "largura fixa: os botoes nao andam quando a palavra muda");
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
    }
}
