using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TelaTradutor.App;

/// <summary>Barra de titulo das janelas secundarias (combina com a principal, inclusive no tema escuro).</summary>
public sealed class TitleBar : DockPanel
{
    private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 16 };

    public string Title { get => _title.Text; set => _title.Text = value; }

    public TitleBar()
    {
        Height = 46;
        LastChildFill = false;
        Margin = new Thickness(20, 0, 5, 0);
        _title.SetResourceReference(StyleProperty, "Heading");
        _title.FontSize = 16;
        Children.Add(_title);

        var close = new Button { Content = "", FontSize = 10, ToolTip = "Fechar" };
        close.SetResourceReference(StyleProperty, "ChromeButton");
        AutomationProperties.SetName(close, "Fechar");
        close.Click += (_, _) => Window.GetWindow(this)?.Close();
        SetDock(close, Dock.Right);
        Children.Add(close);

        Loaded += (_, _) =>
        {
            if (Window.GetWindow(this) is not { } window) return;
            // Maximizada, a janela sem moldura passa alguns pixels da borda do monitor.
            window.StateChanged += (_, _) =>
            {
                if (window.Content is FrameworkElement root) root.Margin = new Thickness(window.WindowState == WindowState.Maximized ? 7 : 0);
            };
        };
    }
}
