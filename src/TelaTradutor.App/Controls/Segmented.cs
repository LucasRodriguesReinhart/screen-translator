using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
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
    private int _selected;

    /// <summary>A pessoa escolheu outra opcao (nao dispara ao definir por codigo).</summary>
    public event Action<int>? Picked;

    public bool Tabs { get; set; }

    /// <summary>Cada opcao com a largura do seu texto, em vez de dividir a largura toda por igual.</summary>
    public bool Fit { get; set; }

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

    public int Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            if (value >= 0 && value < _buttons.Count) _buttons[value].IsChecked = true;
        }
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        Build();
    }

    /// <summary>Com nome, o leitor de tela diz do que e a escolha antes da opcao.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => AutomationProperties.GetName(this).Length > 0 ? new GroupPeer(this) : null;

    private void Build()
    {
        Children.Clear();
        _buttons.Clear();
        var row = new Grid { HorizontalAlignment = Fit ? HorizontalAlignment.Left : HorizontalAlignment.Stretch };
        var items = _items.Split('|');
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var parts = items[i].Split(':', 2);
            var button = new RadioButton { Content = parts[^1], GroupName = _group };
            button.SetResourceReference(StyleProperty, Tabs ? "Tab" : "Segment");
            if (parts.Length == 2) Icon.SetGlyph(button, parts[0]);
            if (!Tabs && i > 0) button.BorderThickness = new Thickness(1.5, 0, 0, 0);
            AutomationProperties.SetName(button, parts[^1]);
            button.Checked += (_, _) =>
            {
                if (_selected == index) return;
                _selected = index;
                Picked?.Invoke(index);
            };
            // Entre as abas, um espaco de 26 px que so encolhe quando a janela aperta.
            if (Tabs && i > 0) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = 26 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = Tabs || Fit ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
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
            var outline = new Border { BorderThickness = new Thickness(1.5), IsHitTestVisible = false, HorizontalAlignment = row.HorizontalAlignment };
            outline.SetResourceReference(Border.BorderBrushProperty, "Tinta");
            // Com a largura do texto, o contorno acompanha a fileira de opcoes.
            if (Fit) outline.SetBinding(WidthProperty, new System.Windows.Data.Binding(nameof(ActualWidth)) { Source = row });
            Children.Add(outline);
        }
        Selected = Math.Clamp(_selected, 0, _buttons.Count - 1);
    }
}
