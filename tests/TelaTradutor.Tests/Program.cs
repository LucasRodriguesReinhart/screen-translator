using System.Text;
using TelaTradutor.Core;

namespace TelaTradutor.Tests;

/// <summary>
/// Uso: (sem argumentos) testes de logica; --janelas abre as janelas fora da area visivel;
/// --nome texto roda so os que tem isso no nome (varios separados por |); --parte 1/3 roda um terco deles, para dividir entre processos; --so-ia so os da IA local; --render pasta desenha cada estado das janelas em imagens, sem mostrar nada;
/// --legendas-tempo mede o desenho das legendas; --letras mede a haste das letras de varias fontes, para ajustar TextLook; --offline ciclo completo com imagens; --integration cenarios na tela real;
/// --rede conferencia da rede do tradutor (servidor de mentira; "--rede real" usa o Google);
/// --page modo interno que exibe a janela de teste em outro processo.
/// </summary>
public static class Program
{
    private static int _passed, _failed;
    private static string[]? _only;
    private static int _part, _parts = 1, _seen;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--page")) return TestPageHost.Run();
        if (args.Contains("--jogo")) return FakeGame.Run();
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Contains("--letras")) { LookTests.Calibrate(); return 0; }
        if (Array.IndexOf(args, "--nome") is >= 0 and var at) _only = args[at + 1].Split('|');
        if (Array.IndexOf(args, "--parte") is >= 0 and var part && args[part + 1].Split('/') is [var which, var many]) (_part, _parts) = (int.Parse(which) - 1, int.Parse(many));
        if (args.FirstOrDefault(a => a.StartsWith("--ia-")) is { } ai) return AiModes.Run(ai, args);
        if (args.Contains("--offline")) return Away(Offline.Run(args));
        if (args.Contains("--rede")) return NetworkCheck.Run(args);
        if (args.Contains("--preview")) return ImagePreview.Run(args[^2], args[^1]);
        if (args.Contains("--paginas")) return ImagePreview.Pages(args[Array.IndexOf(args, "--paginas") + 1], args.Contains("preciso"), _part, _parts);
        if (args.Contains("--render")) return Away(RenderPreview.Run(args[Array.IndexOf(args, "--render") + 1], args.ElementAtOrDefault(Array.IndexOf(args, "--render") + 2)));
        if (args.Contains("--legendas-tempo")) return CaptionBench.Run(args.Length > 1 ? int.Parse(args[^1]) : 200);
        if (args.Contains("--memory")) return MemoryProbe.Run(args);
        if (args.Contains("--integration")) return Integration.Run(args);
        if (args.Contains("--janelas")) HiddenWindows.Run(); else { if (!args.Contains("--so-ia")) UnitTests.Run(); AiTests.Run(); }
        Test("testes: nada passou pelas pastas de verdade da pessoa", () => Equal(0, Away(0)));
        Console.WriteLine($"\n{_passed} aprovados, {_failed} reprovados");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>Os testes usam pastas temporarias. Um que abrisse as de verdade podia apagar os nomes e as traducoes de quem usa o computador.</summary>
    private static int Away(int result)
    {
        if (!UserFolders.Used) return result;
        Console.WriteLine("algo pediu a pasta de verdade do programa (UserFolders): passe uma pasta temporaria a quem a usa");
        return 1;
    }

    public static void Test(string name, Action action)
    {
        if (_only != null && !_only.Any(o => name.Contains(o, StringComparison.OrdinalIgnoreCase))) return;
        if (_seen++ % _parts != _part) return;
        try
        {
            action();
            _passed++;
            Console.WriteLine("ok     " + name);
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("FALHOU " + name + ": " + ex.Message);
            // Um erro que nao e das proprias verificacoes nao diz onde foi.
            if (ex.GetType() != typeof(Exception)) Console.WriteLine(string.Join('\n', (ex.StackTrace ?? "").Split('\n').Where(line => line.Contains("TelaTradutor")).Take(4)));
        }
    }

    public static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Equal<T>(T expected, T actual, string what = "valor")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{what}: esperado '{expected}', obtido '{actual}'");
    }
}
