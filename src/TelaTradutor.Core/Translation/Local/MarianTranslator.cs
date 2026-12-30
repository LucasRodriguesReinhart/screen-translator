using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Um par de linguas traduzido no proprio computador, sem internet. Executa os modelos que a Mozilla treina para o
/// Firefox: codificador transformer e decodificador SSRU, em inteiros de 8 bits. Uma frase leva poucos milissegundos
/// num nucleo do processador, e a placa de video fica livre.
/// </summary>
public sealed unsafe class MarianTranslator : IDisposable
{
    /// <summary>Pedacos por frase. Texto maior e partido antes (ver Sentences).</summary>
    private const int MaxSource = 192;

    private readonly struct Attention(MarianFile f, string at, int d)
    {
        public readonly Int8Matrix Q = f.Matrix(at + "_Wq", at + "_Wq_QuantMultA"), K = f.Matrix(at + "_Wk", at + "_Wk_QuantMultA");
        public readonly Int8Matrix V = f.Matrix(at + "_Wv", at + "_Wv_QuantMultA"), O = f.Matrix(at + "_Wo", at + "_Wo_QuantMultA");
        public readonly float* Bq = f.Floats(at + "_bq", d), Bk = f.Floats(at + "_bk", d), Bv = f.Floats(at + "_bv", d), Bo = f.Floats(at + "_bo", d);
        public readonly float* Scale = f.Floats(at + "_Wo_ln_scale", d), Shift = f.Floats(at + "_Wo_ln_bias", d);
    }

    private readonly struct Feed(MarianFile f, string at, int d, int inner)
    {
        public readonly Int8Matrix In = f.Matrix(at + "_W1", at + "_W1_QuantMultA"), Out = f.Matrix(at + "_W2", at + "_W2_QuantMultA");
        public readonly float* Bin = f.Floats(at + "_b1", inner), Bout = f.Floats(at + "_b2", d);
        public readonly float* Scale = f.Floats(at + "_ffn_ln_scale", d), Shift = f.Floats(at + "_ffn_ln_bias", d);
    }

    /// <summary>A memoria do decodificador (SSRU): uma recorrencia leve no lugar da atencao sobre o que ja saiu.</summary>
    private readonly struct Recurrence(MarianFile f, string at, int d)
    {
        public readonly Int8Matrix W = f.Matrix(at + "_W", at + "_W_QuantMultA"), Forget = f.Matrix(at + "_Wf", at + "_Wf_QuantMultA");
        public readonly float* Bias = f.Floats(at + "_bf", d);
        public readonly float* Scale = f.Floats(at + "_ffn_ln_scale", d), Shift = f.Floats(at + "_ffn_ln_bias", d);
    }

    private readonly MarianFile _file;
    private readonly SentencePieceVocab _from, _to;
    private readonly Shortlist _shortlist;
    private readonly Int8Matrix _reads, _writes;
    private readonly float* _wordBias;
    private readonly float[] _ownBias;
    private readonly Accent? _accent;
    private readonly bool _english;
    private readonly int _subject, _subjectFirst;
    private readonly (Attention Self, Feed Feed)[] _encoder;
    private readonly (Recurrence Memory, Attention Source, Feed Feed)[] _decoder;
    private readonly int _dim, _inner, _heads;
    private readonly ConcurrentBag<Workspace> _idle = new();
    private int _disposed;

    /// <param name="vocabulary">O vocabulario da origem; <paramref name="targetVocabulary"/> so existe quando o destino tem outro.</param>
    /// <param name="accent">O jeito de falar de quem le; null = como o modelo aprendeu.</param>
    /// <param name="english">A origem e o ingles: os tropecos dos quadrinhos sao acertados antes.</param>
    internal MarianTranslator(string model, string vocabulary, string? targetVocabulary, string shortlist, Accent? accent = null, bool english = false)
    {
        _english = english;
        _from = new SentencePieceVocab(File.ReadAllBytes(vocabulary));
        _to = targetVocabulary == null ? _from : new SentencePieceVocab(File.ReadAllBytes(targetVocabulary));
        _shortlist = new Shortlist(File.ReadAllBytes(shortlist), targetVocabulary == null);
        _file = new MarianFile(model);
        try
        {
            _dim = Number("dim-emb");
            _inner = Number("transformer-dim-ffn");
            _heads = Number("transformer-heads");
            if (_dim % (_heads * Vector256<float>.Count) != 0 || !_file.Config.Contains("dec-cell: ssru", StringComparison.Ordinal))
                throw new InvalidDataException("Arquivo de tradução de um tipo que este programa não conhece.");
            bool shared = _file.Has("Wemb");
            var scale = _file.Has("none_QuantMultA") ? "none_QuantMultA" : null;
            _reads = _file.Matrix(shared ? "Wemb" : "encoder_Wemb", scale, turned: false);
            _writes = shared ? _reads : _file.Matrix("decoder_Wemb", scale, turned: false);
            if (_reads.Outputs != _from.Count || _writes.Outputs != _to.Count) throw new InvalidDataException("O vocabulário não é o deste arquivo de tradução.");
            // Copia fixa na memoria: os pontos tirados nao podem ir para o arquivo.
            _ownBias = GC.AllocateUninitializedArray<float>(_writes.Outputs, pinned: true);
            new ReadOnlySpan<float>(_file.Floats("decoder_ff_logit_out_b", _writes.Outputs), _ownBias.Length).CopyTo(_ownBias);
            if (accent != null)
            {
                _accent = accent;
                for (int i = 0; i < _ownBias.Length; i++) _ownBias[i] -= accent.Cost(_to.Piece(i));
                _subject = _to.Find(SentencePieceVocab.Space + accent.Subject);
                _subjectFirst = _to.Find(SentencePieceVocab.Space + char.ToUpperInvariant(accent.Subject[0]).ToString() + accent.Subject[1..]);
            }
            _wordBias = (float*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_ownBias));
            _encoder = Enumerable.Range(1, Number("enc-depth")).Select(l =>
                (new Attention(_file, $"encoder_l{l}_self", _dim), new Feed(_file, $"encoder_l{l}_ffn", _dim, _inner))).ToArray();
            _decoder = Enumerable.Range(1, Number("dec-depth")).Select(l =>
                (new Recurrence(_file, $"decoder_l{l}_rnn", _dim), new Attention(_file, $"decoder_l{l}_context", _dim), new Feed(_file, $"decoder_l{l}_ffn", _dim, _inner))).ToArray();
        }
        catch { _file.Dispose(); throw; }
    }

    private int Number(string key)
    {
        foreach (var line in _file.Config.AsSpan().EnumerateLines())
            if (line.StartsWith(key, StringComparison.Ordinal) && line.Length > key.Length && line[key.Length] == ':'
                && int.TryParse(line[(key.Length + 1)..], out int value) && value is > 0 and < 65536) return value;
        throw new InvalidDataException($"Arquivo de tradução sem a medida \"{key}\".");
    }

    /// <summary>Traduz uma frase. Pode ser chamado de varios lugares ao mesmo tempo.</summary>
    public string Translate(string sentence, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!_english) return Answer(sentence, ct);
        var (steady, shaken) = English.Steady(English.Mend(sentence));
        var answer = Answer(steady, ct);
        return shaken ? English.Shake(answer) : answer;
    }

    private string Answer(string said, CancellationToken ct)
    {
        if (_accent?.Phrase(said) is { } phrase) return phrase;
        var sentence = _english && _accent != null ? Idioms.Plain(said) : said;
        var ids = _from.Encode(sentence);
        if (ids.Count <= 1) return "";
        if (ids.Count > MaxSource)
        {
            ids.RemoveRange(MaxSource - 1, ids.Count - MaxSource + 1);
            ids.Add(SentencePieceVocab.End);
        }
        if (!_idle.TryTake(out var work)) work = new Workspace(_dim, _inner, _decoder.Length);
        try
        {
            if (_accent == null) return _to.Decode(Run(ids, null, work, ct));
            bool order = _english && _accent.Forbids(sentence);
            List<Correction>? corrections = null;
            for (int round = 0; ; round++)
            {
                var output = Run(ids, corrections, work, ct);
                if (round == Rounds || Correct(output, _accent, order) is not { } correction) return _accent.Fix(_to.Decode(output), sentence);
                (corrections ??= new()).Add(correction);
            }
        }
        finally
        {
            _idle.Add(work);
            if (Volatile.Read(ref _disposed) != 0) Drain();
        }
    }

    /// <summary>Quantas vezes uma frase e refeita por causa de uma palavra que nao serve.</summary>
    private const int Rounds = 3;

    /// <summary>No passo Step sai a palavra Id (Force), ou qualquer uma menos ela. As correcoes seguintes contam com as anteriores.</summary>
    private readonly record struct Correction(int Step, int Id, bool Force);

    /// <summary>Procura a primeira palavra errada da resposta e diz como refaze-la.</summary>
    private Correction? Correct(List<int> output, Accent accent, bool order)
    {
        var words = new List<(int Start, string Text)>();
        for (int start = 0, end; start < output.Count; start = end)
        {
            for (end = start + 1; end < output.Count && !_to.StartsWord(output[end]);) end++;
            words.Add((start, _to.Decode(output[start..end])));
            var fault = accent.Judge(words[^1].Text, words.Count > 1 ? words[^2].Text : "");
            if (fault == Fault.None) continue;
            // "Nao me deixes!": numa ordem nao ha sujeito a por, e a palavra se acerta depois.
            if (order && accent.IsForbidding(string.Join(' ', words.Skip(Math.Max(0, words.Count - 3)).Select(w => w.Text.Trim())))) continue;
            if (fault == Fault.Person)
            {
                int first = words.Count - 1;
                while (first > 0 && accent.ComesAfterSubject(words[first - 1].Text)) first--;
                // Ja dito ha pouco ("voce deveria ter me contado"): repetir o sujeito no meio da locucao nao conserta.
                bool said = words.Skip(Math.Max(0, first - 4)).Take(Math.Min(first, 4)).Any(w => w.Text.Equals(accent.Subject, StringComparison.OrdinalIgnoreCase));
                bool opens = first == 0 || ".!?…:\"“".Contains(words[first - 1].Text[^1]);
                int subject = opens ? _subjectFirst : _subject;
                if (!said && subject != SentencePieceVocab.Unknown) return new Correction(words[first].Start, subject, true);
            }
            return new Correction(start, output[start], false);
        }
        return null;
    }

    private List<int> Run(List<int> source, List<Correction>? corrections, Workspace w, CancellationToken ct)
    {
        int n = source.Count, d = _dim;
        float root = MathF.Sqrt(d);
        for (int i = 0; i < n; i++)
        {
            _reads.Embedding(source[i], root, w.States + (long)i * d);
            AddPosition(w.States + (long)i * d, i);
        }
        foreach (ref readonly var layer in _encoder.AsSpan())
        {
            ct.ThrowIfCancellationRequested();
            layer.Self.K.Apply(w.States, n, layer.Self.Bk, w.Keys, w.Bytes);
            layer.Self.V.Apply(w.States, n, layer.Self.Bv, w.Values, w.Bytes);
            Attend(layer.Self, w.States, n, w.Keys, w.Values, n, w);
            FeedForward(layer.Feed, w.States, n, w);
        }
        for (int l = 0; l < _decoder.Length; l++)
        {
            _decoder[l].Source.K.Apply(w.States, n, _decoder[l].Source.Bk, w.SourceKeys(l), w.Bytes);
            _decoder[l].Source.V.Apply(w.States, n, _decoder[l].Source.Bv, w.SourceValues(l), w.Bytes);
        }

        var candidates = _shortlist.For(source, _to.Count);
        int limit = Math.Min(2 * n + 12, Workspace.MaxTarget);
        var output = new List<int>(limit);
        float* x = w.Current;
        new Span<float>(w.Memory, _decoder.Length * d).Clear();
        for (int step = 0; step < limit; step++)
        {
            ct.ThrowIfCancellationRequested();
            if (step == 0) new Span<float>(x, d).Clear();
            else _writes.Embedding(output[^1], root, x);
            AddPosition(x, step);
            for (int l = 0; l < _decoder.Length; l++)
            {
                ref readonly var layer = ref _decoder[l];
                Remember(layer.Memory, x, w.Memory + (long)l * d, w);
                Attend(layer.Source, x, 1, w.SourceKeys(l), w.SourceValues(l), n, w);
                FeedForward(layer.Feed, x, 1, w);
            }
            int next = Choose(x, step, candidates, corrections, w);
            if (next <= SentencePieceVocab.End || Looping(output, next)) break;
            output.Add(next);
        }
        return output;
    }

    private int Choose(float* x, int step, int[] candidates, List<Correction>? corrections, Workspace w)
    {
        if (corrections != null)
            foreach (var c in corrections)
            {
                if (c.Step != step) continue;
                if (c.Force) return c.Id;
                candidates = Array.FindAll(candidates, id => id != c.Id);
            }
        return _writes.Best(x, candidates, _wordBias, w.Bytes, SentencePieceVocab.Unknown);
    }

    /// <summary>Frase muito estranha pode prender o modelo repetindo a mesma coisa: para na quarta volta.</summary>
    private static bool Looping(List<int> output, int next)
    {
        for (int size = 1; size <= 6; size++)
        {
            int need = size * 4 - 1;
            if (output.Count < need) return false;
            bool same = output[^size] == next;
            for (int i = 1; same && i <= need - size; i++) same = output[^i] == output[^(i + size)];
            if (same) return true;
        }
        return false;
    }

    private void AddPosition(float* x, int position)
    {
        int half = _dim / 2;
        float step = MathF.Log(10000f) / (half - 1);
        for (int i = 0; i < half; i++)
        {
            var (sin, cos) = MathF.SinCos(position * MathF.Exp(-step * i));
            x[i] += sin;
            x[half + i] += cos;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Remember(in Recurrence r, float* x, float* memory, Workspace w)
    {
        int d = _dim;
        r.W.Apply(x, 1, null, w.Inner, w.Bytes);
        r.Forget.Apply(x, 1, r.Bias, w.Inner + d, w.Bytes);
        for (int i = 0; i < d; i += 8)
        {
            var gate = Vector256<float>.One / (Vector256<float>.One + Vector256.Exp(-Vector256.Load(w.Inner + d + i)));
            var kept = gate * Vector256.Load(memory + i) + (Vector256<float>.One - gate) * Vector256.Load(w.Inner + i);
            kept.Store(memory + i);
            (Vector256.Load(x + i) + Vector256.Max(kept, Vector256<float>.Zero)).Store(x + i);
        }
        Normalize(x, r.Scale, r.Shift);
    }

    private void FeedForward(in Feed f, float* x, int rows, Workspace w)
    {
        for (int first = 0; first < rows; first += Int8Matrix.Group)
        {
            int group = Math.Min(rows - first, Int8Matrix.Group);
            f.In.Apply(x, group, f.Bin, w.Inner, w.Bytes, relu: true);
            f.Out.Apply(w.Inner, group, f.Bout, w.Mixed, w.Bytes);
            for (int r = 0; r < group; r++, x += _dim)
            {
                Add(x, w.Mixed + (long)r * _dim);
                Normalize(x, f.Scale, f.Shift);
            }
        }
    }

    /// <summary>Atencao com varias cabecas: x consulta as chaves e soma os valores conforme a semelhanca.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Attend(in Attention a, float* x, int rows, float* keys, float* values, int n, Workspace w)
    {
        int d = _dim, size = d / _heads;
        float scale = 1f / MathF.Sqrt(size);
        float* weights = w.Weights;
        // As consultas de todas as palavras saem antes de x comecar a mudar.
        a.Q.Apply(x, rows, a.Bq, w.Queries, w.Bytes);
        for (int first = 0; first < rows; first += Int8Matrix.Group)
        {
            int group = Math.Min(rows - first, Int8Matrix.Group);
            for (int r = 0; r < group; r++)
                for (int h = 0; h < d; h += size)
                    Head(w.Queries + (long)(first + r) * d + h, keys + h, values + h, n, size, scale, weights, w.Mixed + (long)r * d + h);
            a.O.Apply(w.Mixed, group, a.Bo, w.Inner, w.Bytes);
            for (int r = 0; r < group; r++, x += d)
            {
                Add(x, w.Inner + (long)r * d);
                Normalize(x, a.Scale, a.Shift);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Head(float* query, float* keys, float* values, int n, int size, float scale, float* weights, float* mixed)
    {
        float top = float.NegativeInfinity;
        for (int j = 0; j < n; j++)
        {
            float* key = keys + (long)j * _dim;
            var sum = Vector256<float>.Zero;
            for (int i = 0; i < size; i += 8) sum += Vector256.Load(query + i) * Vector256.Load(key + i);
            weights[j] = Vector256.Sum(sum) * scale;
            top = Math.Max(top, weights[j]);
        }
        // O espaco dos pesos tem folga para a ultima volta passar de n.
        var most = Vector256.Create(top);
        for (int j = 0; j < n; j += 8) Vector256.Exp(Vector256.Load(weights + j) - most).Store(weights + j);
        float total = 0;
        for (int j = 0; j < n; j++) total += weights[j];
        float inverse = 1f / total;
        new Span<float>(mixed, size).Clear();
        for (int j = 0; j < n; j++)
        {
            float* value = values + (long)j * _dim;
            var weight = Vector256.Create(weights[j] * inverse);
            for (int i = 0; i < size; i += 8) (Vector256.Load(mixed + i) + weight * Vector256.Load(value + i)).Store(mixed + i);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(float* x, float* y)
    {
        for (int i = 0; i < _dim; i += 8) (Vector256.Load(x + i) + Vector256.Load(y + i)).Store(x + i);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Normalize(float* x, float* scale, float* shift)
    {
        int d = _dim;
        var sum = Vector256<float>.Zero;
        for (int i = 0; i < d; i += 8) sum += Vector256.Load(x + i);
        var mean = Vector256.Create(Vector256.Sum(sum) / d);
        var squares = Vector256<float>.Zero;
        for (int i = 0; i < d; i += 8)
        {
            var off = Vector256.Load(x + i) - mean;
            squares += off * off;
        }
        var inverse = Vector256.Create(1f / MathF.Sqrt(Vector256.Sum(squares) / d + 1e-9f));
        for (int i = 0; i < d; i += 8)
            ((Vector256.Load(x + i) - mean) * inverse * Vector256.Load(scale + i) + Vector256.Load(shift + i)).Store(x + i);
    }

    private void Drain()
    {
        while (_idle.TryTake(out var work)) work.Dispose();
    }

    /// <summary>So depois que ninguem mais estiver traduzindo (ver LocalTranslator, que espera).</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Drain();
        _file.Dispose();
    }

    /// <summary>Memoria de uma traducao em andamento, reaproveitada pela seguinte.</summary>
    private sealed class Workspace : IDisposable
    {
        public const int MaxTarget = 400;
        private readonly float* _block;
        private readonly long _source;
        public readonly float* States, Queries, Keys, Values, Current, Memory, Inner, Mixed, Weights;
        private readonly float* _context;
        public readonly byte* Bytes;

        public Workspace(int dim, int inner, int layers)
        {
            _source = (long)MaxSource * dim;
            long wide = Int8Matrix.Group * (long)Math.Max(inner, 2 * dim);
            long floats = 4 * _source + 2 * layers * _source + dim + (long)layers * dim + wide + Int8Matrix.Group * (long)dim + MaxSource + 8 + wide / 4;
            _block = (float*)NativeMemory.AlignedAlloc((nuint)(floats * sizeof(float)), 64);
            float* at = _block;
            float* Next(long size)
            {
                float* here = at;
                at += size;
                return here;
            }
            States = Next(_source);
            Queries = Next(_source);
            Keys = Next(_source);
            Values = Next(_source);
            _context = Next(2 * layers * _source);
            Current = Next(dim);
            Memory = Next((long)layers * dim);
            Inner = Next(wide);
            Mixed = Next(Int8Matrix.Group * (long)dim);
            Weights = Next(MaxSource + 8);
            Bytes = (byte*)Next(wide / 4);
        }

        public float* SourceKeys(int layer) => _context + 2 * layer * _source;
        public float* SourceValues(int layer) => _context + (2 * layer + 1) * _source;

        public void Dispose() => NativeMemory.AlignedFree(_block);
    }
}
