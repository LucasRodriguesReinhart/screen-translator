using System.Text.Json;
using System.Text.Json.Serialization;

namespace TelaTradutor.Core.Context;

/// <summary>
/// O que a pessoa escreveu ou aceitou para um jogo. E so isto que vai para o arquivo: texto lido da
/// tela, nome aprendido sozinho e titulo de janela nunca entram aqui.
/// </summary>
public sealed class GameProfile
{
    public int Version { get; set; } = 1;
    /// <summary>Nome do processo, como o Windows mostra.</summary>
    public string Game { get; set; } = "";
    public List<Term> Terms { get; set; } = new();
    public List<Correction> Corrections { get; set; } = new();
    /// <summary>Sugestoes que a pessoa dispensou: nao voltam.</summary>
    public List<string> Dismissed { get; set; } = new();
    /// <summary>Genero de quem fala quando a fala nao tem rotulo.</summary>
    public Gender DefaultSpeaker { get; set; }
    /// <summary>"Sobre o jogo": o que a pessoa quer que a IA saiba (genero, epoca, tom).</summary>
    public string? Note { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Terms.Count == 0 && Corrections.Count == 0 && Dismissed.Count == 0 && DefaultSpeaker == Gender.None && Note == null;
}

/// <summary>Perfis em %APPDATA%\TelaTradutor\perfis, um arquivo por jogo. So existe arquivo de jogo em que a pessoa guardou algo.</summary>
public sealed class ProfileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        // A pessoa pode abrir o arquivo: letras japonesas legiveis, sem \uXXXX.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    private readonly string _folder;
    /// <summary>Arquivos que existem mas nao abriram: guardados de lado antes de qualquer gravacao por cima.</summary>
    private readonly HashSet<string> _unreadable = new();

    public ProfileStore(string? folder = null) => _folder = folder ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TelaTradutor", "perfis");

    /// <summary>Nome de arquivo seguro para o processo: minusculas, sem ".exe" e sem caractere proibido.</summary>
    public static string KeyFor(string process)
    {
        process = process.Trim();
        if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) process = process[..^4];
        var key = string.Concat(process.ToLowerInvariant().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        if (key.Length > 80) key = key[..80];
        // CON, NUL e parecidos sao nomes reservados do Windows, mesmo com extensao.
        return key is "con" or "prn" or "aux" or "nul" || key.Length == 4 && (key.StartsWith("com") || key.StartsWith("lpt")) && char.IsDigit(key[3]) ? key + "_" : key;
    }

    private string PathFor(string key) => Path.Combine(_folder, key + ".json");

    public bool Exists(string key) => File.Exists(PathFor(key));

    public GameProfile Load(string key, string game)
    {
        try
        {
            if (File.Exists(PathFor(key)) && JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(PathFor(key)), Json) is { } profile)
            {
                profile.Terms = (profile.Terms ?? new()).Where(t => t is { Source.Length: > 0, Target.Length: > 0 }).ToList();
                profile.Corrections = (profile.Corrections ?? new()).Where(c => c is { Original.Length: > 0, Translation.Length: > 0, Target: not null }).ToList();
                profile.Dismissed ??= new();
                if (string.IsNullOrEmpty(profile.Game)) profile.Game = game;
                return profile;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _unreadable.Add(key);
        }
        return new GameProfile { Game = game };
    }

    /// <summary>Grava o perfil; vazio, apaga o arquivo. Devolve o problema, ou null.</summary>
    public string? Save(string key, GameProfile profile)
    {
        try
        {
            var path = PathFor(key);
            // Nunca grava por cima de uma lista que nao conseguiu ler: ela pode ser horas de trabalho da pessoa.
            if (_unreadable.Contains(key) && File.Exists(path)) File.Move(path, path + ".antigo", overwrite: true);
            _unreadable.Remove(key);
            if (profile.IsEmpty)
            {
                if (File.Exists(path)) File.Delete(path);
                return null;
            }
            Directory.CreateDirectory(_folder);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(profile, Json));
            File.Move(path + ".tmp", path, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A mensagem do .NET vem em ingles e com o caminho inteiro: aqui so o motivo.
            var why = (ex.HResult & 0xFFFF) switch
            {
                39 or 112 => "o disco está cheio",
                32 or 33 => "outro programa está usando o arquivo",
                _ => "o Windows não deixou gravar",
            };
            return $"Não foi possível guardar o perfil do jogo: {why}. As mudanças valem só até fechar o programa.";
        }
    }

    /// <summary>Jogos com perfil guardado, por nome.</summary>
    public IReadOnlyList<GameInfo> List()
    {
        try
        {
            if (!Directory.Exists(_folder)) return Array.Empty<GameInfo>();
            return Directory.EnumerateFiles(_folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f))
                .Select(key => new GameInfo(key, Load(key, key).Game)).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<GameInfo>(); }
    }
}
