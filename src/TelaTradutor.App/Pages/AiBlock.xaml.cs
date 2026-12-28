using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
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
        /// <summary>Algo demora sem medida: a pista no lugar do quadrado.</summary>
        public bool Walking { get; init; }
        public bool Bold { get; init; }
        public (string Name, Action Do)? Act { get; init; }
        /// <summary>O botao resolve o problema da pagina: e ele que acende.</summary>
        public bool Urgent { get; init; }
        public (string Name, Action Do)? Link { get; init; }
        /// <summary>O discreto fica embaixo do botao.</summary>
        public bool Stacked { get; init; }
        public bool Tall => Under != null;
    }

    private IAiControl _ai = null!;
    private bool _on, _asking, _busy, _lit;
    private AiPhase? _phase;
    private Face _face = new("");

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

    /// <summary>Ha um botao ou uma barra acesa na placa: o "Ligar" do pe fica neutro.</summary>
    internal bool Lit => _lit;
    internal event Action? LitChanged;

    /// <summary>A IA que a placa mostra e se a chave da funcao esta ligada.</summary>
    internal void Show(IAiControl ai, bool on)
    {
        (_ai, _on) = (ai, on);
        Show();
    }

    private void Show()
    {
        var view = _ai.View;
        if (view.Phase != _phase)
        {
            // A pergunta, o aviso e a fala do teste eram do estado anterior. O teste pode subir a IA: a fala dele
            // chega depois disso.
            (_phase, _asking) = (view.Phase, false);
            Notice.Visibility = Proof.Visibility = Visibility.Collapsed;
        }
        // Desligada e sem saber o que ha no disco, a placa nao tem o que dizer: a explicacao da chave basta.
        Visibility = view is { Phase: AiPhase.Off, TotalBytes: 0 } ? Visibility.Collapsed : Visibility.Visible;
        _face = _asking ? new Face("Apagar 1,4 GB da IA deste computador?", MarkKind.Attention) : FaceOf(view);

        bool downloading = view.Phase == AiPhase.Downloading;
        Progress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = view.TotalBytes > 0 ? (double)view.DoneBytes / view.TotalBytes : 0;
        Mark.Visibility = _face.Walking || downloading ? Visibility.Collapsed : Visibility.Visible;
        Mark.Kind = _face.Mark;
        Track.Visibility = _face.Walking ? Visibility.Visible : Visibility.Collapsed;
        // O leitor de tela ouve a troca de estado, nao cada passo do download.
        if (downloading) Main.Text = _face.Text;
        else if (Main.Text != _face.Text) Aloud.Say(Main, _face.Text);
        Main.FontWeight = _face.Bold ? FontWeights.SemiBold : FontWeights.Normal;
        Write(Beside, _face.Beside);
        Write(Under, _face.Under);

        Plate.Padding = _face.Tall ? new Thickness(16, 14, 16, 14) : new Thickness(16, 8, 16, 8);
        Plate.MinHeight = _face.Tall ? 72 : 60;
        Actions.Visibility = _asking || _face is { Act: null, Link: null } ? Visibility.Collapsed : Visibility.Visible;
        Confirm.Visibility = _asking ? Visibility.Visible : Visibility.Collapsed;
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

        bool lit = Visibility == Visibility.Visible && (_face.Urgent || _face.Walking || downloading);
        if (lit == _lit) return;
        _lit = lit;
        LitChanged?.Invoke();
    }

    private static void Write(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private Face FaceOf(AiView view)
    {
        // Sem servidor local nao ha o que apagar.
        (string, Action)? remove = view.Custom ? null : ("Remover", Ask);
        string? pace = view.TypicalMs is { } ms ? (ms / 1000).ToString("0.0", Portuguese) + " s por fala" : null;
        switch (view.Phase)
        {
            case AiPhase.Off when view.DoneBytes >= view.TotalBytes:
                return new("IA instalada") { Bold = true, Beside = "desligada", Link = remove };
            case AiPhase.Off or AiPhase.NotInstalled:
                return new("Precisa da IA de tradução: 1,4 GB, gratuita, roda no seu computador.")
                {
                    Under = "llama.cpp no GitHub · modelo no Hugging Face\nMIT · Apache-2.0",
                    Act = ("Baixar e instalar", Install), Urgent = _on, Link = ("Já tenho os arquivos", Import), Stacked = true,
                };
            case AiPhase.Downloading:
                return new(view.TotalBytes > 0 ? $"{Size(view.DoneBytes)} de {Size(view.TotalBytes)}" : "Começando o download…")
                {
                    Bold = true, Under = view.Message == null ? "Pode sair desta página: o download continua." : view.Message + " Pode sair desta página.", Act = ("Cancelar", _ai.CancelInstall),
                };
            case AiPhase.Verifying:
                return new(view.Message ?? "Conferindo os arquivos…") { Walking = true };
            case AiPhase.Damaged:
                return new(view.Message ?? "O arquivo veio diferente do original e foi apagado.", MarkKind.Problem) { Act = ("Baixar de novo", Install), Urgent = true };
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
            default:
                return new(view.Message ?? "A IA parou de responder." + StillFine, MarkKind.Problem) { Act = ("Tentar de novo", _ai.Retry), Urgent = true, Link = remove };
        }
    }

    /// <summary>Como os sites e o Windows mostram downloads: MB inteiros, GB com duas casas.</summary>
    private static string Size(long bytes) => bytes < 1_000_000_000 ? $"{bytes / 1_000_000} MB" : (bytes / 1e9).ToString("0.00", Portuguese) + " GB";

    private void OnAct(object sender, RoutedEventArgs e) => _face.Act?.Do();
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
        (ProofSource.Text, ProofBefore.Text, ProofAfter.Text) = (sample.Source, sample.Before, sample.After);
        Proof.Visibility = Visibility.Visible;
    }

    private void Ask()
    {
        _asking = true;
        Show();
        Keep.Focus();
    }

    private void OnKeep(object sender, RoutedEventArgs e) => StopAsking();

    private void StopAsking()
    {
        _asking = false;
        Show();
        Link.Focus();
    }

    private void OnErase(object sender, RoutedEventArgs e)
    {
        _asking = false;
        Work(_ai.RemoveAsync);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !_asking) return;
        StopAsking();
        e.Handled = true;
    }

    private async void Work(Func<Task<string?>> work) => await Do(work);

    /// <summary>Faz uma coisa por vez; o que ela devolver aparece como aviso embaixo da placa.</summary>
    private async Task Do(Func<Task<string?>> work)
    {
        if (_busy) return;
        Notice.Visibility = Visibility.Collapsed;
        var running = work();
        _busy = !running.IsCompleted;
        Show();
        string? problem = await running;
        _busy = false;
        Show();
        // O que a placa ja diz nao se repete embaixo dela.
        if (problem == null || problem == Main.Text || problem == Beside.Text) return;
        Notice.Visibility = Visibility.Visible;
        Aloud.Say(NoticeText, problem);
    }
}
