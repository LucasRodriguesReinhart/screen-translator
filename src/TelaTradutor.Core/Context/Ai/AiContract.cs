namespace TelaTradutor.Core.Context.Ai;

/// O que a página mostra sobre a IA. Um valor só, trocado inteiro a cada mudança.
public enum AiPhase
{
    Off,            // chave desligada
    NotInstalled,   // chave ligada, faltam arquivos
    Downloading, Verifying,
    Damaged,        // o arquivo veio diferente e foi apagado
    Idle,           // instalada; sobe quando a tradução ligar
    Loading,        // subindo ou aquecendo
    Ready,
    WaitingMemory,  // sem memória de vídeo livre agora
    Busy,           // placa ocupada: mediana alta ou pausa por estouros seguidos
    PairUnsupported,// par de idiomas fora do medido
    Failed,         // com Message pronta para mostrar
}

public sealed record AiView(AiPhase Phase, string? Message = null, long DoneBytes = 0, long TotalBytes = 0,
    double? TypicalMs = null, bool Custom = false);   // Custom: servidor próprio da pessoa

public sealed record AiSample(string Speaker, string Source, string Before, string After, double Ms);

/// Tudo aqui pode ser chamado da thread da interface e volta na hora ou é assíncrono. Changed chega na thread da interface.
public interface IAiControl
{
    AiView View { get; }
    event Action? Changed;
    Task InstallAsync();                       // baixa e confere; erros viram View
    void CancelInstall();
    Task<string?> ImportAsync(string folder);  // null = deu certo; senão a frase pronta
    Task<string?> RemoveAsync();
    Task<AiSample?> TestAsync();               // null = não deu; o motivo fica em View
    void Retry();
    string? GameNote { get; }                  // "Sobre o jogo", guardado no perfil do jogo atual
    string? SetGameNote(string? text, string? game = null);   // null = deu certo; game: ver GameContext
}
