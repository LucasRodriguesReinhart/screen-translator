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
            // Nos esbocos o mouse esta no botao das legendas do terceiro.
            ((System.Windows.Controls.Button)compact.FindName("HideButton")).SetValue(ComponentRender.MouseOver, i == 2);
            Pump(200);
            sheet.Shot($"compacta-{i + 1}", bar);
        }
        // Sem ninguem mexer.
        compact.Update(states[2].Reading, "titulo", "mensagem", false);
        Pump(4600);
        sheet.Shot("compacta-8", bar);
    }
}
