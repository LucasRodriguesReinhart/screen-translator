namespace TelaTradutor.Core.Context;

/// <summary>
/// Decide qual e o jogo pela janela em primeiro plano. Um Alt+Tab rapido nao troca o perfil: a
/// janela nova precisa ficar na frente um tempo, menor se ela ja tem perfil (voltar ao jogo).
/// </summary>
public sealed class GameWatcher
{
    public const int NewGameMs = 4000, KnownGameMs = 700;

    /// <summary>Partes do Windows que ficam na frente sem ser jogo nenhum.</summary>
    private static readonly HashSet<string> Shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "SearchHost", "SearchApp", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "LockApp",
        "ApplicationFrameHost", "SystemSettings", "Taskmgr", "dwm", "Idle",
    };

    private readonly GameContext _game;
    private string _candidate = "";
    private long _since;
    private bool _any;

    public GameWatcher(GameContext game) => _game = game;

    /// <summary>process = dono da janela em primeiro plano; vazio quando nao serve (o proprio programa, aplicativo excluido).</summary>
    public void See(string process, long nowMs)
    {
        if (process.Length == 0 || Shell.Contains(process)) { _candidate = ""; return; }
        if (process != _candidate) (_candidate, _since) = (process, nowMs);
        // A primeira janela depois de ligar vale na hora: a primeira fala ja usa a lista do jogo.
        if (_any && nowMs - _since < (_game.Knows(process) ? KnownGameMs : NewGameMs)) return;
        _any = true;
        _game.Open(process);
    }
}
