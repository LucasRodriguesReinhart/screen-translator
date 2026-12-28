using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

internal static class RegionRender
{
    public static void Run(Sheet sheet)
    {
        var selector = new RegionSelectorWindow(new MonitorInfo(@"\\.\DISPLAY1", new RectI(0, 0, 1280, 720), true, 1));
        var region = Detach(selector, 1280, 720, Game);
        Pump(200);
        sheet.Shot("regiao-1", region);
    }
}
