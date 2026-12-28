using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

public enum MarkKind { Off, Starting, Live, Working, Attention, Warning, Problem }

/// <summary>
/// Marcador de estado da marca: um quadrado, nunca so a cor. Contorno = parado; a Luz entrando
/// pelo corte do N = preparando; cheio de Luz = ao vivo; cheio de Tinta = etapa funcionando;
/// meio cheio de Tinta = atencao ou em pausa; Cobre = aviso; Coral = com problema. O desenho de
/// cada estado esta em Theme.xaml.
/// </summary>
public sealed class StateMark : Control
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(MarkKind), typeof(StateMark));

    public MarkKind Kind { get => (MarkKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
}
