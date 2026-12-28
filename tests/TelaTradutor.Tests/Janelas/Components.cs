using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TelaTradutor.App;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>As pecas que as paginas dividem: campos, listas, segmentado, abas, deslizante, rolagem e dicas.</summary>
internal static class ComponentScenarios
{
    private static T Part<T>(Control control, string name) where T : class => (T)control.Template.FindName(name, control);

    private static bool Is(Brush brush, string key) => ReferenceEquals(brush, Application.Current.FindResource(key));

    public static void Run(Bench bench)
    {
        // Mostra a peca numa janela longe dos monitores, roda o cenario e fecha.
        void On(FrameworkElement piece, Action check)
        {
            var window = Host(piece);
            window.Show();
            Pump(40);
            try { check(); }
            finally { window.Close(); }
            bench.NoErrors();
        }

        Test("pecas: o anel de foco e so de quem chega pelo teclado; pelo mouse ou pelo programa o campo so escurece o contorno", () =>
        {
            var field = new TextBox();
            var other = new Button { Content = "outro" };
            On(new StackPanel { Children = { field, other } }, () =>
            {
                field.Focus();
                Pump(20);
                Assert(field.IsKeyboardFocused, "com o foco");
                // Nenhuma tecla foi apertada nesta janela: o foco veio do programa.
                Assert(!Field.GetRinged(field), "sem anel");
                Equal(Visibility.Collapsed, Part<Border>(field, "Ring").Visibility);
                Assert(Is(field.BorderBrush, "Tinta"), "contorno na cor Tinta");
                Field.SetRinged(field, true);
                Equal(Visibility.Visible, Part<Border>(field, "Ring").Visibility, "pelo teclado, o anel");
                other.Focus();
                Pump(20);
                Assert(!Field.GetRinged(field) && Is(field.BorderBrush, "Linha"), "sem o foco, volta ao normal");
                Field.SetWrong(field, true);
                Assert(Is(field.BorderBrush, "Problema"), "com erro, contorno na cor Problema");
            });
        });

        Test("pecas: o campo vazio mostra o exemplo; escrito, a busca ganha o X que limpa", () =>
        {
            var search = new TextBox();
            Field.SetExample(search, "Procurar");
            Field.SetClearable(search, true);
            var password = new PasswordBox();
            On(new StackPanel { Children = { search, password } }, () =>
            {
                var (example, clear) = (Part<TextBlock>(search, "Example"), Part<Button>(search, "Clear"));
                Assert(example.Visibility == Visibility.Visible && clear.Visibility == Visibility.Collapsed, "vazio");
                Equal(44.0, search.ActualHeight, "o exemplo nao muda a altura do campo");
                search.Text = "floresta";
                Assert(example.Visibility == Visibility.Collapsed && clear.Visibility == Visibility.Visible, "escrito");
                search.UpdateLayout();
                Equal("44x44", $"{clear.ActualWidth}x{clear.ActualHeight}", "alvo do X");
                ((RoutedCommand)clear.Command).Execute(null, search);
                Equal("", search.Text, "limpou");
                Assert(search.IsKeyboardFocused, "e o cursor fica no campo");
                password.Password = "segredo";
                Assert(Field.GetFilled(password), "senha escrita");
                password.Clear();
                Assert(!Field.GetFilled(password), "senha vazia");
            });
        });

        Test("pecas: o menu dos campos e em portugues e o texto escolhido troca de cor com o fundo", () =>
        {
            var field = new TextBox();
            On(field, () =>
            {
                Equal("Recortar Ctrl+X|Copiar Ctrl+C|Colar Ctrl+V", string.Join("|", field.ContextMenu.Items.Cast<MenuItem>().Select(i => $"{i.Header} {i.InputGestureText}")));
                Assert(Is(field.SelectionBrush, "Tinta") && Is(field.SelectionTextBrush, "Fundo") && field.SelectionOpacity == 1, "inversao");
                // Sem esta chave o WPF ignora o SelectionTextBrush: o texto escolhido sumiria sob a cor.
                Assert(AppContext.TryGetSwitch("Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", out bool adorner) && !adorner, "chave do projeto de testes");
                string config = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TelaTradutor.runtimeconfig.json"));
                Assert(config.Contains("UseAdornerForTextboxSelectionRendering\": false"), "chave do programa");
            });
        });

        Test("pecas: a lista suspensa mostra ate seis itens, do tamanho do campo, e a dos idiomas abre para cima", () =>
        {
            var combo = new ComboBox { Width = 200, ItemsSource = Enumerable.Range(1, 9).Select(i => "Item " + i).ToList() };
            Field.SetExample(combo, "Escolha uma janela");
            On(combo, () =>
            {
                var popup = Part<Popup>(combo, "PART_Popup");
                var example = Part<TextBlock>(combo, "Example");
                Assert(example.Visibility == Visibility.Visible && example.Text == "Escolha uma janela", "sem escolha, o exemplo");
                combo.SelectedIndex = 2;
                Equal(Visibility.Collapsed, example.Visibility, "com escolha, some");
                Equal(6 * 44 + 2 * 2.0, combo.MaxDropDownHeight, "seis itens inteiros de 44 e o contorno, que a 100% tem 2 px");
                Equal(200.0, ((Border)popup.Child).Width, "a largura do campo");
                Equal(PlacementMode.Bottom, popup.Placement);
                Assert(popup.VerticalOffset < 0 && !popup.AllowsTransparency, "colada no campo, as bordas uma sobre a outra");
                Field.SetOpensUp(combo, true);
                Assert(popup.Placement == PlacementMode.Top && popup.VerticalOffset > 0, "para cima");
            });
        });

        Test("pecas: o segmentado inteiro desabilitado apaga o contorno; uma opcao so, nao", () =>
        {
            var choice = new Segmented { Items = "Tela|Janela|Região", Selected = 0 };
            On(choice, () =>
            {
                var buttons = Find<RadioButton>(choice).ToList();
                var outline = choice.Children.OfType<Border>().Single();
                Border Box(RadioButton button) => Part<Border>(button, "Box");
                buttons[1].IsEnabled = false;
                Assert(Is(outline.BorderBrush, "Tinta") && Is(buttons[1].BorderBrush, "Tinta") && Is(buttons[1].Foreground, "Inativo"), "so a opcao apaga");
                buttons[1].IsEnabled = true;
                choice.IsEnabled = false;
                Assert(Is(outline.BorderBrush, "Linha") && buttons.All(b => Is(b.BorderBrush, "Linha")), "contorno e divisorias apagam");
                Assert(Is(Box(buttons[0]).Background, "Linha") && Is(buttons[0].Foreground, "Apagado") && Is(buttons[2].Foreground, "Inativo"), "a escolhida continua se vendo");
                choice.IsEnabled = true;
                Assert(Is(outline.BorderBrush, "Tinta") && Is(Box(buttons[0]).Background, "Tinta"), "de volta");
            });
            var small = new Segmented { Items = "—|ele|ela", Small = true };
            On(small, () => Equal("44x36 44x36 44x36", string.Join(" ", Find<RadioButton>(small).Select(b => $"{b.ActualWidth}x{b.ActualHeight}")), "pequeno, dentro de uma linha"));
        });

        Test("pecas: entre as abas ha 26 px, ou 20 na janela estreita", () =>
        {
            var tabs = new Segmented { Items = "Um|Dois|Três", Tabs = true, Width = 660, HorizontalAlignment = HorizontalAlignment.Left };
            On(tabs, () =>
            {
                double Gap()
                {
                    tabs.UpdateLayout();
                    var buttons = Find<RadioButton>(tabs).ToList();
                    return Math.Round(buttons[1].TranslatePoint(new Point(0, 0), tabs).X - buttons[0].TranslatePoint(new Point(buttons[0].ActualWidth, 0), tabs).X);
                }
                Equal(26.0, Gap(), "janela de 940");
                tabs.Width = 520;
                Equal(20.0, Gap(), "janela de 800");
                tabs.Width = 660;
                Equal(26.0, Gap(), "de volta");
            });
        });

        Test("pecas: o deslizante anda um passo com as setas e cinco com Page Up", () =>
        {
            var slider = new Slider { Minimum = 0, Maximum = 2, TickFrequency = 0.05, Value = 1 };
            On(slider, () =>
            {
                Slider.IncreaseSmall.Execute(null, slider);
                Equal(1.05, Math.Round(slider.Value, 3), "um passo");
                Slider.IncreaseLarge.Execute(null, slider);
                Equal(1.3, Math.Round(slider.Value, 3), "cinco passos");
            });
        });

        Test("pecas: a faixa inteira da barra de rolagem aceita o clique e a barra nao fica menor que 32 px", () =>
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Visible, Content = new Border { Height = 60000 } };
            On(scroll, () =>
            {
                var bar = Find<ScrollBar>(scroll).First(b => b.Orientation == Orientation.Vertical);
                Equal(12.0, bar.ActualWidth, "faixa");
                foreach (double x in new[] { .5, 6, 11.5 }) Assert(bar.InputHitTest(new Point(x, 200)) != null, "clicavel em x = " + x);
                Equal(32.0, Find<Thumb>(bar).Single().ActualHeight, "minimo da barra");
            });
        });

        Test("pecas: a dica com atalho mostra as teclas so quando ele funciona", () =>
        {
            var tip = new KeyTip { Text = "Ligar", Combo = "Ctrl+Alt+T" };
            Assert(tip.Works, "com as teclas");
            tip.Works = false;
            Assert(!tip.Works && tip.Text == "Ligar", "so o texto");
            Assert(ReferenceEquals(tip.Style, Application.Current.FindResource(typeof(ToolTip))), "no desenho das outras dicas");
            Equal(500, ToolTipService.GetInitialShowDelay(new Button()), "abre meio segundo depois");
        });

        Test("pecas: na moldura e sobre o jogo a dica tem contorno branco; no vazio, de dia, ele some na placa", () =>
        {
            Button inside = new(), outside = new();
            var frame = new StackPanel { Children = { inside } };
            ThemeManager.Dress(frame);
            _ = new StackPanel { Children = { frame, outside } };
            var tip = new ToolTip { Content = "Tradutor: funcionando" };
            // A dica nao e aberta (apareceria no monitor): so o aviso de que abriu, que e quando ela escolhe a cor.
            Color Outline(Button on)
            {
                tip.PlacementTarget = on;
                tip.RaiseEvent(new RoutedEventArgs(ToolTip.OpenedEvent, tip));
                return ((SolidColorBrush)tip.FindResource("DicaContorno")).Color;
            }
            Equal(Colors.White, Outline(inside), "na moldura");
            Equal(((SolidColorBrush)Application.Current.FindResource("Noite")).Color, Outline(outside), "no vazio");
        });

        Test("pecas: o quadrado de estado tem forma propria em cada estado, nos dois tamanhos", () =>
        {
            string Look(MarkKind kind, double size)
            {
                var mark = new StateMark { Kind = kind, Width = size, Height = size };
                // Fora de uma janela o estilo so chega com a peca iniciada.
                mark.BeginInit();
                mark.EndInit();
                mark.ApplyTemplate();
                var box = Part<Border>(mark, "Box");
                return $"{box.BorderThickness.Left.ToString(System.Globalization.CultureInfo.InvariantCulture)} {(Is(box.BorderBrush, "Tinta") ? "Tinta" : Is(box.BorderBrush, "Apagado") ? "Apagado" : "cheio")}"
                    + (Part<FrameworkElement>(mark, "Half").Visibility == Visibility.Visible ? " meio" : "") + (Part<FrameworkElement>(mark, "Sign").Visibility == Visibility.Visible ? " !" : "");
            }
            Equal("1.5 Apagado|1.5 Tinta|1.5 Tinta|1.5 Tinta meio|1.5 cheio !", string.Join("|", new[] { MarkKind.Off, MarkKind.Live, MarkKind.Working, MarkKind.Attention, MarkKind.Problem }.Select(k => Look(k, 12))));
            Equal("1 Apagado|1 Tinta|1 Apagado meio|1 cheio|1 cheio", string.Join("|", new[] { MarkKind.Off, MarkKind.Working, MarkKind.Attention, MarkKind.Warning, MarkKind.Problem }.Select(k => Look(k, 8))));
        });
    }
}
