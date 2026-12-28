using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.Tests;

/// <summary>Uma IA de mentira: mostra o estado que o teste mandar e anota o que a pagina pediu.</summary>
internal sealed class FakeAi : IAiControl
{
    private AiView _view = new(AiPhase.NotInstalled);

    public AiView View { get => _view; set { _view = value; Changed?.Invoke(); } }
    public event Action? Changed;

    public List<string> Asked { get; } = new();
    /// <summary>O que Import, Remove e SetGameNote respondem; null = deu certo.</summary>
    public string? Problem { get; set; }
    public AiSample? Sample { get; set; }
    public Task Install { get; set; } = Task.CompletedTask;
    /// <summary>Quanto demoram o teste e a remocao.</summary>
    public Task Working { get; set; } = Task.CompletedTask;

    public Task InstallAsync() { Asked.Add("instalar"); return Install; }
    public void CancelInstall() => Asked.Add("cancelar");
    public Task<string?> ImportAsync(string folder) { Asked.Add("importar " + folder); return Task.FromResult(Problem); }
    public async Task<string?> RemoveAsync() { Asked.Add("remover"); await Working; return Problem; }
    public async Task<AiSample?> TestAsync() { Asked.Add("testar"); await Working; return Sample; }
    public void Retry() => Asked.Add("de novo");
    public string? GameNote { get; private set; }

    public string? SetGameNote(string? text, string? game = null)
    {
        if (Problem == null) GameNote = text;
        return Problem;
    }
}
