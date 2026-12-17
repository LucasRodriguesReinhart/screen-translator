using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Escolha entre poucas opcoes com uma pastilha que desliza ate a escolhida. Deitado vira
/// controle segmentado; em pe, a navegacao lateral das configuracoes.
/// </summary>
public sealed class Segmented : Border
{
    private static int _groups;
    private readonly Grid _grid = new();
    private readonly Border _thumb = new() { CornerRadius = new CornerRadius(8) };
    private readonly TranslateTransform _move = new();
    private readonly List<RadioButton> _buttons = new();
    private readonly string _group = "seg" + _groups++;
    private int _selected = -1;

    /// <summary>A pessoa escolheu outra opcao (nao dispara ao definir por codigo).</summary>
    public event Action<int>? Picked;

    public Orientation Orientation { get; set; } = Orientation.Horizontal;

    /// <summary>Opcoes separadas por "|". Um icone pode vir antes do texto: "&#xE7F4;:Tela".</summary>
    public string Items
    {
        get => string.Join("|", _buttons.Select(AutomationProperties.GetName));
        set => Build(value.Split('|'));
    }

    public int Selected
    {
        get => _selected;
        set => Select(value, animate: IsLoaded);
    }

    public Segmented()
    {
        CornerRadius = new CornerRadius(10);
        Child = _grid;
        _thumb.RenderTransform = _move;
        _thumb.HorizontalAlignment = HorizontalAlignment.Left;
        _thumb.VerticalAlignment = VerticalAlignment.Top;
        SizeChanged += (_, _) => Place(false);
    }

    private void Build(string[] items)
    {
        bool flat = Orientation == Orientation.Horizontal;
        if (flat)
        {
            SetResourceReference(BackgroundProperty, "Control");
            Padding = new Thickness(3);
            _thumb.SetResourceReference(BackgroundProperty, "Card");
            _thumb.SetResourceReference(BorderBrushProperty, "Stroke");
            _thumb.BorderThickness = new Thickness(1);
        }
        else _thumb.SetResourceReference(BackgroundProperty, "AccentSoft");

        _grid.Children.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.RowDefinitions.Clear();
        _buttons.Clear();
        _grid.Children.Add(_thumb);
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var parts = items[i].Split(':', 2);
            var text = parts[^1];
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            if (parts.Length == 2)
            {
                var icon = new TextBlock { Text = parts[0], Margin = new Thickness(0, 1, flat ? 7 : 11, 0), FontSize = flat ? 12 : 14, FontWeight = FontWeights.Normal };
                icon.SetResourceReference(StyleProperty, "Icon");
                content.Children.Add(icon);
            }
            content.Children.Add(new TextBlock { Text = text });
            var button = new RadioButton { Content = content, GroupName = _group };
            button.SetResourceReference(StyleProperty, "SegmentButton");
            if (!flat)
            {
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.Padding = new Thickness(12, 0, 10, 0);
                button.Height = 38;
            }
            AutomationProperties.SetName(button, text);
            button.Checked += (_, _) =>
            {
                if (_selected == index) return;
                _selected = index;
                Place(IsLoaded);
                Picked?.Invoke(index);
            };
            if (flat)
            {
                _grid.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(button, i);
            }
            else
            {
                _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(button, i);
            }
            _buttons.Add(button);
            _grid.Children.Add(button);
        }
        if (flat) Grid.SetColumnSpan(_thumb, items.Length);
        else Grid.SetRowSpan(_thumb, items.Length);
        Selected = 0;
    }

    private void Select(int index, bool animate)
    {
        if (index < 0 || index >= _buttons.Count) return;
        _selected = index;
        _buttons[index].IsChecked = true;
        Place(animate);
    }

    private void Place(bool animate)
    {
        if (_selected < 0 || _grid.ActualWidth <= 0) return;
        bool flat = Orientation == Orientation.Horizontal;
        double size = flat ? _grid.ActualWidth / _buttons.Count : _buttons[0].ActualHeight;
        if (size <= 0) return;
        _thumb.Width = flat ? size : _grid.ActualWidth;
        _thumb.Height = flat ? _grid.ActualHeight : size;
        var property = flat ? TranslateTransform.XProperty : TranslateTransform.YProperty;
        if (animate) Motion.To(_move, property, size * _selected, 280, Motion.Sweep);
        else Motion.Set(_move, property, size * _selected);
    }
}
