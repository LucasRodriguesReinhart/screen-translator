using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.App;

/// <summary>Ocupa o lugar da IA enquanto o miolo dela nao esta ligado ao programa: nada instala nem responde.</summary>
internal sealed class NoAi : IAiControl
{
    private const string Absent = "A IA ainda não está disponível nesta versão.";

    public AiView View { get; } = new(AiPhase.Off);
    public event Action? Changed { add { } remove { } }
    public Task InstallAsync() => Task.CompletedTask;
    public void CancelInstall() { }
    public Task<string?> ImportAsync(string folder) => Task.FromResult<string?>(Absent);
    public Task<string?> RemoveAsync() => Task.FromResult<string?>(Absent);
    public Task<AiSample?> TestAsync() => Task.FromResult<AiSample?>(null);
    public void Retry() { }
    public string? GameNote => null;
    public string? SetGameNote(string? text) => Absent;
}
