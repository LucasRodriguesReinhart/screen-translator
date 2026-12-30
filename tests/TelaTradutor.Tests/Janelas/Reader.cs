using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Reading;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;
using static TelaTradutor.Tests.HiddenWindows;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>O Leitor: abrir, traduzir o que esta a vista, rolar, voltar ao mesmo ponto, mudar a letra e ouvir.</summary>
internal static class ReaderScenarios
{
    /// <summary>Uma pagina aberta numa janela longe da tela, com as leituras numa pasta so dela.</summary>
    private sealed class Room : IDisposable
    {
        public FakeReader Fake { get; } = new();
        public SettingsService Settings { get; }
        public ReaderPage Page { get; }
        public Window Window { get; }
        public string Folder { get; }

        public Room(HiddenWindows.Bench bench, string? folder = null)
        {
            Folder = folder ?? Directory.CreateDirectory(Path.Combine(bench.Temp, "leitor-" + Guid.NewGuid().ToString("N"))).FullName;
            Settings = new SettingsService(Path.Combine(Folder, "settings.json"));
            Page = new ReaderPage(Settings, Fake.Tools);
            Window = Host(Page);
            Window.Show();
            Page.Enter();
            Pump(60);
        }

        public T Named<T>(string name) => (T)Page.FindName(name);
        public ListBox Pages => Named<ListBox>("Pages");
        public ScrollViewer Scroll => (ScrollViewer)Pages.Template.FindName("Scroll", Pages);
        public ReaderLine Line(int i) => (ReaderLine)Pages.Items[i];
        public string Status => Named<TextBlock>("StatusText").Text;

        /// <summary>Comeca de dentro da fila da janela, como um clique: a resposta volta para ela.</summary>
        public void Open(string path)
        {
            Page.Dispatcher.Invoke(() => { _ = Page.OpenAsync(path); });
            for (int i = 0; i < 60 && Named<FrameworkElement>("Opening").IsVisible; i++) Pump(30);
            Pump(120);
        }

        public string Book(int chapters = 12, string name = "Alice.txt")
        {
            var path = Path.Combine(Folder, name);
            File.WriteAllText(path, FakeReader.Text(chapters));
            return path;
        }

        /// <summary>O primeiro trecho a vista (ou o primeiro que comeca na tela), e a altura do comeco dele.</summary>
        public (int Index, double Top) First(bool starting = false) => Find<ListBoxItem>(Pages).Where(item => item.IsVisible).Select(item => (((ReaderLine)item.DataContext).Index, Top: item.TranslatePoint(default, Scroll).Y, item.ActualHeight))
            .Where(row => starting ? row.Top >= 0 : row.Top + row.ActualHeight > 24).OrderBy(row => row.Index).Select(row => (row.Index, row.Top)).First();

        public void Dispose() => Window.Close();
    }

    public static void Run(HiddenWindows.Bench bench)
    {
        Test("leitor: abre um livro, traduz o que esta a vista e um clique mostra o original", () =>
        {
            using var room = new Room(bench);
            Equal("Leia em português", room.Named<TextBlock>("InviteTitle").Text);
            Assert(room.Named<FrameworkElement>("InviteWords").IsVisible && !room.Named<FrameworkElement>("Recents").IsVisible, "sem livros, o convite inteiro");
            Assert(room.Page.Lit, "no Leitor o Ligar do pe fica sem luz");
            room.Fake.Holds = new TaskCompletionSource();
            room.Open(room.Book());
            Assert(room.Named<FrameworkElement>("Reading").IsVisible && !room.Named<FrameworkElement>("Start").IsVisible, "o livro tomou a pagina");
            Equal("Alice", room.Named<TextBlock>("BookTitle").Text);
            Equal("Inglês|Português", $"{((LangOption)room.Named<ComboBox>("SourceBox").SelectedItem).Name}|{room.Named<TextBlock>("TargetText").Text}");
            Assert(room.Line(2) is { Waiting: true } waiting && waiting.Text.StartsWith("Alice was beginning"), "sem a traducao, o original guarda o lugar");
            Equal("Traduzindo…", room.Status);
            room.Page.Dispatcher.Invoke(room.Fake.Holds.SetResult);
            Pump(200);
            Assert(room.Line(2) is { Waiting: false } done && done.Text.StartsWith("Alice começava"), "a traducao entrou no lugar");
            Assert(room.Fake.Asked.Count < 80, "o livro inteiro nao foi traduzido: " + room.Fake.Asked.Count);
            Equal("Clique em um parágrafo para ver o original.", room.Status);

            var item = (ListBoxItem)room.Pages.ItemContainerGenerator.ContainerFromIndex(2);
            string Seen() => string.Join("|", Find<TextBlock>(item).Where(t => t.IsVisible).Select(t => t.Text[..5]));
            Equal("Alice", Seen());
            var text = Find<TextBlock>(item).First();
            text.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseUpEvent });
            Pump(60);
            Equal("Alice|Alice", Seen(), "o original embaixo");
            Assert(room.Line(2).ShowsOriginal && !room.Line(3).ShowsOriginal, "so o clicado");
            bench.NoErrors();
        });

        Test("leitor: volta ao mesmo ponto, com a letra que for, e a lista esquece quem a pessoa tirar", () =>
        {
            string folder, path;
            int at;
            using (var room = new Room(bench))
            {
                (folder, path) = (room.Folder, room.Book());
                room.Open(path);
                room.Scroll.ScrollToVerticalOffset(2600);
                Pump(200);
                at = room.First().Index;
                Assert(at > 5 && room.Line(at).Waiting == false, "rolou e traduziu ali: " + at);
                Assert(room.Named<TextBlock>("PlaceText").Text is var place && place != "0%" && place != "100%", "lugar");
                Click(room.Named<Button>("Back"));
                Pump(80);
                Equal(1, room.Fake.Rests, "fechado o livro, o tradutor descansa");
                Assert(room.Named<FrameworkElement>("Recents").IsVisible && !room.Named<FrameworkElement>("InviteWords").IsVisible, "o livro esta em Continuar lendo e o convite encolheu");
            }
            using (var room = new Room(bench, folder))
            {
                room.Settings.Current.ReaderSize = 26;
                var row = Find<Button>(room.Named<ItemsControl>("RecentList")).First();
                room.Page.Dispatcher.Invoke(() => Click(row));
                for (int i = 0; i < 40 && !room.Named<FrameworkElement>("Reading").IsVisible; i++) Pump(30);
                Pump(200);
                Equal(at, room.First().Index, "reabriu no mesmo trecho");
                Click(room.Named<Button>("Back"));
                Pump(60);
                Click(Find<Button>(room.Named<ItemsControl>("RecentList")).Last());
                Pump(60);
                Assert(!room.Named<FrameworkElement>("Recents").IsVisible && !File.Exists(Path.Combine(folder, "leituras.json")) && File.Exists(path), "tirado da lista, o livro continua no disco");
            }
            bench.NoErrors();
        });

        Test("leitor: a linha que se le nao pula quando as traducoes chegam nem quando a letra muda", () =>
        {
            using var room = new Room(bench);
            room.Open(room.Book());
            room.Fake.Holds = new TaskCompletionSource();
            // Muito longe do que ja estava pronto: em volta esta tudo no original.
            room.Scroll.ScrollToVerticalOffset(room.Scroll.ScrollableHeight * .6);
            Pump(120);
            var before = room.First(starting: true);
            Assert(room.Line(before.Index - 1).Waiting && room.Line(before.Index).Waiting, "ainda no original");
            room.Page.Dispatcher.Invoke(room.Fake.Holds.SetResult);
            Pump(300);
            var after = room.First(starting: true);
            int top = room.First().Index;
            Assert(after.Index == before.Index && Math.Abs(after.Top - before.Top) < 3, $"{before} virou {after}");
            foreach (var press in new[] { "Bigger", "Bigger", "Bigger", "Smaller" }) { Click(room.Named<Button>(press)); Pump(60); }
            Equal(20.0, room.Settings.Current.ReaderSize);
            Equal(top, room.First().Index, "letra maior, mesmo trecho no alto");
            Equal("20", room.Named<TextBlock>("SizeText").Text);
            bench.NoErrors();
        });

        Test("leitor: letra, espaco e original junto valem na hora e ficam guardados", () =>
        {
            using var room = new Room(bench);
            room.Open(room.Book(2));
            double Line() => Find<TextBlock>((ListBoxItem)room.Pages.ItemContainerGenerator.ContainerFromIndex(2)).First().LineHeight;
            double normal = Line();
            void Pick(string box, int index) => ((RadioButton)Find<RadioButton>(room.Named<Segmented>(box)).ElementAt(index)).IsChecked = true;
            room.Named<Popup>("TypeSheet").IsOpen = true;
            Pump(80);
            Pick("SpaceBox", 2);
            Pick("FaceBox", 1);
            var both = room.Named<CheckBox>("BothBox");
            both.IsChecked = true;
            Click(both);
            Pump(80);
            Assert(Line() > normal && room.Pages.FontFamily.Source.StartsWith("Georgia"), "largo e com serifa");
            Assert(room.Line(2).ShowsOriginal && room.Line(3).ShowsOriginal && !room.Line(2).Open, "todos com o original");
            Equal("O original está embaixo de cada parágrafo.", room.Status);
            room.Named<Popup>("TypeSheet").IsOpen = false;
            var saved = new SettingsService(Path.Combine(room.Folder, "settings.json")).Current;
            Equal("2 True True", $"{saved.ReaderSpacing} {saved.ReaderSerif} {saved.ReaderBoth}");
            for (int i = 0; i < 40; i++) Click(room.Named<Button>("Bigger"));
            Equal(AppSettings.LargestReading, room.Settings.Current.ReaderSize);
            Assert(!room.Named<Button>("Bigger").IsEnabled && room.Named<Button>("Smaller").IsEnabled, "no maximo");
            bench.NoErrors();
        });

        Test("leitor: capitulos com o nome traduzido levam ao comeco deles", () =>
        {
            using var room = new Room(bench);
            room.Open(room.Book());
            Click(room.Named<Button>("Chapters"));
            Pump(250);
            var list = room.Named<ListBox>("ChapterList");
            Equal(12, list.Items.Count);
            var seventh = (ReaderChapter)list.Items[6];
            Equal("CAPÍTULO VII.|Outra porta, a de número 7", $"{seventh.First.Text}|{seventh.Second!.Text}", "fora da tela, mas traduzido para a lista");
            Equal(0, list.SelectedIndex, "marcado o de agora");
            list.SelectedIndex = 6;
            Press((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(6), Key.Enter);
            Pump(200);
            Assert(!room.Named<Popup>("ChapterSheet").IsOpen, "escolheu, fechou");
            Assert(Math.Abs(room.First().Index - seventh.First.Index) <= 1, $"{room.First().Index}, capitulo em {seventh.First.Index}");
            bench.NoErrors();
        });

        Test("leitor: em voz alta anda sozinho, espera a traducao, e para no Esc", () =>
        {
            using var room = new Room(bench);
            room.Open(room.Book(2));
            var (voice, listen) = (room.Fake.Voice, room.Named<Button>("Listen"));
            Click(listen);
            Pump(60);
            Equal("pt-BR|CAPÍTULO I.", $"{voice.Language}|{string.Join('|', voice.Said)}");
            Assert(room.Line(0).Speaking && Field.GetLit(listen), "o trecho falado e o botao acesos");
            // Cada vez que a voz acaba, o trecho seguinte; a pausa entre cenas nao se le.
            for (int i = 0; i < 6; i++) { voice.Busy = false; Pump(220); }
            Assert(voice.Said.Count == 7 && voice.Said[^1].StartsWith("A toca seguia reta"), $"{voice.Said.Count}: {voice.Said[^1]}");
            Assert(room.Line(7).Speaking && !room.Line(0).Speaking, "a luz anda junto");
            Press(room.Pages, Key.Escape);
            Assert(!voice.Busy && !room.Line(7).Speaking && !Field.GetLit(listen) && room.Named<FrameworkElement>("Reading").IsVisible, "o primeiro Esc so para a voz");
            Press(room.Pages, Key.Escape);
            Assert(room.Named<FrameworkElement>("Start").IsVisible, "o segundo fecha o livro");
            room.Fake.Voice = new FakeVoice("ja");
            using var mute = new Room(bench) { Fake = { Voice = new FakeVoice("ja") } };
            mute.Open(mute.Book(1));
            Click(mute.Named<Button>("Listen"));
            Assert(mute.Named<Notice>("Notice").Text.StartsWith("O Windows não tem uma voz em português"), "sem voz: " + mute.Named<Notice>("Notice").Text);
            bench.NoErrors();
        });

        Test("leitor: colar texto, imagem e arquivo; o que nao da para ler diz por que", () =>
        {
            var before = ReaderPage.Copied;
            try
            {
                using var room = new Room(bench);
                void Paste(object? what)
                {
                    ReaderPage.Copied = () => what;
                    room.Page.Dispatcher.Invoke(() => Click(room.Named<Button>("PasteText")));
                    for (int i = 0; i < 40 && room.Named<FrameworkElement>("Opening").IsVisible; i++) Pump(30);
                    Pump(80);
                }
                string Problem() => room.Named<FrameworkElement>("StartProblem").IsVisible ? room.Named<TextBlock>("StartProblemText").Text : "";
                Paste(null);
                Assert(Problem().StartsWith("Não há texto nem imagem copiados"), Problem());
                Paste(new ReaderPage.Pasted("The sea was calm that night.\n\nNobody spoke."));
                Equal("PT Nobody spoke.", room.Line(1).Text);
                Equal("The sea was calm that night.", room.Named<TextBlock>("BookTitle").Text);
                Assert(room.Named<Button>("Chapters").Visibility == Visibility.Collapsed && Problem() == "", "sem capitulos nao ha botao deles");
                Assert(!File.Exists(Path.Combine(room.Folder, "leituras.json")), "texto colado nao vai para o disco");
                Click(room.Named<Button>("Back"));

                room.Fake.Page = [new OcrLine { Bounds = new RectI(10, 10, 300, 30), Box = RotatedBox.FromRect(new RectI(10, 10, 300, 30)), Text = "Words in a photo.", Confidence = .95f, DetectionScore = .9f }];
                Paste(new WriteableBitmap(40, 30, 96, 96, PixelFormats.Bgra32, null));
                Equal("Imagem colada|PT Words in a photo.", $"{room.Named<TextBlock>("BookTitle").Text}|{room.Line(0).Text}");
                Click(room.Named<Button>("Back"));
                room.Fake.Page = [];
                var photo = Path.Combine(room.Folder, "vazia.png");
                using (var file = File.Create(photo))
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(new WriteableBitmap(40, 30, 96, 96, PixelFormats.Bgr24, null)));
                    png.Save(file);
                }
                Paste(photo);
                Equal("Não encontrei texto nesta imagem.", Problem());
                File.WriteAllText(photo + ".jpg", "isto nao e uma imagem");
                Paste(photo + ".jpg");
                Assert(Problem().StartsWith("O Windows não conseguiu abrir esta imagem"), Problem());
                Paste(Path.Combine(room.Folder, "sumiu.epub"));
                Equal("O arquivo não está mais no lugar de antes.", Problem());
                bench.NoErrors();
            }
            finally { ReaderPage.Copied = before; }
        });

        Test("leitor: idioma baixando, tradutor falhando, texto que ja esta em portugues e troca da lingua", () =>
        {
            using var room = new Room(bench);
            room.Fake.Holds = new TaskCompletionSource();
            room.Fake.Coming = new PackProgress(LanguagePack.All.First(p => p.Source == "ja"), 42, 100);
            room.Open(room.Book(2));
            Pump(300);
            Equal("Baixando japonês: 42%. Só na primeira vez.", room.Status);
            room.Fake.Coming = null;
            room.Fake.Fails = new TranslationException("Sem internet para baixar o idioma.");
            room.Page.Dispatcher.Invoke(room.Fake.Holds.SetResult);
            Pump(150);
            Equal("Sem internet para baixar o idioma.", room.Status);
            var retry = room.Named<Button>("Retry");
            Assert(retry.IsVisible && room.Line(2).Waiting, "oferece tentar de novo");
            (room.Fake.Holds, room.Fake.Fails) = (null, null);
            room.Page.Dispatcher.Invoke(() => Click(retry));
            Pump(200);
            Assert(!retry.IsVisible && !room.Line(2).Waiting, "tentou e veio");

            var source = room.Named<ComboBox>("SourceBox");
            room.Page.Dispatcher.Invoke(() => source.SelectedItem = source.Items.Cast<LangOption>().First(l => l.Code == "pt"));
            Pump(120);
            Equal("Este texto já está em português.", room.Status);
            Assert(room.Line(2) is { Waiting: false, ShowsOriginal: false } same && same.Text.StartsWith("Alice was"), "fica como veio, sem parecer que falta algo");
            Equal("pt", new Shelf(Path.Combine(room.Folder, "leituras.json")).Items[0].Language, "a correcao fica com o livro");
            bench.NoErrors();
        });
    }
}
