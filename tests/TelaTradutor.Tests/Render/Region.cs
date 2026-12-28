using System.Windows;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>O seletor de regiao por cima do jogo: "scale" e a escala do monitor (a foto sai em pixels de 100%).</summary>
internal static class RegionRender
{
    public static void Run(Sheet sheet)
    {
        void Shot(string name, bool dark, Rect? drag, double scale = 1)
        {
            const int w = GameScene.Width, h = GameScene.Height;
            var monitor = new MonitorInfo(@"\\.\DISPLAY1", new RectI(0, 0, (int)(w * scale), (int)(h * scale)), true, scale);
            var selector = new RegionSelectorWindow(monitor);
            var region = Detach(selector, w, h, new ImageBrush(GameScene.Bitmap(w, h, new GameScene(dark).Draw)));
            Layout(region);
            if (drag is { } area)
            {
                selector.Press(area.TopLeft);
                selector.Drag(area.BottomRight);
            }
            Pump(60);
            sheet.Shot(name, region);
        }
        Shot("regiao-1-inicio", true, null);
        Shot("regiao-2-arrastando", true, new Rect(130, 150, 640, 360));
        Shot("regiao-3-pequena-no-alto", true, new Rect(34, 14, 48, 30));
        Shot("regiao-4-jogo-claro", false, new Rect(130, 340, 700, 176));
        Shot("regiao-5-tela-inteira", false, new Rect(0, 0, GameScene.Width, GameScene.Height));
        Shot("regiao-6-escala-150", true, new Rect(130, 150, 640, 300), scale: 1.5);
        Shot("regiao-7-canto-de-baixo", false, new Rect(0, 400, 380, 140));
    }
}
