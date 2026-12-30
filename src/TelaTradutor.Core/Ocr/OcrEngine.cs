using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Ocr;

/// <summary>Pequeno para achar e para ler; pequeno para achar e medio para ler (o de sempre, com placa de video); medio nos dois.</summary>
public enum OcrProfile { Fast, Balanced, Accurate }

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
    private readonly LruCache<ulong, (RecognizedText Text, OcrScript Script, bool Vertical)> _cache = new(4000);
    private string _cacheSignature = "";
    private readonly LruCache<ulong, RecognizedText[]> _gridCache = new(2000);
    private Task _tending = Task.CompletedTask;

    public OcrProfile Profile { get; }
    public bool UsingGpu => _detector.UsingGpu && _universal.UsingGpu;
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
        _detector = new TextDetector(Path.Combine(modelsDir, det), device, sessions, freeMb);
        // O ultimo numero diz quantas larguras de linha podem ter sessao propria na placa de video. Medido (RX 6600):
        // cada uma segura de 90 a 150 MB. Duas cobrem as larguras de quase toda leitura; quem escolhe Precisao aceita
        // pagar por tres. O detector nao tem nenhuma: uma so custaria de 330 MB (faixa) a 1,1 GB (tela cheia).
        _universal = new TextRecognizer(Path.Combine(modelsDir, rec), device, profile == OcrProfile.Accurate ? 3 : 2, sessions, freeMb);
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

    // Em imagens limpas os dois detectores empatam (57 de 57 linhas), e o pequeno segura 1,1 GB a menos: ele e o de
    // sempre. Em imagens borradas ou comprimidas o medio acha mais (73% -> 80% de acerto): fica para quem escolhe Precisao.
    public static (string Det, string Rec) ModelNames(OcrProfile profile) =>
        (profile == OcrProfile.Accurate ? "PP-OCRv6_medium_det" : "PP-OCRv6_small_det",
         profile == OcrProfile.Fast ? "PP-OCRv6_small_rec" : "PP-OCRv6_medium_rec");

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

    private TextRecognizer Open(OcrScript script)
    {
        var name = script switch
        {
            OcrScript.Korean => "korean_PP-OCRv5_mobile_rec",
            OcrScript.Cyrillic => "eslav_PP-OCRv5_mobile_rec",
            _ => "arabic_PP-OCRv5_mobile_rec",
        };
        // Os extras leem poucas linhas: na CPU nao reservam memoria de video.
        return new TextRecognizer(Path.Combine(_modelsDir, name), ComputeDevice.Cpu, sessions: _sessions);
    }

    /// <summary>
    /// Na GPU cada sessao so guarda compilado o primeiro formato que roda: a faixa de
    /// mudanca no detector e o lote de linhas curtas no reconhecedor. A tela inteira roda
    /// uma vez para a primeira leitura nao pagar a reserva de memoria dela.
    /// </summary>
    public void Warmup(int width, int height, OcrOptions options, CancellationToken ct = default)
    {
        var blank = new PixelBuffer(Math.Max(64, width), Math.Max(64, height));
        foreach (int h in new[] { 256, blank.Height })
        {
            ct.ThrowIfCancellationRequested();
            if (h <= blank.Height) _detector.Detect(blank, new RectI(0, 0, blank.Width, h), options);
        }
        ct.ThrowIfCancellationRequested();
        Recognizer(options.ForcedScript ?? OcrScript.Universal).Warmup();
    }

    public const double NoiseThreshold = 3.0;

    public List<DetectedBox> Detect(PixelBuffer image, RectI roi, OcrOptions options)
    {
        var boxes = _detector.Detect(image, roi, options);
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

        var results = new (RecognizedText Text, OcrScript Script, bool Vertical)?[boxes.Count];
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
            for (int k = 0; k < normal.Count; k++) results[normal[k]] = (texts[k], script, false);
            int offset = normal.Count;
            foreach (var (index, images) in columnCandidates)
            {
                var reads = texts.Skip(offset).Take(images.Count).ToArray();
                offset += images.Count;
                var best = reads.OrderByDescending(r => r.Confidence * Math.Min(r.Text.Length + 2, 8)).First();
                results[index] = (best, script, images.Count == 1 || best.Text.Length > 1);
            }

            // Testado e descartado: reler linhas fracas de uma copia suavizada (granulado
            // ficou igual, +34 ms por pagina). A suavizacao so ajuda na deteccao.
            var deferred = new HashSet<int>();
            if (options.ForcedScript == null && options.ExtraScripts.Count > 0)
                deferred = TryOtherScripts(image, boxes, normal, results, options, ct);

            // Linha que ainda deve uma consulta aos modelos extras nao entra no cache.
            foreach (int i in pending)
                if (!deferred.Contains(i)) _cache.Add(keys[i], results[i]!.Value);
        }

        var lines = new List<OcrLine>(boxes.Count);
        for (int i = 0; i < boxes.Count; i++)
        {
            var r = results[i]!.Value;
            lines.Add(new OcrLine
            {
                Box = boxes[i].Box,
                Bounds = boxes[i].Box.Bounds.Intersect(image.Bounds),
                Text = Kana.FixKatakanaLookalikes(r.Text.Text),
                Confidence = r.Text.Confidence,
                DetectionScore = boxes[i].Score,
                Script = r.Script,
                Vertical = r.Vertical,
            });
        }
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

    /// <summary>Alguma linha foi lida sem consultar os modelos extras: vale reler com a tela calma.</summary>
    public bool ExtrasDeferred { get; private set; }

    /// <summary>Devolve as linhas cuja consulta ficou para depois.</summary>
    private HashSet<int> TryOtherScripts(PixelBuffer image, IReadOnlyList<DetectedBox> boxes, List<int> indexes,
        (RecognizedText Text, OcrScript Script, bool Vertical)?[] results, OcrOptions options, CancellationToken ct)
    {
        var scripts = options.ExtraScripts;
        // Numero ou simbolo lido com folga ("120 / 300", "→") nao e duvida.
        var doubtful = indexes.Where(i => results[i]!.Value.Text.Confidence < 0.85f).ToList();
        if (doubtful.Count == 0) return new();
        // Desenhos animados parecem letras e passavam pelos tres modelos a cada quadro
        // (medido: 70% de um nucleo). Depois de muitas tentativas em vao, uma por vez basta.
        long now = Environment.TickCount64;
        if (options.ThrottleExtras && _extraMisses >= ExtraPatience && now - _extraRanAt < ExtraProbeMs)
        {
            ExtrasDeferred = true;
            return doubtful.ToHashSet();
        }
        if (options.ThrottleExtras && !ExtrasReady(scripts))
        {
            ExtrasDeferred = true;
            return doubtful.ToHashSet();
        }
        ExtrasDeferred = false;
        _extraRanAt = now;
        bool helped = false;
        var images = doubtful.Select(i => LineImage.FromBox(image, boxes[i].Box)).ToList();
        foreach (var script in scripts)
        {
            if (script == OcrScript.Universal || _unable.Contains(script)) continue;
            var texts = Recognizer(script).Recognize(images, ct);
            for (int k = 0; k < doubtful.Count; k++)
            {
                int i = doubtful[k];
                // So troca quando o outro modelo le a escrita dele com folga. Se o
                // principal nao leu letra nenhuma, basta uma leitura razoavel.
                var current = results[i]!.Value.Text;
                float needed = current.Text.Any(char.IsLetter) ? current.Confidence + 0.08f : 0.6f;
                if (texts[k].Confidence > needed && ContainsScript(texts[k].Text, script))
                {
                    results[i] = (texts[k], script, false);
                    // Um circulo tambem e lido como "О" russo: uma letra so nao prova nada.
                    helped |= texts[k].Text.Count(char.IsLetter) >= 2;
                }
            }
        }
        _extraMisses = helped ? 0 : Math.Min(_extraMisses + doubtful.Count, 10_000);
        return new();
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
