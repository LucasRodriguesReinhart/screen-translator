using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// <summary>Quem refaz as falas com contexto: ninguem, a IA deste computador ou um servidor da propria pessoa.</summary>
public enum ContextAiMode { Off, Local, Custom }
/// <summary>A luz da interface: a unica cor que acende (as seis da marca LN STUDIOS).</summary>
public enum AccentColor { Blue, Coral, Pink, Violet, Sky, Copper }

public sealed class AppSettings
{
    /// <summary>Versao das preferencias salvas (para ajustar padroes antigos). Arquivo sem o campo = versao 1.</summary>
    public int Version { get; set; } = 1;
    public const int CurrentVersion = 3;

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
    public ProviderKind Provider { get; set; } = ProviderKind.Local;
    /// <summary>Com o tradutor deste computador: depois da legenda, o texto vai ao Google e ela e trocada pela resposta dele.</summary>
    public bool OnlineRefine { get; set; }
    public string AzureRegion { get; set; } = "";
    /// <summary>Chaves protegidas por DPAPI (so este usuario do Windows consegue ler).</summary>
    public Dictionary<string, string> ProtectedKeys { get; set; } = new();
    public bool OnlineConsent { get; set; }
    /// <summary>A versao dos termos que a pessoa aceitou (Legal.Version); 0 = nenhuma ainda.</summary>
    public int AgreedTerms { get; set; }
    /// <summary>A permissao para guardar o caderno de treino. So a pessoa liga.</summary>
    public bool Training { get; set; }
    /// <summary>Espera falas digitadas letra a letra ficarem completas antes de traduzir.</summary>
    public bool WaitForTyping { get; set; } = true;
    /// <summary>Guarda as traducoes entre sessoes (arquivo criptografado para este usuario).</summary>
    public bool RememberTranslations { get; set; }

    // IA com contexto
    public ContextAiMode ContextAi { get; set; } = ContextAiMode.Off;
    /// <summary>Id do modelo local no catalogo (LocalAiCatalog).</summary>
    public string ContextAiModel { get; set; } = LocalAiCatalog.Official.Default.Id;
    /// <summary>Servidor proprio. AiAddress.Problem diz se o endereco serve.</summary>
    public string ContextAiBaseUrl { get; set; } = "";
    public string ContextAiModelName { get; set; } = "";
    /// <summary>Legenda rapida: a IA e perguntada por toda fala, com ou sem contexto, e quem responder primeiro mostra. null = a
    /// pessoa nao mexeu: ligada com a IA deste computador, desligada com um servidor proprio, que passaria a receber mais falas.</summary>
    public bool? FastCaption { get; set; }
    /// <summary>A legenda rapida vale agora. So com a IA ligada. A escolha igual a que ja viria e como nao mexer: religada com a
    /// IA deste computador, ela nao vai junto quando a pessoa indica um servidor proprio.</summary>
    [JsonIgnore]
    public bool UsesFastCaption
    {
        get => ContextAi != ContextAiMode.Off && (FastCaption ?? ContextAi == ContextAiMode.Local);
        set => FastCaption = value == (ContextAi == ContextAiMode.Local) ? null : value;
    }
    /// <summary>Chave do servidor proprio, guardada em ProtectedKeys como as dos tradutores.</summary>
    [JsonIgnore]
    public string? ContextAiKey { get => Unprotect(nameof(ContextAi)); set => Protect(nameof(ContextAi), value); }

    // Exibicao
    public DisplayMode Display { get; set; } = DisplayMode.Replace;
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

    // Leitor
    /// <summary>Tamanho da letra do Leitor (pontos logicos).</summary>
    public double ReaderSize { get; set; } = 18;
    public const double SmallestReading = 14, LargestReading = 36;
    /// <summary>Letra de livro, com serifa, no lugar da letra do programa.</summary>
    public bool ReaderSerif { get; set; }
    /// <summary>Espaco entre as linhas: 0 justo, 1 normal, 2 largo.</summary>
    public int ReaderSpacing { get; set; } = 1;
    /// <summary>O original embaixo de cada paragrafo.</summary>
    public bool ReaderBoth { get; set; }

    // Privacidade
    public List<string> ExcludedProcesses { get; set; } = new() { "KeePass", "KeePassXC", "1Password", "Bitwarden" };
    public List<string> SensitiveTitles { get; set; } = new() { "senha", "password", "banco", "bank", "cofre" };
    public bool PauseOnSensitive { get; set; } = true;
    /// <summary>
    /// Guardar no computador o registro de erros e a janela escolhida. So se a pessoa pedir; desligado, o que ja estava
    /// gravado fica como esta, e nada novo entra.
    /// </summary>
    public bool KeepLog { get; set; }

    /// <summary>Liga ou desliga a IA com contexto. Ligada, um servidor proprio com endereco vale no lugar da IA local.</summary>
    public void UseContextAi(bool on) => ContextAi = !on ? ContextAiMode.Off : ContextAiBaseUrl.Length > 0 ? ContextAiMode.Custom : ContextAiMode.Local;

    /// <summary>Com estas escolhas algum texto lido sai pela internet para ser traduzido.</summary>
    [JsonIgnore]
    public bool SendsTexts => Provider != ProviderKind.Local || OnlineRefine;
    /// <summary>Falta a permissao para o que as escolhas pedem: o programa pergunta antes de ligar.</summary>
    [JsonIgnore]
    public bool NeedsConsent => SendsTexts && !OnlineConsent;

    public string? GetKey(ProviderKind provider) => Unprotect(provider.ToString());

    public void SetKey(ProviderKind provider, string? key) => Protect(provider.ToString(), key);

    private string? Unprotect(string name)
    {
        if (!ProtectedKeys.TryGetValue(name, out var value) || value.Length == 0) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }

    private void Protect(string name, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) ProtectedKeys.Remove(name);
        else ProtectedKeys[name] = Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));
    }

    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, SettingsService.Json), SettingsService.Json)!;
}

/// <summary>Grava as preferencias automaticamente em %APPDATA%\TelaTradutor.</summary>
public sealed class SettingsService
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new ForgivingEnums() },
    };

    private readonly string _path;
    private readonly object _gate = new();
    /// <summary>O arquivo existe e nao foi lido, por estar preso: o que o programa usava no lugar dele. Null = lido, ou nao existe.</summary>
    private JsonObject? _instead;
    /// <summary>A janela que esta no arquivo. Sem KeepLog, a escolhida agora vale so ate fechar, e esta continua la.</summary>
    private (string Title, string Process) _window = ("", "");
    /// <summary>O arquivo esta estragado: antes de gravar, ele e guardado de lado.</summary>
    private bool _damaged;

    public AppSettings Current { get; private set; }
    /// <summary>O que deu errado com o arquivo, ao abrir ou na ultima gravacao; null = esta tudo no disco.</summary>
    public string? LoadError { get; private set; }
    /// <summary>A pasta das preferencias: os perfis dos jogos ficam ao lado delas.</summary>
    public string Folder => Path.GetDirectoryName(_path)!;
    /// <summary>Onde fica o que nao viaja com a conta do Windows: as traducoes guardadas e os arquivos da IA. Com as preferencias em outra pasta (testes), e ela.</summary>
    public string LocalFolder { get; }
    /// <summary>As preferencias foram gravadas (na thread de quem gravou): a IA liga e desliga por aqui, sem religar a traducao.</summary>
    public event Action? Saved;

    public SettingsService(string? path = null)
    {
        _path = path ?? Path.Combine(UserFolders.Roaming, "settings.json");
        LocalFolder = path == null ? UserFolders.Local : Folder;
        Current = Load();
        _window = (Current.WindowTitle, Current.WindowProcess);
    }

    private AppSettings Load()
    {
        var plain = new AppSettings();
        try { return Read() is { } json ? Sanitize(json.Deserialize<AppSettings>(Json)!) : plain; }
        catch (JsonException)
        {
            _damaged = true;
            LoadError = "O arquivo de preferências está danificado e vale o padrão. Ao gravar, ele fica guardado com o final “.antigo”.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _instead = ToJson(plain);
            LoadError = "As preferências não abriram: outro programa está usando o arquivo. Por enquanto vale o padrão, e nada foi apagado.";
        }
        return plain;
    }

    private static JsonObject ToJson(AppSettings settings) => JsonSerializer.SerializeToNode(settings, Json)!.AsObject();

    /// <summary>O que esta gravado, ou null se nao ha arquivo.</summary>
    private JsonObject? Read()
    {
        if (UserFile.Read(_path) is not { } bytes) return null;
        using var text = new StreamReader(new MemoryStream(bytes));
        try
        {
            var json = JsonNode.Parse(text.ReadToEnd()) as JsonObject ?? throw new JsonException("vazio");
            json.Deserialize<AppSettings>(Json);
            // So ao contar os campos ele percebe um repetido.
            return json.Count > 0 ? json : null;
        }
        catch (ArgumentException ex) { throw new JsonException(ex.Message, ex); }
    }

    /// <summary>
    /// O arquivo que estava preso ao abrir, com as mudancas feitas desde entao por cima. Ele continua preso: solta o
    /// erro, e nada e gravado.
    /// </summary>
    private AppSettings Recover(JsonObject instead)
    {
        JsonObject? saved;
        try { saved = Read(); }
        catch (JsonException) { (_damaged, saved) = (true, null); }
        if (saved == null) return Current;
        var stored = saved.Deserialize<AppSettings>(Json)!;
        _window = (stored.WindowTitle ?? "", stored.WindowProcess ?? "");
        foreach (var (name, value) in ToJson(Current))
            if (!JsonNode.DeepEquals(value, instead[name])) saved[name] = value?.DeepClone();
        return Sanitize(saved.Deserialize<AppSettings>(Json)!);
    }

    private static AppSettings Sanitize(AppSettings s)
    {
        // As faixas sao as dos controles de Ajustes: um valor que eles nao alcancam deixaria a pagina
        // sempre com mudanca por salvar.
        s.IntervalMs = Math.Clamp(s.IntervalMs, 100, 2000);
        s.FontScale = Math.Clamp(s.FontScale, 0.7f, 1.8f);
        s.FixedFontSize = Math.Clamp(s.FixedFontSize, 0f, 32f);
        s.BackgroundOpacity = Math.Clamp(s.BackgroundOpacity, 0.8f, 1f);
        // Versao 1 tinha 0,55 como padrao: quem nunca mexeu passa ao novo padrao.
        if (s.Version < 2 && Math.Abs(s.MinConfidence - 0.55f) < 0.001f) s.MinConfidence = 0.7f;
        s.MinConfidence = Math.Clamp(s.MinConfidence, 0.3f, 0.9f);
        s.Sensitivity = Math.Clamp(s.Sensitivity, 0.25f, 0.7f);
        s.MinFontSize = Math.Clamp(s.MinFontSize, 7f, 16f);
        s.ReaderSize = Math.Clamp(s.ReaderSize, AppSettings.SmallestReading, AppSettings.LargestReading);
        s.ReaderSpacing = Math.Clamp(s.ReaderSpacing, 0, 2);
        s.ProtectedKeys ??= new();
        // Versoes anteriores aceitavam servicos pagos.
        if (s.Provider is ProviderKind.Azure or ProviderKind.GoogleCloud || !Enum.IsDefined(s.Provider)) s.Provider = ProviderKind.Local;
        // Ate a versao 2 o padrao era o Google, com a legenda onde coubesse: quem nunca mexeu passa a traduzir no proprio
        // computador, com a traducao no lugar do original.
        if (s.Version < 3)
        {
            if (s.Provider == ProviderKind.GoogleWeb) s.Provider = ProviderKind.Local;
            if (s.Display == DisplayMode.Auto) s.Display = DisplayMode.Replace;
        }
        if (!Enum.IsDefined(s.Display)) s.Display = DisplayMode.Replace;
        s.ExcludedProcesses ??= new();
        s.SensitiveTitles ??= new();
        if (s.Region is { Length: not 4 }) s.Region = null;
        if (s.CompactPosition is { Length: not 2 }) s.CompactPosition = null;
        // Um numero fora da lista nao tem cor: volta a luz padrao.
        if (!Enum.IsDefined(s.Accent)) s.Accent = AccentColor.Blue;
        if (!Enum.IsDefined(s.ContextAi)) s.ContextAi = ContextAiMode.Off;
        if (LocalAiCatalog.Official.Models.All(m => m.Id != s.ContextAiModel)) s.ContextAiModel = LocalAiCatalog.Official.Default.Id;
        s.ContextAiBaseUrl ??= "";
        s.ContextAiModelName ??= "";
        return s;
    }

    /// <summary>False = nada foi para o disco, e LoadError diz por que; as mudancas valem so nesta sessao.</summary>
    public bool Save()
    {
        bool written;
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (_instead is { } instead) Current = Recover(instead);
                _instead = null;
                if (_damaged && File.Exists(_path)) File.Move(_path, _path + ".antigo", overwrite: true);
                _damaged = false;
                Current.Version = AppSettings.CurrentVersion;
                var window = Current.KeepLog ? (Current.WindowTitle, Current.WindowProcess) : _window;
                var json = ToJson(Current);
                (json[nameof(AppSettings.WindowTitle)], json[nameof(AppSettings.WindowProcess)]) = window;
                var temp = _path + ".tmp";
                File.WriteAllText(temp, json.ToJsonString(Json));
                File.Move(temp, _path, overwrite: true);
                _window = window;
                LoadError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Preso desde que o programa abriu: a proxima gravacao tenta de novo, sem perder nada.
                LoadError = "As preferências não foram gravadas: o arquivo está em uso por outro programa ou o disco está cheio.";
            }
            written = LoadError == null;
        }
        Saved?.Invoke();
        return written;
    }
}

/// <summary>
/// Opcoes gravadas pelo nome. Um nome que esta versao nao conhece (arquivo de outra versao) vale a primeira opcao da
/// lista, que e a padrao em todas: recusar so ele jogaria fora as preferencias inteiras.
/// </summary>
internal sealed class ForgivingEnums : JsonConverterFactory
{
    public override bool CanConvert(Type type) => type.IsEnum;

    public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Of<>).MakeGenericType(type))!;

    private sealed class Of<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
            return reader.TokenType == JsonTokenType.String && Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var value) && Enum.IsDefined(value) ? value : default;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
