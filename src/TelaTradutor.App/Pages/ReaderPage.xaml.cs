using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Reading;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.App;

/// <summary>O que o Leitor usa do resto do programa; os testes trocam por versoes de mentira.</summary>
internal sealed record ReaderTools(
    Func<IReadOnlyList<string>, string, string, CancellationToken, Task<IReadOnlyList<string>>> Translate,
    Func<string, string, string> LanguageOf,
    Func<PixelBuffer, CancellationToken, Task<List<OcrLine>>> ReadImage,
    Func<PackProgress?> Downloading,
    Action Rest,
    Func<IVoice> Voice)
{
    public static ReaderTools Of(SessionController session) => new(
        async (texts, source, target, ct) => (await session.Local.TranslateAsync(texts, source, target, ct)).Select(r => r.Text).ToList(),
        (text, target) => session.Local.LanguageOf(text, target),
        session.ReadImageAsync,
        () => session.Local.Packs.Downloading,
        () => { if (!session.IsOn) session.Local.Rest(); },
        () => new WindowsVoice());
}

/// <summary>
/// O Leitor: um livro, um texto colado ou uma pagina fotografada, traduzidos paragrafo a paragrafo no lugar do original,
/// com a letra e o espaco que a pessoa quiser e leitura em voz alta. Traduz sempre neste computador.
/// </summary>
public partial class ReaderPage : UserControl, IShellPage
{
    /// <summary>Uma linha confortavel tem umas 70 letras: a coluna acompanha o tamanho da letra.</summary>
    private const double LettersPerLine = 35;
    private static readonly double[] Spacing = [1.42, 1.62, 1.9];
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Um cartao que desce de um botao: as bordas direitas no mesmo prumo, contando a folga da sombra.</summary>
    public static readonly CustomPopupPlacementCallback UnderRight = (popup, target, _) => [new CustomPopupPlacement(new Point(target.Width - popup.Width + 16, target.Height - 8), PopupPrimaryAxis.Horizontal)];

    /// <summary>O que esta na area de transferencia: um arquivo, uma imagem ou um texto. Os testes trocam.</summary>
    internal static Func<object?> Copied { get; set; } = () =>
        Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } files ? files[0]
        : Clipboard.ContainsText() ? new Pasted(Clipboard.GetText())
        : Clipboard.ContainsImage() ? Clipboard.GetImage() : null;

    /// <summary>Um texto colado, para nao ser confundido com o caminho de um arquivo.</summary>
    internal sealed record Pasted(string Text);

    private readonly SettingsService _settings;
    private readonly ReaderTools _tools;
    private readonly Shelf _shelf;
    /// <summary>Depois que a rolagem assenta: guardar o ponto a cada passo dela gravaria o arquivo dezenas de vezes por segundo.</summary>
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromSeconds(1.2) };
    private readonly DispatcherTimer _speech = new() { Interval = TimeSpan.FromMilliseconds(90) };
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Book? _book;
    /// <summary>De onde o livro veio; null = colado ou fotografado, e nao entra em "Continuar lendo".</summary>
    private string? _path;
    private List<ReaderLine> _lines = new();
    private ReadingFeed? _feed;
    private CancellationTokenSource? _opening;
    private ScrollViewer? _scroll;
    private IVoice? _voice;
    private int _speaking = -1;
    private bool _said, _filling;
    private string _source = "en", _target = "pt-BR";
    private string? _chosen, _problem;
    private (int First, int Last) _seen;

    /// <summary>Aqui a pessoa esta lendo, e nao traduzindo a tela: o Ligar do pe fica discreto.</summary>
    public bool Lit => true;

    internal ReaderPage(SettingsService settings, ReaderTools tools)
    {
        InitializeComponent();
        (_settings, _tools) = (settings, tools);
        _shelf = new Shelf(System.IO.Path.Combine(settings.LocalFolder, "leituras.json"));
        SourceBox.ItemsSource = LangOption.Sources.Skip(1).ToList();
        FaceBox.Picked += _ => Restyle(s => s.ReaderSerif = FaceBox.Selected == 1);
        SpaceBox.Picked += _ => Restyle(s => s.ReaderSpacing = SpaceBox.Selected);
        _settle.Tick += (_, _) => KeepPlace();
        _speech.Tick += (_, _) => Speak();
        _wait.Tick += (_, _) => ShowStatus();
        Pages.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(); };
        // Outra pagina, ou o programa fechando: o ponto da leitura vai para o disco e a voz para.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            StopSpeaking();
            KeepPlace();
        };
        Dress();
        ShowStart();
    }

    private AppSettings Current => _settings.Current;
    internal Book? Shown => _book;

    public void Enter()
    {
        InviteTitle.Text = "Leia em " + LangOption.NameOf(Current.TargetLanguage).ToLower(Portuguese);
        // A lingua de quem le mudou em outra pagina: o livro aberto passa a ela.
        if (_book != null && _target != Current.TargetLanguage) Translate();
        if (_book != null) Pages.Focus();
    }

    public void Update(Snapshot snapshot) { }

    // ---- abrir ----

    private void OnOpenFile(object sender, RoutedEventArgs e) => Browse();

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Abrir no Leitor",
            Filter = "Livros, textos e imagens|*.epub;*.txt;*.md;*.html;*.htm;*.xhtml;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic|Todos os arquivos|*.*",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) _ = OpenAsync(dialog.FileName);
    }

    private void OnPaste(object sender, RoutedEventArgs e) => Paste();

    private void Paste()
    {
        object? clip;
        try { clip = Copied(); }
        catch (COMException)
        {
            Complain("Área de transferência ocupada. Tente de novo.");
            return;
        }
        switch (clip)
        {
            case string path: _ = OpenAsync(path); break;
            case Pasted { Text: var text } when text.Trim().Length > 0: _ = LoadAsync("Preparando o texto…", null, _ => Task.Run(() => Book.FromText(text))); break;
            case BitmapSource image:
                image.Freeze();
                _ = LoadAsync("Lendo a imagem…", null, ct => ReadAsync(() => Photo.From(image), "Imagem colada", ct));
                break;
            default: Complain("Não há texto nem imagem copiados. Copie um texto (Ctrl+C) e volte aqui."); break;
        }
    }

    /// <summary>Abre um arquivo do computador.</summary>
    internal Task OpenAsync(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        return Photo.Is(path) ? LoadAsync("Lendo a imagem…", null, ct => ReadAsync(() => Photo.Open(path), name, ct))
            : LoadAsync($"Abrindo “{name}”…", path, _ => Task.Run(() => Book.Open(path)));
    }

    private async Task<Book> ReadAsync(Func<PixelBuffer> open, string title, CancellationToken ct)
    {
        var image = await Task.Run(open, ct);
        var lines = await _tools.ReadImage(image, ct);
        return await Task.Run(() => PageText.Read(lines, title), ct);
    }

    private async Task LoadAsync(string doing, string? path, Func<CancellationToken, Task<Book>> load)
    {
        _opening?.Cancel();
        var opening = _opening = new CancellationTokenSource();
        CloseBook();
        ShowStart();
        OpeningText.Text = doing;
        Opening.Visibility = Visibility.Visible;
        try
        {
            var book = await load(opening.Token);
            if (_opening != opening) return;
            Show(book, path);
        }
        catch (OperationCanceledException) { }
        catch (ReadingException ex) { if (_opening == opening) Complain(ex.Message); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { if (_opening == opening) Complain("Não foi possível abrir: " + ex.Message); }
        finally { if (_opening == opening) Opening.Visibility = Visibility.Collapsed; }
    }

    private void Complain(string text)
    {
        if (_book != null)
        {
            Notice.Say(text, problem: true);
            return;
        }
        StartProblem.Visibility = Visibility.Visible;
        Notice.Announce(StartProblemText, text);
        Motion.Enter(StartProblem, dy: -8);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        bool can = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText);
        e.Effects = can ? DragDropEffects.Copy : DragDropEffects.None;
        DropRing.Visibility = can ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropRing.Visibility = Visibility.Collapsed;

    private void OnDrop(object sender, DragEventArgs e)
    {
        DropRing.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) _ = OpenAsync(files[0]);
        else if (e.Data.GetData(DataFormats.UnicodeText) is string text && text.Trim().Length > 0) _ = LoadAsync("Preparando o texto…", null, _ => Task.Run(() => Book.FromText(text)));
        e.Handled = true;
    }

    // ---- a estante ----

    private void ShowStart()
    {
        bool was = Start.Visibility == Visibility.Visible;
        Start.Visibility = Visibility.Visible;
        Reading.Visibility = Visibility.Collapsed;
        StartProblem.Visibility = Visibility.Collapsed;
        ShowRecents();
        if (!was) Motion.Enter(Start, dx: -22);
    }

    private void ShowRecents()
    {
        RecentList.ItemsSource = _shelf.Items;
        bool known = _shelf.Items.Count > 0;
        Recents.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
        // Quem ja leu aqui sabe o que a pagina faz: o convite encolhe para os livros dele aparecerem.
        InviteIcon.Visibility = InviteTitle.Visibility = InviteWords.Visibility = known ? Visibility.Collapsed : Visibility.Visible;
        InviteBody.MaxWidth = known ? 560 : 460;
        Invite.Padding = known ? new Thickness(20, 20, 20, 16) : new Thickness(24, 30, 24, 26);
        Invite.MinHeight = known ? 0 : 320;
    }

    private void OnRecent(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ShelfItem item) _ = OpenAsync(item.Path);
    }

    private void OnForget(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ShelfItem item) return;
        _shelf.Remove(item.Path);
        ShowRecents();
    }

    private void OnBack(object sender, RoutedEventArgs e) => LeaveBook();

    private void LeaveBook()
    {
        CloseBook();
        ShowStart();
        OpenFile.Focus();
    }

    private void CloseBook()
    {
        if (_book == null) return;
        StopSpeaking();
        KeepPlace();
        _feed?.Dispose();
        (_feed, _book, _path, _chosen) = (null, null, null, null);
        _wait.Stop();
        TypeSheet.IsOpen = ChapterSheet.IsOpen = false;
        Pages.ItemsSource = null;
        ChapterList.ItemsSource = null;
        _lines = new();
        _tools.Rest();
    }

    // ---- o livro ----

    private void Show(Book book, string? path)
    {
        (_book, _path) = (book, path);
        var before = path == null ? null : _shelf.Find(path);
        _chosen = before?.Language;
        BookTitle.Text = book.Title;
        Start.Visibility = Visibility.Collapsed;
        Reading.Visibility = Visibility.Visible;
        Translate(before is { } item && item.Count == book.Pieces.Count ? item.Place : 0);
        Motion.Enter(Reading, dx: 22);
        KeepPlace();
        Pages.Focus();
    }

    /// <summary>Monta as linhas na lingua de agora e comeca a traduzir do ponto pedido (ou do que esta a vista).</summary>
    private void Translate(int? from = null)
    {
        StopSpeaking();
        int place = from ?? _seen.First;
        _feed?.Dispose();
        var pieces = _book!.Pieces;
        _target = Current.TargetLanguage;
        _source = _chosen ?? Guess(pieces);
        _problem = null;
        _lines = pieces.Select((piece, i) => new ReaderLine(i, pieces.Count, piece, _source) { Both = Current.ReaderBoth }).ToList();
        _filling = true;
        SourceBox.SelectedItem = SourceBox.Items.Cast<LangOption>().FirstOrDefault(l => LanguagePack.Code(l.Code) == LanguagePack.Code(_source));
        _filling = false;
        TargetText.Text = LangOption.NameOf(_target);
        var route = LanguagePack.Route(_source, _target);
        _feed = null;
        if (route is { Count: > 0 })
        {
            var (source, target) = (_source, _target);
            _feed = new ReadingFeed(pieces, (texts, ct) => _tools.Translate(texts, source, target, ct));
            _feed.Arrived += OnArrived;
            _feed.Failed += ex =>
            {
                _problem = ex is TranslationException ? ex.Message : "A tradução parou: " + ex.Message;
                ShowStatus();
            };
        }
        else
        {
            // Ja e a lingua da pessoa, ou um par que nao existe: o texto fica como veio, inteiro e sem parecer que falta algo.
            foreach (var line in _lines) line.Translate(line.Original, _source);
            if (route == null) _problem = $"O Leitor ainda não traduz de {Called(_source)} para {Called(_target)}.";
        }
        ShowChapters();
        Pages.ItemsSource = _lines;
        Fit();
        Pages.UpdateLayout();
        if (place > 0) Go(Math.Min(place, _lines.Count - 1));
        Look();
        ShowStatus();
        if (_feed != null) _wait.Start(); else _wait.Stop();
    }

    private static string Called(string language) => LangOption.NameOf(language).ToLower(Portuguese);

    /// <summary>A lingua do livro sai de um pedaco do meio dele: o comeco costuma ter nomes, datas e a ficha da editora.</summary>
    private string Guess(IReadOnlyList<Piece> pieces)
    {
        var sample = new System.Text.StringBuilder();
        foreach (var piece in pieces.Skip(pieces.Count / 3).Concat(pieces.Take(pieces.Count / 3)).Where(p => p.Kind == PieceKind.Body))
            if (sample.Append(piece.Text).Append('\n').Length > 3000) break;
        return _tools.LanguageOf(sample.Length > 0 ? sample.ToString() : string.Join('\n', pieces.Select(p => p.Text)), _target);
    }

    private void OnSource(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || _book == null || SourceBox.SelectedItem is not LangOption option) return;
        _chosen = option.Code;
        Translate();
        KeepPlace();
    }

    /// <summary>As traducoes entram no lugar do original sem que a linha que a pessoa esta lendo saia de onde esta.</summary>
    private void OnArrived(IReadOnlyList<int> indexes)
    {
        _problem = null;
        Hold(() => { foreach (int i in indexes) _lines[i].Translate(_feed![i]!, _target); });
        // So o que esta a vista precisa surgir; o resto ja chega pronto quando a rolagem alcanca.
        foreach (int i in indexes)
            if (i >= _seen.First && i <= _seen.Last && Pages.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem item && VisualTreeHelper.GetChildrenCount(item) > 0)
                Motion.Swap((FrameworkElement)VisualTreeHelper.GetChild(item, 0), 260);
        ShowStatus();
    }

    // ---- rolagem ----

    /// <summary>
    /// Faz uma mudanca que mexe na altura das linhas sem tirar do lugar o que a pessoa esta lendo: fica parado o primeiro
    /// trecho que comeca na tela ou, se um so a ocupa toda, o mesmo ponto dele.
    /// </summary>
    private void Hold(Action change)
    {
        var visible = Containers().Where(c => c.Bottom > Peek).ToList();
        var anchor = visible.FirstOrDefault(c => c.Top >= 0 && c.Top < _scroll!.ViewportHeight * .7);
        if (anchor.Item == null) anchor = visible.FirstOrDefault();
        change();
        Pages.UpdateLayout();
        if (anchor.Item == null) return;
        double height = anchor.Bottom - anchor.Top;
        for (int step = 0; step < 6; step++)
        {
            if (Pages.ItemContainerGenerator.ContainerFromIndex(anchor.Index) is not ListBoxItem item) Pages.ScrollIntoView(_lines[anchor.Index]);
            else
            {
                double moved = Top(item) - (anchor.Top < 0 && height > 0 ? anchor.Top * item.ActualHeight / height : anchor.Top);
                double to = Math.Clamp(_scroll!.VerticalOffset + moved, 0, _scroll.ScrollableHeight);
                if (Math.Abs(to - _scroll.VerticalOffset) < .5) return;
                _scroll.ScrollToVerticalOffset(to);
            }
            Pages.UpdateLayout();
        }
    }

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        _scroll ??= (ScrollViewer)sender;
        Look();
        _settle.Stop();
        _settle.Start();
    }

    /// <summary>Menos que isto do fim de um trecho aparecendo no alto e so a sobra dele: o ponto da leitura e o seguinte.</summary>
    private const double Peek = 24;

    private double Top(ListBoxItem item) => item.TranslatePoint(default, _scroll).Y;

    /// <summary>As linhas que existem agora na tela (e uma pagina para cada lado), de cima para baixo.</summary>
    private IEnumerable<(ListBoxItem Item, int Index, double Top, double Bottom)> Containers()
    {
        _scroll ??= Pages.Template.FindName("Scroll", Pages) as ScrollViewer;
        if (_scroll == null || PanelOf(_scroll) is not { } panel) return [];
        return panel.Children.OfType<ListBoxItem>().Where(item => item.DataContext is ReaderLine && item.IsArrangeValid)
            .Select(item => (item, ((ReaderLine)item.DataContext).Index, Top(item), Top(item) + item.ActualHeight)).OrderBy(c => c.Index);
    }

    private static Panel? PanelOf(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is VirtualizingStackPanel panel) return panel;
            if (PanelOf(child) is { } found) return found;
        }
        return null;
    }

    private void Look()
    {
        if (_book == null || _scroll == null) return;
        var visible = Containers().Where(c => c.Bottom > Peek && c.Top < _scroll.ViewportHeight - 4).ToList();
        if (visible.Count == 0) return;
        _seen = (visible[0].Index, visible[^1].Index);
        _feed?.Look(_seen.First, _seen.Last);
        ShowPlace();
    }

    /// <summary>Leva um trecho para o alto da pagina.</summary>
    private void Go(int index)
    {
        Pages.ScrollIntoView(_lines[index]);
        Pages.UpdateLayout();
        _scroll ??= Pages.Template.FindName("Scroll", Pages) as ScrollViewer;
        // A altura das linhas que ainda nao existem e um palpite: cada passo chega mais perto.
        for (int step = 0; step < 6 && _scroll != null; step++)
        {
            if (Pages.ItemContainerGenerator.ContainerFromIndex(index) is not ListBoxItem item) Pages.ScrollIntoView(_lines[index]);
            else
            {
                double away = Top(item) - (_lines[index].Kind == PieceKind.Title ? 8 : 14);
                double to = Math.Clamp(_scroll.VerticalOffset + away, 0, _scroll.ScrollableHeight);
                if (Math.Abs(to - _scroll.VerticalOffset) < 1) return;
                _scroll.ScrollToVerticalOffset(to);
            }
            Pages.UpdateLayout();
        }
    }

    private void KeepPlace()
    {
        _settle.Stop();
        if (_book == null || _path == null) return;
        bool end = _scroll != null && _scroll.ScrollableHeight > 0 && _scroll.VerticalOffset >= _scroll.ScrollableHeight - 2;
        _shelf.Keep(new ShelfItem(_path, _book.Title, end ? _lines.Count - 1 : _seen.First, _lines.Count) { Language = _chosen });
    }

    // ---- o que se diz embaixo ----

    private void ShowPlace()
    {
        if (_lines.Count == 0 || _scroll == null) return;
        bool end = _scroll.VerticalOffset >= _scroll.ScrollableHeight - 2;
        int percent = end ? 100 : (int)(100.0 * _seen.First / Math.Max(1, _lines.Count));
        PlaceText.Text = $"{percent}%";
        PlaceText.ToolTip = "Quanto do texto já passou";
        PlaceText.Visibility = _scroll.ScrollableHeight > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowStatus()
    {
        if (_book == null) return;
        bool waiting = _feed != null && Enumerable.Range(_seen.First, Math.Max(0, _seen.Last - _seen.First + 1)).Any(i => i < _lines.Count && _lines[i].Waiting);
        var coming = waiting || _feed?.Working == true ? _tools.Downloading() : null;
        StatusText.Text = _problem
            ?? (coming is { } pack ? $"Baixando {Called(pack.Pack.Foreign)}: {pack.Share:P0}. Só na primeira vez."
            : _feed == null ? $"Este texto já está em {Called(_target)}."
            : waiting ? "Traduzindo…"
            : Current.ReaderBoth ? "O original está embaixo de cada parágrafo." : "Clique em um parágrafo para ver o original.");
        StatusMark.Visibility = _problem != null ? Visibility.Visible : Visibility.Collapsed;
        Retry.Visibility = _problem != null && _feed != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRetry(object sender, RoutedEventArgs e)
    {
        _problem = null;
        Look();
        ShowStatus();
    }

    // ---- um trecho ----

    private ReaderLine? Chosen => Pages.SelectedItem as ReaderLine;

    private void OnPassage(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Pages, (DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: ReaderLine line }) Reveal(line);
    }

    private void Reveal(ReaderLine line)
    {
        if (line.Kind != PieceKind.Break) line.Open = !line.Open;
    }

    private void OnMenu(object sender, RoutedEventArgs e)
    {
        foreach (var item in ((ContextMenu)sender).Items.OfType<MenuItem>()) item.IsEnabled = Chosen is { Kind: not PieceKind.Break };
    }

    private void OnCopy(object sender, RoutedEventArgs e) { if (Chosen is { } line) Notice.Copy(line.Text); }
    private void OnCopyOriginal(object sender, RoutedEventArgs e) { if (Chosen is { } line) Notice.Copy(line.Original); }
    private void OnListenHere(object sender, RoutedEventArgs e) { if (Chosen is { } line) StartSpeaking(line.Index); }

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.O when control: Browse(); break;
            case Key.V when control: Paste(); break;
            case Key.C when control && Chosen is { } line: Notice.Copy(line.Text); break;
            case Key.OemPlus or Key.Add when Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _book != null: Resize(1); break;
            case Key.OemMinus or Key.Subtract when control && _book != null: Resize(-1); break;
            case Key.Escape when TypeSheet.IsOpen || ChapterSheet.IsOpen: TypeSheet.IsOpen = ChapterSheet.IsOpen = false; break;
            case Key.Escape when _speaking >= 0: StopSpeaking(); break;
            case Key.Escape when _book != null: LeaveBook(); break;
            case Key.Enter when Chosen is { } line && Pages.IsKeyboardFocusWithin: Reveal(line); break;
            // Sem um trecho escolhido na tela, a seta comeca pelo primeiro que se ve, e nao pelo comeco do livro.
            case Key.Down or Key.Up when Pages.IsKeyboardFocusWithin && (Chosen is not { } line || line.Index < _seen.First || line.Index > _seen.Last):
                Pages.SelectedIndex = _seen.First;
                (Pages.ItemContainerGenerator.ContainerFromIndex(_seen.First) as ListBoxItem)?.Focus();
                break;
            case Key.Space when Pages.IsKeyboardFocusWithin && _scroll != null:
                if (Keyboard.Modifiers == ModifierKeys.Shift) _scroll.PageUp(); else _scroll.PageDown();
                break;
            default: return;
        }
        e.Handled = true;
    }

    // ---- letra e espaco ----

    private void OnType(object sender, RoutedEventArgs e) => TypeSheet.IsOpen = !TypeSheet.IsOpen;
    private void OnSmaller(object sender, RoutedEventArgs e) => Resize(-1);
    private void OnBigger(object sender, RoutedEventArgs e) => Resize(1);

    private void Resize(int step) => Restyle(s =>
    {
        // Letra maior, passo maior: de 14 a 24 de um em um, e dai em diante de dois em dois.
        double by = s.ReaderSize + (step < 0 ? -.5 : .5) >= 24 ? 2 : 1;
        s.ReaderSize = Math.Clamp(s.ReaderSize + step * by, AppSettings.SmallestReading, AppSettings.LargestReading);
    });

    private void OnBoth(object sender, RoutedEventArgs e) => Restyle(s => s.ReaderBoth = BothBox.IsChecked == true);

    /// <summary>Muda o desenho da pagina sem perder o ponto em que a pessoa estava.</summary>
    private void Restyle(Action<AppSettings> change)
    {
        change(Current);
        _settings.Save();
        Hold(() =>
        {
            Dress();
            foreach (var line in _lines) line.Both = Current.ReaderBoth;
            Fit();
        });
        if (_book == null) return;
        Look();
        ShowStatus();
    }

    private void Dress()
    {
        double size = Current.ReaderSize, line = Math.Round(size * Spacing[Current.ReaderSpacing]);
        Resources["LeituraLetra"] = size;
        Resources["LeituraLinha"] = line;
        Resources["LeituraTitulo"] = Math.Round(size * 1.38);
        Resources["LeituraTituloLinha"] = Math.Round(size * 1.38 * 1.28);
        Resources["LeituraOriginal"] = Math.Max(13.5, Math.Round(size * .84 * 2) / 2);
        Resources["LeituraOriginalLinha"] = Math.Round(Math.Max(13.5, size * .84) * Spacing[Current.ReaderSpacing]);
        Resources["LeituraVao"] = new Thickness(18, Math.Round(line * .3), 18, Math.Round(line * .3));
        // Georgia vem em todo Windows e foi desenhada para telas; o que ela nao tem (japones, chines) cai na letra do programa.
        if (Current.ReaderSerif) Pages.FontFamily = new FontFamily("Georgia, " + ((FontFamily)FindResource("LetraTexto")).Source.Split(',', 2)[^1].Trim());
        else Pages.ClearValue(FontFamilyProperty);
        SizeText.Text = size.ToString("0", Portuguese);
        Smaller.IsEnabled = size > AppSettings.SmallestReading;
        Bigger.IsEnabled = size < AppSettings.LargestReading;
        FaceBox.Selected = Current.ReaderSerif ? 1 : 0;
        SpaceBox.Selected = Current.ReaderSpacing;
        BothBox.IsChecked = Current.ReaderBoth;
    }

    /// <summary>A coluna do texto no meio do cartao, com a largura boa para o tamanho da letra.</summary>
    private void Fit()
    {
        double side = Math.Max(14, Math.Floor((Pages.ActualWidth - Current.ReaderSize * LettersPerLine - 36) / 2));
        if (Pages.ActualWidth <= 0) return;
        Resources["LeituraColuna"] = Math.Floor(Pages.ActualWidth) - side * 2;
        if (Pages.Padding.Left != side) Pages.Padding = new Thickness(side, 0, side, 0);
    }

    // ---- capitulos ----

    private void ShowChapters()
    {
        var chapters = new List<ReaderChapter>();
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i].Kind != PieceKind.Title) continue;
            var second = i + 1 < _lines.Count && _lines[i + 1].Kind == PieceKind.Title && _lines[i].Original.Length < 24 ? _lines[i + 1] : null;
            chapters.Add(new ReaderChapter(_lines[i], second));
            if (second != null) i++;
        }
        ChapterList.ItemsSource = chapters;
        Chapters.Visibility = chapters.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnChapters(object sender, RoutedEventArgs e)
    {
        ChapterSheet.IsOpen = !ChapterSheet.IsOpen;
        if (!ChapterSheet.IsOpen) return;
        var chapters = (List<ReaderChapter>)ChapterList.ItemsSource;
        var now = chapters.LastOrDefault(c => c.First.Index <= _seen.First + 1);
        ChapterList.SelectedItem = now;
        ChapterList.UpdateLayout();
        if (now != null) ChapterList.ScrollIntoView(now);
        (ChapterList.ItemContainerGenerator.ContainerFromItem(now) as ListBoxItem)?.Focus();
        _feed?.Ask(chapters.Take(400).SelectMany(c => c.Second == null ? new[] { c.First.Index } : [c.First.Index, c.Second.Index]));
    }

    private void OnChapter(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(ChapterList, (DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: ReaderChapter chapter }) Jump(chapter);
    }

    private void OnChapterKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) ChapterSheet.IsOpen = false;
        else if (e.Key is Key.Enter or Key.Space && ChapterList.SelectedItem is ReaderChapter chapter) Jump(chapter);
        else return;
        e.Handled = true;
    }

    private void Jump(ReaderChapter chapter)
    {
        ChapterSheet.IsOpen = false;
        bool speaking = _speaking >= 0;
        Go(chapter.First.Index);
        Motion.Swap(Pages);
        Look();
        if (speaking) StartSpeaking(chapter.First.Index);
    }

    private void OnSheetClosed(object? sender, EventArgs e) { if (_book != null && IsVisible) Pages.Focus(); }

    // ---- em voz alta ----

    private void OnListen(object sender, RoutedEventArgs e)
    {
        if (_speaking >= 0) StopSpeaking();
        else StartSpeaking(Chosen is { } line && line.Index >= _seen.First && line.Index <= _seen.Last ? line.Index : _seen.First);
    }

    private void StartSpeaking(int index)
    {
        StopSpeaking();
        _voice ??= _tools.Voice();
        // Num texto que ja estava na lingua da pessoa (ou que nao se traduz), a voz e a da lingua dele.
        var language = _feed == null ? _source : _target;
        if (!_voice.Choose(language))
        {
            Notice.Say($"O Windows não tem uma voz em {Called(language)}. Baixe uma em Configurações > Hora e idioma > Fala.", problem: true);
            return;
        }
        ShowListening(true);
        Begin(index);
        _speech.Start();
    }

    private void Begin(int index)
    {
        if (_speaking >= 0) _lines[_speaking].Speaking = false;
        while (index < _lines.Count && _lines[index].Kind == PieceKind.Break) index++;
        if (index >= _lines.Count) { StopSpeaking(); return; }
        (_speaking, _said) = (index, false);
        _lines[index].Speaking = true;
        var at = Containers().FirstOrDefault(c => c.Index == index);
        if (at.Item == null || at.Top < 0 || at.Bottom > _scroll!.ViewportHeight) Go(index);
        Speak();
    }

    /// <summary>De tempos em tempos: comeca o trecho assim que a traducao dele chega e passa ao seguinte quando a voz acaba.</summary>
    private void Speak()
    {
        if (_speaking < 0 || _voice == null) return;
        if (!_said)
        {
            if (_lines[_speaking].Waiting) return;
            _voice.Say(_lines[_speaking].Text);
            _said = true;
        }
        else if (!_voice.Busy) Begin(_speaking + 1);
    }

    private void StopSpeaking()
    {
        _speech.Stop();
        if (_speaking < 0) return;
        if (_speaking < _lines.Count) _lines[_speaking].Speaking = false;
        _speaking = -1;
        _voice?.Stop();
        ShowListening(false);
    }

    private void ShowListening(bool on)
    {
        Icon.SetGlyph(Listen, on ? "parar" : "som");
        Field.SetLit(Listen, on);
        Listen.ToolTip = on ? "Parar de ler" : "Ler em voz alta";
        AutomationProperties.SetName(Listen, (string)Listen.ToolTip);
    }
}
