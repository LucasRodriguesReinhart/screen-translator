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
/// Os cenarios dividem uma janela so e o ultimo a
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
        string Detail() => Named<TextBlock>(window, "StateDetail").Text;
        string PowerText() => (string)Named<Button>(window, "Power").Content;
        // O botao principal esta aceso (cheio de Luz)?
        bool Lit() => ReferenceEquals(Named<Button>(window, "Power").Style, Application.Current.FindResource("MainButton"));
        MarkKind Mark(string name) => Named<StateMark>(window, name).Kind;
        string Tip(string name) => (string)Named<FrameworkElement>(window, name).ToolTip;

        Test("janela principal: abre na pagina Traduzir, desligada", () =>
        {
            // quiet: sem atalhos globais nem carga do reconhecimento, para nao mexer no computador de quem roda os testes.
            window = Away(new MainWindow(service, bench.Diagnostics, quiet: true));
            double wide = window.Width;
            window.Width = 800;
            window.Show();
            Pump(400);
            Equal("Ctrl+Alt+T", Detail(), "aberta ja estreita, o pe usa o texto curto");
            window.Width = wide;
            Pump(60);
            Assert(Host().Content is TranslatePage, "pagina de entrada");
            Equal("Desligado", Word(), "estado no pe");
            Equal("Ctrl+Alt+T liga e desliga", Detail(), "detalhe no pe");
            Equal("Ligar", PowerText(), "botao do pe");
            Assert(Lit(), "desligado, o Ligar e a unica coisa acesa");
            Equal(MarkKind.Off, Mark("StateSquare"), "quadrado de estado");
            Equal(MarkKind.Off, Mark("TranslatorMark"), "saude na haste");
            Equal("Tradutor: desligado", Tip("TranslatorRow"), "a saude diz o estado por extenso");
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

            Click(Named<Button>(window, "HealthBlock"));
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
            var compact = Named<Button>(window, "CompactButton");
            var panel = Named<FrameworkElement>(window, "Consent");
            var yes = Named<Button>(window, "ConsentYes");
            var answer = window.AskConsent();
            Pump(350);
            Equal(Visibility.Visible, panel.Visibility, "a pergunta aparece por cima da pagina");
            Assert(!power.IsEnabled && !compact.IsEnabled, "com a pergunta aberta, o Ligar e a barra compacta esperam");
            Assert(!Host().IsEnabled, "a pagina atras do painel nao responde");
            Assert(Named<TextBlock>(window, "ConsentService").Text.Contains("Google Tradutor"), "diz para onde os textos vao");
            Assert(yes.IsDefault && Find<Button>(panel).Single(b => b != yes).IsCancel, "Enter aceita e Esc recusa");
            window.CloseConsent(false);
            Equal(false, answer.GetAwaiter().GetResult());
            Equal(Visibility.Collapsed, panel.Visibility, "a pergunta some");
            Assert(power.IsEnabled && compact.IsEnabled && Host().IsEnabled, "tudo volta");

            var second = window.AskConsent();
            Pump(100);
            window.Navigate(ShellPage.History);
            Pump(100);
            Assert(second.IsCompleted && !second.Result, "sair da pagina vale como Agora nao");
            Equal(Visibility.Collapsed, panel.Visibility, "o painel so existe na pagina Traduzir");
            Assert(power.IsEnabled, "o botao volta");
            Assert(!service.Current.OnlineConsent, "nada foi permitido");

            var third = window.AskConsent();
            Pump(100);
            Assert(Host().Content is TranslatePage, "a pergunta traz a pagina Traduzir de volta");
            Click(yes);
            Assert(third.IsCompleted && third.Result, "Permitir e ligar responde que sim");
            bench.NoErrors();
        });

        Test("janela principal: o pe, a haste e a pagina acompanham os sete estados", () =>
        {
            var page = (TranslatePage)Host().Content;
            var reading = DiagnosticsScenarios.Reading(12, new RegionReport(1, new RectI(60, 600, 700, 40), "昨日の夜", "Ontem à noite", "Exibido", null, 0.98f, "ja"));
            string Title() => Named<TextBlock>(page, "TitleText").Text;
            string Sentence() => Named<TextBlock>(page, "Sentence").Text;
            var captions = Named<Button>(window, "Captions");

            window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
            Pump(60);
            Equal("Preparando", Word());
            Equal("Carregando o reconhecimento de texto", Detail(), "da mensagem do motor, a primeira frase sem o ponto");
            Equal("Carregando o reconhecimento de texto...", Tip("StateBlock"), "a mensagem inteira fica na dica");
            Equal("Cancelar", PowerText());
            Assert(!Lit(), "ligado, o botao principal nao fica aceso");
            Equal("PREPARANDO", Title());
            Equal("Carregando o reconhecimento de texto...", Sentence());
            Equal(MarkKind.Off, Mark("StateSquare"), "preparando: o quadrado ainda e contorno");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Pattern").Visibility, "preparando: o padrao fica");
            Equal("A leitura já vai começar.", Named<TextBlock>(page, "PreviewText").Text);
            Equal(MarkKind.Working, Mark("CaptureMark"), "captura em ordem");
            Equal(MarkKind.Attention, Mark("ReadingMark"), "leitura ainda sem dispositivo");
            Equal(MarkKind.Attention, Mark("TranslatorMark"), "tradutor ainda sem resposta");
            Equal("Leitura: preparando", Tip("ReadingRow"));

            window.Show(reading);
            Pump(60);
            Equal("Ao vivo", Word());
            Equal("Desligar", PowerText());
            Equal("TRADUZINDO\nA TELA", Title());
            Equal(MarkKind.Live, Mark("StateSquare"), "quadrado aceso");
            Equal(MarkKind.Working, Mark("TranslatorMark"), "tradutor funcionando");
            Equal("Tradutor: funcionando", Tip("TranslatorRow"));
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Map").Visibility, "ao vivo: o mapa do que e lido");
            Equal("11 de 12 na tela", Named<TextBlock>(page, "PreviewText").Text);
            Assert(Detail().EndsWith("japonês para português"), "ritmo: " + Detail());
            window.Show(reading with { Displayed = 12, CaptureFailures = 3 });
            Equal("12 na tela", Named<TextBlock>(page, "PreviewText").Text, "todos na tela");
            Equal(MarkKind.Attention, Mark("CaptureMark"), "captura com falhas contadas");
            Equal("Captura: com falhas", Tip("CaptureRow"));

            // Legendas escondidas: o botao fica marcado e muda de nome.
            Click(captions);
            window.Show(reading);
            Pump(60);
            Equal("Ao vivo", Word());
            Equal("Legendas escondidas · Ctrl+Alt+H mostra", Detail());
            Equal("Legendas escondidas. Ctrl+Alt+H mostra de novo.", Sentence());
            Assert(Field.GetMarked(captions), "o botao Legendas fica marcado");
            Equal("Mostrar as legendas", System.Windows.Automation.AutomationProperties.GetName(captions));
            Click(captions);
            Assert(!Field.GetMarked(captions), "desmarcado");
            Equal("Esconder as legendas", System.Windows.Automation.AutomationProperties.GetName(captions));

            window.Show(reading with { State = EngineState.Paused, Message = "Pausado: janela sensível em foco (Banco). A tradução volta quando ela sair." });
            Pump(60);
            Equal("Em pausa", Word());
            Equal("Pausado: janela sensível em foco (Banco)", Detail());
            Equal("EM PAUSA", Title());
            Equal("Desligar", PowerText());
            Equal(MarkKind.Attention, Mark("StateSquare"), "quadrado meio cheio");

            window.Show(reading with { Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão. Verifique a internet." });
            Pump(60);
            Equal("Tradutor fora do ar", Word());
            Equal("Sem conexão", Detail(), "do erro do tradutor, so a causa");
            Equal("Google: sem conexão. Verifique a internet.", Tip("StateBlock"), "o erro inteiro fica na dica");
            Equal(MarkKind.Problem, Mark("StateSquare"));
            Equal(MarkKind.Problem, Mark("TranslatorMark"), "tradutor com problema");
            Equal("Tradutor: fora do ar", Tip("TranslatorRow"));
            Equal("TRADUZINDO\nA TELA", Title(), "a leitura continua");
            Equal("Google: sem conexão. Verifique a internet.", Sentence(), "o erro vai para a pagina");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "ProblemMark").Visibility, "com o quadrado Coral");
            Equal("Desligar", PowerText());
            window.Show(reading with { Translator = ServiceHealth.RateLimited });
            Equal("Limite de uso atingido", Detail());
            window.Show(reading with { Translator = ServiceHealth.BadCredentials });
            Equal("Chave de API recusada", Detail());

            window.Show(Snapshot.Idle(EngineState.Error, "Não foi possível capturar a tela. Tente o modo janela."));
            Pump(60);
            Equal("Algo deu errado", Word());
            Equal("Não foi possível capturar a tela", Detail());
            Equal("ALGO DEU\nERRADO", Title());
            Equal("Tentar de novo", PowerText(), "falhou ao ligar: o botao tenta de novo");
            Assert(Lit(), "e e a unica coisa acesa");
            Equal(MarkKind.Off, Mark("CaptureMark"), "desligado, a saude apaga");

            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(60);
            Equal("Desligado", Word());
            Equal("Ligar", PowerText());
            Equal("TRADUZIR\nA TELA", Title());
            Equal("Ligue para ver o que é lido.", Named<TextBlock>(page, "PreviewText").Text);

            // Janela estreita: no pe so a parte curta do detalhe.
            window.Width = 800;
            Pump(120);
            Equal("Ctrl+Alt+T", Detail());
            window.Width = 940;
            Pump(120);
            Equal("Ctrl+Alt+T liga e desliga", Detail());
            bench.NoErrors();
        });

        Test("janela principal: salvar os ajustes troca a luz e o tema da moldura na hora", () =>
        {
            var stem = Named<FrameworkElement>(window, "Stem");
            Equal(Color.FromRgb(0x05, 0x08, 0x1A), Tone(stem, "Fundo"), "moldura de dia");
            window.Navigate(ShellPage.Settings);
            Pump(120);
            var page = (SettingsPage)Host().Content;
            Assert(Lit(), "sem mudanca por salvar, o Ligar esta aceso");
            Named<CheckBox>(page, "ReduceMotion").IsChecked = true;
            Pump(60);
            Assert(!Lit(), "com mudanca por salvar a luz e do Salvar: o Ligar fica so com o contorno");
            Click(Named<Button>(page, "Discard"));
            Pump(60);
            Assert(Lit(), "descartado, o Ligar acende de novo");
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
            Assert(Lit(), "salvo, o Ligar acende de novo");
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
