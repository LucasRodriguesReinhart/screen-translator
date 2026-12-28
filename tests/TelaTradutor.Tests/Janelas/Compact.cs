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
            var power = (Button)bar.FindName("PowerButton");
            var hide = (Button)bar.FindName("HideButton");
            var expected = new Dictionary<MainWindow.VisualMode, string>
            {
                [MainWindow.VisualMode.Off] = "Desligado", [MainWindow.VisualMode.Starting] = "Preparando", [MainWindow.VisualMode.On] = "Ao vivo",
                [MainWindow.VisualMode.Busy] = "Ao vivo", [MainWindow.VisualMode.Paused] = "Pausado", [MainWindow.VisualMode.Problem] = "Com problema",
            };
            foreach (var mode in Enum.GetValues<MainWindow.VisualMode>())
            {
                bool on = mode != MainWindow.VisualMode.Off, hidden = mode == MainWindow.VisualMode.Busy;
                bar.Update(new MainWindow.Reading(mode, on, false), "titulo", "mensagem", hidden);
                Equal(expected[mode], word.Text, mode.ToString());
                Equal(on ? "pausar" : "jogar", Icon.GetGlyph(power), "botao de ligar em " + mode);
                Equal(hidden ? "olho-cortado" : "olho", Icon.GetGlyph(hide), "botao das legendas em " + mode);
            }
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
