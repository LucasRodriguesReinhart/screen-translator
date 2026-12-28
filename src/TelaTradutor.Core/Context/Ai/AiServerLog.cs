using System.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>Registro do que o servidor escreve, enquanto "on" deixar: um arquivo pequeno e o anterior (".1"). Falha ao gravar nunca atrapalha a IA.</summary>
public sealed class AiServerLog(string? path, Func<bool>? on = null, long limit = 256 * 1024)
{
    private readonly object _gate = new();

    public void Write(string line)
    {
        if (path == null || on?.Invoke() == false) return;
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                if (File.Exists(path) && new FileInfo(path).Length > limit) File.Move(path, path + ".1", overwrite: true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {DiagnosticsService.WithoutUserFolder(line)}{Environment.NewLine}", Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Linha que pode ir para o arquivo depois que as falas do jogo comecam a passar pelo servidor: so as da camada
    /// da placa (ggml, Vulkan), que nunca ve texto. O resto e descartado para que nenhuma fala chegue ao disco.
    /// </summary>
    public static bool IsAboutTheDevice(string line) =>
        line.Contains("ggml", StringComparison.OrdinalIgnoreCase) || line.Contains("vk::", StringComparison.Ordinal);
}
