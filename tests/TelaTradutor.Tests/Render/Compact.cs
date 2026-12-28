using System.Windows;
using TelaTradutor.App;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class CompactRender
{
    public static void Run(Sheet sheet)
    {
        var compact = new CompactWindow(null);
        // A barra tem o tamanho do que mostra; em volta, um pouco do "jogo" para o corte aparecer.
        var bar = Detach(compact, 0, 0, Game);
        bar.Padding = new Thickness(16);
        bar.Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        (bar.Width, bar.Height) = (bar.Child.DesiredSize.Width + 32, bar.Child.DesiredSize.Height + 32);
        var states = new[]
        {
            (new MainWindow.Reading(MainWindow.VisualMode.Off, false, false), false),
            (new MainWindow.Reading(MainWindow.VisualMode.On, true, false), false),
            (new MainWindow.Reading(MainWindow.VisualMode.Problem, true, true), false),
            (new MainWindow.Reading(MainWindow.VisualMode.On, true, false), true),
        };
        for (int i = 0; i < states.Length; i++)
        {
            compact.Update(states[i].Item1, "titulo", "mensagem", states[i].Item2);
            Pump(200);
            sheet.Shot($"compacta-{i + 1}", bar);
        }
    }
}
