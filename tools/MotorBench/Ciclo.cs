using System.Diagnostics;
using System.Runtime.CompilerServices;
using TelaTradutor.Core;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;

namespace MotorBench;

/// <summary>O que um passo do ciclo custou no motor de leitura (ms de parede).</summary>
public sealed class Tique
{
    public bool Mudou;
    public double Detectar, Reconhecer, Grade;
    public double Ocr => Detectar + Reconhecer + Grade;
}

/// <summary>
/// Replica do miolo de LiveTranslator.Step / ReadChanges / PlanRegions com o OcrEngine e o
/// ChangeDetector de verdade, sem captura, tradutor, espera de digitacao nem layout: um
/// quadro entra, o passo roda ate o fim e devolve o tempo de cada parte. So usa o que as
/// duas compilacoes do Core comparadas tem em comum; o que e novo passa por
/// <see cref="Novo"/>.
/// </summary>
public sealed class CicloReplica
{
    private readonly OcrEngine _engine;
    private readonly OcrOptions _options;
    private readonly RectI _area;
    private readonly ChangeDetector _changes = new();
    private List<OcrLine> _lines = new();
    private PixelBuffer? _linesFrame;
    private int _calmReads;

    public IReadOnlyList<OcrLine> Linhas => _lines;

    public CicloReplica(OcrEngine engine, OcrOptions options, RectI area)
    {
        _engine = engine;
        _options = options;
        _area = area;
        engine.ClearCache();
    }

    public Tique Passo(PixelBuffer frame)
    {
        var t = new Tique();
        var change = _changes.Compare(frame, _area, null);
        t.Mudou = change.Any;
        if (!change.Any)
        {
            // Tela parada: o motor arruma tudo o que tiver para arrumar.
            Novo.Arrumar(_engine, esperar: true);
            return t;
        }

        var rois = PlanRegions(change);
        long inicio = Stopwatch.GetTimestamp();
        var boxes = new List<DetectedBox>();
        foreach (var roi in rois)
            foreach (var box in _engine.Detect(frame, roi, _options))
                if (!boxes.Any(other => other.Box.Bounds.IoU(box.Box.Bounds) > 0.5)) boxes.Add(box);
        t.Detectar = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;

        var linesFrame = _linesFrame;
        bool sameSize = linesFrame != null && linesFrame.Width == frame.Width && linesFrame.Height == frame.Height;
        var kept = _lines.Where(l => !rois.Any(r => r.Intersects(Core(l.Bounds))) ||
            (l.GridCell && sameSize && linesFrame!.HashRegion(l.Bounds) == frame.HashRegion(l.Bounds))).ToList();
        var pendingBoxes = boxes.Where(b => !kept.Any(l => l.Bounds.IoU(b.Box.Bounds) > 0.4 ||
            l.Bounds.Intersect(b.Box.Bounds).Area > b.Box.Bounds.Area * 0.5)).ToList();

        var antes = string.Join("\n", _lines.Select(l => l.Text).Order());
        inicio = Stopwatch.GetTimestamp();
        var read = _engine.Recognize(frame, pendingBoxes, _options, new OcrTimings());
        t.Reconhecer = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
        inicio = Stopwatch.GetTimestamp();
        _lines = _engine.SplitGrids(frame, kept.Concat(read).ToList(), _options);
        _linesFrame = frame;
        t.Grade = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;

        // So o fundo se mexe e os textos continuam os mesmos: o ciclo ao vivo tambem trata como calma.
        _calmReads = antes == string.Join("\n", _lines.Select(l => l.Text).Order()) ? _calmReads + 1 : 0;
        if (_calmReads >= 4) Novo.Arrumar(_engine, esperar: false);
        return t;
    }

    private static RectI Core(RectI r) => r.Inflate(0, -r.H / 4);

    /// <summary>Copia de LiveTranslator.PlanRegions.</summary>
    private List<RectI> PlanRegions(FrameChange change)
    {
        if (change.ChangedFraction > 0.45 || _lines.Count == 0) return new List<RectI> { _area };

        var bands = new List<RectI>(change.Bands);
        for (int i = 0; i < bands.Count; i++)
        {
            var band = bands[i];
            bool grew;
            do
            {
                grew = false;
                foreach (var line in _lines)
                {
                    if (!Core(line.Bounds).Intersects(band) || (line.Bounds.Y >= band.Y && line.Bounds.Bottom <= band.Bottom)) continue;
                    band = RectI.FromEdges(band.X, Math.Min(band.Y, line.Bounds.Y - 8), band.Right, Math.Max(band.Bottom, line.Bounds.Bottom + 8));
                    grew = true;
                }
            } while (grew);

            int height = (band.H + 255) / 256 * 256;
            if (height >= _area.H * 3 / 4) return new List<RectI> { _area };
            int y = Math.Clamp(band.Y - (height - band.H) / 2, _area.Y, _area.Bottom - height);
            bands[i] = new RectI(_area.X, y, _area.W, height);
        }

        var merged = new List<RectI>();
        foreach (var band in bands.OrderBy(b => b.Y))
        {
            if (merged.Count > 0 && band.Y <= merged[^1].Bottom) merged[^1] = merged[^1].Union(band);
            else merged.Add(band);
        }
        if (merged.Sum(m => m.H) > _area.H * 0.6) return new List<RectI> { _area };
        return merged.Select(m =>
        {
            int h = Math.Min(_area.H, (m.H + 255) / 256 * 256);
            return new RectI(m.X, Math.Clamp(m.Y, _area.Y, _area.Bottom - h), m.W, h);
        }).ToList();
    }
}

/// <summary>
/// O que so existe no Core atual. Cada chamada fica num metodo proprio, que so e compilado
/// quando roda: com a compilacao antiga do Core carregada, vira "nao tem" em vez de erro.
/// </summary>
public static class Novo
{
    /// <summary>O Core da versao anterior tem numero de versao menor que o pedido na compilacao, e o .NET o recusaria.</summary>
    [ModuleInitializer]
    internal static void AceitarCoreAntigo() => System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (contexto, nome) =>
        nome.Name == "TelaTradutor.Core" ? contexto.LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "TelaTradutor.Core.dll")) : null;

    /// <summary>Quantas arrumacoes o motor fez (-1 = este Core nao tem isso).</summary>
    public static int Arrumar(OcrEngine engine, bool esperar)
    {
        try
        {
            int feitas = 0;
            while (feitas < 8 && ArrumarUma(engine, esperar) && esperar) feitas++;
            return feitas;
        }
        catch (Exception ex) when (ex is MissingMemberException or TypeLoadException) { return -1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ArrumarUma(OcrEngine engine, bool esperar)
    {
        // Depois de cada arrumacao o motor espera uma medida nova da folga: aqui ela sai na hora.
        if (esperar) VideoMemory.MeasureSlackMb();
        var tarefa = engine.Tend();
        if (tarefa.IsCompleted) return false;
        if (esperar) tarefa.Wait();
        return true;
    }

    /// <summary>O que o motor faz com a traducao desligada ha um tempo; nada no Core antigo.</summary>
    public static void Desligar(OcrEngine engine)
    {
        try { for (int i = 0; i < 8 && Devolver(engine); i++) ; }
        catch (Exception ex) when (ex is MissingMemberException or TypeLoadException) { }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Devolver(OcrEngine engine)
    {
        VideoMemory.MeasureSlackMb();
        var tarefa = engine.Rest();
        if (tarefa.IsCompleted) return false;
        tarefa.Wait();
        return true;
    }

    /// <summary>
    /// Execucoes do detector e do reconhecedor ate agora, e quantas delas foram fora do
    /// caminho rapido (formato recompilado na hora); null no Core antigo.
    /// </summary>
    public static (int Det, int DetLentas, int Rec, int RecLentas)? Trabalho(OcrEngine engine)
    {
        try { return Ler(engine); }
        catch (Exception ex) when (ex is MissingMemberException or TypeLoadException) { return null; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (int, int, int, int) Ler(OcrEngine engine)
    {
        var (det, rec) = (engine.DetectionWork, engine.RecognitionWork);
        return (det.Runs, det.SlowRuns, rec.Runs, rec.SlowRuns);
    }

    /// <summary>Formatos que rodam sem recompilar; "-" no Core antigo.</summary>
    public static string Sessoes(OcrEngine engine)
    {
        try { return LerSessoes(engine); }
        catch (Exception ex) when (ex is MissingMemberException or TypeLoadException) { return "-"; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string LerSessoes(OcrEngine engine) => engine.Sessions;
}
