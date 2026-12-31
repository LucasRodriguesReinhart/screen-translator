using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>Cada aba do alto ate o fim, com e sem mudanca por salvar.</summary>
internal static class SettingsRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open();
        var page = Open(window);
        var discard = (Button)page.FindName("Discard");

        // "scroll" em fracao do que ha para rolar; "at" em pixels.
        void Shot(string name, int tab, double scroll = 0, double at = 0)
        {
            page.OpenPage(tab);
            var panel = (ScrollViewer)((Panel)page.FindName("Panels")).Children[tab];
            panel.UpdateLayout();
            Pump(tab == 0 && scroll == 0 ? 500 : 200);
            Layout(host);
            panel.ScrollToVerticalOffset(at > 0 ? at : scroll * panel.ScrollableHeight);
            Pump(60);
            sheet.Shot(name, host);
        }

        Shot("ajustes-1", 0);
        page.ShowShortcuts(new[] { "Ctrl+Alt+M" });
        Shot("ajustes-4", 0, scroll: 1);
        page.ShowShortcuts(Array.Empty<string>());
        ((RadioButton)((Panel)page.FindName("Lights")).Children[(int)AccentColor.Coral]).IsChecked = true;
        ((CheckBox)page.FindName("ReduceMotion")).IsChecked = true;
        Shot("ajustes-3", 0);
        discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Shot("ajustes-5", 1);
        Shot("ajustes-9", 1, scroll: 1);
        HiddenWindows.Find<RadioButton>((Segmented)page.FindName("DisplayBox")).ElementAt(1).IsChecked = true;
        Shot("ajustes-7", 1);
        discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        // Ao vivo, a barra avisa que salvar reinicia a traducao.
        window.Show(Live(4));
        Pump(600);
        ((Slider)page.FindName("FontScale")).Value = 1.2;
        Shot("ajustes-8", 1, at: 246);
        discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.Show(Snapshot.Idle(EngineState.Off, ""));
        HiddenWindows.Find<RadioButton>((Segmented)page.FindName("CaptionThemeBox")).ElementAt(1).IsChecked = true;
        Shot("ajustes-6", 1);
        discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Shot("ajustes-10", 2);
        // O servidor proprio: aberto e preenchido, e com um endereco que nao serve.
        HiddenWindows.Open((ToggleButton)page.FindName("OwnServer"), true);
        ((TextBox)page.FindName("AiUrl")).Text = "http://127.0.0.1:8080";
        ((TextBox)page.FindName("AiModel")).Text = "meu-modelo";
        Shot("ajustes-15", 2, scroll: 1);
        HiddenWindows.TypeAndLeave((TextBox)page.FindName("AiUrl"), "127.0.0.1:porta");
        Shot("ajustes-23", 2, scroll: 1);
        discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        HiddenWindows.Open((ToggleButton)page.FindName("OwnServer"), false);
        // O servico que pede chave.
        ((ComboBox)page.FindName("Provider")).SelectedIndex = 1;
        ((PasswordBox)page.FindName("ApiKey")).Password = "chave-inventada:fx";
        Shot("ajustes-12", 2);
        discard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Shot("ajustes-16", 3);
        Shot("ajustes-17", 3, scroll: 1);
        Shot("ajustes-18", 4);
        Shot("ajustes-19", 5);
        window.Show(Live(4));
        Pump(600);
        var excluded = (TextBox)page.FindName("Excluded");
        excluded.Text = "cofre-de-senhas, banco-digital, carteira, mensagens, navegador, gerenc";
        // Fora de uma janela aberta nao ha foco: aqui ficam o anel e o contorno que ele daria.
        Field.SetRinged(excluded, true);
        excluded.SetResourceReference(Control.BorderBrushProperty, "LuzTexto");
        Shot("ajustes-20", 5, at: 152);

        // Traducoes guardadas que o Salvar vai apagar.
        (window, host) = sheet.Open(s => s.RememberTranslations = true);
        page = Open(window);
        Pump(500);
        Shot("ajustes-13", 2, scroll: 1);
        ((Button)page.FindName("ForgetButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Shot("ajustes-14", 2, scroll: 1);
        page.Enter();
        ((CheckBox)page.FindName("RememberTranslations")).IsChecked = false;
        Shot("ajustes-24", 2, at: 120);

        // A menor janela permitida: as seis abas tem de caber.
        (window, host) = sheet.Open(null, 800, 540);
        page = Open(window);
        Shot("ajustes-22", 1, at: 150);
        window.Show(Live(4));
        Pump(600);
        ((RadioButton)((Panel)page.FindName("Lights")).Children[(int)AccentColor.Violet]).IsChecked = true;
        Shot("ajustes-21", 0);
        ((Button)page.FindName("Discard")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static SettingsPage Open(MainWindow window)
    {
        window.Navigate(ShellPage.Settings);
        return (SettingsPage)((ContentControl)window.FindName("Host")).Content;
    }
}
