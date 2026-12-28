using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

public enum MarkKind { Off, Starting, Live, Working, Paused, Warning, Problem }

/// <summary>
/// Marcador de estado da marca: um quadrado. Contorno = parado; cheio de Luz = ao vivo;
/// cheio de Tinta = etapa funcionando; Cobre = atencao; Coral = com problema. O desenho
/// de cada estado esta em Theme.xaml.
/// </summary>
public sealed class StateMark : Control
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(MarkKind), typeof(StateMark));

    public MarkKind Kind { get => (MarkKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
}
