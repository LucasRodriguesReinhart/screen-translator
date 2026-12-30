using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TelaTradutor.Core;
using Run = System.Windows.Documents.Run;

namespace TelaTradutor.App;

/// <summary>
/// Os termos de uso e a politica de privacidade, numa folha por cima da janela. Na primeira abertura (ou quando os textos mudam)
/// ela pergunta e o programa espera; dos Ajustes, ela so mostra um dos textos.
/// </summary>
public partial class LegalLayer : UserControl
{
    private Action<bool, bool>? _answer;
    private bool _open;
    /// <summary>Quem estava com o teclado antes do texto aberto.</summary>
    private IInputElement? _before;

    public LegalLayer()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Reading.Visibility != Visibility.Visible) return;
            OnBack(this, e);
            e.Handled = true;
        };
    }

    /// <summary>A pergunta esta aberta: nada mais no programa anda antes da resposta.</summary>
    public bool Asking => _answer != null;
    internal bool IsOpen => _open;
    internal Legal.Document? Shown { get; private set; }

    /// <summary>Mostra a pergunta. "answer" recebe se a pessoa concordou e se permitiu o treino. "again" = os textos mudaram desde a ultima vez.</summary>
    public void Ask(bool again, bool training, Action<bool, bool> answer)
    {
        _answer = answer;
        Training.IsChecked = training;
        WelcomeTitle.Text = again ? "Os termos mudaram" : "Boas-vindas ao Tela Tradutor";
        (Welcome.Visibility, Reading.Visibility, Shown) = (Visibility.Visible, Visibility.Collapsed, null);
        Open();
        Yes.Focus();
    }

    /// <summary>Mostra um dos textos; fechado, a folha some ou volta para a pergunta.</summary>
    public void Read(Legal.Document which)
    {
        _before = Keyboard.FocusedElement;
        ReadingTitle.Text = which == Legal.Document.Terms ? "Termos de uso" : "Política de privacidade";
        Words.Children.Clear();
        foreach (var part in Legal.Read(which))
            if (part.Kind != Legal.Kind.Title) Words.Children.Add(Block(part));
        var contact = new Button { Content = "Falar com a gente no GitHub", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        contact.SetResourceReference(StyleProperty, "LinkButton");
        contact.Click += (_, _) => Go(Legal.Contact);
        Words.Children.Add(contact);
        (Welcome.Visibility, Reading.Visibility, Shown) = (Visibility.Collapsed, Visibility.Visible, which);
        Scroll.ScrollToTop();
        if (!_open) Open();
        else Motion.Enter(Reading, dy: 14);
        Scroll.Focus();
    }

    private FrameworkElement Block(Legal.Part part)
    {
        var text = new TextBlock();
        text.SetResourceReference(StyleProperty, part.Kind == Legal.Kind.Heading ? "Title16" : "Paragraph");
        foreach (var run in part.Runs)
        {
            var words = new Run(run.Text);
            if (run.Bold) words.FontWeight = FontWeights.SemiBold;
            else if (part.Kind != Legal.Kind.Heading) words.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Apagado");
            text.Inlines.Add(words);
        }
        if (part.Kind == Legal.Kind.Heading)
        {
            text.Margin = new Thickness(0, 20, 0, 4);
            AutomationProperties.SetHeadingLevel(text, AutomationHeadingLevel.Level2);
        }
        else text.Margin = new Thickness(0, 0, 0, 8);
        if (part.Kind != Legal.Kind.Item) return text;
        var dot = new TextBlock { Text = "•", Width = 16 };
        dot.SetResourceReference(StyleProperty, "Paragraph");
        dot.SetResourceReference(TextBlock.ForegroundProperty, "LuzTexto");
        DockPanel.SetDock(dot, Dock.Left);
        return new DockPanel { Children = { dot, text } };
    }

    private void Open()
    {
        _open = true;
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        UpdateLayout();
        Motion.To(Veil, OpacityProperty, 1, 260, Motion.Sai, from: 0);
        Motion.To(Shift, TranslateTransform.YProperty, 0, 520, Motion.Mola, from: ActualHeight);
        Opened?.Invoke();
    }

    /// <summary>A folha abriu, e a folha fechou: o resto da janela fica fora do alcance enquanto isso.</summary>
    public event Action? Opened, Closed;

    private void Close()
    {
        _open = false;
        Shown = null;
        IsHitTestVisible = false;
        Motion.To(Veil, OpacityProperty, 0, 220, Motion.Sai);
        Motion.To(Shift, TranslateTransform.YProperty, ActualHeight, 260, Motion.Sai, done: () => { if (!_open) Visibility = Visibility.Collapsed; });
        Closed?.Invoke();
    }

    private void Answer(bool agreed)
    {
        if (_answer is not { } answer) return;
        _answer = null;
        if (agreed) Close();
        answer(agreed, agreed && Training.IsChecked == true);
    }

    private void OnYes(object sender, RoutedEventArgs e) => Answer(true);
    private void OnNo(object sender, RoutedEventArgs e) => Answer(false);
    private void OnTerms(object sender, RoutedEventArgs e) => Read(Legal.Document.Terms);
    private void OnPrivacy(object sender, RoutedEventArgs e) => Read(Legal.Document.Privacy);

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (!Asking) Close();
        else
        {
            (Welcome.Visibility, Reading.Visibility, Shown) = (Visibility.Visible, Visibility.Collapsed, null);
            Motion.Enter(Welcome, dy: -14);
        }
        (_before ?? Yes).Focus();
    }

    /// <summary>Abre no navegador ou no Explorador. False = o Windows nao tem com o que abrir.</summary>
    internal static bool Go(string what, string arguments = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(what, arguments) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }
}
