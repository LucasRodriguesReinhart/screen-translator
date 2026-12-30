using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core.Pipeline;

public enum EngineState { Off, Starting, Running, Processing, Paused, Error }

public sealed record RegionReport(long Id, RectI Bounds, string Original, string? Translation, string Status, string? Reason, float Confidence, string? Language);

/// <summary>Retrato do que esta na tela agora, para a camada, o painel e o diagnostico.</summary>
public sealed record Snapshot
{
    public required EngineState State { get; init; }
    public string Message { get; init; } = "";
    public MonitorInfo? Monitor { get; init; }
    public string Target { get; init; } = "";
    public IReadOnlyList<Caption> Captions { get; init; } = Array.Empty<Caption>();
    public IReadOnlyList<RegionReport> Regions { get; init; } = Array.Empty<RegionReport>();
    public int Lines { get; init; }
    public int Blocks { get; init; }
    public int Translated { get; init; }
    public int Displayed { get; init; }
    public int NotShown { get; init; }
    public int Rejected { get; init; }
    public int Pending { get; init; }
    public int Failed { get; init; }
    public string CaptureStatus { get; init; } = "-";
    public ServiceHealth Translator { get; init; } = ServiceHealth.Unknown;
    public string TranslatorName { get; init; } = "";
    public string? TranslatorError { get; init; }
    /// <summary>O idioma que esta sendo baixado para traduzir no computador, se ha um.</summary>
    public PackProgress? Downloading { get; init; }
    public string Device { get; init; } = "";
    /// <summary>Falhas de captura desde que a traducao ligou, para o diagnostico.</summary>
    public int CaptureFailures { get; init; }
    /// <summary>A captura falhou ha pouco: as de antes, ja recuperadas, nao contam.</summary>
    public bool CaptureUnstable { get; init; }
    /// <summary>A placa de video falhou e a leitura esta no processador, mais lenta, ate ela voltar.</summary>
    public bool ReadingOnCpu { get; init; }

    public static Snapshot Idle(EngineState state, string message) => new() { State = state, Message = message };

    public static string StatusName(TextBlock b, bool displayed, bool notShown) => b.State switch
    {
        BlockState.Translated when displayed => "Exibido",
        BlockState.Translated when notShown => "Não exibido",
        BlockState.Translated => "Traduzido",
        BlockState.Translating => "Traduzindo",
        BlockState.Failed => "Falhou",
        BlockState.Rejected => "Rejeitado",
        _ => "Reconhecido",
    };
}
