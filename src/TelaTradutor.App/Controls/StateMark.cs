using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TelaTradutor.App;

public enum MarkKind { Off, Live, Working, Attention, Warning, Problem }

/// <summary>
/// Marcador de estado: um ponto, nunca so a cor. Anel = parado, preparando ou por salvar; laranja, como o ponto de
/// gravacao do iOS = ao vivo; cheio da cor escolhida = etapa funcionando; meio cheio = atencao, em espera ou em pausa;
/// amarelo = aviso; vermelho com "!" = com problema. O desenho de cada estado esta em Theme.xaml.
/// </summary>
public sealed class StateMark : Control
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(MarkKind), typeof(StateMark),
        new PropertyMetadata(MarkKind.Off, (o, e) => { if (e.NewValue is MarkKind.Live) ((StateMark)o).Pulse(); }));

    public MarkKind Kind { get => (MarkKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>Ao entrar ao vivo, um anel sai do ponto uma vez.</summary>
    private void Pulse()
    {
        if (!IsVisible || !Motion.Enabled || Template?.FindName("Halo", this) is not UIElement halo) return;
        var scale = new ScaleTransform();
        halo.RenderTransform = scale;
        Motion.To(halo, OpacityProperty, 0, 900, Motion.Sai, from: .55);
        Motion.To(scale, ScaleTransform.ScaleXProperty, 2.8, 900, Motion.Sai, from: 1);
        Motion.To(scale, ScaleTransform.ScaleYProperty, 2.8, 900, Motion.Sai, from: 1);
    }
}
