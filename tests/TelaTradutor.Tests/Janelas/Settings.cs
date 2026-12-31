using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A pagina de ajustes: o rascunho, a barra de salvar e o que muda na hora.</summary>
internal static class SettingsScenarios
{
    private static T Named<T>(FrameworkElement page, string name) => (T)page.FindName(name);

    /// <summary>Abre a pagina numa janela longe dos monitores e, no fim, devolve o tema que ela trocou.</summary>
    private static void With(SettingsService service, Action<SettingsPage> scenario)
    {
        var page = new SettingsPage(service);
        var window = Host(page);
        try
        {
            window.Show();
            Pump(80);
            scenario(page);
        }
        finally
        {
            window.Close();
            ThemeManager.Apply(AppTheme.Light, AccentColor.Blue);
            Motion.Reduced = false;
        }
    }

    private static Visibility Bar(SettingsPage page) => Named<FrameworkElement>(page, "Pending").Visibility;

    public static void Run(Bench bench)
    {
        var path = Path.Combine(bench.Temp, "a.json");

        Test("ajustes: abrir e salvar sem mexer mantem tudo igual", () =>
        {
            var service = new SettingsService(path);
            var s = service.Current;
            (s.Theme, s.CaptionTheme, s.ReduceMotion, s.Display) = (AppTheme.Dark, CaptionTheme.Dark, false, DisplayMode.Below);
            (s.IntervalMs, s.Device, s.OnlineConsent, s.MinFontSize, s.FontScale) = (100, ComputeDevice.Gpu, true, 9, 1.25f);
            (s.AnimateCaptions, s.WaitForTyping, s.RememberTranslations, s.ShowReading) = (false, false, true, false);
            (s.Accent, s.ShowIntro, s.IntroSeen) = (AccentColor.Violet, false, true);
            s.ExcludedProcesses = new() { "KeePass", "Banco" };
            service.Save();
            var before = JsonSerializer.Serialize(service.Current);
            With(service, page =>
            {
                for (int i = 0; i < 6; i++) { page.OpenPage(i); Pump(60); }
                Assert(!page.Dirty, "abrir nao muda o rascunho");
                Equal(Visibility.Collapsed, Bar(page), "sem mudanca, descartar e salvar nao aparecem");
                Click(Named<Button>(page, "Save"));
            });
            Equal(before, JsonSerializer.Serialize(new SettingsService(path).Current));
            bench.NoErrors();
        });

        Test("ajustes: a chave do registro vem desligada, e ao salvar o programa passa a gravar ou para na hora", () =>
        {
            var folder = Path.Combine(bench.Temp, "registro-" + Guid.NewGuid().ToString("N"));
            var service = new SettingsService(Path.Combine(folder, "settings.json"));
            var log = new DiagnosticsService(Path.Combine(folder, "logs"));
            _ = new SessionController(System.Windows.Threading.Dispatcher.CurrentDispatcher, service, log);
            With(service, page =>
            {
                page.OpenPage(5);
                Pump(60);
                var keep = Named<CheckBox>(page, "KeepLog");
                Assert(keep.IsChecked == false && !page.Dirty, "de fabrica, desligada");
                log.Log("antes");
                Assert(!File.Exists(log.LogPath), "desligada, nada no disco");
                keep.IsChecked = true;
                Click(Named<Button>(page, "Save"));
                log.Log("durante");
                Assert(File.ReadAllText(log.LogPath).Contains("durante"), "ligada, grava");
                keep.IsChecked = false;
                Click(Named<Button>(page, "Save"));
                log.Log("depois");
                Assert(!File.ReadAllText(log.LogPath).Contains("depois"), "desligada, para na hora");
            });
            bench.NoErrors();
        });

        Test("ajustes: um arquivo com valores fora da faixa dos controles nao abre com mudanca por salvar", () =>
        {
            var file = Path.Combine(bench.Temp, "faixas.json");
            foreach (var values in new[] { "50, 0.6, -3, 0.4, 0.2, 0.2, 5", "5000, 2, 50, 3, 0.95, 0.8, 20" })
            {
                var v = values.Split(", ");
                File.WriteAllText(file, $"{{ \"Version\": 2, \"IntervalMs\": {v[0]}, \"FontScale\": {v[1]}, \"FixedFontSize\": {v[2]}, \"BackgroundOpacity\": {v[3]}, " +
                                        $"\"MinConfidence\": {v[4]}, \"Sensitivity\": {v[5]}, \"MinFontSize\": {v[6]} }}");
                With(new SettingsService(file), page =>
                {
                    Assert(!page.Dirty, "ninguem mexeu: " + values);
                    Equal(Visibility.Collapsed, Bar(page), "a barra de salvar nao aparece");
                });
            }
            bench.NoErrors();
        });

        Test("ajustes: padroes nao mudam o que foi salvo ate clicar em Salvar", () =>
        {
            var service = new SettingsService(path);
            var before = JsonSerializer.Serialize(service.Current);
            With(service, page =>
            {
                Click(Find<Button>(page).First(b => b.Content as string == "Restaurar padrões"));
                Pump(60);
                Equal(0, Named<Segmented>(page, "ThemeBox").Selected, "tema");
                Assert(page.Dirty, "os padroes ficam no rascunho");
                Equal(Visibility.Visible, Bar(page), "ha mudanca por salvar");
                Assert(Named<CheckBox>(page, "Consent").IsChecked == true, "a permissao de envio fica como esta");
            });
            Equal(before, JsonSerializer.Serialize(service.Current), "em uso");
            Equal(before, JsonSerializer.Serialize(new SettingsService(path).Current), "no arquivo");
            bench.NoErrors();
        });

        Test("ajustes: descartar volta ao que esta gravado e salvar grava", () =>
        {
            var file = Path.Combine(bench.Temp, "rascunho.json");
            var service = new SettingsService(file);
            int saved = 0, pending = 0;
            With(service, page =>
            {
                page.Saved += () => saved++;
                page.PendingChanged += () => pending++;
                var theme = Named<Segmented>(page, "ThemeBox");
                var lights = Named<Panel>(page, "Lights");
                var scale = Named<Slider>(page, "FontScale");
                var intro = Named<CheckBox>(page, "ShowIntro");
                var excluded = Named<TextBox>(page, "Excluded");
                void Change()
                {
                    // Como a pessoa faria: escolhe Escuro, a cor roxa, solta a abertura, mexe na letra e na lista.
                    Find<RadioButton>(theme).First(b => b.Content as string == "Escuro").IsChecked = true;
                    ((RadioButton)lights.Children[(int)AccentColor.Violet]).IsChecked = true;
                    intro.IsChecked = false;
                    scale.Value = 1.4;
                    excluded.Text = "KeePass, Jogo";
                    Pump(40);
                }

                Assert(!page.Dirty, "comeca igual ao gravado");
                Change();
                Assert(page.Dirty, "o rascunho mudou");
                Equal(Visibility.Visible, Bar(page), "descartar e salvar aparecem");
                Equal(1, pending, "avisa uma vez que ha mudanca por salvar");
                Equal("Roxo", Named<System.Windows.Documents.Run>(page, "LightName").Text, "o nome da luz escolhida");
                Assert(ThemeManager.IsDark, "o tema muda na hora, antes de salvar");
                Equal(ThemeManager.Light(AccentColor.Violet), ((SolidColorBrush)Application.Current.FindResource("Luz")).Color, "a luz muda na hora");
                Equal(AppTheme.Light, service.Current.Theme, "nada vale ate salvar");
                Assert(!File.Exists(file), "nada foi gravado");

                Click(Named<Button>(page, "Discard"));
                Pump(40);
                Assert(!page.Dirty, "descartado");
                Equal(Visibility.Collapsed, Bar(page), "a barra some");
                Equal(2, pending, "avisa que nao ha mais o que salvar");
                Equal(0, theme.Selected, "tema de volta");
                Assert(((RadioButton)lights.Children[0]).IsChecked == true, "luz de volta");
                Assert(intro.IsChecked == true, "abertura de volta");
                Assert(Math.Abs(scale.Value - 1) < 0.001, "letra de volta");
                Equal(string.Join(", ", new AppSettings().ExcludedProcesses), excluded.Text, "lista de volta");
                Assert(!ThemeManager.IsDark, "o tema volta junto");
                Equal(ThemeManager.Light(AccentColor.Blue), ((SolidColorBrush)Application.Current.FindResource("Luz")).Color, "a luz volta junto");

                Change();
                Click(Named<Button>(page, "Save"));
                Pump(40);
                Equal(1, saved, "avisou que gravou");
                Assert(!page.Dirty, "gravado");
                Equal(Visibility.Collapsed, Bar(page), "a barra some depois de salvar");
            });
            var stored = new SettingsService(file).Current;
            Equal(AppTheme.Dark, stored.Theme, "tema gravado");
            Equal(AccentColor.Violet, stored.Accent, "luz gravada");
            Equal(false, stored.ShowIntro, "abertura gravada");
            Equal(1.4f, stored.FontScale, "letra gravada");
            Equal("KeePass|Jogo", string.Join("|", stored.ExcludedProcesses), "lista gravada");
            bench.NoErrors();
        });

        Test("ajustes: o servidor proprio de IA so salva com um endereco que serve, e troca quem faz a segunda leitura", () =>
        {
            var file = Path.Combine(bench.Temp, "servidor.json");
            var service = new SettingsService(file);
            service.Current.UseContextAi(true);
            With(service, page =>
            {
                page.OpenPage(2);
                Pump(60);
                var (panel, url, problem, save) = (Named<FrameworkElement>(page, "OwnServerPanel"), Named<TextBox>(page, "AiUrl"), Named<FrameworkElement>(page, "AiUrlProblem"), Named<Button>(page, "Save"));
                Equal(Visibility.Collapsed, panel.Visibility, "comeca fechado");
                Open(Named<System.Windows.Controls.Primitives.ToggleButton>(page, "OwnServer"), true);
                Pump(60);
                Equal(Visibility.Visible, panel.Visibility);
                url.Text = "http://exemplo.com";
                Equal(Visibility.Collapsed, problem.Visibility, "enquanto escreve nao reclama");
                Assert(page.Dirty && !page.Lit && !save.IsEnabled, "mas nao deixa salvar");
                Equal("Corrija o endereço", Named<TextBlock>(page, "PendingText").Text, "e a barra diz por que");
                Leave(url);
                Equal(Visibility.Visible, problem.Visibility, "ao sair, diz o que ha de errado");
                Equal(TelaTradutor.Core.Context.Ai.AiAddress.Problem("http://exemplo.com"), Named<TextBlock>(page, "AiUrlProblemText").Text);
                url.Text = "http://127.0.0.1:8080";
                Equal(Visibility.Collapsed, problem.Visibility, "consertado, some na hora");
                Assert(!page.Lit && !save.IsEnabled, "sem o modelo nao ha servidor");
                Assert(!Field.GetWrong(url), "o contorno de erro sai junto");
                Equal("Falta o modelo", Named<TextBlock>(page, "PendingText").Text);
                Leave(Named<TextBox>(page, "AiModel"));
                Equal($"Visible {TelaTradutor.Core.Context.Ai.AiAddress.NoModel}", $"{Named<FrameworkElement>(page, "AiModelProblem").Visibility} {Named<TextBlock>(page, "AiModelProblemText").Text}", "e diz o que falta");
                Named<TextBox>(page, "AiModel").Text = " meu-modelo ";
                Named<PasswordBox>(page, "AiKey").Password = "chave-inventada";
                Assert(page.Lit && save.IsEnabled && Named<FrameworkElement>(page, "AiModelProblem").Visibility == Visibility.Collapsed, "da para salvar");
                Click(save);
                Pump(40);
                Assert(!page.Dirty, "gravado: nada fica pendente");
                Equal(ContextAiMode.Custom, service.Current.ContextAi, "a funcao ligada passa a usar o servidor proprio");
                Click(Find<Button>(page).Single(b => b.Content as string == "Restaurar padrões"));
                Pump(40);
                Equal("http://127.0.0.1:8080|chave-inventada", url.Text + "|" + Named<PasswordBox>(page, "AiKey").Password, "os padroes nao apagam o que e da pessoa");
                Click(Named<Button>(page, "Discard"));
                url.Text = "";
                Leave(url);
                Equal(Visibility.Collapsed, problem.Visibility, "sem endereco nao ha erro");
                Click(save);
                Equal(ContextAiMode.Local, service.Current.ContextAi, "sem endereco volta a IA deste computador");
            });
            var stored = new SettingsService(file).Current;
            Equal("meu-modelo|chave-inventada", stored.ContextAiModelName + "|" + stored.ContextAiKey);
            Assert(!File.ReadAllText(file).Contains("chave-inventada"), "a chave nunca vai aberta para o disco");
            bench.NoErrors();
        });

        Test("ajustes: Enter salva e Esc descarta, menos nos campos de varias linhas", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "teclas.json"));
            With(service, page =>
            {
                int saved = 0;
                page.Saved += () => saved++;
                var motion = Named<CheckBox>(page, "ReduceMotion");
                Press(motion, Key.Enter);
                Equal(0, saved, "sem mudanca, Enter nao faz nada");
                motion.IsChecked = true;
                Press(motion, Key.Escape);
                Assert(!page.Dirty && motion.IsChecked == false, "Esc descarta");
                motion.IsChecked = true;
                Press(motion, Key.Enter);
                Equal(1, saved, "Enter salva");
                motion.IsChecked = false;
                Press(Find<RadioButton>(Named<Segmented>(page, "ThemeBox")).First(b => b.IsChecked == true), Key.Enter);
                Equal(2, saved, "tambem a partir de uma opcao ja escolhida");
                page.OpenPage(5);
                Pump(60);
                var excluded = Named<TextBox>(page, "Excluded");
                excluded.Text = "KeePass";
                Press(excluded, Key.Escape);
                Assert(page.Dirty, "no campo de varias linhas, Esc nao descarta");
                Press(excluded, Key.Enter);
                Equal(2, saved, "nem Enter salva");
            });
            bench.NoErrors();
        });

        Test("ajustes: a barra e os avisos dizem o que Salvar vai causar, e a previa fica presa nas Legendas", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "avisos.json"));
            service.Current.RememberTranslations = true;
            With(service, page =>
            {
                var text = Named<TextBlock>(page, "PendingText");
                var remember = Named<CheckBox>(page, "RememberTranslations");
                var note = Named<FrameworkElement>(page, "ForgetNote");
                var pinned = Named<FrameworkElement>(page, "Pinned");
                Equal(Visibility.Collapsed, note.Visibility, "guardando, nenhum aviso");
                remember.IsChecked = false;
                Equal(Visibility.Visible, note.Visibility, "desligar avisa que salvar apaga");
                Equal("Mudanças por salvar", text.Text);
                page.Update(RenderPreview.Live(1));
                Equal("Salvar reinicia a tradução", text.Text, "ao vivo");
                page.Update(Snapshot.Idle(EngineState.Off, ""));
                Equal("Mudanças por salvar", text.Text, "desligada de novo");
                Click(Named<Button>(page, "Discard"));
                Equal(Visibility.Collapsed, note.Visibility, "descartado, o aviso some");

                Equal(Visibility.Collapsed, pinned.Visibility, "a previa e so das Legendas");
                page.OpenPage(1);
                Pump(60);
                var preview = Named<FrameworkElement>(page, "Preview");
                Assert(pinned.IsVisible && preview.ActualHeight == 96, "previa de 96 px");
                double Top() => preview.TranslatePoint(default, page).Y;
                double before = Top();
                Named<Panel>(page, "Panels").Children.OfType<ScrollViewer>().ElementAt(1).ScrollToEnd();
                Pump(60);
                Equal(before, Top(), "rolar nao leva a previa");
                Window.GetWindow(page)!.Width = 588;
                Pump(60);
                remember.IsChecked = false;
                Pump(60);
                Assert(preview.ActualHeight == 96 && preview.ActualWidth <= 588 && text.IsVisible && !Tips.IsCut(text), "na janela estreita a previa e o texto da barra cabem");
            });
            bench.NoErrors();
        });

        Test("ajustes: os idiomas deste computador baixam, mostram o andamento e podem ser apagados", () =>
        {
            var folder = Path.Combine(bench.Temp, "idiomas");
            using var http = new HttpClient(new Refusing(System.Net.HttpStatusCode.ServiceUnavailable));
            var store = new LanguagePackStore(folder, http, LocalTranslationTests.RealLanguages) { RetryWaits = [] };
            var list = new LanguageList();
            (int Ready, int All) counted = (0, 0);
            list.Counted += (ready, all) => counted = (ready, all);
            list.Show(store, "pt-BR");
            var window = Host(list);
            window.Show();
            Pump(60);
            var rows = list.Children.OfType<Border>().ToList();
            Assert(rows.Count > 10 && counted == (1, rows.Count), $"{rows.Count} linguas, {counted}");
            int Row(string code) => LangOption.Sources.Where(l => l.Code is not ("auto" or "pt" or "pt-BR")).Select(l => l.Code).ToList().IndexOf(code);
            int english = Row("en"), spanish = Row("es");
            string Said(int row) => string.Join("|", Find<TextBlock>(rows[row]).Where(t => t.IsVisible).Select(t => t.Text));
            Button Of(int row, string text) => Find<Button>(rows[row]).Single(b => (string)b.Content == text);
            Assert(Said(english).Contains("Já vem com o programa") && !Of(english, "Apagar").IsVisible, Said(english));
            Assert(Said(spanish).Contains(" MB") && Of(spanish, "Baixar").IsVisible, Said(spanish));
            // Sem internet: diz na linha e deixa tentar de novo, sem derrubar nada.
            Click(Of(spanish, "Baixar"));
            for (int i = 0; i < 40 && !Find<Button>(rows[spanish]).Any(b => (string)b.Content == "Tentar de novo"); i++) Pump(50);
            Assert(Of(spanish, "Tentar de novo").IsVisible, Said(spanish));
            // O idioma chega (aqui, posto na pasta) e a linha acompanha.
            foreach (var file in LanguagePack.Route("es", "en")!.Single().Files)
            {
                Directory.CreateDirectory(Path.Combine(folder, "es-en"));
                using var made = File.Create(Path.Combine(folder, "es-en", file.FileName));
                made.SetLength(file.Bytes);
            }
            list.Show(store, "fr");
            list.Show(store, "pt-BR");
            Pump(60);
            rows = list.Children.OfType<Border>().ToList();
            Assert(Said(spanish).Contains("Pronto") && counted.Ready == 2, Said(spanish));
            Click(Of(spanish, "Apagar"));
            Pump(60);
            Assert(counted.Ready == 1 && Of(spanish, "Baixar").IsVisible, "apagado");
            window.Close();
            bench.NoErrors();
        });

        Test("ajustes: trocar de servico guarda a chave protegida e pede a permissao de novo", () =>
        {
            var file = Path.Combine(bench.Temp, "servico.json");
            var service = new SettingsService(file);
            service.Current.Provider = ProviderKind.GoogleWeb;
            service.Current.OnlineConsent = true;
            service.Save();
            With(service, page =>
            {
                page.OpenPage(2);
                Pump(60);
                var provider = Named<ComboBox>(page, "Provider");
                var note = Named<FrameworkElement>(page, "ProviderNote");
                Equal(Visibility.Collapsed, Named<FrameworkElement>(page, "KeyPanel").Visibility, "o Google gratuito nao pede chave");
                Equal(Visibility.Collapsed, note.Visibility, "sem trocar de servico, nenhum aviso");
                provider.SelectedIndex = 2;
                Equal(Visibility.Visible, Named<FrameworkElement>(page, "KeyPanel").Visibility, "o DeepL pede a chave");
                Equal(Visibility.Visible, note.Visibility, "trocar de servico avisa que a permissao sera pedida de novo");
                Named<PasswordBox>(page, "ApiKey").Password = "chave-de-teste:fx";
                Assert(page.Dirty, "o rascunho mudou");
                Click(Named<Button>(page, "Save"));
                Pump(40);
                Assert(!page.Dirty, "gravado: nada fica pendente");
                Equal(Visibility.Collapsed, note.Visibility, "gravado, o aviso some");
                Assert(Named<CheckBox>(page, "Consent").IsChecked == false, "a chave da permissao mostra o que ficou gravado");
                // Voltar ao Google e ao DeepL de novo: a chave digitada continua la.
                provider.SelectedIndex = 1;
                provider.SelectedIndex = 2;
                Equal("chave-de-teste:fx", Named<PasswordBox>(page, "ApiKey").Password, "a chave fica guardada por servico");
                Assert(!page.Dirty, "ir e voltar nao muda nada");
            });
            var stored = new SettingsService(file).Current;
            Equal(ProviderKind.DeepL, stored.Provider, "servico gravado");
            Equal(false, stored.OnlineConsent, "servico novo, permissao nova");
            Equal("chave-de-teste:fx", stored.GetKey(ProviderKind.DeepL), "chave gravada");
            Assert(!File.ReadAllText(file).Contains("chave-de-teste"), "chave em texto puro no disco");
            bench.NoErrors();
        });

        Test("ajustes: a permissao de treino mostra o caderno, e retira-la apaga tudo", () =>
        {
            var service = new SettingsService(Path.Combine(bench.Temp, "treino.json"));
            var book = new TrainingNotebook(Path.Combine(bench.Temp, "caderno.txt"));
            var page = new SettingsPage(service) { Notebook = () => book };
            var window = Host(page);
            window.Show();
            page.OpenPage(5);
            page.Enter();
            Pump(80);
            var training = Named<CheckBox>(page, "Training");
            var panel = Named<FrameworkElement>(page, "NotebookPanel");
            Assert(training.IsChecked == false && panel.Visibility == Visibility.Collapsed, "de fabrica nao ha caderno");
            Click(training);
            training.IsChecked = true;
            Assert(page.Dirty && panel.Visibility == Visibility.Collapsed, "so vale depois de salvar");
            Click(Named<Button>(page, "Save"));
            Pump(60);
            Assert(service.Current.Training && panel.Visibility == Visibility.Visible, "salvo, o caderno aparece");
            Equal("Caderno vazio", Named<System.Windows.Controls.TextBlock>(page, "NotebookCount").Text);
            Assert(!Named<Button>(page, "NotebookSend").IsVisible, "vazio, nao ha o que enviar");
            book.Correct(new Lesson("I overslept", "Esquentei demais", "Perdi a hora", "en", "pt-BR"));
            page.Enter();
            Pump(60);
            Equal("Caderno com 1 trecho", Named<System.Windows.Controls.TextBlock>(page, "NotebookCount").Text);
            Assert(Named<Button>(page, "NotebookSend").IsVisible && File.Exists(book.Path), "da para ver, enviar e apagar");
            training.IsChecked = false;
            Click(Named<Button>(page, "Save"));
            Pump(60);
            Assert(!service.Current.Training && !File.Exists(book.Path) && panel.Visibility == Visibility.Collapsed, "retirada a permissao, o arquivo nao existe mais");
            Equal("O caderno de treino foi apagado.", Named<Notice>(page, "NotebookNotice").Text);
            Legal.Document? asked = null;
            page.ReadRequested += which => asked = which;
            Click(Find<Button>(page).Single(b => b.Content as string == "Termos de uso"));
            Equal(Legal.Document.Terms, asked);
            window.Close();
            bench.NoErrors();
        });

        Test("ajustes: o que nao foi gravado continua por salvar, e o arquivo que estava preso volta inteiro", () =>
        {
            var file = Path.Combine(bench.Temp, "preso.json");
            var first = new SettingsService(file);
            (first.Current.ExcludedProcesses, first.Current.IntervalMs) = (["MeuBanco"], 500);
            first.Save();
            FileStream Hold() => File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
            var held = Hold();
            var service = new SettingsService(file);
            With(service, page =>
            {
                var (save, text) = (Named<Button>(page, "Save"), Named<TextBlock>(page, "PendingText"));
                var mark = Named<FrameworkElement>(page, "UnwrittenMark");
                Named<Slider>(page, "FontScale").Value = 1.4;
                Equal(Visibility.Collapsed, mark.Visibility, "ainda nao tentou");
                Click(save);
                Assert(page.Dirty && save.IsEnabled && Bar(page) == Visibility.Visible, "preso: a barra fica, para tentar de novo");
                Equal("Não foi gravado", text.Text);
                Assert(mark.Visibility == Visibility.Visible && text.ToolTip as string == service.LoadError, "com o quadrado e o motivo");
                Window.GetWindow(page)!.Width = 588;
                Pump(60);
                Assert(text.IsVisible && text.ActualWidth >= text.DesiredSize.Width - text.Margin.Left - text.Margin.Right - 1e-6, "o aviso aparece tambem na janela estreita");
                held.Dispose();
                Click(save);
                Assert(!page.Dirty && Bar(page) == Visibility.Collapsed && service.LoadError == null, "solto: gravou");
                Equal("MeuBanco", Named<TextBox>(page, "Excluded").Text, "a pagina mostra o que estava no arquivo");
                Equal(500.0, Named<Slider>(page, "Interval").Value);
            });
            // Outra parte do programa grava primeiro: a pagina, ja aberta com o padrao, nao pode devolver o padrao ao arquivo.
            using (Hold()) service = new SettingsService(file);
            With(service, page =>
            {
                service.Current.TargetLanguage = "es";
                Assert(service.Save(), "gravou");
                page.Enter();
                Assert(!page.Dirty, "nada por salvar");
                Equal("MeuBanco", Named<TextBox>(page, "Excluded").Text, "o do arquivo, nao o padrao");
            });
            var stored = new SettingsService(file).Current;
            Equal(("MeuBanco", 500, 1.4f, "es"), (stored.ExcludedProcesses.Single(), stored.IntervalMs, stored.FontScale, stored.TargetLanguage));
            bench.NoErrors();
        });

        Test("ajustes: a abertura espera com as animacoes reduzidas, apagar vale na hora e o atalho em uso aparece", () =>
        {
            var file = Path.Combine(bench.Temp, "detalhes.json");
            With(new SettingsService(file), page =>
            {
                var intro = Named<CheckBox>(page, "ShowIntro");
                Assert(intro.IsEnabled && intro.IsChecked == true, "a abertura comeca ligada");
                Equal("Dura menos de dois segundos. Um clique ou uma tecla pula.", Field.GetHint(intro));
                Named<CheckBox>(page, "ReduceMotion").IsChecked = true;
                Pump(40);
                Assert(!intro.IsEnabled && intro.IsChecked == true, "com as animacoes reduzidas a opcao espera, sem perder a marca");
                Equal("Com as animações reduzidas, a abertura não aparece.", Field.GetHint(intro));
                Click(Named<Button>(page, "Discard"));
                Pump(40);
                Assert(intro.IsEnabled, "de volta");

                var forget = Named<Button>(page, "ForgetButton");
                Click(forget);
                Equal(Visibility.Collapsed, forget.Visibility, "depois de apagar, o botao da lugar ao aviso");
                Equal(Visibility.Visible, Named<FrameworkElement>(page, "Forgotten").Visibility, "aviso");
                Assert(!page.Dirty, "apagar vale na hora: nada fica por salvar");
                page.Enter();
                Equal(Visibility.Visible, forget.Visibility, "ao voltar a pagina, o botao esta la de novo");

                Equal(MainWindow.Product, Named<TextBlock>(page, "VersionText").Text, "a versao, no fim da aba");
                var shortcuts = Named<Panel>(page, "Shortcuts");
                Equal(3, shortcuts.Children.Count, "atalhos");
                // O que o leitor de tela recebe, nao so o nome gravado no elemento.
                string Spoken(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element) is { } peer ? $"{peer.GetAutomationControlType()} {peer.GetName()}" : "nada";
                string Said(int row) => Spoken(shortcuts.Children[row]).Replace("Group ", "");
                Equal("Group Tema", Spoken(Named<Segmented>(page, "ThemeBox")), "a escolha diz do que e");
                Equal("Group Prévia das legendas", Spoken(Named<UIElement>(page, "Preview")), "previa");
                Assert(!Said(2).Contains("em uso"), "atalho livre: " + Said(2));
                page.ShowShortcuts(new[] { "Ctrl+Alt+M" });
                Equal(3, shortcuts.Children.Count, "atalhos");
                Equal("Ctrl+Alt+M: Trocar entre a janela e a barra compacta, em uso por outro programa", Said(2));
                Assert(Find<TextBlock>(shortcuts).Any(block => block.Text == "Em uso por outro programa. Feche-o e abra o Tela Tradutor de novo."), "o aviso diz o que fazer");
                Assert(!Said(0).Contains("em uso"), "so o atalho ocupado muda: " + Said(0));
            });
            Assert(!File.Exists(file), "nada foi gravado");
            bench.NoErrors();
        });
    }
}
