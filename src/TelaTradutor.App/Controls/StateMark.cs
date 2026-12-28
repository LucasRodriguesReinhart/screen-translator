using System.Windows;
using System.Windows.Controls;

namespace TelaTradutor.App;

public enum MarkKind { Off, Live, Working, Attention, Warning, Problem }

/// <summary>
/// Marcador de estado da marca: um quadrado, nunca so a cor. Contorno = parado, preparando ou por
/// salvar; cheio de Luz com contorno = ao vivo; cheio de Tinta = etapa funcionando; meio cheio de
/// Tinta = atencao, em espera ou em pausa; Cobre = aviso; Coral = com problema. O desenho de cada
/// estado esta em Theme.xaml.
/// </summary>
public sealed class StateMark : Control
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(MarkKind), typeof(StateMark));

    public MarkKind Kind { get => (MarkKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
}
