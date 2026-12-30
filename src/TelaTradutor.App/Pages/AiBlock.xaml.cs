using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using TelaTradutor.Core;
using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.App;

/// <summary>
/// O estado da IA que rele as falas e o que da para fazer com ela: instalar, trazer os arquivos,
/// cancelar, testar, tentar de novo e remover (que pergunta antes, aqui mesmo).
/// </summary>
public partial class AiBlock : UserControl
{
    private const string StillFine = " As legendas continuam normais.";
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O que a placa mostra em um estado. Act e o botao; Link, o discreto.</summary>
    private sealed record Face(string Text, MarkKind Mark = MarkKind.Off)
    {
        public string? Beside { get; init; }
        public string? Under { get; init; }
        /// <summary>Algo demora sem medida: a roda no lugar do ponto.</summary>
        public bool Walking { get; init; }
        public bool Bold { get; init; }
        public (string Name, Action Do)? Act { get; init; }
        /// <summary>O botao resolve o problema da pagina: e ele que acende.</summary>
        public bool Urgent { get; init; }
        public (string Name, Action Do)? Link { get; init; }
        /// <summary>Por que a ultima instalacao ou o ultimo teste nao deu certo: aparece embaixo da placa.</summary>
        public string? Problem { get; init; }
        /// <summary>O discreto fica embaixo do botao.</summary>
        public bool Stacked { get; init; }
        public bool Tall => Under != null;
    }

    /// <summary>O que se pergunta antes de apagar algo, no lugar do estado.</summary>
    private sealed record Question(string Text, string No, Action Do, Button From);

    /// <summary>A partir daqui, cancelar o download joga fora um tempo que a pessoa sentiria.</summary>
    private const long WorthAsking = 100_000_000;

    private IAiControl _ai = null!;
    /// <summary>A chave ligada; servidor proprio escrito em Ajustes; e ele ligado, mas faltando algo la.</summary>
    private bool _on, _own, _missing;
    private bool _busy, _lit, _held;
    private AiPhase? _phase;
    private Face _face = new("");
    private Question? _question;
    /// <summary>O que a ultima acao respondeu, se nao deu certo.</summary>
    private string? _said;
    /// <summary>O que o botao (ou a pergunta) da placa diz agora, e desde quando.</summary>
    private string? _shown;
    private long _changedAt = long.MinValue / 2;

    public AiBlock()
    {
        InitializeComponent();
        PickFolder = () =>
        {
            var dialog = new OpenFolderDialog { Title = "Pasta com os arquivos da IA" };
            return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FolderName : null;
        };
    }

    /// <summary>Pergunta onde estao os arquivos; os testes respondem sem abrir janela.</summary>
    internal Func<string?> PickFolder { get; set; }

    /// <summary>Ha um botao ou uma barra acesa na placa: o "Ligar" da barra de baixo fica neutro.</summary>
    internal bool Lit => _lit;
    internal event Action? LitChanged;
    /// <summary>O que falta esta em outra pagina.</summary>
    internal event Action<ShellPage>? NavigateRequested;
    /// <summary>Um botao que acabou de trocar de funcao espera isto: o segundo clique de um clique duplo era para o anterior.</summary>
    internal TimeSpan SettleTime { get; set; } = TimeSpan.FromMilliseconds(600);

    /// <summary>A IA que a placa mostra e as preferencias que valem para ela.</summary>
    internal void Show(IAiControl ai, AppSettings settings)
    {
        (_ai, _on, _own) = (ai, settings.ContextAi != ContextAiMode.Off, settings.ContextAiBaseUrl.Length > 0);
        _missing = settings.ContextAi == ContextAiMode.Custom && AiAddress.Missing(settings) != null;
        Show();
    }

    private void Show()
    {
        HoldFocus();
        var view = _ai.View;
        if (view.Phase != _phase)
        {
            // A pergunta, o aviso e a fala do teste eram do estado anterior. O teste pode subir a IA: a fala dele
            // chega depois disso.
            (_phase, _question, _said) = (view.Phase, null, null);
            Proof.Visibility = Visibility.Collapsed;
        }
        // Desligada e sem nada no disco, quem usa um servidor proprio nao precisa do convite de instalar.
        Visibility = view.Phase == AiPhase.Off && (view.TotalBytes == 0 || _own && view.DoneBytes < view.TotalBytes) ? Visibility.Collapsed : Visibility.Visible;
        var before = _shown;
        _face = _question is { } question ? new Face(question.Text, MarkKind.Attention) : FaceOf(view);
        _shown = _question?.Text ?? _face.Act?.Name;
        if (before != null && _shown != null && _shown != before) _changedAt = Environment.TickCount64;

        bool downloading = view.Phase == AiPhase.Downloading;
        Progress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = view.TotalBytes > 0 ? (double)view.DoneBytes / view.TotalBytes : 0;
        Mark.Visibility = _face.Walking || downloading ? Visibility.Collapsed : Visibility.Visible;
        Mark.Kind = _face.Mark;
        Track.Visibility = _face.Walking ? Visibility.Visible : Visibility.Collapsed;
        // O leitor de tela ouve a troca de estado, nao cada passo do download.
        if (downloading && _question == null) Main.Text = _face.Text;
        else if (Main.Text != _face.Text) Notice.Announce(Main, _face.Text);
        Main.FontWeight = _face.Bold ? FontWeights.SemiBold : FontWeights.Normal;
        Write(Beside, _face.Beside);
        Write(Under, _face.Under);

        Plate.Padding = _face.Tall ? new Thickness(0, 12, 16, 12) : new Thickness(0, 6, 16, 6);
        Plate.MinHeight = _face.Tall ? 72 : 57;
        Actions.Visibility = _question != null || _face is { Act: null, Link: null } ? Visibility.Collapsed : Visibility.Visible;
        Confirm.Visibility = _question != null ? Visibility.Visible : Visibility.Collapsed;
        Act.Visibility = _face.Act == null ? Visibility.Collapsed : Visibility.Visible;
        Act.Content = _face.Act?.Name;
        if (_face.Urgent) Act.SetResourceReference(StyleProperty, "MainButton");
        else Act.ClearValue(StyleProperty);
        Link.Visibility = _face.Link == null ? Visibility.Collapsed : Visibility.Visible;
        Link.Content = _face.Link?.Name;
        Link.MinHeight = _face.Stacked ? 36 : 44;
        Link.Margin = _face.Stacked || _face.Act == null ? default : new Thickness(0, 0, 20, 0);
        DockPanel.SetDock(Link, _face.Stacked ? Dock.Bottom : Dock.Left);
        // O Tab segue o que se ve: o botao primeiro quando ele esta em cima.
        (Act.TabIndex, Link.TabIndex) = _face.Stacked ? (0, 1) : (1, 0);
        // O download e longo e o Cancelar dele continua valendo.
        Actions.IsEnabled = Confirm.IsEnabled = !_busy || downloading;
        // O que a placa ja diz nao se repete embaixo dela.
        Tell((_face.Problem ?? _said) is { } problem && problem != _face.Text ? problem : null);
        ReturnFocus();

        bool lit = Visibility == Visibility.Visible && (_face.Urgent || _face.Walking || downloading);
        if (lit == _lit) return;
        _lit = lit;
        LitChanged?.Invoke();
    }

    private void Tell(string? problem)
    {
        bool news = problem != null && (Fault.Visibility != Visibility.Visible || FaultText.Text != problem);
        Fault.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        if (news) Notice.Announce(FaultText, problem!);
    }

    // Os botoes somem e se apagam enquanto a IA trabalha, e o foco do teclado cairia no comeco da janela: a placa
    // lembra que ele era dela e o devolve ao primeiro botao que servir, se a pessoa nao foi para outro lugar.
    private void HoldFocus()
    {
        if (IsKeyboardFocusWithin) _held = true;
        else if (Keyboard.FocusedElement is not (null or Window)) _held = false;
    }

    private void ReturnFocus()
    {
        // Sem foco nenhum a janela nao esta em uso: o programa nunca o toma de volta.
        var now = Keyboard.FocusedElement;
        if (!_held || !(now is Window || IsKeyboardFocusWithin && now is UIElement { IsVisible: false } or UIElement { IsEnabled: false })) return;
        new[] { Keep, Act, Link }.FirstOrDefault(b => b.IsVisible && b.IsEnabled)?.Focus();
    }

    private static void Write(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private Face FaceOf(AiView view)
    {
        // So se apaga o que esta neste computador.
        (string, Action)? remove = view.Custom || view.DoneBytes < view.TotalBytes ? null : ("Remover", AskRemove);
        (string, Action) settings = ("Ir para Ajustes", () => NavigateRequested?.Invoke(ShellPage.Settings));
        string? pace = view.TypicalMs is { } ms ? (ms / 1000).ToString("0.0", Portuguese) + " s por fala" : null;
        switch (view.Phase)
        {
            case AiPhase.Off when view.DoneBytes >= view.TotalBytes:
                return new("IA instalada") { Bold = true, Beside = "desligada", Link = remove, Problem = view.Message };
            case AiPhase.Off or AiPhase.NotInstalled:
                return new("Precisa da IA de tradução: 1,4 GB, gratuita, roda no seu computador.")
                {
                    Under = "llama.cpp no GitHub · modelo no Hugging Face\nMIT · Apache-2.0",
                    Act = ("Baixar e instalar", Install), Urgent = _on, Link = ("Já tenho os arquivos", Import), Stacked = true, Problem = view.Message,
                };
            case AiPhase.Downloading:
                return new(view.TotalBytes > 0 ? $"{Size(view.DoneBytes)} de {Size(view.TotalBytes)}" : "Começando o download…")
                {
                    Bold = true, Under = view.Message == null ? "Pode sair desta página: o download continua." : view.Message + " Pode sair desta página.", Act = ("Cancelar", Cancel),
                };
            case AiPhase.Verifying:
                return new(view.Message ?? "Conferindo os arquivos…") { Walking = true };
            case AiPhase.Damaged:
                return new(view.Message ?? "O arquivo veio diferente do original e foi apagado.", MarkKind.Problem) { Act = ("Baixar de novo", Install), Urgent = true };
            case AiPhase.Idle when view.Message is { } why and not AiControl.Resting:
                return new("O teste não deu certo", MarkKind.Problem) { Bold = true, Act = ("Testar", Test), Link = remove, Problem = why };
            case AiPhase.Idle:
                return new(view.Custom ? "Servidor próprio" : "IA pronta", MarkKind.Working)
                {
                    Bold = true, Beside = view.Message ?? (view.Custom ? "é usado quando a tradução ligar" : "carrega quando a tradução ligar"), Act = ("Testar", Test), Link = remove,
                };
            case AiPhase.Loading:
                return new(view.Custom ? "Chamando o servidor…" : "Carregando a IA…") { Walking = true };
            case AiPhase.Ready:
                string where = view.Custom ? "servidor próprio" : "placa de vídeo";
                return new("IA pronta", MarkKind.Working) { Bold = true, Beside = pace == null ? where : where + " · " + pace, Act = ("Testar", Test), Link = remove };
            case AiPhase.WaitingMemory:
                return new(view.Message ?? "Sem memória de vídeo livre agora." + StillFine, MarkKind.Attention) { Link = remove };
            case AiPhase.Busy:
                return new(view.Message ?? (view.Custom ? "O servidor está demorando para responder." : "A placa de vídeo está ocupada agora.") + StillFine, MarkKind.Attention) { Link = remove };
            case AiPhase.PairUnsupported:
                return new("Esta função ainda não vale para este par de idiomas.")
                {
                    Under = "Funciona só de japonês, inglês, chinês e coreano para português do Brasil.", Link = remove,
                };
            case AiPhase.Failed when _missing:
                return new(view.Message ?? "Falta configurar o servidor próprio.", MarkKind.Problem) { Act = settings, Urgent = true };
            default:
                return new(view.Message ?? "A IA parou de responder." + StillFine, MarkKind.Problem) { Act = ("Tentar de novo", _ai.Retry), Urgent = true, Link = view.Custom ? settings : remove };
        }
    }

    /// <summary>Como os sites e o Windows mostram downloads: MB inteiros, GB com duas casas.</summary>
    private static string Size(long bytes) => bytes < 1_000_000_000 ? $"{bytes / 1_000_000} MB" : (bytes / 1e9).ToString("0.00", Portuguese) + " GB";

    private bool Settled => Environment.TickCount64 - _changedAt >= SettleTime.TotalMilliseconds;

    private void OnAct(object sender, RoutedEventArgs e) { if (Settled) _face.Act?.Do(); }
    private void OnLink(object sender, RoutedEventArgs e) => _face.Link?.Do();

    private void Install() => Work(async () => { await _ai.InstallAsync(); return null; });

    private void Import()
    {
        if (PickFolder() is { } folder) Work(() => _ai.ImportAsync(folder));
    }

    private async void Test()
    {
        Proof.Visibility = Visibility.Collapsed;
        AiSample? sample = null;
        await Do(async () =>
        {
            sample = await _ai.TestAsync();
            // O motivo pode ja estar na placa; se ela continua dizendo "pronta", o aviso conta.
            return sample == null && _face.Mark == MarkKind.Working ? _ai.View.Message ?? "O teste ficou sem resposta. Tente de novo." : null;
        });
        if (sample == null) return;
        (ProofWho.Text, ProofSource.Text, ProofBefore.Text) = (sample.Speaker, sample.Source, sample.Before);
        Proof.Visibility = Visibility.Visible;
        AutomationProperties.SetName(ProofAfter, $"Antes: {sample.Before} Depois: {sample.After}");
        Notice.Announce(ProofAfter, sample.After);
    }

    private void Cancel()
    {
        // Copiando de uma pasta (o miolo diz) nada se perde: os arquivos continuam la.
        if (_ai.View is { Message: null, DoneBytes: >= WorthAsking and var done }) Ask(new($"Cancelar e apagar o que já veio ({Size(done)})?", "Continuar", _ai.CancelInstall, Act));
        else _ai.CancelInstall();
    }

    private void AskRemove() => Ask(new("Apagar 1,4 GB da IA deste computador?", "Manter", () => Work(_ai.RemoveAsync), Link));

    private void Ask(Question question)
    {
        _question = question;
        Keep.Content = question.No;
        Show();
        Keep.Focus();
    }

    private void OnKeep(object sender, RoutedEventArgs e) => StopAsking();

    private void StopAsking()
    {
        var from = _question?.From;
        _question = null;
        Show();
        from?.Focus();
    }

    private void OnErase(object sender, RoutedEventArgs e)
    {
        if (!Settled || _question is not { } question) return;
        _question = null;
        question.Do();
        Show();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _question == null) return;
        StopAsking();
        e.Handled = true;
    }

    private async void Work(Func<Task<string?>> work) => await Do(work);

    /// <summary>Faz uma coisa por vez; o que ela devolver aparece como aviso embaixo da placa.</summary>
    private async Task Do(Func<Task<string?>> work)
    {
        if (_busy) return;
        _said = null;
        var running = work();
        _busy = !running.IsCompleted;
        Show();
        _said = await running;
        _busy = false;
        Show();
    }
}
