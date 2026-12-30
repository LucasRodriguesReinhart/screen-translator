using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TelaTradutor.App;
using TelaTradutor.Core;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A folha dos termos: a pergunta da primeira abertura, os textos inteiros e a permissao de treino.</summary>
internal static class TermsScenarios
{
    public static void Run(Bench bench)
    {
        Test("termos: a pergunta espera a resposta, e o treino so vale se a pessoa ligar", () =>
        {
            var layer = new LegalLayer();
            var window = Host(layer);
            window.Show();
            Pump(80);
            Equal(Visibility.Collapsed, layer.Visibility, "sem ninguem pedir, nada aparece");
            var answers = new List<string>();
            layer.Ask(again: false, training: false, (agreed, training) => answers.Add($"{agreed} {training}"));
            Pump(600);
            var training = (CheckBox)layer.FindName("Training");
            var title = (System.Windows.Controls.TextBlock)layer.FindName("WelcomeTitle");
            Assert(layer.IsVisible && layer.Asking && layer.IsOpen, "a pergunta esta aberta");
            Equal(false, training.IsChecked, "o treino vem desligado");
            Assert(title.Text.StartsWith("Boas-vindas"), title.Text);

            Click(Find<Button>(layer).Single(b => b.Content as string == "Política de privacidade"));
            Pump(300);
            var words = (Panel)layer.FindName("Words");
            Assert(layer.Shown == Legal.Document.Privacy && words.Children.Count > 25, "o texto inteiro");
            Assert(Find<System.Windows.Controls.TextBlock>(words).All(t => t.ActualHeight > 0), "tudo desenhado");
            var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            ((UIElement)layer.FindName("Scroll")).RaiseEvent(press);
            Pump(300);
            Assert(layer.Shown == null && layer.Asking && answers.Count == 0, "Esc fecha o texto, e nao a pergunta");
            Assert(((FrameworkElement)layer.FindName("Yes")).IsVisible, "a pergunta volta");

            training.IsChecked = true;
            Click((Button)layer.FindName("Yes"));
            Pump(500);
            Equal("True True", string.Join("|", answers));
            Assert(!layer.IsOpen && layer.Visibility == Visibility.Collapsed, "respondida, a folha some");

            layer.Ask(again: true, training: true, (agreed, training) => answers.Add($"{agreed} {training}"));
            Pump(60);
            Assert(title.Text == "Os termos mudaram" && training.IsChecked == true, "quem ja permitiu continua como estava");
            Click((Button)layer.FindName("No"));
            Equal("True True|False False", string.Join("|", answers), "Sair nao aceita nem permite nada");
            window.Close();
            bench.NoErrors();
        });
    }
}
