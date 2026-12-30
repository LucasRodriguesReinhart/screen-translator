namespace TelaTradutor.Core.Ocr;

public enum OcrScript { Universal, Korean, Cyrillic, Arabic }

public sealed record DetectedBox(RotatedBox Box, float Score);

public sealed record RecognizedText(string Text, float Confidence);

/// <summary>Uma linha de texto lida na tela, em coordenadas da imagem analisada.</summary>
public sealed class OcrLine
{
    public required RectI Bounds { get; init; }
    public required RotatedBox Box { get; init; }
    public required string Text { get; init; }
    public required float Confidence { get; init; }
    public required float DetectionScore { get; init; }
    public bool Vertical { get; init; }
    /// <summary>Escrita inclinada, como um grito de quadrinho: a caixa reta em volta dela e bem mais alta que a linha.</summary>
    public bool Leans => !Vertical && Math.Abs(Box.Angle) > 0.05f;
    /// <summary>A altura da linha, sem o que a inclinacao soma.</summary>
    public int Tall => Leans ? Math.Min(Bounds.H, (int)MathF.Round(Box.Height)) : Bounds.H;
    /// <summary>Uma casa de grade de letras (tela de digitar nome).</summary>
    public bool GridCell { get; init; }
    public OcrScript Script { get; init; } = OcrScript.Universal;
    /// <summary>O balao em que a linha esta, e o tamanho da nossa letra que parece igual a dela (0 = nao se mediu). Ver TextGrouper.Look.</summary>
    public Layout.Balloon? Balloon { get; set; }
    public float Letter { get; set; }
}

public sealed record OcrOptions
{
    /// <summary>Fator aplicado antes da deteccao (1 = resolucao nativa).</summary>
    public float DetectScale { get; init; } = 1.0f;
    /// <summary>
    /// Ao vivo: quando coreano, cirilico e arabe nao aparecem, os modelos extras (CPU) sao
    /// consultados so de tempos em tempos. Ver OcrEngine.ExtrasDeferred.
    /// </summary>
    public bool ThrottleExtras { get; init; }
    public int MaxDetectSide { get; init; } = 2560;
    public float DetThreshold { get; init; } = 0.2f;
    public float DetBoxThreshold { get; init; } = 0.45f;
    public float DetUnclipRatio { get; init; } = 1.4f;
    public bool VerticalText { get; init; } = true;
    /// <summary>Quais modelos extras (coreano, cirilico, arabe) tentar quando o principal hesita.</summary>
    public IReadOnlyList<OcrScript> ExtraScripts { get; init; } = Array.Empty<OcrScript>();
    /// <summary>
    /// Deteccao tambem numa copia suavizada. Medido: acha mais linhas em imagens com
    /// ruido e JPEG forte, sem perder nada nas limpas.
    /// </summary>
    public bool DenoiseDetect { get; init; }
    /// <summary>Separa grades de letras soltas em casas individuais.</summary>
    public bool KanaGrids { get; init; } = true;
    /// <summary>Idioma manual: usa apenas esse modelo.</summary>
    public OcrScript? ForcedScript { get; init; }
}

public sealed class OcrTimings
{
    public double DetectMs { get; set; }
    public double RecognizeMs { get; set; }
    public int CacheHits { get; set; }
    public int Recognized { get; set; }
}

/// <summary>Trabalho acumulado de um modelo: preparar a entrada, rodar e ler a saida.</summary>
public record struct ModelWork(double PrepareMs, double RunMs, double DecodeMs, int Runs, int SlowRuns)
{
    /// <summary>
    /// SlowRuns: execucoes na placa de video com um formato que nenhuma sessao guarda
    /// compilado (cada uma recompila o modelo).
    /// </summary>
    public static ModelWork operator +(ModelWork a, ModelWork b) =>
        new(a.PrepareMs + b.PrepareMs, a.RunMs + b.RunMs, a.DecodeMs + b.DecodeMs, a.Runs + b.Runs, a.SlowRuns + b.SlowRuns);

    public static ModelWork operator -(ModelWork a, ModelWork b) =>
        new(a.PrepareMs - b.PrepareMs, a.RunMs - b.RunMs, a.DecodeMs - b.DecodeMs, a.Runs - b.Runs, a.SlowRuns - b.SlowRuns);
}
