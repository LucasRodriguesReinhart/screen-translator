using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>Os tempos de uma etapa e o eixo em que sao desenhados, tudo em milissegundos.</summary>
public readonly record struct Pace(double Median, double P95, double Scale, double Step);

/// <summary>
/// A faixa de uma etapa na aba Desempenho: eixo de 0 ate Scale, com um risco de 1 px a cada
/// Step; barra de 10 px ate a mediana e, dela, um traco de 2 px ate o p95, fechado por um
/// risco de 2 x 10. Nada aqui acende.
/// </summary>
public sealed class PaceBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(Pace), typeof(PaceBar),
        new FrameworkPropertyMetadata(default(Pace), FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty InkProperty = Tone("Ink");
    private static readonly DependencyProperty LineProperty = Tone("Line");

    public PaceBar()
    {
        SetResourceReference(InkProperty, "Tinta");
        SetResourceReference(LineProperty, "Linha");
    }

    public Pace Value
    {
        get => (Pace)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    private static DependencyProperty Tone(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(PaceBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        var pace = Value;
        // O ultimo risco ocupa o ultimo pixel da faixa.
        double length = ActualWidth - 1;
        if (pace.Scale <= 0 || pace.Step <= 0 || length <= 0) return;
        double perMs = length / pace.Scale;
        var line = (Brush)GetValue(LineProperty);
        // Os riscos descem ate a divisoria de baixo: de uma linha para a outra parecem um traco so.
        for (double ms = 0; ms <= pace.Scale; ms += pace.Step) dc.DrawRectangle(line, null, new Rect(Math.Round(ms * perMs), 0, 1, ActualHeight + 1));

        var ink = (Brush)GetValue(InkProperty);
        double top = Math.Round((ActualHeight - 10) / 2);
        double median = Math.Max(2, Math.Round(pace.Median * perMs)), end = Math.Max(median + 2, Math.Round(pace.P95 * perMs));
        dc.DrawRectangle(ink, null, new Rect(0, top, median, 10));
        dc.DrawRectangle(ink, null, new Rect(median, top + 4, end - median, 2));
        dc.DrawRectangle(ink, null, new Rect(end - 2, top, 2, 10));
    }
}
