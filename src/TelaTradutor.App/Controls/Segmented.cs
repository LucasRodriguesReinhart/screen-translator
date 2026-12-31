using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Escolha entre poucas opcoes: um trilho cinza e, sobre a escolhida, um polegar que desliza ate a seguinte com mola.
/// Com Tabs serve de abas: letra menor e cada opcao com a largura do seu texto.
/// </summary>
public sealed class Segmented : Grid
{
    private static int _groups;
    private readonly List<RadioButton> _buttons = new();
    private readonly string _group = "seg" + _groups++;
    private readonly TranslateTransform _at = new();
    private string _items = "";
    private bool _applying, _placed;
    private Border? _thumb;
    private Grid? _row;

    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(nameof(Selected), typeof(int), typeof(Segmented),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (o, _) => ((Segmented)o).Apply()));

    /// <summary>A pessoa escolheu outra opcao (nao dispara ao definir por codigo).</summary>
    public event Action<int>? Picked;

    public bool Tabs { get; set; }

    /// <summary>Cada opcao com a largura do seu texto, em vez de dividir a largura toda por igual.</summary>
    public bool Fit { get; set; }

    /// <summary>
    /// O tamanho de dentro de uma linha: opcoes de 44 x 36, com o anel do teclado por dentro. O Tab para
    /// uma vez no conjunto e as setas andam entre as opcoes, para uma lista comprida nao virar tres paradas por linha.
    /// </summary>
    public bool Small { get; set; }

    /// <summary>O que o leitor de tela diz de cada opcao, quando o texto dela sozinho nao diz (um traco).</summary>
    public string? Spoken { get; set; }

    /// <summary>Opcoes separadas por "|". Um icone pode vir antes do texto: "tela:Tela".</summary>
    public string Items
    {
        get => _items;
        set
        {
            _items = value;
            if (IsInitialized) Build();
        }
    }

    public int Selected { get => (int)GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }

    private void Apply()
    {
        if (Selected < 0 || Selected >= _buttons.Count) return;
        _applying = true;
        _buttons[Selected].IsChecked = true;
        _applying = false;
        Place(slide: true);
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        Build();
        IsEnabledChanged += (_, _) => { if (_thumb != null) _thumb.Opacity = IsEnabled ? 1 : .5; };
    }

    /// <summary>Leva o polegar ate a opcao escolhida: deslizando quando ela mudou a vista, de uma vez quando a largura mudou ou a pagina acabou de aparecer.</summary>
    private void Place(bool slide)
    {
        if (_thumb == null || _row == null || Selected < 0 || Selected >= _buttons.Count) return;
        var to = _buttons[Selected];
        if (to.ActualWidth <= 0 || !to.IsArrangeValid) return;
        double x = to.TranslatePoint(default, _row).X;
        if (slide && _placed && IsVisible)
        {
            Motion.To(_at, TranslateTransform.XProperty, x, 400, Motion.Mola);
            Motion.To(_thumb, WidthProperty, to.ActualWidth, 300, Motion.Sai);
        }
        else
        {
            Motion.Set(_at, TranslateTransform.XProperty, x);
            Motion.Set(_thumb, WidthProperty, to.ActualWidth);
        }
        _placed = true;
    }

    /// <summary>As abas apertam o espaco de dentro na janela estreita, para caberem todas.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (Tabs && !double.IsInfinity(constraint.Width))
        {
            Squeeze(null);
            double wide = base.MeasureOverride(constraint with { Width = double.PositiveInfinity }).Width;
            if (wide > constraint.Width && _buttons.Count > 0)
            {
                double side = Math.Max(4, _buttons[0].Padding.Left - (wide - constraint.Width) / _buttons.Count / 2 - .5);
                Squeeze(side);
            }
        }
        return base.MeasureOverride(constraint);
    }

    /// <summary>A folga dos lados de cada opcao; null = a do estilo. O WPF so mede de novo quem tem o Padding trocado se alguem pedir.</summary>
    private void Squeeze(double? side)
    {
        foreach (var button in _buttons)
        {
            var padding = button.Padding;
            if (side is { } room) button.Padding = new Thickness(room, 0, room, 0); else button.ClearValue(Control.PaddingProperty);
            if (button.Padding != padding) button.InvalidateMeasure();
        }
    }

    /// <summary>Com nome, o leitor de tela diz do que e a escolha antes da opcao.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => AutomationProperties.GetName(this).Length > 0 ? new GroupPeer(this) : null;

    private void Build()
    {
        Children.Clear();
        _buttons.Clear();
        _placed = false;
        bool fit = Fit || Small || Tabs;
        var row = _row = new Grid();
        var items = _items.Split('|');
        var spoken = Spoken?.Split('|');
        if (Small)
        {
            Height = 36;
            KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(row, KeyboardNavigationMode.Contained);
        }
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var parts = items[i].Split(':', 2);
            var button = new RadioButton { Content = parts[^1], GroupName = _group };
            button.SetResourceReference(StyleProperty, Tabs ? "Tab" : Small ? "SegmentSmall" : "Segment");
            if (parts.Length == 2) Icon.SetGlyph(button, parts[0]);
            AutomationProperties.SetName(button, spoken?[i] ?? parts[^1]);
            button.Checked += (_, _) =>
            {
                if (_applying || Selected == index) return;
                SetCurrentValue(SelectedProperty, index);
                Picked?.Invoke(index);
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = fit ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            SetColumn(button, i);
            _buttons.Add(button);
            row.Children.Add(button);
        }
        double round = Small ? 10 : 13;
        _thumb = new Border { CornerRadius = new CornerRadius(round - 3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0, RenderTransform = _at, Margin = new Thickness(0, 0, 0, 1) };
        _thumb.SetResourceReference(Border.BackgroundProperty, "Polegar");
        // A sombra e um segundo retangulo, um pixel abaixo: um efeito de sombra custaria uma camada por controle.
        var shade = new Border { CornerRadius = new CornerRadius(round - 3), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = _at, Margin = new Thickness(0, 1, 0, 0), Opacity = .14, Background = Brushes.Black };
        shade.SetBinding(WidthProperty, new System.Windows.Data.Binding(nameof(Width)) { Source = _thumb });
        // O polegar e as opcoes na mesma caixa: a posicao de uma vale para o outro.
        var box = new Grid { Children = { shade, _thumb, row } };
        var track = new Border { CornerRadius = new CornerRadius(round), Padding = new Thickness(3), Child = box, HorizontalAlignment = fit ? HorizontalAlignment.Left : HorizontalAlignment.Stretch };
        track.SetResourceReference(Border.BackgroundProperty, "Campo");
        Children.Add(track);
        row.SizeChanged += (_, _) => Place(slide: false);
        foreach (var button in _buttons) button.SizeChanged += (_, _) => Place(slide: false);
        // Escondida, a opcao mudou sem o polegar andar.
        IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(() => Place(slide: false), System.Windows.Threading.DispatcherPriority.Loaded);
        Apply();
    }
}
