using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.Core;

public enum CaptureMode { Monitor, Window, Region }
public enum PerformanceProfile { Automatic, Precision, Performance }
public enum AppTheme { Light, Dark, System }
/// <summary>Cores das legendas que nao copiam o fundo do original.</summary>
public enum CaptionTheme { Light, Dark }
/// <summary>A luz da interface: a unica cor que acende (as seis da marca LN STUDIOS).</summary>
public enum AccentColor { Blue, Coral, Pink, Violet, Sky, Copper }
/// <summary>Quem rele a fala com o contexto da conversa: ninguem, a IA deste computador ou o servidor da propria pessoa.</summary>
public enum ContextAiMode { Off, Local, Custom }

public sealed class AppSettings
{
    /// <summary>Versao das preferencias salvas (para ajustar padroes antigos). Arquivo sem o campo = versao 1.</summary>
    public int Version { get; set; } = 1;
    public const int CurrentVersion = 2;

    // Captura
    public CaptureMode CaptureMode { get; set; } = CaptureMode.Monitor;
    public string MonitorDevice { get; set; } = "";
    public string WindowTitle { get; set; } = "";
    public string WindowProcess { get; set; } = "";
    public int[]? Region { get; set; }
    public int IntervalMs { get; set; } = 300;
    public bool ForceGdiCapture { get; set; }

    // Reconhecimento
    public string SourceLanguage { get; set; } = "auto";
    public PerformanceProfile Profile { get; set; } = PerformanceProfile.Automatic;
    public ComputeDevice Device { get; set; } = ComputeDevice.Auto;
    public bool VerticalText { get; set; } = true;
    public bool ExtraScripts { get; set; } = true;
    // Nas paginas com gabarito (OcrBench --conf) nenhuma linha abaixo de 0,70 saiu
    // certa, em nenhuma escrita: abaixo disso o texto vira lixo traduzido.
    public float MinConfidence { get; set; } = 0.7f;
    public float Sensitivity { get; set; } = 0.45f; // limiar da caixa do detector

    // Traducao
    public string TargetLanguage { get; set; } = "pt-BR";
    public ProviderKind Provider { get; set; } = ProviderKind.GoogleWeb;
    public string AzureRegion { get; set; } = "";
    /// <summary>Chaves protegidas por DPAPI (so este usuario do Windows consegue ler).</summary>
    public Dictionary<string, string> ProtectedKeys { get; set; } = new();
    public bool OnlineConsent { get; set; }
    /// <summary>Espera falas digitadas letra a letra ficarem completas antes de traduzir.</summary>
    public bool WaitForTyping { get; set; } = true;
    /// <summary>Guarda as traducoes entre sessoes (arquivo criptografado para este usuario).</summary>
    public bool RememberTranslations { get; set; }

    // Contexto da conversa (experimental)
    public ContextAiMode ContextAi { get; set; } = ContextAiMode.Off;
    /// <summary>Servidor proprio: sem endereco, nao e usado. So vale o que OwnServer.Accepts aceita.</summary>
    public string ContextAiBaseUrl { get; set; } = "";
    public string ContextAiModelName { get; set; } = "";
    /// <summary>Protegida por DPAPI, como as outras chaves.</summary>
    public string ContextAiKey { get; set; } = "";

    // Exibicao
    public DisplayMode Display { get; set; } = DisplayMode.Auto;
    public float FontScale { get; set; } = 1f;
    public float FixedFontSize { get; set; }
    public float BackgroundOpacity { get; set; } = 1f; // abaixo disso o original transparece
    public bool MatchColors { get; set; } = true;
    public bool ShowOriginal { get; set; }
    /// <summary>Leitura (romaji) de letras soltas e palavras curtas em japones.</summary>
    public bool ShowReading { get; set; } = true;
    /// <summary>Menor fonte permitida (pontos logicos): menor = mais legendas cabem.</summary>
    public float MinFontSize { get; set; } = 10f;

    /// <summary>Legendas novas se abrem da esquerda para a direita.</summary>
    public bool AnimateCaptions { get; set; } = true;
    public CaptionTheme CaptionTheme { get; set; } = CaptionTheme.Light;

    // Aparencia
    public AppTheme Theme { get; set; } = AppTheme.Light;
    public AccentColor Accent { get; set; } = AccentColor.Blue;
    public bool ReduceMotion { get; set; }
    /// <summary>Mostra a abertura da marca ao iniciar; a primeira vez (IntroSeen falso) e a mais longa.</summary>
    public bool ShowIntro { get; set; } = true;
    public bool IntroSeen { get; set; }
    /// <summary>Canto da barra compacta (pontos logicos da area de trabalho).</summary>
    public double[]? CompactPosition { get; set; }

    // Privacidade
    public List<string> ExcludedProcesses { get; set; } = new() { "KeePass", "KeePassXC", "1Password", "Bitwarden" };
    public List<string> SensitiveTitles { get; set; } = new() { "senha", "password", "banco", "bank", "cofre" };
    public bool PauseOnSensitive { get; set; } = true;

    /// <summary>Liga ou desliga o contexto da conversa. Ligado, um servidor proprio com endereco vale no lugar da IA local.</summary>
    public void UseContextAi(bool on) => ContextAi = !on ? ContextAiMode.Off : ContextAiBaseUrl.Length > 0 ? ContextAiMode.Custom : ContextAiMode.Local;

    public string? GetKey(ProviderKind provider) => Unprotect(ProtectedKeys.GetValueOrDefault(provider.ToString()));

    public void SetKey(ProviderKind provider, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) ProtectedKeys.Remove(provider.ToString());
        else ProtectedKeys[provider.ToString()] = Protect(key);
    }

    public string? GetContextAiKey() => Unprotect(ContextAiKey);
    public void SetContextAiKey(string? key) => ContextAiKey = string.IsNullOrWhiteSpace(key) ? "" : Protect(key);

    private static string Protect(string key) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));

    private static string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }

    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, SettingsService.Json), SettingsService.Json)!;
}

/// <summary>Grava as preferencias automaticamente em %APPDATA%\TelaTradutor.</summary>
public sealed class SettingsService
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly object _gate = new();

    public AppSettings Current { get; private set; }
    public string? LoadError { get; private set; }
    /// <summary>A pasta das preferencias: os perfis dos jogos ficam ao lado delas.</summary>
    public string Folder => Path.GetDirectoryName(_path)!;

    public SettingsService(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TelaTradutor", "settings.json");
        Current = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
                return Sanitize(JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json) ?? new AppSettings());
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            LoadError = "Preferências ilegíveis; usando o padrão. " + ex.Message;
        }
        return new AppSettings();
    }

    private static AppSettings Sanitize(AppSettings s)
    {
        // As faixas sao as dos controles de Ajustes: um valor que eles nao alcancam deixaria a pagina
        // sempre com mudanca por salvar.
        s.IntervalMs = Math.Clamp(s.IntervalMs, 100, 2000);
        s.FontScale = Math.Clamp(s.FontScale, 0.7f, 1.8f);
        s.FixedFontSize = Math.Clamp(s.FixedFontSize, 0f, 32f);
        s.BackgroundOpacity = Math.Clamp(s.BackgroundOpacity, 0.5f, 1f);
        // Versao 1 tinha 0,55 como padrao: quem nunca mexeu passa ao novo padrao.
        if (s.Version < 2 && Math.Abs(s.MinConfidence - 0.55f) < 0.001f) s.MinConfidence = 0.7f;
        s.MinConfidence = Math.Clamp(s.MinConfidence, 0.3f, 0.9f);
        s.Sensitivity = Math.Clamp(s.Sensitivity, 0.25f, 0.7f);
        s.MinFontSize = Math.Clamp(s.MinFontSize, 7f, 16f);
        s.ProtectedKeys ??= new();
        if (!Enum.IsDefined(s.ContextAi)) s.ContextAi = ContextAiMode.Off;
        (s.ContextAiBaseUrl, s.ContextAiModelName, s.ContextAiKey) = (s.ContextAiBaseUrl ?? "", s.ContextAiModelName ?? "", s.ContextAiKey ?? "");
        if (!OwnServer.Accepts(s.ContextAiBaseUrl)) s.ContextAiBaseUrl = "";
        s.UseContextAi(s.ContextAi != ContextAiMode.Off);
        // Versoes anteriores aceitavam servicos pagos.
        if (s.Provider is ProviderKind.Azure or ProviderKind.GoogleCloud) s.Provider = ProviderKind.GoogleWeb;
        s.ExcludedProcesses ??= new();
        s.SensitiveTitles ??= new();
        if (s.Region is { Length: not 4 }) s.Region = null;
        if (s.CompactPosition is { Length: not 2 }) s.CompactPosition = null;
        // Um numero fora da lista nao tem cor: volta a luz padrao.
        if (!Enum.IsDefined(s.Accent)) s.Accent = AccentColor.Blue;
        return s;
    }

    public void Save()
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                Current.Version = AppSettings.CurrentVersion;
                var temp = _path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(Current, Json));
                File.Move(temp, _path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LoadError = "Não foi possível salvar as preferências: " + ex.Message;
            }
        }
    }
}
