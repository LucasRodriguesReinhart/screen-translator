using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>
/// A janela inteira: a moldura em L, a navegacao, o pedido de permissao e o encerramento.
/// Os cenarios dividem uma janela so (ela carrega o reconhecimento ao abrir) e o ultimo a
/// fecha, o que encerra a aplicacao: por isso este arquivo roda por ultimo.
/// </summary>
internal static class ShellScenarios
{
    private static T Named<T>(FrameworkElement owner, string name) => (T)owner.FindName(name);

    private static Color Tone(FrameworkElement element, string key) => ((SolidColorBrush)element.Resources[key]).Color;

    public static void Run(Bench bench)
    {
        var service = new SettingsService(Path.Combine(bench.Temp, "janela.json"));
        MainWindow window = null!;
        bool ended = false;
        bench.App.Exit += (_, _) => ended = true;
        ContentControl Host() => Named<ContentControl>(window, "Host");
        string Word() => Named<TextBlock>(window, "StateWord").Text;
        string PowerText() => (string)Named<Button>(window, "Power").Content;

        Test("janela principal: abre na pagina Traduzir, desligada", () =>
        {
            window = Away(new MainWindow(service, bench.Diagnostics));
            window.Show();
            Pump(400);
            Assert(Host().Content is TranslatePage, "pagina de entrada");
            Equal("Desligado", Word(), "estado no pe");
            Equal("Ligar", PowerText(), "botao do pe");
            Equal(MarkKind.Off, Named<StateMark>(window, "StateSquare").Kind, "quadrado de estado");
            Equal(MarkKind.Off, Named<StateMark>(window, "TranslatorMark").Kind, "saude na haste");
            Equal(Visibility.Visible, Named<Button>(window, "Captions").Visibility, "o botao das legendas fica no pe mesmo desligado");
            Equal("TRADUZIR\nA TELA", Named<TextBlock>((TranslatePage)Host().Content, "TitleText").Text, "titulo");
            bench.NoErrors();
        });

        Test("janela principal: o menu, a saude e o atalho do historico trocam a pagina e as paginas ficam guardadas", () =>
        {
            var menu = Named<Panel>(window, "Menu");
            var types = new[] { typeof(TranslatePage), typeof(HistoryPage), typeof(ContextPage), typeof(SettingsPage), typeof(DiagnosticsPage) };
            var seen = new List<object>();
            for (int i = types.Length - 1; i >= 0; i--)
            {
                // Como a pessoa faria: escolhe o item do menu.
                ((RadioButton)menu.Children[i]).IsChecked = true;
                Pump(120);
                Equal(types[i], Host().Content.GetType(), "pagina " + i);
                seen.Add(Host().Content);
            }
            window.Navigate(ShellPage.Settings);
            Assert(ReferenceEquals(seen[1], Host().Content), "a pagina e criada uma vez e guardada");
            Assert(((RadioButton)menu.Children[(int)ShellPage.Settings]).IsChecked == true, "o menu acompanha a navegacao por codigo");

            Click(Named<Button>(window, "Health"));
            Pump(120);
            Assert(Host().Content is DiagnosticsPage, "a saude das etapas abre o diagnostico");

            window.Navigate(ShellPage.Translate);
            Pump(120);
            Click(Find<Button>(Host()).First(b => b.Content as string == "Ver histórico"));
            Pump(120);
            Assert(Host().Content is HistoryPage, "ver historico");
            Assert(((RadioButton)menu.Children[(int)ShellPage.History]).IsChecked == true, "o menu acompanha");
            window.Navigate(ShellPage.Translate);
            Pump(120);
            bench.NoErrors();
        });

        Test("janela principal: pergunta antes de enviar textos, e sair da pagina responde que nao", () =>
        {
            var power = Named<Button>(window, "Power");
            var answer = window.AskConsent();
            Pump(350);
            var page = (TranslatePage)Host().Content;
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Consent").Visibility, "a pergunta aparece na pagina");
            Assert(!power.IsEnabled, "com a pergunta aberta, o botao do pe espera");
            Assert(Named<TextBlock>(page, "ConsentText").Text.Contains("Google Tradutor"), "diz para onde os textos vao");
            window.CloseConsent(false);
            Equal(false, answer.GetAwaiter().GetResult());
            Equal(Visibility.Collapsed, Named<FrameworkElement>(page, "Consent").Visibility, "a pergunta some");
            Assert(power.IsEnabled, "o botao volta");

            var second = window.AskConsent();
            Pump(100);
            window.Navigate(ShellPage.History);
            Pump(100);
            Assert(second.IsCompleted && !second.Result, "sair da pagina vale como Agora nao");
            Assert(power.IsEnabled, "o botao volta");
            Assert(!service.Current.OnlineConsent, "nada foi permitido");

            var third = window.AskConsent();
            Pump(100);
            Assert(Host().Content is TranslatePage, "a pergunta traz a pagina Traduzir de volta");
            Click(Named<Button>((TranslatePage)Host().Content, "ConsentYes"));
            Assert(third.IsCompleted && third.Result, "Permitir e ligar responde que sim");
            bench.NoErrors();
        });

        Test("janela principal: o pe, a haste e a pagina acompanham o estado", () =>
        {
            var page = (TranslatePage)Host().Content;
            var reading = DiagnosticsScenarios.Reading(12, new RegionReport(1, new RectI(60, 600, 700, 40), "昨日の夜", "Ontem à noite", "Exibido", null, 0.98f, "ja"));
            string Title() => Named<TextBlock>(page, "TitleText").Text;

            window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
            Pump(60);
            Equal("Preparando", Word());
            Equal("Cancelar", PowerText());
            Equal("TRADUZINDO\nA TELA", Title());
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Pattern").Visibility, "preparando: o padrao fica");

            window.Show(reading);
            Pump(60);
            Equal("Ao vivo", Word());
            Equal("Desligar", PowerText());
            Equal(MarkKind.Live, Named<StateMark>(window, "StateSquare").Kind, "quadrado aceso");
            Equal(MarkKind.Working, Named<StateMark>(window, "TranslatorMark").Kind, "tradutor funcionando");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Map").Visibility, "ao vivo: o mapa do que e lido");
            Equal("12 textos lidos agora, 11 na tela", Named<TextBlock>(page, "PreviewText").Text);
            Assert(Named<TextBlock>(window, "StateDetail").Text.EndsWith("japonês para português"), "ritmo: " + Named<TextBlock>(window, "StateDetail").Text);

            window.Show(reading with { State = EngineState.Paused, Message = "Janela sensível aberta." });
            Pump(60);
            Equal("Pausado", Word());
            Equal(MarkKind.Paused, Named<StateMark>(window, "StateSquare").Kind, "quadrado em pausa");

            window.Show(reading with { Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão." });
            Pump(60);
            Equal("Tradutor fora do ar", Word());
            Equal("Google: sem conexão.", Named<TextBlock>(window, "StateDetail").Text, "o erro vai para o pe");
            Equal(MarkKind.Problem, Named<StateMark>(window, "TranslatorMark").Kind, "tradutor com problema");
            Equal("Google: sem conexão.", Named<TextBlock>(page, "Sentence").Text, "e para a pagina");

            window.Show(Snapshot.Idle(EngineState.Error, "Não foi possível capturar a tela."));
            Pump(60);
            Equal("Algo deu errado", Word());
            Equal("Ligar", PowerText(), "falhou ao ligar: o botao tenta de novo");

            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(60);
            Equal("Desligado", Word());
            Equal("TRADUZIR\nA TELA", Title());
            bench.NoErrors();
        });

        Test("janela principal: salvar os ajustes troca a luz e o tema da moldura na hora", () =>
        {
            var stem = Named<FrameworkElement>(window, "Stem");
            Equal(Color.FromRgb(0x05, 0x08, 0x1A), Tone(stem, "Fundo"), "moldura de dia");
            window.Navigate(ShellPage.Settings);
            Pump(120);
            var page = (SettingsPage)Host().Content;
            Find<RadioButton>(Named<Segmented>(page, "ThemeBox")).First(b => b.Content as string == "Noite").IsChecked = true;
            ((RadioButton)Named<Panel>(page, "Lights").Children[(int)AccentColor.Coral]).IsChecked = true;
            Pump(60);
            Equal(Color.FromRgb(0x15, 0x1B, 0x40), Tone(stem, "Fundo"), "moldura de noite");
            Equal(Color.FromRgb(0xFF, 0x52, 0x36), ((SolidColorBrush)Application.Current.FindResource("Luz")).Color, "luz coral");
            Click(Named<Button>(page, "Save"));
            Pump(60);
            Equal(AppTheme.Dark, service.Current.Theme, "tema gravado");
            Equal(AccentColor.Coral, service.Current.Accent, "luz gravada");
            Assert(!page.Dirty, "nada pendente");
            window.Navigate(ShellPage.Translate);
            Pump(120);
            bench.NoErrors();
        });

        Test("janela principal: fechar encerra o programa sem travar", () =>
        {
            window.Close();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!ended && watch.ElapsedMilliseconds < 8000 && !bench.App.Dispatcher.HasShutdownStarted) Pump(50);
            bench.NoErrors();
            Assert(bench.App.Dispatcher.HasShutdownStarted || ended, "o programa nao encerrou");
            Console.WriteLine($"       encerrou em {watch.ElapsedMilliseconds} ms");
        });
    }
}
