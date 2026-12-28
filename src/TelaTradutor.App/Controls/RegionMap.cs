using System.Windows;
using System.Windows.Media;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>
/// Mapa do que esta sendo lido: um retangulo por texto, no lugar dele dentro do monitor
/// capturado; os que tem legenda na tela ganham o contorno de Luz. Nunca mostra pixels da
/// tela de quem usa o programa.
/// </summary>
public sealed class RegionMap : FrameworkElement
{
    private static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(Brush), typeof(RegionMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty LightProperty = DependencyProperty.Register("Light", typeof(Brush), typeof(RegionMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private Snapshot? _snapshot;

    public RegionMap()
    {
        SetResourceReference(TextProperty, "Linha");
        SetResourceReference(LightProperty, "Luz");
        ClipToBounds = true;
    }

    public void Show(Snapshot snapshot)
    {
        _snapshot = snapshot;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_snapshot is not { Regions.Count: > 0 } s) return;
        // Sem monitor conhecido, a moldura do mapa e o que foi lido.
        var area = s.Monitor?.Bounds ?? s.Regions.Select(r => r.Bounds).Aggregate((a, b) =>
            RectI.FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
        if (area.W <= 0 || area.H <= 0) return;
        double sx = ActualWidth / area.W, sy = ActualHeight / area.H;
        var pen = new Pen((Brush)GetValue(LightProperty), 2);
        foreach (var region in s.Regions)
        {
            var box = new Rect(Math.Round((region.Bounds.X - area.X) * sx), Math.Round((region.Bounds.Y - area.Y) * sy),
                Math.Max(4, Math.Round(region.Bounds.W * sx)), Math.Max(3, Math.Round(region.Bounds.H * sy)));
            dc.DrawRectangle((Brush)GetValue(TextProperty), null, box);
            if (region.Status != "Exibido") continue; // o nome que o motor da a quem tem legenda na tela
            box.Inflate(4, 4);
            dc.DrawRectangle(null, pen, box);
        }
    }
}
