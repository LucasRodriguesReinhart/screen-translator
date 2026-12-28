using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Native;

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

    /// <summary>
    /// Programas que muitos jogos usam sem trocar o nome (RPG Maker, NW.js, Java, Ren'Py): so o nome do
    /// processo juntaria os nomes de todos num perfil. A pasta do jogo separa um do outro.
    /// </summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "game", "nw", "javaw", "java", "main", "start", "launch", "launcher", "play", "player", "app", "application", "rpg_rt", "rpg2003", "python", "pythonw", "electron", "love", "client", "program", "release", "final",
    };

    private static readonly HashSet<string> InnerFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "binaries", "win64", "win32", "x64", "x86", "windows", "release", "debug", "build", "lib", "jre", "runtime", "app", "game", "www", "dist", "system",
    };

    /// <summary>O nome que identifica o jogo: o do processo, ou, se ele nao diz nada, com a pasta junto.</summary>
    public static string NameFor(string process, string? path)
    {
        if (!Generic.Contains(process) || string.IsNullOrEmpty(path)) return process;
        var folder = Path.GetDirectoryName(path);
        while (folder != null && InnerFolders.Contains(Path.GetFileName(folder))) folder = Path.GetDirectoryName(folder);
        var name = folder == null ? "" : Path.GetFileName(folder);
        return name.Length == 0 ? process : $"{process} ({name})";
    }

    /// <summary>
    /// O jogo da janela escolhida em Traduzir, com o mesmo nome que ele tem com a traducao ligada. null = o processo
    /// tem um nome que muitos jogos usam, e sem a janela aberta nao ha como saber qual deles e.
    /// </summary>
    public static string? OfWindow(string process, string title)
    {
        if (!Generic.Contains(process)) return process;
        if (DesktopInfo.Find(process, title) is not { } window) return null;
        Win32.GetWindowThreadProcessId(window.Handle, out uint pid);
        return NameFor(process, DesktopInfo.ProcessPath(pid));
    }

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
