using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Ocr;

/// <summary>Os modelos pequenos (os de sempre) ou os medios, para achar e para ler.</summary>
public enum OcrProfile { Fast, Accurate }

/// <summary>
/// Deteccao + reconhecimento, com reaproveitamento por conteudo: um recorte de
/// pixels identico nao e reconhecido de novo.
/// </summary>
public sealed class OcrEngine : IDisposable
{
    private readonly string _modelsDir;
    private readonly Func<SessionFactory, SessionFactory>? _sessions;
    private readonly TextDetector _detector;
    private readonly TextRecognizer _universal;
    private readonly Dictionary<OcrScript, TextRecognizer> _extra = new();
    private readonly LruCache<ulong, Reading> _cache = new(4000);
    private string _cacheSignature = "";
    private readonly LruCache<ulong, RecognizedText[]> _gridCache = new(2000);
    private Task _tending = Task.CompletedTask;

    /// <summary>O que se leu de uma linha. Owes: duvidoso, e os modelos das outras escritas ainda nao foram consultados.</summary>
    private readonly record struct Reading(RecognizedText Text, OcrScript Script, bool Vertical, bool Owes = false);

    public OcrProfile Profile { get; }
    /// <summary>Tudo o que devia estar na placa de video esta la.</summary>
    public bool UsingGpu => _detector.UsingGpu && (_universal.UsingGpu || _readsOnCpu);
    private readonly bool _readsOnCpu;
    /// <summary>Onde ele roda e com que modelo, para o diagnostico.</summary>
    public string Device => $"{(!UsingGpu ? "CPU" : _readsOnCpu ? "GPU (DirectML) para achar o texto, CPU para ler" : "GPU (DirectML)")}, modelo {(Profile == OcrProfile.Fast ? "leve" : "preciso")}";
    public string? GpuFailure => _detector.GpuFailure ?? _universal.GpuFailure;

    public OcrEngine(string modelsDir, OcrProfile profile, ComputeDevice device, string? detModel = null, string? recModel = null,
        Func<SessionFactory, SessionFactory>? sessions = null, Func<long>? freeMb = null)
    {
        _modelsDir = modelsDir;
        _sessions = sessions;
        Profile = profile;
        var (det, rec) = ModelNames(profile);
        det = detModel ?? det;
        rec = recModel ?? rec;
        // Achar o texto rende mais na placa de video; ler, com o modelo pequeno, no processador: 40 linhas saem em uns 370 ms com
        // 4 nucleos, sem compilar formato nenhum nem disputar a placa com o jogo. Quem escolheu a placa a mao fica com ela nos dois.
        _readsOnCpu = profile == OcrProfile.Fast && device == ComputeDevice.Auto;
        _detector = new TextDetector(Path.Combine(modelsDir, det), device, sessions, freeMb, spare: _readsOnCpu, grain: profile == OcrProfile.Fast);
        // O ultimo numero diz quantas larguras de linha podem ter sessao propria na placa de video. Medido (RX 6600):
        // cada uma segura de 90 a 150 MB. Duas cobrem as larguras de quase toda leitura; quem escolhe Precisao aceita
        // pagar por tres. O detector nao tem nenhuma: uma so custaria de 330 MB (faixa) a 1,1 GB (tela cheia).
        _universal = new TextRecognizer(Path.Combine(modelsDir, rec), _readsOnCpu ? ComputeDevice.Cpu : device, profile == OcrProfile.Accurate ? 3 : 2, sessions, freeMb);
    }

    /// <summary>Trabalho acumulado dos modelos (preparar, rodar, ler a saida), para o diagnostico.</summary>
    public ModelWork DetectionWork => _detector.Work;
    public ModelWork RecognitionWork => _extra.Values.Aggregate(_universal.Work, (sum, r) => sum + r.Work);

    /// <summary>Formatos de entrada que hoje rodam sem recompilar (lote x largura x altura), para o diagnostico.</summary>
    public string Sessions => $"detector: {_detector.Sessions}. reconhecedor: {_universal.Sessions}";

    /// <summary>
    /// Para chamar com a tela calma: prepara em segundo plano o caminho rapido dos formatos
    /// de entrada mais usados (ver <see cref="ShapePlan"/>), uma sessao por vez entre os dois
    /// modelos, para nao disputar a placa de video com a proxima leitura.
    /// </summary>
    public Task Tend()
    {
        if (!_tending.IsCompleted) return _tending;
        _tending = _detector.Tend();
        if (_tending.IsCompleted) _tending = _universal.Tend();
        return _tending;
    }

    /// <summary>Se falta memoria de video, devolve uma sessao propria (o detector nao tem nenhuma). Serve em qualquer passo do ciclo.</summary>
    public Task Shrink() => _tending.IsCompleted ? _tending = _universal.Shrink() : _tending;

    /// <summary>Com a traducao desligada ha um tempo: devolve, uma coisa por chamada, o que so serve para ler depressa.</summary>
    public Task Rest()
    {
        if (!_tending.IsCompleted) return _tending;
        DropExtras();
        _tending = _detector.Rest();
        if (_tending.IsCompleted) _tending = _universal.Rest();
        return _tending;
    }

    // Medido nas 26 paginas de prova: os dois pequenos leem 473 linhas com 20 diferencas para os medios, quase todas de espaco, e nenhum
    // texto sai errado, num sexto do tempo. Os medios ganham em imagem muito borrada ou comprimida: ficam para quem escolhe Precisao.
    public static (string Det, string Rec) ModelNames(OcrProfile profile) =>
        profile == OcrProfile.Accurate ? ("PP-OCRv6_medium_det", "PP-OCRv6_medium_rec") : ("PP-OCRv6_small_det", "PP-OCRv6_small_rec");

    private TextRecognizer Recognizer(OcrScript script)
    {
        if (script == OcrScript.Universal) return _universal;
        return _extra.TryGetValue(script, out var r) ? r : _extra[script] = Open(script);
    }

    private Task<Dictionary<OcrScript, TextRecognizer?>>? _opening;
    /// <summary>Modelos que nao abriram (arquivo faltando): a leitura segue sem eles, sem insistir.</summary>
    private readonly HashSet<OcrScript> _unable = new();

    /// <summary>
    /// Os modelos das outras escritas (uns 40 MB cada um) so sao abertos quando uma linha pede, e fora da leitura: ela
    /// segue com o que leu, e a linha e consultada de novo assim que eles chegam. False = ainda nao.
    /// </summary>
    private bool ExtrasReady(IReadOnlyList<OcrScript> scripts)
    {
        if (_opening is { IsCompleted: true } opened)
        {
            _opening = null;
            foreach (var (script, model) in opened.Result)
                if (model == null) _unable.Add(script);
                else if (!_extra.TryAdd(script, model)) model.Dispose();
        }
        var missing = scripts.Where(s => s != OcrScript.Universal && !_unable.Contains(s) && !_extra.ContainsKey(s)).ToList();
        if (missing.Count == 0) return true;
        _opening ??= Task.Run(() =>
        {
            var models = new Dictionary<OcrScript, TextRecognizer?>();
            foreach (var script in missing)
            {
                models[script] = null;
                try
                {
                    var model = models[script] = Open(script);
                    // A primeira leitura de um modelo e a mais lenta: fica feita aqui.
                    model.Recognize(new[] { new LineImage(160) });
                }
                catch (Exception ex) when (ex is IOException or OnnxRuntimeException or InvalidDataException or FormatException) { }
            }
            return models;
        });
        return false;
    }

    private void DropExtras()
    {
        _opening?.ContinueWith(t => { foreach (var model in t.Result.Values) model?.Dispose(); }, TaskContinuationOptions.OnlyOnRanToCompletion);
        _opening = null;
        foreach (var r in _extra.Values) r.Dispose();
        _extra.Clear();
    }

    private string FolderOf(OcrScript script) => Path.Combine(_modelsDir, script switch
    {
        OcrScript.Korean => "korean_PP-OCRv5_mobile_rec",
        OcrScript.Cyrillic => "eslav_PP-OCRv5_mobile_rec",
        _ => "arabic_PP-OCRv5_mobile_rec",
    });

    private bool HasModel(OcrScript script) => File.Exists(Path.Combine(FolderOf(script), "inference.onnx"));

    // Os extras leem poucas linhas: na CPU nao reservam memoria de video.
    private TextRecognizer Open(OcrScript script) => new(FolderOf(script), ComputeDevice.Cpu, sessions: _sessions);

    /// <summary>
    /// Na GPU cada sessao so guarda compilado o primeiro formato que roda: a faixa de
    /// mudanca no detector e o lote de linhas curtas no reconhecedor. A tela inteira roda
    /// uma vez para a primeira leitura nao pagar a reserva de memoria dela. No processador basta
    /// uma faixa: a primeira execucao de cada modelo e a mais lenta.
    /// </summary>
    public void Warmup(int width, int height, OcrOptions options, CancellationToken ct = default)
    {
        var blank = new PixelBuffer(Math.Max(64, width), Math.Max(64, height));
        foreach (int h in new[] { 256, blank.Height })
        {
            ct.ThrowIfCancellationRequested();
            if (h <= blank.Height && (_detector.UsingGpu || h == 256)) _detector.Detect(blank, new RectI(0, 0, blank.Width, h), options);
        }
        _detector.Warmup(blank, new RectI(0, 0, blank.Width, Math.Min(256, blank.Height)), options);
        ct.ThrowIfCancellationRequested();
        Recognizer(options.ForcedScript ?? OcrScript.Universal).Warmup();
    }

    /// <summary>Ver <see cref="TextDetector.AnyShape"/>.</summary>
    public bool AnyShape => _detector.AnyShape;

    /// <summary>Quantas linhas ler antes de mostrar o que ja se leu: o bastante para ocupar os nucleos, ou um lote cheio na placa de video.</summary>
    public int Stretch => _universal.UsingGpu ? 32 : Math.Clamp(OrtSession.Cores * 2, 6, 16);

    /// <summary>Esta caixa ja foi lida, com os mesmos pontos: sai na hora.</summary>
    public bool Knows(PixelBuffer image, DetectedBox box) => _cache.TryGet(image.HashRegion(box.Box.Bounds), out _);

    public const double NoiseThreshold = 3.0;

    public List<DetectedBox> Detect(PixelBuffer image, RectI roi, OcrOptions options)
    {
        var boxes = _detector.Detect(image, roi, options);
        // Uma caixa de fala vazia ou uma sombra ja saiu como uma "linha" de meia tela de altura, e o texto dentro dela sumia.
        int most = Math.Max(240, Math.Min(image.Width, image.Height) * 2 / 5);
        boxes.RemoveAll(b => Math.Min(b.Box.Width, b.Box.Height) > most);
        // A passada suavizada so ajuda com granulado (camera, video ruim). Medido: telas
        // e imagens limpas ficam abaixo de 1,5; granuladas, perto de 19.
        if (options.DenoiseDetect && image.NoiseLevel(roi) > NoiseThreshold)
        {
            foreach (var b in _detector.Detect(image.Smoothed(roi.Inflate(2, 2)), roi, options))
                if (!boxes.Any(o => o.Box.Bounds.Intersect(b.Box.Bounds).Area > Math.Min(o.Box.Bounds.Area, b.Box.Bounds.Area) * 0.3))
                    boxes.Add(b);
        }
        return boxes;
    }

    private bool[]? _kanaMask;

    /// <summary>Troca grades de letras soltas por casas individuais (ver <see cref="KanaGrid"/>).</summary>
    public List<OcrLine> SplitGrids(PixelBuffer image, IReadOnlyList<OcrLine> lines, OcrOptions options, CancellationToken ct = default)
    {
        if (!options.KanaGrids || options.ForcedScript is OcrScript.Korean or OcrScript.Cyrillic or OcrScript.Arabic) return lines.ToList();
        _kanaMask ??= _universal.MaskFor(Kana.IsGridSymbol);
        return KanaGrid.Split(image, lines, _universal, _kanaMask, ct, _gridCache);
    }

    public List<OcrLine> Read(PixelBuffer image, OcrOptions options, OcrTimings? timings = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var boxes = Detect(image, image.Bounds, options);
        if (timings != null) timings.DetectMs += sw.Elapsed.TotalMilliseconds;
        return SplitGrids(image, Recognize(image, boxes, options, timings, ct), options, ct);
    }

    public List<OcrLine> Recognize(PixelBuffer image, IReadOnlyList<DetectedBox> boxes, OcrOptions options,
        OcrTimings? timings = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var signature = options.ForcedScript + "|" + string.Join(",", options.ExtraScripts) + "|" + options.VerticalText;
        if (signature != _cacheSignature) { _cache.Clear(); _cacheSignature = signature; }

        var results = new Reading?[boxes.Count];
        var keys = new ulong[boxes.Count];
        var pending = new List<int>();
        for (int i = 0; i < boxes.Count; i++)
        {
            keys[i] = image.HashRegion(boxes[i].Box.Bounds);
            if (_cache.TryGet(keys[i], out var hit)) results[i] = hit;
            else pending.Add(i);
        }

        if (pending.Count > 0)
        {
            var script = options.ForcedScript ?? OcrScript.Universal;
            var rec = Recognizer(script);
            var columns = pending.Where(i => options.VerticalText && IsColumn(boxes[i].Box)).ToHashSet();
            var normal = pending.Where(i => !columns.Contains(i)).ToList();

            // Linhas e candidatos das colunas verticais vao juntos: lotes cheios rendem
            // muito mais que varias chamadas pequenas.
            var lineImages = normal.Select(i => LineImage.FromBox(image, boxes[i].Box)).ToList();
            var columnCandidates = columns.Select(i => (Index: i, Images: ColumnCandidates(image, boxes[i].Box))).ToList();
            var all = lineImages.Concat(columnCandidates.SelectMany(c => c.Images)).ToList();
            var texts = rec.Recognize(all, ct);
            for (int k = 0; k < normal.Count; k++) results[normal[k]] = new Reading(texts[k], script, false);
            int offset = normal.Count;
            foreach (var (index, images) in columnCandidates)
            {
                var reads = texts.Skip(offset).Take(images.Count).ToArray();
                offset += images.Count;
                var best = reads.OrderByDescending(r => r.Confidence * Math.Min(r.Text.Length + 2, 8)).First();
                results[index] = new Reading(best, script, images.Count == 1 || best.Text.Length > 1);
            }

            // Testado e descartado: reler linhas fracas de uma copia suavizada (granulado
            // ficou igual, +34 ms por pagina). A suavizacao so ajuda na deteccao.
            if (options.ForcedScript == null && options.ExtraScripts.Any(CanOpen))
                foreach (int i in normal)
                    // Numero ou simbolo lido com folga ("120 / 300", "→") nao e duvida.
                    if (results[i]!.Value is var read && read.Text.Confidence < Sure) results[i] = read with { Owes = true };
            foreach (int i in pending) _cache.Add(keys[i], results[i]!.Value);
        }

        var lines = new List<OcrLine>(boxes.Count);
        for (int i = 0; i < boxes.Count; i++)
        {
            var r = results[i]!.Value;
            lines.Add(new OcrLine
            {
                Box = boxes[i].Box,
                Bounds = boxes[i].Box.Bounds.Intersect(image.Bounds),
                Text = Tidy.Line(r.Text.Text),
                Confidence = r.Text.Confidence,
                DetectionScore = boxes[i].Score,
                Script = r.Script,
                Vertical = r.Vertical,
                Owes = r.Owes,
            });
        }
        if (!options.ThrottleExtras) lines = Ask(image, lines, options, ct);
        if (timings != null)
        {
            timings.RecognizeMs += sw.Elapsed.TotalMilliseconds;
            timings.CacheHits += boxes.Count - pending.Count;
            timings.Recognized += pending.Count;
        }
        return lines;
    }

    private static bool IsColumn(RotatedBox b) => b.Height >= b.Width * 1.6f;

    /// <summary>Formas de ler uma coluna vertical; vence a leitura mais confiante.</summary>
    private static List<LineImage> ColumnCandidates(PixelBuffer image, RotatedBox box)
    {
        var candidates = new List<LineImage> { LineImage.FromRotatedColumn(image, box) };
        var stacked = LineImage.FromStackedColumn(image, box);
        if (stacked != null) candidates.Add(stacked);
        // Um unico caractere alto (ex.: "1" ou "!") tambem pode ser lido em pe.
        if (box.Height < box.Width * 3f) candidates.Add(LineImage.FromBox(image, box));
        return candidates;
    }

    /// <summary>Linhas duvidosas seguidas em que nenhum modelo extra ajudou.</summary>
    private int _extraMisses;
    private long _extraRanAt;
    private const int ExtraPatience = 24, ExtraProbeMs = 1500;

    /// <summary>Abaixo disto a leitura e duvidosa, e os modelos das outras escritas tambem opinam.</summary>
    private const float Sure = 0.85f;

    /// <summary>A escrita que respondeu por ultimo vai primeiro: numa pagina em coreano, as outras nem sao abertas para ler.</summary>
    private OcrScript _helped = OcrScript.Korean;

    /// <summary>Ficou linha sem passar pelos modelos das outras escritas: vale consultar com a tela calma.</summary>
    public bool ExtrasDeferred { get; private set; }

    private bool CanOpen(OcrScript script) => script != OcrScript.Universal && !_unable.Contains(script) && (_extra.ContainsKey(script) || HasModel(script));

    /// <summary>
    /// Da para consultar os modelos das outras escritas agora? Nao, se eles ainda estao abrindo ou se ha pouco nao ajudaram em
    /// nada: desenhos animados parecem letras e passavam pelos tres modelos a cada quadro (medido: 70% de um nucleo).
    /// </summary>
    public bool ExtrasNow(OcrOptions options) => options.ForcedScript == null && options.ExtraScripts.Count > 0 &&
        (_extraMisses < ExtraPatience || Environment.TickCount64 - _extraRanAt >= ExtraProbeMs) && ExtrasReady(options.ExtraScripts);

    /// <summary>
    /// Ao vivo, depois da leitura: as linhas duvidosas passam pelos modelos das outras escritas, se der agora. Devolve as linhas com o que
    /// eles leram; as que ficaram para depois continuam devendo.
    /// </summary>
    public List<OcrLine> Consult(PixelBuffer image, IReadOnlyList<OcrLine> lines, OcrOptions options, CancellationToken ct = default)
    {
        ExtrasDeferred = lines.Any(l => l.Owes) && !ExtrasNow(options);
        return ExtrasDeferred ? lines.ToList() : Ask(image, lines, options, ct);
    }

    private List<OcrLine> Ask(PixelBuffer image, IReadOnlyList<OcrLine> lines, OcrOptions options, CancellationToken ct)
    {
        var result = lines.ToList();
        var doubtful = Enumerable.Range(0, lines.Count).Where(i => lines[i].Owes).ToList();
        if (doubtful.Count == 0) return result;
        _extraRanAt = Environment.TickCount64;
        bool helped = false;
        var images = doubtful.ToDictionary(i => i, i => LineImage.FromBox(image, lines[i].Box));
        var left = doubtful.ToList();
        foreach (var script in options.ExtraScripts.Where(CanOpen).OrderByDescending(s => s == _helped).ToList())
        {
            if (left.Count == 0) break;
            var texts = Recognizer(script).Recognize(left.Select(i => images[i]).ToList(), ct);
            for (int k = left.Count - 1; k >= 0; k--)
            {
                // So troca quando o outro modelo le a escrita dele com folga. Se o
                // principal nao leu letra nenhuma, basta uma leitura razoavel.
                var current = result[left[k]];
                float needed = current.Text.Any(char.IsLetter) ? current.Confidence + 0.08f : 0.6f;
                if (texts[k].Confidence <= needed || !ContainsScript(texts[k].Text, script)) continue;
                result[left[k]] = new OcrLine
                {
                    Box = current.Box, Bounds = current.Bounds, Text = texts[k].Text, Confidence = texts[k].Confidence, DetectionScore = current.DetectionScore,
                    Script = script, Balloon = current.Balloon, Letter = current.Letter, Owes = true,
                };
                // Um circulo tambem e lido como "О" russo: uma letra so nao prova nada.
                if (texts[k].Text.Count(char.IsLetter) >= 2) (helped, _helped) = (true, script);
                if (texts[k].Confidence >= Sure) left.RemoveAt(k);
            }
        }
        foreach (int i in doubtful)
        {
            var line = result[i] = result[i].Settled();
            _cache.Add(image.HashRegion(line.Box.Bounds), new Reading(new RecognizedText(line.Text, line.Confidence), line.Script, line.Vertical));
        }
        _extraMisses = helped ? 0 : Math.Min(_extraMisses + doubtful.Count, 10_000);
        return result;
    }

    public static bool ContainsScript(string text, OcrScript script)
    {
        int hits = 0, letters = 0;
        foreach (var ch in text)
        {
            if (!char.IsLetter(ch)) continue;
            letters++;
            bool hit = script switch
            {
                OcrScript.Korean => ch is >= '가' and <= '힣' or >= 'ᄀ' and <= 'ᇿ' or >= '㄰' and <= '㆏',
                OcrScript.Cyrillic => ch is >= 'Ѐ' and <= 'ӿ',
                OcrScript.Arabic => ch is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﻿',
                _ => true,
            };
            if (hit) hits++;
        }
        return letters > 0 && hits * 2 >= letters;
    }

    public void ClearCache()
    {
        _cache.Clear();
        _gridCache.Clear();
        _extraMisses = 0;
        ExtrasDeferred = false;
    }

    public void Dispose()
    {
        _detector.Dispose();
        _universal.Dispose();
        DropExtras();
    }
}
