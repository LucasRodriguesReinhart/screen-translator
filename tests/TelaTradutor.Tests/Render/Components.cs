using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;

namespace TelaTradutor.Tests.Render;

/// <summary>As folhas de componentes: cada peca em cada estado, no vazio e na moldura.</summary>
internal static class ComponentRender
{
    private static readonly DependencyPropertyKey Over = Key(typeof(UIElement), "IsMouseOverPropertyKey"), Down = Key(typeof(ButtonBase), "IsPressedPropertyKey"),
        HighlightedKey = Key(typeof(ComboBoxItem), "IsHighlightedPropertyKey");

    internal static DependencyPropertyKey Highlighted => HighlightedKey;
    internal static DependencyPropertyKey MouseOver => Over;

    /// <summary>O WPF so deixa o proprio mouse mudar estes estados; para a foto parada, a chave interna.</summary>
    private static DependencyPropertyKey Key(Type owner, string name)
    {
        for (var type = owner; type != null; type = type.BaseType)
            if (type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) is { } field) return (DependencyPropertyKey)field.GetValue(null)!;
        throw new MissingFieldException(owner.Name, name);
    }

    private static T Styled<T>(T element, string? style) where T : FrameworkElement
    {
        if (style != null) element.SetResourceReference(FrameworkElement.StyleProperty, style);
        return element;
    }

    private static Button Push(string? style, string? text, string? glyph = null)
    {
        var button = Styled(new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left }, style);
        App.Icon.SetGlyph(button, glyph);
        return button;
    }

    /// <summary>Normal, mouse em cima, apertado, desabilitado e, se pedido, marcado (parado e com o mouse).</summary>
    private static UIElement States(string name, Func<Control> make, bool marked = false, double width = 130)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(new TextBlock { Text = name, Width = 130, VerticalAlignment = VerticalAlignment.Center });
        for (int i = 0; i < (marked ? 7 : 4); i++)
        {
            var piece = make();
            if (i is 1 or 5) piece.SetValue(Over, true);
            if (i == 2) piece.SetValue(Down, true);
            if (i is 3 or 6) piece.IsEnabled = false;
            if (i >= 4) Field.SetMarked(piece, true);
            row.Children.Add(new Border { Width = width, Child = piece });
        }
        return row;
    }

    private static Border Page(double width, params UIElement[] rows)
    {
        var stack = new StackPanel { Margin = new Thickness(20) };
        foreach (var row in rows) stack.Children.Add(row);
        return new Border { Width = width, Child = stack };
    }

    private static void Shot(RenderPreview.Sheet sheet, string name, double height, params FrameworkElement[] columns)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var column in columns) row.Children.Add(column);
        var window = new Window { Content = row, Style = (Style)Application.Current.FindResource("BrandWindow") };
        var host = RenderPreview.Detach(window, columns.Sum(c => c.Width), height);
        RenderPreview.Draw(host);
        RenderPreview.Pump(40);
        sheet.Shot(name, host);
        window.Close();
    }

    public static void Run(RenderPreview.Sheet sheet)
    {
        ThemeManager.Apply(sheet.Theme, AccentColor.Blue);
        UIElement[] Buttons() => new[]
        {
            States("Principal", () => Push("MainButton", "Ligar", "jogar")),
            States("Só texto", () => Push("MainButton", "Salvar")),
            States("Neutro", () => Push(null, "Descartar"), marked: true),
            States("Com ícone", () => Push(null, "Legendas", "olho"), marked: true, width: 140),
            States("Discreto", () => Push("LinkButton", "Ver histórico")),
            States("De ícone", () => Push("IconButton", null, "copiar"), marked: true),
            States("Aceso", () => { var button = Push("IconButton", null, "jogar"); Field.SetLit(button, true); return button; }),
            States("Seção", () => Styled(new ToggleButton { Content = "Como funciona" }, "Section")),
        };
        var frame = Page(1090, Buttons());
        frame.Background = (Brush)Application.Current.FindResource("Moldura");
        ThemeManager.Dress(frame);
        frame.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Tinta");
        Shot(sheet, "pecas-botoes", 500, Page(1090, Buttons()));
        Shot(sheet, "pecas-botoes-moldura", 500, frame);

        TextBox Text(string value = "", string? glyph = null, bool clear = false)
        {
            var field = new TextBox { Text = value, Margin = new Thickness(0, 0, 0, 14) };
            Field.SetExample(field, "Procurar no original ou na tradução");
            Field.SetClearable(field, clear);
            App.Icon.SetGlyph(field, glyph);
            return field;
        }
        var ringed = Text("Com o foco do teclado");
        Field.SetRinged(ringed, true);
        var wrong = Text("Com erro");
        Field.SetWrong(wrong, true);
        var off = Text("", "buscar");
        off.IsEnabled = false;
        var password = new PasswordBox { Password = "segredo", Margin = new Thickness(0, 0, 0, 14) };
        App.Icon.SetGlyph(password, "chave-api");
        ComboBox List(int selected, bool enabled = true)
        {
            var list = new ComboBox { ItemsSource = new[] { "Português (Brasil)" }, SelectedIndex = selected, IsEnabled = enabled, Margin = new Thickness(0, 0, 0, 14) };
            Field.SetExample(list, "Escolha uma janela");
            return list;
        }
        var over = List(0);
        over.SetValue(Over, true);
        ComboBoxItem Entry(string text, bool selected = false, bool highlighted = false, bool enabled = true)
        {
            var item = new ComboBoxItem { Content = text, IsSelected = selected, IsEnabled = enabled, FontSize = 15.5 };
            item.SetValue(Highlighted, highlighted);
            return item;
        }
        Segmented Choice(string items, bool fit = false, bool small = false, bool tabs = false, bool enabled = true) =>
            new() { Items = items, Fit = fit, Small = small, Tabs = tabs, IsEnabled = enabled, Selected = 0, Margin = new Thickness(0, 0, 0, 14) };
        Slider Rail(bool enabled = true) => new() { Maximum = 1, TickFrequency = 0.1, Value = 0.5, IsEnabled = enabled };
        CheckBox Check(string? style, bool on, bool enabled = true, bool ring = false)
        {
            var box = Styled(new CheckBox { Content = "Mostrar a abertura ao iniciar", IsChecked = on, IsEnabled = enabled }, style);
            Field.SetHint(box, "Um clique ou uma tecla pula.");
            Field.SetRinged(box, ring);
            return box;
        }
        var marks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 14) };
        foreach (double size in new[] { 12.0, 8 })
            foreach (var kind in Enum.GetValues<MarkKind>()) marks.Children.Add(new StateMark { Kind = kind, Width = size, Height = size, Margin = new Thickness(0, 0, 14, 0) });
        var strip = new Trilha { Short = true, Walking = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
        var pattern = new Trilha { Walking = true, Width = 276, Height = 172, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
        var icons = new WrapPanel();
        foreach (var name in Icons.Names) icons.Children.Add(new App.Icon { Kind = name, Margin = new Thickness(0, 0, 8, 8) });
        Shot(sheet, "pecas-controles", 760,
            Page(380, Text(), Text("floresta", "buscar", clear: true), ringed, wrong, off, password, List(0), over, List(-1), List(0, enabled: false),
                Entry("Detectar idioma"), Entry("Japonês", selected: true), Entry("Inglês", highlighted: true)),
            Page(420, Choice("tela:Tela|janela:Janela|regiao:Região"), Choice("tela:Tela|janela:Janela|regiao:Região", enabled: false), Choice("Dia|Noite|Igual ao Windows", fit: true), Choice("—|ele|ela", small: true),
                Choice("Aparência|Legendas|Tradução", tabs: true), Rail(), Rail(enabled: false), Check(null, false), Check(null, true, ring: true), Check(null, true, enabled: false), Check("Switch", true, ring: true), Check("Switch", false, enabled: false)),
            Page(360, marks, strip, pattern, new Levels { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) }, new ProgressBar { Value = 40, Margin = new Thickness(0, 0, 0, 14) },
                new Keys { Combo = "Ctrl+Alt+T", Margin = new Thickness(0, 0, 0, 14) }, icons));
    }
}
