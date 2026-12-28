namespace TelaTradutor.Core;

/// <summary>Arquivos da pessoa que outro programa (antivirus, copia de seguranca) pode segurar por um instante.</summary>
internal static class UserFile
{
    private const int Attempts = 6, WaitMs = 50;

    /// <summary>O conteudo, ou null se o arquivo nao existe. Preso o tempo todo, solta o erro da ultima tentativa.</summary>
    public static byte[]? Read(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
            catch (Exception ex) when (attempt < Attempts && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(WaitMs); }
        }
    }

    /// <summary>False = continua no disco.</summary>
    public static bool Delete(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == Attempts) return false;
                Thread.Sleep(WaitMs);
            }
        }
    }
}
