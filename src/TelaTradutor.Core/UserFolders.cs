namespace TelaTradutor.Core;

/// <summary>
/// As pastas do programa na conta do Windows. So passa por aqui quem nao recebeu outra pasta: os testes conferem no
/// fim que ninguem passou, e assim nunca leem, gravam ou apagam os arquivos de verdade de quem usa o computador.
/// </summary>
public static class UserFolders
{
    /// <summary>Preferencias e perfis dos jogos: viajam com a conta.</summary>
    public static string Roaming => Of(Environment.SpecialFolder.ApplicationData);

    /// <summary>O que fica so neste computador: traducoes guardadas, registro, a IA.</summary>
    public static string Local => Of(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>Alguem pediu uma delas nesta execucao.</summary>
    public static bool Used { get; private set; }

    private static string Of(Environment.SpecialFolder folder)
    {
        Used = true;
        return Path.Combine(Environment.GetFolderPath(folder), "TelaTradutor");
    }
}
