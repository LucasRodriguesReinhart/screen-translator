using System.Windows;
using TelaTradutor.App;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class CompactRender
{
    public static void Run(Sheet sheet)
    {
        var compact = new CompactWindow(null);
        // Em volta da barra, um pouco do "jogo" para o corte aparecer.
        var bar = Detach(compact, 336 + 32, 44 + 32, Game);
        bar.Padding = new Thickness(16);
        var states = new (MainWindow.Reading Reading, bool Hidden)[]
        {
            (new(MainWindow.VisualMode.Off, false, false), false),
            (new(MainWindow.VisualMode.Starting, true, false), false),
            (new(MainWindow.VisualMode.On, true, false), false),
            (new(MainWindow.VisualMode.On, true, false), true),
            (new(MainWindow.VisualMode.Paused, true, false), false),
            (new(MainWindow.VisualMode.Problem, true, true), false),
            // O motor nao ligou: o botao de ligar volta, aceso.
            (new(MainWindow.VisualMode.Problem, false, false), false),
        };
        for (int i = 0; i < states.Length; i++)
        {
            compact.Update(states[i].Reading, "titulo", "mensagem", states[i].Hidden);
            Pump(200);
            sheet.Shot($"compacta-{i + 1}", bar);
        }
    }
}
