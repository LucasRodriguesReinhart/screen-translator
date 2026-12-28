using System.Windows;
using System.Windows.Media;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

/// <summary>
/// Mapa do que esta sendo lido: um retangulo por texto, no lugar e no tamanho dele dentro da
/// area capturada (a area enche a caixa); os que tem legenda na tela ganham o contorno de Luz.
/// Nunca mostra pixels da tela de quem usa o programa.
/// </summary>
public sealed class RegionMap : FrameworkElement
{
    private static readonly DependencyProperty TextProperty = Tone("Text");
    private static readonly DependencyProperty LightProperty = Tone("Light");

    private RectI _area;
    /// <summary>Cada texto lido, e se ele tem legenda na tela.</summary>
    private List<(RectI Bounds, bool Captioned)> _texts = new();

    public RegionMap()
    {
        SetResourceReference(TextProperty, "Padrao");
        SetResourceReference(LightProperty, "Luz");
        ClipToBounds = true;
    }

    private static DependencyProperty Tone(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(RegionMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// A area capturada e os textos lidos dentro dela, nas mesmas coordenadas. Com as legendas escondidas
    /// (captions falso) nenhum ganha o contorno. So redesenha se algo mudou de lugar.
    /// </summary>
    public void Show(RectI area, IReadOnlyList<RegionReport> texts, bool captions = true)
    {
        // "Exibido" e o nome que o motor da a quem tem legenda na tela.
        var now = area.IsEmpty ? new() : texts.Select(t => (t.Bounds, captions && t.Status == "Exibido")).ToList();
        if (area == _area && now.SequenceEqual(_texts)) return;
        _area = area;
        _texts = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_area.IsEmpty) return;
        double sx = ActualWidth / _area.W, sy = ActualHeight / _area.H;
        var light = new Pen((Brush)GetValue(LightProperty), 2);
        foreach (var (bounds, captioned) in _texts)
        {
            // Um texto miudo ainda aparece: nenhum retangulo fica com menos de 5 px.
            var box = new Rect(Math.Round((bounds.X - _area.X) * sx), Math.Round((bounds.Y - _area.Y) * sy),
                Math.Max(5, Math.Round(bounds.W * sx)), Math.Max(5, Math.Round(bounds.H * sy)));
            dc.DrawRectangle((Brush)GetValue(TextProperty), null, box);
            // O contorno fica por dentro.
            if (captioned) dc.DrawRectangle(null, light, Rect.Inflate(box, -1, -1));
        }
    }
}
