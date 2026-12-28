using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;

namespace TelaTradutor.App;

/// <summary>
/// Escolha entre poucas opcoes. Normal: o segmentado da marca, com contorno de 1,5 px e a
/// escolhida cheia de Tinta. Com Tabs: abas de texto, a atual com a barra acesa embaixo.
/// </summary>
public sealed class Segmented : Grid
{
    private static int _groups;
    private readonly List<RadioButton> _buttons = new();
    private readonly string _group = "seg" + _groups++;
    private string _items = "";
    private bool _applying;
    private Border? _outline;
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

    /// <summary>Opcoes separadas por "|". Um icone da marca pode vir antes do texto: "tela:Tela".</summary>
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
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        Build();
        IsEnabledChanged += (_, _) => ShowEnabled();
    }

    /// <summary>Todo desabilitado, o contorno e as divisorias tambem apagam; com uma opcao so, ficam como estao.</summary>
    private void ShowEnabled()
    {
        if (_outline == null) return;
        string line = IsEnabled ? "Tinta" : "Linha";
        _outline.SetResourceReference(Border.BorderBrushProperty, line);
        foreach (var button in _buttons) button.SetResourceReference(Control.BorderBrushProperty, line);
    }

    /// <summary>O vao entre as abas: 26 px, ou 20 na janela estreita (a pagina tem 280 px a menos que a janela).</summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (!Tabs || _row == null || !info.WidthChanged) return;
        double gap = info.NewSize.Width < MainWindow.NarrowWidth - 280 ? 20 : 26;
        for (int i = 1; i < _row.ColumnDefinitions.Count - 1; i += 2) _row.ColumnDefinitions[i].MaxWidth = gap;
    }

    /// <summary>Com nome, o leitor de tela diz do que e a escolha antes da opcao.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => AutomationProperties.GetName(this).Length > 0 ? new GroupPeer(this) : null;

    private void Build()
    {
        Children.Clear();
        _buttons.Clear();
        if (Small) Height = 36;
        var row = _row = new Grid { HorizontalAlignment = Fit || Small ? HorizontalAlignment.Left : HorizontalAlignment.Stretch };
        var items = _items.Split('|');
        var spoken = Spoken?.Split('|');
        if (Small)
        {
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
            if (!Tabs && i > 0) button.BorderThickness = new Thickness(1.5, 0, 0, 0);
            AutomationProperties.SetName(button, spoken?[i] ?? parts[^1]);
            button.Checked += (_, _) =>
            {
                if (_applying || Selected == index) return;
                SetCurrentValue(SelectedProperty, index);
                Picked?.Invoke(index);
            };
            // Entre as abas, um espaco que so encolhe alem do normal quando nem assim elas cabem.
            if (Tabs && i > 0) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = 26 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = Tabs || Fit || Small ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            SetColumn(button, row.ColumnDefinitions.Count - 1);
            _buttons.Add(button);
            row.Children.Add(button);
        }
        if (Tabs)
        {
            // O que sobra da largura fica depois da ultima aba.
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var line = new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
            line.SetResourceReference(Shape.FillProperty, "Linha");
            Children.Add(line);
        }
        Children.Add(row);
        if (!Tabs)
        {
            var outline = _outline = new Border { BorderThickness = new Thickness(1.5), IsHitTestVisible = false, HorizontalAlignment = row.HorizontalAlignment };
            // Com a largura do texto, o contorno acompanha a fileira de opcoes.
            if (Fit || Small) outline.SetBinding(WidthProperty, new System.Windows.Data.Binding(nameof(ActualWidth)) { Source = row });
            Children.Add(outline);
            ShowEnabled();
        }
        Apply();
    }
}
