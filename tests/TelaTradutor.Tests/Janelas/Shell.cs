using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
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
    /// <summary>Um motor de mentira: conta as partidas e publica o que o cenario mandar. Nada e capturado nem enviado.</summary>
    private sealed class FakeEngine
    {
        private sealed class Session(Action stopped) : IAsyncDisposable
        {
            public ValueTask DisposeAsync() { stopped(); return ValueTask.CompletedTask; }
        }

        private int _stopped;
        public List<AppSettings> Started { get; } = new();
        public Action? Starting { get; set; }
        public int Stopped => Volatile.Read(ref _stopped);
        public Action<Snapshot> Publish { get; private set; } = _ => { };

        public IAsyncDisposable Start(AppSettings settings, Action<Snapshot> publish)
        {
            Starting?.Invoke();
            Started.Add(settings);
            Publish = publish;
            return new Session(() => Interlocked.Increment(ref _stopped));
        }
    }

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr w, IntPtr l);

    private static T Named<T>(FrameworkElement owner, string name) => (T)owner.FindName(name);

    /// <summary>A IA de verdade desta janela conta com a traducao ligada? Desligada, o servidor dela encerra.</summary>
    private static bool AiStays(MainWindow window)
    {
        object Field(object owner, string name) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
        return (bool)Field(Field(window.Session, "_ai"), "_on");
    }

    /// <summary>Nunca chega a internet: anota o servidor pedido e responde com erro, para a reserva entrar.</summary>
    private sealed class DeadNet : HttpMessageHandler
    {
        public HashSet<string> Hosts { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Hosts.Add(request.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        }
    }

    private static Color Tone(FrameworkElement element, string key) => ((SolidColorBrush)element.Resources[key]).Color;

    public static void Run(Bench bench)
    {
        var service = new SettingsService(Path.Combine(bench.Temp, "janela.json"));
        // Quase tudo aqui passa pela pergunta da internet: o servico de partida e um que pergunta.
        service.Current.Provider = ProviderKind.GoogleWeb;
        MainWindow window = null!;
        var engine = new FakeEngine();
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
            // O motor e de mentira.
            window = Away(new MainWindow(service, bench.Diagnostics, quiet: true, engine.Start));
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
            Assert(Named<Button>(window, "Captions") is { Visibility: Visibility.Visible, IsEnabled: false }, "o botao das legendas fica no pe mesmo desligado, sem o que fazer");
            Equal("Ligar", Named<KeyTip>(window, "PowerTip").Text, "dica do Ligar");
            Equal("TRADUZIR\nA TELA", Named<TextBlock>((TranslatePage)Host().Content, "TitleText").Text, "titulo");
            bench.NoErrors();
        });

        Test("janela principal: nos testes nao ha abertura; quando ela acaba, conta como vista", () =>
        {
            var root = Named<Grid>(window, "Root");
            Assert(!root.Children.OfType<IntroLayer>().Any(), "janela dos testes: sem abertura");
            Assert(!service.Current.IntroSeen, "ainda nao vista");
            var intro = window.Cover(IntroLayer.First);
            Pump(30);
            Assert(ReferenceEquals(intro, root.InputHitTest(new Point(300, 20))) && ReferenceEquals(intro, root.InputHitTest(new Point(100, 580))), "cobre a janela inteira, com a faixa de arrastar");
            intro.Finish();
            Assert(!service.Current.IntroSeen, "tirada antes de comecar (a janela nasceu minimizada): a da primeira vez continua valendo");
            intro = window.Cover(IntroLayer.First);
            intro.Play();
            Pump(30);
            intro.Finish();
            Assert(!root.Children.OfType<IntroLayer>().Any(), "saiu");
            Assert(service.Current.IntroSeen, "vista");
            Assert(root.InputHitTest(new Point(470, 570)) is not (null or IntroLayer), "a janela esta em uso");
            bench.NoErrors();
        });

        Test("janela principal: o reconhecimento so carrega depois da abertura", () =>
        {
            var intro = window.Cover(IntroLayer.First);
            intro.Play();
            var settled = window.Settled();
            Pump(1000);
            Assert(!settled.IsCompleted, "no meio da abertura, espera");
            intro.Finish();
            Pump(40);
            Assert(settled.IsCompleted, "acabou ou foi pulada: pode carregar");
            var plain = window.Settled();
            Pump(850);
            Assert(plain.IsCompleted, "sem abertura, so o instante de sempre");
            bench.NoErrors();
        });

        Test("janela principal: agir numa janela coberta acaba com a abertura, venha a acao de onde vier", () =>
        {
            var root = Named<Grid>(window, "Root");
            // Um leitor de tela aperta o botao sem mouse nem teclado: chega so o Click.
            foreach (var (why, act) in new (string, Action)[]
            {
                ("ligar", () => Click(Named<Button>(window, "Power"))),
                ("legendas", () => Click(Named<Button>(window, "Captions"))),
                ("menu", () => ((RadioButton)Named<Panel>(window, "Menu").Children[1]).IsChecked = true),
            })
            {
                window.Cover(IntroLayer.Again).Play();
                Pump(30);
                act();
                Assert(!root.Children.OfType<IntroLayer>().Any(), why + ": a abertura saiu");
                window.CloseConsent(false);
            }
            Click(Named<Button>(window, "Captions"));
            window.Navigate(ShellPage.Translate);
            Pump(400);
            Equal(0, engine.Started.Count, "sem permissao nada ligou");
            bench.NoErrors();
        });

        Test("janela principal: ao ligar, a luz sai do botao pelo corte e volta por ele", () =>
        {
            if (!Motion.Enabled) return;
            var power = Named<Button>(window, "Power");
            var before = Named<System.Windows.Shapes.Rectangle>(window, "PowerBefore");
            // A cor da foto num ponto do botao que nao tem letra nem icone.
            Color Kept()
            {
                var picture = (System.Windows.Media.Imaging.BitmapSource)((ImageBrush)before.Fill).ImageSource;
                var pixel = new byte[4];
                picture.CopyPixels(new Int32Rect(picture.PixelWidth - 8, 8, 1, 1), pixel, 4, 0);
                return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
            }
            var light = ((SolidColorBrush)window.FindResource("Luz")).Color;
            void Gone(string why) => Assert(before.Visibility == Visibility.Collapsed && before.Fill == null && power.Clip == null, why + ": so o botao novo fica");

            Assert(Lit() && power.Clip == null, "comeca aceso e parado");
            window.Show(Snapshot.Idle(EngineState.Starting, ""));
            Assert(!Lit() && before.Visibility == Visibility.Visible, "o botao novo ja vale e o antigo ainda se ve");
            Equal(light, Kept(), "o antigo com a luz");
            // No meio do caminho cada lado da diagonal mostra um dos dois, e nenhum ponto fica sem dono.
            var move = (TranslateTransform)((TransformGroup)power.Clip!.Transform).Children[1];
            Motion.Set(move, TranslateTransform.XProperty, 40);
            foreach (double y in new[] { 2.0, 22, 42 })
            {
                double edge = 40 + Cut.Slope * y;
                Assert(power.Clip.FillContains(new Point(edge - 1, y)) && !before.Clip.FillContains(new Point(edge - 1, y)), "a esquerda, o novo");
                Assert(!power.Clip.FillContains(new Point(edge + 1, y)) && before.Clip.FillContains(new Point(edge + 1, y)), "a direita, o antigo");
            }

            // Desligar e ligar no mesmo instante, como ao salvar os ajustes: o Ligar aceso do meio nao pisca.
            window.Show(DiagnosticsScenarios.Reading(12));
            Pump(500);
            Gone("ligado");
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            window.Show(Snapshot.Idle(EngineState.Starting, ""));
            Assert(Kept() != light, "a foto e do Desligar, sem luz");
            Pump(500);
            Gone("reiniciado");

            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Assert(Lit() && Kept() != light, "ao desligar o antigo e o apagado");
            Pump(500);
            Gone("desligado");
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

            // Servidor proprio faltando algo: a placa da IA leva a secao dele, ja aberta.
            (service.Current.ContextAiBaseUrl, service.Current.ContextAi) = ("http://127.0.0.1:8080", ContextAiMode.Custom);
            service.Save();
            window.Navigate(ShellPage.Context);
            // O botao trocou de funcao agora: ele espera um instante antes de aceitar o clique.
            Pump(700);
            Click(Find<Button>(Host()).Single(b => b.Content as string == "Ir para Ajustes"));
            Pump(120);
            Assert(Host().Content is SettingsPage settings && Named<FrameworkElement>(settings, "OwnServerPanel").IsVisible, "a secao do servidor proprio");
            (service.Current.ContextAiBaseUrl, service.Current.ContextAi) = ("", ContextAiMode.Off);
            service.Save();
            window.Navigate(ShellPage.Translate);
            Pump(120);
            bench.NoErrors();
        });

        Test("janela principal: a permissao cita todos os servicos que podem receber os textos", () =>
        {
            var names = new Dictionary<string, string> { ["api-free.deepl.com"] = "DeepL", ["translate.googleapis.com"] = "Google Tradutor", ["api.mymemory.translated.net"] = "MyMemory" };
            foreach (var kind in new[] { ProviderKind.GoogleWeb, ProviderKind.DeepL })
            {
                var net = new DeadNet();
                using var http = new HttpClient(net);
                var provider = ProviderFactory.Create(kind, http, "chave-de-teste:fx", null);
                try { provider.TranslateAsync(new[] { "台詞" }, "ja", "pt-BR", default).GetAwaiter().GetResult(); }
                catch (TranslationException) { }
                Assert(net.Hosts.Count == 2, $"{kind}: o servico e a reserva: {string.Join(", ", net.Hosts)}");
                foreach (var host in net.Hosts) Assert(MainWindow.ProviderName(kind).Contains(names[host]), $"{kind}: '{MainWindow.ProviderName(kind)}' nao cita {host}");
            }
            // Com a IA num servidor da pessoa, a mesma permissao vale para ele.
            var asked = Named<TextBlock>(window, "ConsentService");
            window.AskConsent();
            Assert(!asked.Text.Contains("servidor próprio"), "sem ele, nada a dizer");
            window.CloseConsent(false);
            service.Current.ContextAi = ContextAiMode.Custom;
            window.AskConsent();
            Assert(asked.Text.Contains("servidor próprio de IA"), asked.Text);
            window.CloseConsent(false);
            service.Current.ContextAi = ContextAiMode.Off;
            Pump(400);
            bench.NoErrors();
        });

        Test("janela principal: pergunta antes de enviar textos, e sair da pagina responde que nao", () =>
        {
            var power = Named<Button>(window, "Power");
            var compact = Named<Button>(window, "CompactButton");
            var panel = Named<FrameworkElement>(window, "Consent");
            var yes = Named<Button>(window, "ConsentYes");
            var answer = window.AskConsent();
            // Ate a animacao assentar: com a maquina cheia ela passa dos 350 ms.
            for (int i = 0; i < 40 && Math.Abs(Named<System.Windows.Shapes.Polygon>(window, "ConsentEdge").RenderTransform.Value.OffsetX - (panel.ActualWidth - 176)) > 1e-6; i++) Pump(50);
            Equal(Visibility.Visible, panel.Visibility, "a pergunta aparece por cima da pagina");
            Assert(!power.IsEnabled && !compact.IsEnabled, "com a pergunta aberta, o Ligar e a barra compacta esperam");
            Assert(!Host().IsEnabled, "a pagina atras do painel nao responde");
            Assert(Named<TextBlock>(window, "ConsentService").Text.Contains("Google Tradutor (se ele falhar, MyMemory)"), "diz para onde os textos vao");
            Equal(((SolidColorBrush)window.FindResource("PadraoFundo")).Color, ((SolidColorBrush)((Panel)panel).Background).Color, "placa do tema, nao da moldura");
            Equal("Agora não|Permitir e ligar", string.Join("|", Find<Button>(panel).Select(b => ((KeyTip)b.ToolTip).Text)), "as dicas trazem as teclas");
            // A borda cortada: uma tira por dentro do recorte, no prumo da diagonal.
            var strip = Named<System.Windows.Shapes.Polygon>(window, "ConsentEdge");
            double shift = strip.RenderTransform.Value.OffsetX;
            foreach (double y in new[] { 1.0, 100, 228 })
            {
                double edge = shift + Cut.Slope * y;
                Assert(strip.RenderedGeometry.FillContains(new Point(edge - 1 - shift, y)), "a tira acompanha a diagonal em " + y);
                Assert(panel.Clip!.FillContains(new Point(edge - .5, y)) && !panel.Clip.FillContains(new Point(edge + .5, y)), "o painel acaba nela em " + y);
            }
            Equal(panel.ActualWidth - 176, shift, "e para a 176 px do canto");
            Assert(yes.IsDefault && Find<Button>(panel).Single(b => b != yes).IsCancel, "Enter aceita e Esc recusa");
            window.CloseConsent(false);
            Equal(false, answer.GetAwaiter().GetResult());
            Assert(power.IsEnabled && compact.IsEnabled && Host().IsEnabled, "tudo volta na hora");
            Assert(!panel.IsHitTestVisible, "o painel que sai nao pega o mouse");
            // Perguntar de novo com o painel ainda saindo: ele volta e fica.
            var again = window.AskConsent();
            Pump(500);
            Assert(panel.Visibility == Visibility.Visible && panel.IsHitTestVisible && !again.IsCompleted, "a pergunta nova fica");
            Assert(panel.InputHitTest(new Point(100, panel.ActualHeight / 2)) != null, "inteira, sem o corte no meio");
            window.CloseConsent(false);
            Pump(400);
            Equal(Visibility.Collapsed, panel.Visibility, "a pergunta some");

            var second = window.AskConsent();
            Pump(100);
            window.Navigate(ShellPage.History);
            Equal(Visibility.Collapsed, panel.Visibility, "trocar de pagina tira o painel na hora");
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

        Test("janela principal: nada e enviado sem a permissao, por nenhum caminho que liga", () =>
        {
            var power = Named<Button>(window, "Power");
            var panel = Named<FrameworkElement>(window, "Consent");
            var no = Find<Button>(panel).Single(b => b != Named<Button>(window, "ConsentYes"));
            Click(power);
            Pump(60);
            Equal(Visibility.Visible, panel.Visibility, "ligar pergunta antes");
            Equal(0, engine.Started.Count, "com a pergunta aberta nada ligou");
            Click(no);
            Pump(60);
            Equal("Desligado", Word(), "Agora nao: continua desligado");
            Assert(engine.Started.Count == 0 && !service.Current.OnlineConsent, "e nada foi permitido");

            // Pela barra compacta: ela fecha e a janela volta com a pergunta.
            service.Current.CompactPosition = new[] { -30000.0, -30000.0 };
            Click(Named<Button>(window, "CompactButton"));
            Pump(60);
            Assert(window.Compact != null && !window.IsVisible, "na barra compacta a janela some");
            var bar = window.Compact!;
            bar.Left = -29000;
            Click((Button)bar.FindName("PowerButton"));
            Pump(60);
            Assert(window.Compact == null && window.IsVisible, "a pergunta traz a janela de volta");
            Equal("-29000|-30000", string.Join("|", service.Current.CompactPosition!), "a barra lembra onde estava");
            Equal(Visibility.Visible, panel.Visibility, "com a pergunta");
            Equal(0, engine.Started.Count, "nada ligou");
            Click(Named<Button>(window, "ConsentYes"));
            Assert(!panel.IsHitTestVisible && power.IsEnabled, "respondida, a pergunta ja nao vale nada enquanto sai");
            Pump(400);
            Equal(Visibility.Collapsed, panel.Visibility, "a pergunta saiu");
            Equal(1, engine.Started.Count, "Permitir e ligar liga uma vez");
            Assert(new SettingsService(Path.Combine(bench.Temp, "janela.json")).Current.OnlineConsent, "a permissao fica gravada");
            Equal("Preparando", Word());
            Click(power);
            Pump(60);
            Equal("Desligado", Word(), "cancelar a partida desliga");
            Click(power);
            Pump(60);
            Equal(Visibility.Collapsed, panel.Visibility, "com a permissao dada, nao pergunta de novo");
            Equal(2, engine.Started.Count);
            bench.NoErrors();
        });

        Test("janela principal: com a sessao aberta e parada num erro, Tentar de novo liga de novo", () =>
        {
            int before = engine.Started.Count, stopped = engine.Stopped;
            engine.Publish(DiagnosticsScenarios.Reading(12) with { State = EngineState.Error, Message = "Falha ao ler a tela: tempo esgotado", Translator = ServiceHealth.Offline });
            Pump(80);
            Equal("Algo deu errado", Word(), "o erro da leitura vem antes do erro do tradutor");
            Equal("Falha ao ler a tela: tempo esgotado", Detail(), "a primeira frase do erro");
            Assert(Icon.GetGlyph(Named<Button>(window, "Power")) == null, "Tentar de novo nao tem icone");
            Equal("Tentar de novo", PowerText());
            Assert(Lit(), "o que resolve o problema fica aceso");
            Equal(MarkKind.Off, Mark("CaptureMark"), "nada esta sendo lido: a saude apaga");
            bool stays = false;
            engine.Starting = () => stays = AiStays(window);
            Click(Named<Button>(window, "Power"));
            engine.Starting = null;
            Assert(stays, "o servidor da IA nao cai entre uma e outra");
            Pump(80);
            Equal(before + 1, engine.Started.Count, "um clique tenta de novo");
            Equal(stopped + 1, engine.Stopped, "e a sessao com erro foi encerrada");
            Equal("Preparando", Word());
            bench.NoErrors();
        });

        Test("janela principal: marcar a area com a traducao ligada para a leitura, segura os atalhos e nao derruba a IA", () =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            var ask = TranslatePage.AskArea;
            var mode = service.Current.CaptureMode;
            int before = engine.Started.Count;
            string during = "";
            void PressPower() => SendMessageW(handle, 0x0312, 0x5454, IntPtr.Zero);
            try
            {
                foreach (var area in new RectI?[] { new(10, 20, 640, 360), null })
                {
                    TranslatePage.AskArea = (_, _) =>
                    {
                        PressPower();
                        SendMessageW(handle, 0x0312, 0x5456, IntPtr.Zero);
                        during = $"{window.Session.IsOn} {AiStays(window)} {window.Compact != null} {engine.Started.Count - before}";
                        return area;
                    };
                    ((TranslatePage)Host().Content).PickRegion();
                    Equal("False True False 0", during, "parada, com a IA de pe, sem barra compacta e sem ligar no meio");
                    Equal(++before, engine.Started.Count, "ligou de novo, uma vez");
                    Equal(Core.CaptureMode.Region, engine.Started[^1].CaptureMode, "ja com a area");
                    Equal("10 20 640 360", string.Join(" ", engine.Started[^1].Region!));
                }
                PressPower();
                Assert(!window.Session.IsOn && !AiStays(window), "depois, o atalho volta a valer e desligar encerra a IA");
                PressPower();
                Equal(before + 1, engine.Started.Count, "e liga");
            }
            finally
            {
                TranslatePage.AskArea = ask;
                (service.Current.CaptureMode, service.Current.Region) = (mode, null);
                ((TranslatePage)Host().Content).Enter();
            }
            Pump(80);
            bench.NoErrors();
        });

        Test("janela principal: salvar os ajustes ligado reinicia com o novo, e sem permissao para", () =>
        {
            Assert(engine.Started.Count > 0 && Word() == "Preparando", "comeca ligado");
            var translate = (TranslatePage)Host().Content;
            var panel = Named<FrameworkElement>(window, "Consent");
            var no = Find<Button>(panel).Single(b => b != Named<Button>(window, "ConsentYes"));
            SettingsPage Settings()
            {
                window.Navigate(ShellPage.Settings);
                Pump(80);
                return (SettingsPage)Host().Content;
            }

            int before = engine.Started.Count;
            var page = Settings();
            Named<Slider>(page, "FontScale").Value = 1.3;
            service.Current.TargetLanguage = "es";
            Click(Named<Button>(page, "Save"));
            Pump(80);
            Equal(before + 1, engine.Started.Count, "reiniciou uma vez");
            Equal(1.3f, engine.Started[^1].FontScale, "com o que foi salvo");
            Equal("es", ((LangOption)Named<ComboBox>(translate, "TargetBox").SelectedItem).Code, "a pagina Traduzir le as preferencias de novo");

            // Trocar de servico cancela a permissao: para de enviar e pergunta na hora.
            Named<ComboBox>(page, "Provider").SelectedIndex = 2;
            Click(Named<Button>(page, "Save"));
            Pump(80);
            Equal(before + 1, engine.Started.Count, "nada vai para o servico novo sem permissao");
            Equal("Desligado", Word());
            Equal(Visibility.Visible, panel.Visibility, "a pergunta aparece");
            Assert(Named<TextBlock>(window, "ConsentService").Text.Contains("DeepL"), "sobre o servico novo");
            Click(no);
            Pump(80);
            Equal(before + 1, engine.Started.Count, "Agora nao: fica desligado");

            // Desmarcar a permissao para a traducao; a pergunta fica para quando a pessoa ligar.
            service.Current.OnlineConsent = true;
            Click(Named<Button>(window, "Power"));
            Pump(80);
            Equal(before + 2, engine.Started.Count, "ligado de novo");
            page = Settings();
            Named<CheckBox>(page, "Consent").IsChecked = false;
            Click(Named<Button>(page, "Save"));
            Pump(80);
            Equal("Desligado", Word(), "sem permissao, para");
            Equal(Visibility.Collapsed, panel.Visibility, "sem insistir na pergunta");
            Equal(before + 2, engine.Started.Count);

            service.Current.TargetLanguage = "pt-BR";
            Named<ComboBox>(page, "Provider").SelectedIndex = 1;
            Click(Named<Button>(page, "Save"));
            window.Navigate(ShellPage.Translate);
            Pump(80);
            bench.NoErrors();
        });

        Test("janela principal: traduzindo neste computador liga sem perguntar; a segunda opiniao do Google pergunta, e recusar ainda liga", () =>
        {
            var (power, panel, yes) = (Named<Button>(window, "Power"), Named<FrameworkElement>(window, "Consent"), Named<Button>(window, "ConsentYes"));
            var no = Find<Button>(panel).Single(b => b != yes);
            window.Session.TurnOff();
            (service.Current.Provider, service.Current.OnlineConsent, service.Current.OnlineRefine) = (ProviderKind.Local, false, false);
            window.Navigate(ShellPage.Translate);
            Pump(60);
            int before = engine.Started.Count;
            Click(power);
            Pump(60);
            Equal(Visibility.Collapsed, panel.Visibility, "nada sai do computador: nada a perguntar");
            Equal(before + 1, engine.Started.Count, "ligou na hora");
            Click(power);

            service.Current.OnlineRefine = true;
            Click(power);
            Pump(60);
            Equal(Visibility.Visible, panel.Visibility, "melhorar pela internet pergunta");
            Assert(Named<TextBlock>(window, "ConsentService").Text.Contains("Google Tradutor"), "para onde vai");
            // Sair da pagina nao e resposta: nada liga e a escolha continua.
            window.Navigate(ShellPage.History);
            Pump(60);
            Assert(service.Current.OnlineRefine && engine.Started.Count == before + 1, "so saiu da pagina");
            Click(power);
            Pump(60);
            Click(no);
            Pump(60);
            Equal(before + 2, engine.Started.Count, "recusar traduz sem a internet");
            Assert(!service.Current.OnlineRefine && !service.Current.OnlineConsent, "e nada foi permitido");
            Click(power);

            service.Current.OnlineRefine = true;
            Click(power);
            Pump(60);
            Click(yes);
            Pump(60);
            Assert(service.Current is { OnlineRefine: true, OnlineConsent: true } && engine.Started.Count == before + 3, "permitir liga com ela");
            // Enquanto um idioma baixa o pe diz qual, no lugar de parecer parado.
            var pack = Core.Translation.Local.LanguagePack.All.First(p => p.Source == "ja");
            window.Show(DiagnosticsScenarios.Reading(12) with { Downloading = new(pack, 12_000_000, 40_000_000) });
            Assert(Word() == "Baixando japonês" && Detail().Contains("30"), Word() + " " + Detail());
            window.Session.TurnOff();
            (service.Current.Provider, service.Current.OnlineConsent, service.Current.OnlineRefine) = (ProviderKind.GoogleWeb, false, false);
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(400);
            bench.NoErrors();
        });

        Test("janela principal: preferencias que nao foram gravadas e traducoes que nao foram apagadas aparecem na janela", () =>
        {
            string file = Path.Combine(service.Folder, "janela.json"), memory = Path.Combine(service.LocalFolder, Core.Translation.TranslationMemory.FileName);
            window.Session.TurnOff();
            window.Navigate(ShellPage.Translate);
            var page = (TranslatePage)Host().Content;
            string usual = Named<TextBlock>(page, "Sentence").Text;
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) Assert(!service.Save(), "o arquivo esta preso");
            window.Show(window.Session.Current);
            Equal(service.LoadError, Named<TextBlock>(page, "Sentence").Text, "a frase da pagina diz");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "ProblemMark").Visibility, "com o quadrado Coral");
            Assert(service.Save(), "solto");
            window.Show(window.Session.Current);
            Equal(usual, Named<TextBlock>(page, "Sentence").Text, "gravou: volta a frase de sempre");
            Equal(Visibility.Collapsed, Named<FrameworkElement>(page, "ProblemMark").Visibility);

            window.Navigate(ShellPage.Settings);
            var settings = (SettingsPage)Host().Content;
            settings.OpenPage(2);
            Pump(60);
            var (forget, failed) = (Named<Button>(settings, "ForgetButton"), Named<Notice>(settings, "ForgetFailed"));
            File.WriteAllText(memory, "traducoes");
            using (File.Open(memory, FileMode.Open, FileAccess.Read, FileShare.None)) Click(forget);
            Assert(failed.IsVisible && !forget.IsVisible && !Named<FrameworkElement>(settings, "Forgotten").IsVisible, "nao diz que apagou");
            Equal("Não foi possível apagar: o arquivo está em uso.", failed.Text);
            settings.Enter();
            Click(forget);
            Assert(!File.Exists(memory) && Named<FrameworkElement>(settings, "Forgotten").Visibility == Visibility.Visible, "solto: apagou");
            settings.Enter();
            window.Navigate(ShellPage.Translate);
            bench.NoErrors();
        });

        // Os erros do motor podem ser compridos: esses terminam em reticencias, com a mensagem inteira na dica.
        Test("janela principal: fora dos erros, o detalhe do pe cabe inteiro em todos os estados", () =>
        {
            var reading = DiagnosticsScenarios.Reading(12);
            var states = new List<Snapshot>
            {
                Snapshot.Idle(EngineState.Off, ""), Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."), reading,
                Snapshot.Idle(EngineState.Error, "O Windows não permitiu excluir as legendas da captura (exige Windows 10 versão 2004 ou mais nova)."),
                Snapshot.Idle(EngineState.Error, "Não foi possível iniciar: arquivo de modelo ausente"),
                Snapshot.Idle(EngineState.Error, "Não foi possível iniciar o reconhecimento de texto. Veja o registro em Diagnóstico."), reading with { State = EngineState.Error, Message = "Falha ao ler a tela: tempo esgotado" },
            };
            // Os motivos de pausa que o motor da.
            states.AddRange(new[]
            {
                "Pausado: janela sensível em foco (título contém \"banco\").", "A janela escolhida não está aberta.", "A janela escolhida está minimizada.",
                "A janela escolhida está fora do monitor capturado.", "A região selecionada não cabe neste monitor.",
            }.Select(why => reading with { State = EngineState.Paused, Message = why }));
            states.Add(reading with { Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão. Verifique a internet." });
            states.Add(reading with { Translator = ServiceHealth.Offline, TranslatorError = "Google: o serviço demorou demais para responder." });
            states.Add(reading with { Translator = ServiceHealth.RateLimited, TranslatorError = "Google: o serviço recusou o pedido." });
            states.AddRange(new[] { ServiceHealth.Offline, ServiceHealth.RateLimited, ServiceHealth.BadCredentials }.Select(health => reading with { Translator = health }));
            var detail = Named<TextBlock>(window, "StateDetail");
            var cut = new List<string>();
            foreach (double width in new[] { 940.0, 800 })
            {
                window.Width = width;
                Pump(80);
                foreach (var state in states)
                {
                    window.Show(state);
                    window.UpdateLayout();
                    if (Tips.IsCut(detail) && state.State != EngineState.Error) cut.Add($"{width}: {Word()} {detail.Text}");
                    if (state.State == EngineState.Error) Equal(state.Message, Tip("StateBlock"), "o erro inteiro fica na dica");
                    if (width == 940) Assert(detail.Text.Length > 0, "na largura padrao todo estado tem um detalhe: " + Word());
                }
                Click(Named<Button>(window, "Captions"));
                window.Show(reading);
                window.UpdateLayout();
                if (Tips.IsCut(detail)) cut.Add($"{width}: {detail.Text}");
                Click(Named<Button>(window, "Captions"));
            }
            window.Width = 940;
            Pump(80);
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Assert(cut.Count == 0, "cortados: " + string.Join(" / ", cut));
            Equal("Uma janela sensível está na frente|A janela não está aberta|Janela minimizada|Janela fora do monitor capturado|A região não cabe neste monitor",
                string.Join("|", states.Where(s => s.State == EngineState.Paused).Select(s => MainWindow.Reason(s.Message))));
            bench.NoErrors();
        });

        Test("janela principal: a linha acesa corre uma vez ao ligar, nao a cada volta de uma pausa", () =>
        {
            var spark = Named<FrameworkElement>(window, "Spark");
            var reading = DiagnosticsScenarios.Reading(12);
            // Com as animacoes desligadas no Windows ela nunca corre.
            var runs = Motion.Enabled ? Visibility.Visible : Visibility.Collapsed;
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(900);
            window.Show(Snapshot.Idle(EngineState.Starting, ""));
            Equal(runs, spark.Visibility, "ligou: corre junto com o botao, sem esperar os modelos");
            Pump(900);
            Equal(Visibility.Collapsed, spark.Visibility, "uma volta so");
            window.Show(reading);
            Equal(Visibility.Collapsed, spark.Visibility, "a leitura comecar nao repete a linha");
            foreach (var pause in new[] { reading with { State = EngineState.Paused }, reading with { Translator = ServiceHealth.Offline }, reading with { State = EngineState.Error } })
            {
                window.Show(pause);
                window.Show(reading);
                Equal(Visibility.Collapsed, spark.Visibility, "voltar nao repete a linha");
            }
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            window.Show(reading);
            Equal(runs, spark.Visibility, "ligado de novo, com os modelos prontos, corre de novo");
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(900);
            bench.NoErrors();
        });

        Test("janela principal: minimizada nada trabalha, e ela volta do tamanho que estava", () =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            // Os avisos do Windows chegam com a janela escondida: assim ela nao muda de tamanho num monitor.
            void Tell(int kind) => SendMessageW(handle, 0x0005, kind, IntPtr.Zero);
            const int Restored = 0, Minimized = 1, Maximized = 2;
            var page = (TranslatePage)Host().Content;
            string Preview() => Named<TextBlock>(page, "PreviewText").Text;
            var reading = DiagnosticsScenarios.Reading(12);
            window.Show(reading);
            window.Hide();
            try
            {
                Tell(Maximized);
                Equal(WindowState.Maximized, window.WindowState);
                Assert(Named<Border>(window, "Outline").BorderThickness.Left == 0 && Named<Grid>(window, "Root").Margin.Left >= 7, "maximizada: sem contorno e com a margem do sistema");
                Tell(Minimized);
                Equal(WindowState.Minimized, window.WindowState);
                Equal(Visibility.Hidden, Host().Visibility, "minimizada, a pagina sai de vista: relogios e luz param");
                window.Show(reading with { Blocks = 30 });
                Equal("11 de 12 na tela", Preview(), "e nao se atualiza");
                window.Restore();
                Equal(WindowState.Maximized, window.WindowState, "volta maximizada");
                Tell(Maximized);
                Equal(Visibility.Visible, Host().Visibility, "de volta");
                Equal("11 de 30 na tela", Preview(), "com o estado de agora");
                Tell(Restored);
                Assert(Named<Border>(window, "Outline").BorderThickness.Left == 1 && Named<Grid>(window, "Root").Margin.Left == 0, "normal: contorno de 1 px na borda");
                Tell(Minimized);
                window.Restore();
                Equal(WindowState.Normal, window.WindowState, "quem estava normal volta normal");
                // Falta a area e o atalho chega com a janela na barra de tarefas: ela volta, na pagina que a marca.
                Tell(Restored);
                window.Navigate(ShellPage.History);
                Tell(Minimized);
                var mode = service.Current.CaptureMode;
                service.Current.CaptureMode = Core.CaptureMode.Region;
                SendMessageW(handle, 0x0312, 0x5454, IntPtr.Zero);
                Assert(window.WindowState == WindowState.Normal && Host().Content is TranslatePage, "sem area marcada, o atalho traz a janela");
                service.Current.CaptureMode = mode;
                page.Enter();
            }
            finally
            {
                Tell(Restored);
                window.WindowState = WindowState.Normal;
                window.Left = window.Top = -30000;
                window.Show();
                window.Show(Snapshot.Idle(EngineState.Off, ""));
                Pump(80);
            }
            Equal(Visibility.Visible, Host().Visibility);
            bench.NoErrors();
        });

        Test("janela principal: o Tab segue a tela: haste, pagina, pe e botoes da janela", () =>
        {
            var stem = Named<Panel>(window, "Stem");
            var foot = Named<Panel>(window, "Foot");
            // Por onde o Tab passa, a partir do comeco da janela.
            List<Control> Walk()
            {
                window.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                var stops = new List<Control> { (Control)Keyboard.FocusedElement };
                while (stops.Count < 160)
                {
                    stops[^1].MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                    if (Keyboard.FocusedElement is not Control next || stops.Contains(next)) break;
                    stops.Add(next);
                }
                return stops;
            }
            string Area(Control c) => stem.IsAncestorOf(c) ? "haste" : foot.IsAncestorOf(c) ? "pe" : Host().IsAncestorOf(c) ? "pagina" : "janela";
            string Said(Control c) => c is ContentControl { Content: string text } ? text : c.Name;
            foreach (var target in new[] { ShellPage.Translate, ShellPage.History, ShellPage.Context, ShellPage.Settings, ShellPage.Diagnostics })
            {
                window.Navigate(target);
                // Com textos, os botoes de limpar e copiar do historico ligam.
                window.Show(RenderPreview.Live(4));
                if (target == ShellPage.Settings) Named<CheckBox>((SettingsPage)Host().Content, "ReduceMotion").IsChecked = true;
                Pump(120);
                var stops = Walk();
                Equal("haste pagina pe janela", string.Join(" ", stops.Select(Area).Aggregate(new List<string>(), (areas, area) => { if (areas.LastOrDefault() != area) areas.Add(area); return areas; })), "areas em " + target);
                Equal("Legendas|Desligar", string.Join("|", stops.Where(c => Area(c) == "pe").Select(Said)), "pe");
                var last = string.Join("|", stops.Where(c => Area(c) == "pagina").Select(Said));
                string expected = target switch { ShellPage.History => "Limpar|Copiar tudo", ShellPage.Settings => "Restaurar padrões|Descartar|Salvar", ShellPage.Context => "Ir para Traduzir", ShellPage.Diagnostics => "Congelar a lista|Abrir pasta de registros|Copiar relatório", _ => "Ver histórico" };
                Assert(last.EndsWith(expected), $"fim da pagina {target}: {last}");
                if (target == ShellPage.Settings) Click(Named<Button>((SettingsPage)Host().Content, "Discard"));
            }

            // Em cada aba, nada que se clica fica fora do caminho do Tab.
            static IEnumerable<DependencyObject> Below(DependencyObject at)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
                {
                    var child = VisualTreeHelper.GetChild(at, i);
                    yield return child;
                    foreach (var deeper in Below(child)) yield return deeper;
                }
            }
            foreach (var target in new[] { ShellPage.Settings, ShellPage.Diagnostics })
            {
                window.Navigate(target);
                window.Show(RenderPreview.Live(4));
                var tabs = Named<Segmented>((FrameworkElement)Host().Content, "Tabs");
                for (int tab = 0; tab < tabs.Items.Split('|').Length; tab++)
                {
                    tabs.Selected = tab;
                    Pump(120);
                    var stops = Walk();
                    var missed = Below(window).OfType<Control>()
                        .Where(c => c is ButtonBase or TextBox or PasswordBox or ComboBox or Slider && c is { IsVisible: true, IsEnabled: true, Focusable: true, IsTabStop: true } && !stops.Contains(c))
                        .Select(c => c.GetType().Name + " " + Said(c)).ToList();
                    Equal("", string.Join("|", missed), $"fora do Tab em {target}, aba {tab}");
                }
                tabs.Selected = 0;
            }
            window.Navigate(ShellPage.Translate);
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(120);
            bench.NoErrors();
        });

        Test("janela principal: o pe, a haste e a pagina acompanham os sete estados", () =>
        {
            var page = (TranslatePage)Host().Content;
            var reading = DiagnosticsScenarios.Reading(12, new RegionReport(1, new RectI(60, 600, 700, 40), "昨日の夜", "Ontem à noite", "Exibido", null, 0.98f, "ja"));
            string Title() => Named<TextBlock>(page, "TitleText").Text;
            string Sentence() => Named<TextBlock>(page, "Sentence").Text;
            var captions = Named<Button>(window, "Captions");
            string HealthWords() => string.Join("|", new[] { "CaptureText", "ReadingText", "TranslatorText" }.Select(name => Named<TextBlock>(window, name).Text));

            window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
            Pump(60);
            Equal("Preparando", Word());
            Equal("Carregando o reconhecimento", Detail());
            Equal("Carregando o reconhecimento de texto...", Tip("StateBlock"), "a mensagem inteira fica na dica");
            Equal("Cancelar", PowerText());
            Assert(!Lit(), "ligado, o botao principal nao fica aceso");
            Equal("PREPARANDO", Title());
            Equal("Carregando o reconhecimento de texto.", Sentence());
            Equal(MarkKind.Off, Mark("StateSquare"), "preparando: o quadrado ainda e contorno");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Pattern").Visibility, "preparando: o padrao fica");
            Equal("A leitura já vai começar.", Named<TextBlock>(page, "PreviewText").Text);
            Equal(MarkKind.Working, Mark("CaptureMark"), "captura em ordem");
            Equal(MarkKind.Attention, Mark("ReadingMark"), "leitura ainda sem dispositivo");
            Equal(MarkKind.Attention, Mark("TranslatorMark"), "tradutor ainda sem resposta");
            Equal("Leitura: preparando", Tip("ReadingRow"));
            Equal("Captura|Leitura · preparando|Tradutor · esperando", HealthWords(), "fora do normal, a palavra entra depois do nome");
            Assert(!captions.IsEnabled, "preparando ainda nao ha legendas");

            window.Show(reading);
            Pump(60);
            Equal("Ao vivo", Word());
            Equal("Desligar", PowerText());
            Equal("TRADUZINDO\nA TELA", Title());
            Equal(MarkKind.Live, Mark("StateSquare"), "quadrado aceso");
            Equal(MarkKind.Working, Mark("TranslatorMark"), "tradutor funcionando");
            Equal("Tradutor: funcionando", Tip("TranslatorRow"));
            Equal("Captura|Leitura|Tradutor", HealthWords(), "em ordem, so os nomes");
            Assert(captions.IsEnabled, "ao vivo o botao Legendas responde");
            Equal("Desligar|Esconder as legendas", Named<KeyTip>(window, "PowerTip").Text + "|" + Named<KeyTip>(window, "CaptionsTip").Text, "dicas dos dois botoes");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "Map").Visibility, "ao vivo: o mapa do que e lido");
            Equal("11 de 12 na tela", Named<TextBlock>(page, "PreviewText").Text);
            Assert(Detail().EndsWith("japonês para português"), "ritmo: " + Detail());
            window.Show(reading with { Translator = ServiceHealth.Unknown });
            Equal(MarkKind.Working, Mark("TranslatorMark"), "tudo veio das traducoes guardadas: o tradutor nao precisou responder");
            window.Show(reading with { Translator = ServiceHealth.Unknown, Translated = 0 });
            Equal(MarkKind.Attention, Mark("TranslatorMark"), "nada traduzido e nenhuma resposta ainda");
            window.Show(reading with { CaptureFailures = 3 });
            Equal(MarkKind.Working, Mark("CaptureMark"), "falhas antigas, ja recuperadas, nao acusam nada");
            window.Show(reading with { Displayed = 12, CaptureFailures = 3, CaptureUnstable = true });
            Equal("12 na tela", Named<TextBlock>(page, "PreviewText").Text, "todos na tela");
            Equal(MarkKind.Attention, Mark("CaptureMark"), "captura com falhas contadas");
            Equal("Captura: com falhas", Tip("CaptureRow"));
            window.Show(reading with { ReadingOnCpu = true });
            window.UpdateLayout();
            Equal(MarkKind.Attention, Mark("ReadingMark"), "a placa falhou: a leitura segue no processador");
            Equal("Leitura: mais lenta, no processador", Tip("ReadingRow"));
            Equal("Captura|Leitura · mais lenta|Tradutor", HealthWords());
            var row = Named<FrameworkElement>(window, "ReadingRow");
            Assert(row.DesiredSize.Width <= row.ActualWidth, $"cabe na haste: {row.DesiredSize.Width} de {row.ActualWidth}");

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
            Equal("Uma janela sensível está na frente", Detail(), "o motivo, sem repetir a palavra do estado");
            Equal("Pausado: janela sensível em foco (Banco). A tradução volta quando ela sair.", Tip("StateBlock"), "a mensagem inteira fica na dica");
            Equal("EM PAUSA", Title());
            Equal("Uma janela sensível está na frente. A tradução volta quando ela sair.", Sentence());
            Equal("Em pausa, nada é lido.", Named<TextBlock>(page, "PreviewText").Text);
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
            Equal("Captura|Leitura|Tradutor · fora do ar", HealthWords());
            Equal("TRADUZINDO\nA TELA", Title(), "a leitura continua");
            Equal("Google: sem conexão. Verifique a internet. O programa tenta de novo sozinho.", Sentence(), "o erro vai para a pagina, com o que acontece agora");
            Equal(Visibility.Visible, Named<FrameworkElement>(page, "ProblemMark").Visibility, "com o quadrado Coral");
            Equal("Desligar", PowerText());
            foreach (var (error, cause) in new[] { ("Google: o serviço demorou demais para responder.", "Demorou para responder"), ("Google: resposta inválida.", "O serviço falhou"), ("Google: erro HTTP 503.", "O serviço falhou") })
            {
                window.Show(reading with { Translator = ServiceHealth.Offline, TranslatorError = error });
                Equal(cause, Detail(), "a internet so leva a culpa quando e dela");
            }
            window.Show(reading with { Translator = ServiceHealth.RateLimited });
            Equal("Limite de uso atingido", Detail());
            window.Show(reading with { Translator = ServiceHealth.RateLimited, TranslatorError = "Google: o serviço recusou o pedido." });
            Equal("O serviço recusou", Detail());
            window.Show(reading with { Translator = ServiceHealth.BadCredentials });
            Equal("Chave de API recusada", Detail());
            window.Show(reading with { Translator = ServiceHealth.BadCredentials, TranslatorError = "DeepL: chave de API recusada." });
            Equal("DeepL: chave de API recusada. Confira a chave em Ajustes > Tradução.", Sentence(), "a chave so a pessoa conserta");

            window.Show(Snapshot.Idle(EngineState.Error, "Não foi possível capturar a tela. Tente o modo janela."));
            Pump(60);
            Equal("Algo deu errado", Word());
            Equal("Não foi possível capturar a tela", Detail(), "a primeira frase, sem o ponto");
            Assert(!captions.IsEnabled, "com falha nao ha legendas");
            Equal("O modelo de leitura não abriu", MainWindow.Failure("Não foi possível iniciar: o modelo de leitura não abriu."), "sem repetir que nao iniciou");
            Equal("O reconhecimento não iniciou", MainWindow.Failure("Não foi possível iniciar o reconhecimento de texto. Veja o registro em Diagnóstico."), "curto, para caber no pe");
            Equal("Não foi possível capturar a tela. Tente o modo janela.", Sentence(), "a mensagem inteira fica na pagina");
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

        Test("janela principal: no pe nada anda quando a palavra muda", () =>
        {
            var foot = Named<FrameworkElement>(window, "Foot");
            double X(string name) => Named<FrameworkElement>(window, name).TranslatePoint(new Point(0, 0), foot).X;
            foreach (var (width, shift) in new[] { (940.0, 0.0), (800, 140) })
            {
                window.Width = width;
                foreach (var state in new[] { Snapshot.Idle(EngineState.Off, ""), Snapshot.Idle(EngineState.Starting, ""), DiagnosticsScenarios.Reading(12), Snapshot.Idle(EngineState.Error, "Um erro bem comprido que não cabe no lugar do detalhe do pé da janela") })
                {
                    window.Show(state);
                    Pump(40);
                    var (captions, power) = (Named<Button>(window, "Captions"), Named<Button>(window, "Power"));
                    Equal("248 616 132x44 760 148x44", $"{X("StateSquare")} {X("Captions") + shift} {captions.ActualWidth}x{captions.ActualHeight} {X("Power") + shift} {power.ActualWidth}x{power.ActualHeight}", Word() + " em " + width);
                    var detail = Named<TextBlock>(window, "StateDetail");
                    Assert(detail.TranslatePoint(new Point(detail.ActualWidth, 0), foot).X <= 604.5 - shift, "o detalhe para 12 px antes do botao, em " + Word());
                }
            }
            window.Width = 940;
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Pump(500);
            bench.NoErrors();
        });

        Test("janela principal: no modo Regiao sem area marcada, o Ligar espera por qualquer caminho", () =>
        {
            var power = Named<Button>(window, "Power");
            var (mode, consent) = (service.Current.CaptureMode, service.Current.OnlineConsent);
            int before = engine.Started.Count;
            (service.Current.CaptureMode, service.Current.OnlineConsent) = (Core.CaptureMode.Region, true);
            Assert(service.Current.Region == null, "sem area");
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Equal("Desligado|Falta marcar a área|Ligar", Word() + "|" + Detail() + "|" + PowerText());
            Assert(!power.IsEnabled, "nao ha o que ligar");
            Click(power);
            Pump(60);
            Equal(before, engine.Started.Count, "nem pelo atalho global");
            // Na barra compacta nao ha o que marque a area: a janela volta, com o botao aceso.
            Click(Named<Button>(window, "CompactButton"));
            Pump(60);
            Click((Button)window.Compact!.FindName("PowerButton"));
            Pump(60);
            Assert(window.Compact == null && window.IsVisible && engine.Started.Count == before, "a barra devolve a janela, sem ligar");
            service.Current.Region = new[] { 10, 10, 640, 360 };
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Assert(power.IsEnabled && Detail() == "Ctrl+Alt+T liga e desliga", "marcada, volta ao normal");
            (service.Current.CaptureMode, service.Current.OnlineConsent, service.Current.Region) = (mode, consent, null);
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            bench.NoErrors();
        });

        Test("janela principal: num monitor pequeno ela abre dentro da area de trabalho", () =>
        {
            string Placed(Rect at, Rect area) => FormattableString.Invariant($"{MainWindow.Inside(at, area)}");
            Equal("490,220,940,600", Placed(new Rect(490, 220, 940, 600), new Rect(0, 0, 1920, 1040)), "cabendo, nada muda");
            Equal("170,0,940,560", Placed(new Rect(170, -20, 940, 600), new Rect(0, 0, 1280, 560)), "baixo demais: encolhe a altura");
            Equal("1920,40,900,500", Placed(new Rect(1900, 0, 940, 600), new Rect(1920, 40, 900, 500)), "no monitor em que ela esta");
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
            var entry = (RadioButton)Named<Panel>(window, "Menu").Children[(int)ShellPage.Settings];
            Assert(Field.GetPending(entry) && entry.ToolTip as string == "Há mudanças por salvar", "o item Ajustes do menu fica marcado");
            window.Navigate(ShellPage.History);
            Assert(Field.GetPending(entry), "tambem nas outras paginas");
            Assert(Lit(), "onde o Ligar volta a acender");
            window.Navigate(ShellPage.Settings);
            Click(Named<Button>(page, "Discard"));
            Pump(60);
            Assert(Lit(), "descartado, o Ligar acende de novo");
            Assert(!Field.GetPending(entry) && entry.ToolTip == null, "e a marca do menu sai");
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

        // Depois deste, os atalhos ficam tomados: vem quase no fim.
        Test("janela principal: nenhum texto cita um atalho que outro programa tomou", () =>
        {
            var reading = DiagnosticsScenarios.Reading(12);
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            Assert(Named<KeyTip>(window, "PowerTip").Works && Named<KeyTip>(window, "CompactTip").Works, "as dicas trazem as teclas");
            window.GiveUp("Ctrl+Alt+T");
            Equal("Use o botão Ligar", Detail());
            Assert(!Named<KeyTip>(window, "PowerTip").Works && Named<KeyTip>(window, "CaptionsTip").Works, "so a dica do atalho tomado perde as teclas");
            window.GiveUp("Ctrl+Alt+H");
            window.Show(reading);
            Click(Named<Button>(window, "Captions"));
            window.Show(reading);
            Equal("Legendas escondidas", Detail());
            Equal("Legendas escondidas. O botão Legendas mostra de novo.", Named<TextBlock>((TranslatePage)Host().Content, "Sentence").Text, "nem a frase da pagina");
            Assert(!Named<KeyTip>(window, "CaptionsTip").Works, "nem a das legendas");
            Click(Named<Button>(window, "Captions"));
            window.Show(Snapshot.Idle(EngineState.Off, ""));
            bench.NoErrors();
        });

        Test("janela principal: fechar encerra o programa sem travar", () =>
        {
            window.Close();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!ended && watch.ElapsedMilliseconds < 8000 && !bench.App.Dispatcher.HasShutdownStarted) Pump(50);
            bench.NoErrors();
            Assert(bench.App.Dispatcher.HasShutdownStarted || ended, "o programa nao encerrou");
            Assert(new SettingsService(Path.Combine(bench.Temp, "janela.json")).Current.IntroSeen, "a abertura vista fica gravada ao fechar");
            Console.WriteLine($"       encerrou em {watch.ElapsedMilliseconds} ms");
        });
    }
}
