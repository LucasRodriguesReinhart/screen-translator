using System.Text.Json;
using System.Text.Json.Serialization;

namespace TelaTradutor.Core.Context;

/// <summary>
/// O que a pessoa escreveu ou aceitou para um jogo. E so isto que vai para o arquivo, legivel por quem
/// o abrir: nome aprendido sozinho e titulo de janela nunca entram aqui. Texto lido da tela, so o da
/// fala que a pessoa corrigiu (Corrections), porque a correcao vale para ele.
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
    private readonly object _gate = new();
    /// <summary>Arquivos danificados: guardados de lado antes de qualquer gravacao por cima.</summary>
    private readonly HashSet<string> _damaged = new();

    public ProfileStore(string? folder = null) => _folder = folder ?? Path.Combine(UserFolders.Roaming, "perfis");

    /// <summary>Nome de arquivo seguro para o processo: minusculas, sem ".exe" e sem caractere proibido.</summary>
    public static string KeyFor(string process)
    {
        process = process.Trim();
        if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) process = process[..^4];
        var key = string.Concat(process.ToLowerInvariant().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        if (key.Length > 80) key = key[..80];
        // CON, NUL e parecidos sao nomes reservados do Windows, mesmo com extensao ("con.jogo").
        int dot = key.IndexOf('.');
        var device = dot < 0 ? key : key[..dot];
        bool reserved = device is "con" or "prn" or "aux" or "nul" || device.Length == 4 && (device.StartsWith("com") || device.StartsWith("lpt")) && char.IsDigit(device[3]);
        return reserved ? device + "_" + key[device.Length..] : key;
    }

    private string PathFor(string key) => Path.Combine(_folder, key + ".json");

    public bool Exists(string key) => File.Exists(PathFor(key));

    /// <summary>
    /// problem = a frase a mostrar quando o arquivo existe e nao serviu. busy = outro programa o segurava
    /// (antivirus, copia de seguranca): o que ha nele continua valendo, e gravar agora o apagaria.
    /// </summary>
    public GameProfile Load(string key, string game, out string? problem, out bool busy)
    {
        (problem, busy) = (null, false);
        var path = PathFor(key);
        lock (_gate)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (!File.Exists(path)) return new GameProfile { Game = game };
                    var profile = JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(path), Json) ?? throw new JsonException("vazio");
                    var terms = (profile.Terms ?? new()).Where(t => t is { Source.Length: > 0, Target.Length: > 0 }).ToList();
                    var corrections = (profile.Corrections ?? new()).Where(c => c is { Original.Length: > 0, Translation.Length: > 0, Target: not null }).ToList();
                    var dismissed = (profile.Dismissed ?? new()).Where(d => !string.IsNullOrEmpty(d)).ToList();
                    // Sobrou algo que esta versao nao entende: usa o resto, e o original fica guardado de lado.
                    if (terms.Count != profile.Terms?.Count || corrections.Count != profile.Corrections?.Count || dismissed.Count != profile.Dismissed?.Count) _damaged.Add(key);
                    (profile.Terms, profile.Corrections, profile.Dismissed) = (terms, corrections, dismissed);
                    if (string.IsNullOrEmpty(profile.Game)) profile.Game = game;
                    return profile;
                }
                catch (JsonException)
                {
                    _damaged.Add(key);
                    problem = "O arquivo com os nomes deste jogo está danificado. Ele será guardado com o final “.antigo” quando você salvar algo aqui.";
                    return new GameProfile { Game = game };
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt < 4) { Thread.Sleep(40); continue; }
                    busy = true;
                    problem = $"Não foi possível abrir os nomes deste jogo agora: {Why(ex, "abrir")}. Nada foi alterado; tente de novo em instantes.";
                    return new GameProfile { Game = game };
                }
            }
        }
    }

    /// <summary>A mensagem do .NET vem em ingles e com o caminho inteiro: aqui so o motivo.</summary>
    private static string Why(Exception ex, string what) => (ex.HResult & 0xFFFF) switch
    {
        39 or 112 => "o disco está cheio",
        32 or 33 => "outro programa está usando o arquivo",
        _ => "o Windows não deixou " + what,
    };

    /// <summary>Grava o perfil; vazio, apaga o arquivo. Devolve o problema, ou null.</summary>
    public string? Save(string key, GameProfile profile)
    {
        lock (_gate)
        {
            try
            {
                var path = PathFor(key);
                // Nunca grava por cima de uma lista que nao conseguiu ler: ela pode ser horas de trabalho da pessoa.
                if (_damaged.Contains(key) && File.Exists(path))
                {
                    var aside = path + ".antigo";
                    for (int n = 2; File.Exists(aside); n++) aside = $"{path}.{n}.antigo";
                    File.Move(path, aside);
                }
                _damaged.Remove(key);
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
                return $"Não foi possível guardar o perfil do jogo: {Why(ex, "gravar")}. As mudanças valem só até fechar o programa.";
            }
        }
    }

    /// <summary>Jogos com perfil guardado, por nome.</summary>
    public IReadOnlyList<GameInfo> List()
    {
        try
        {
            if (!Directory.Exists(_folder)) return Array.Empty<GameInfo>();
            return Directory.EnumerateFiles(_folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f))
                .Select(key => new GameInfo(key, NameOf(key))).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<GameInfo>(); }
    }

    private string NameOf(string key)
    {
        try { return JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(PathFor(key)), Json) is { Game.Length: > 0 } profile ? profile.Game : key; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return key; }
    }
}
