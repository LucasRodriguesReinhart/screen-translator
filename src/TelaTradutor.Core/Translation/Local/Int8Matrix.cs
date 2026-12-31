using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Matriz de pesos em inteiros de 8 bits e a conta que o tradutor mais faz: entrada x pesos + desvio. Os pesos de cada
/// saida ficam em sequencia. Usa VNNI ou AVX2 quando o processador tem, e a versao portatil nos demais; as tres dao o
/// mesmo numero.
/// </summary>
internal readonly unsafe struct Int8Matrix
{
    private readonly sbyte* _weights;
    public readonly int Inputs, Outputs;
    private readonly float _quantize, _weightScale;
    /// <summary>Soma dos pesos de cada saida: desfaz o deslocamento de 127 que o VNNI exige na entrada.</summary>
    private readonly int[]? _sums;

    /// <param name="inputScale">Escala da entrada que o treino mediu; 0 = o arquivo nao diz, e cada entrada usa a sua (so em Best).</param>
    public Int8Matrix(sbyte* weights, int inputs, int outputs, float inputScale, float weightScale)
    {
        if (inputs % 32 != 0) throw new InvalidDataException("Arquivo de tradução com medida que este programa não conhece.");
        _weights = weights;
        Inputs = inputs;
        Outputs = outputs;
        _quantize = inputScale;
        _weightScale = weightScale;
        if (!AvxVnni.IsSupported) return;
        _sums = GC.AllocateUninitializedArray<int>(outputs);
        for (int o = 0; o < outputs; o++) _sums[o] = Sum(weights + (long)o * inputs, inputs);
    }

    private static int Sum(sbyte* w, int n)
    {
        var total = Vector256<int>.Zero;
        int i = 0;
        for (; i <= n - 32; i += 32)
        {
            var (low, high) = Vector256.Widen(Vector256.Load(w + i));
            var shorts = low + high;
            var (a, b) = Vector256.Widen(shorts);
            total += a + b;
        }
        int sum = Vector256.Sum(total);
        for (; i < n; i++) sum += w[i];
        return sum;
    }

    /// <summary>Entrada em inteiros de 8 bits. No VNNI ela vai deslocada para ficar sem sinal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Quantize(float* x, byte* q, float by)
    {
        int n = Inputs, i = 0;
        byte shift = AvxVnni.IsSupported ? (byte)127 : (byte)0;
        if (Avx2.IsSupported)
        {
            var scale = Vector256.Create(by);
            var order = Vector256.Create(0, 4, 1, 5, 2, 6, 3, 7);
            var floor = Vector256.Create((sbyte)-127);
            var add = Vector256.Create(shift);
            for (; i <= n - 32; i += 32)
            {
                var a = Avx.ConvertToVector256Int32(Avx.Multiply(Avx.LoadVector256(x + i), scale));
                var b = Avx.ConvertToVector256Int32(Avx.Multiply(Avx.LoadVector256(x + i + 8), scale));
                var c = Avx.ConvertToVector256Int32(Avx.Multiply(Avx.LoadVector256(x + i + 16), scale));
                var d = Avx.ConvertToVector256Int32(Avx.Multiply(Avx.LoadVector256(x + i + 24), scale));
                var packed = Avx2.PackSignedSaturate(Avx2.PackSignedSaturate(a, b), Avx2.PackSignedSaturate(c, d));
                packed = Avx2.PermuteVar8x32(packed.AsInt32(), order).AsSByte();
                Avx.Store(q + i, Avx2.Add(Avx2.Max(packed, floor).AsByte(), add));
            }
        }
        for (; i < n; i++) q[i] = (byte)((sbyte)Math.Clamp(MathF.Round(x[i] * by), -127, 127) + shift);
    }

    /// <summary>Palavras por vez: os pesos passam uma vez pela memoria para o grupo todo, e nao uma vez por palavra.</summary>
    public const int Group = 16;

    /// <summary>
    /// y = x * pesos + desvio, para <paramref name="rows"/> palavras. <paramref name="scratch"/> guarda a entrada em
    /// bytes e precisa de espaco para <see cref="Group"/> palavras.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Apply(float* x, int rows, float* bias, float* y, byte* scratch, bool relu = false)
    {
        for (; rows > 0; rows -= Group, x += Group * (long)Inputs, y += Group * (long)Outputs)
        {
            int group = Math.Min(rows, Group);
            for (int r = 0; r < group; r++) Quantize(x + (long)r * Inputs, scratch + (long)r * Inputs, _quantize);
            Multiply(scratch, group, bias, y, relu);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Multiply(byte* q, int rows, float* bias, float* y, bool relu)
    {
        int o = 0;
        float back = 1f / (_quantize * _weightScale);
        if (Avx2.IsSupported)
        {
            var scale = Vector128.Create(back);
            for (; o <= Outputs - 4; o += 4)
            {
                sbyte* w = _weights + (long)o * Inputs;
                var shift = AvxVnni.IsSupported ? Vector128.Create(_sums!, o) * 127 : default;
                var add = bias != null ? Vector128.Load(bias + o) : default;
                for (int r = 0; r < rows; r++)
                {
                    var sums = Four(q + (long)r * Inputs, w, w + Inputs, w + 2L * Inputs, w + 3L * Inputs, Inputs) - shift;
                    var value = Sse2.ConvertToVector128Single(sums) * scale + add;
                    if (relu) value = Sse.Max(value, Vector128<float>.Zero);
                    value.Store(y + (long)r * Outputs + o);
                }
            }
        }
        for (; o < Outputs; o++)
        {
            for (int r = 0; r < rows; r++)
            {
                float value = One(q + (long)r * Inputs, o) * back + (bias != null ? bias[o] : 0f);
                y[(long)r * Outputs + o] = relu && value < 0 ? 0 : value;
            }
        }
    }

    /// <summary>Quatro saidas de uma vez, com a soma horizontal feita junto.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Four(byte* q, sbyte* w0, sbyte* w1, sbyte* w2, sbyte* w3, int n)
    {
        Vector256<int> s0 = default, s1 = default, s2 = default, s3 = default;
        if (AvxVnni.IsSupported)
        {
            for (int i = 0; i < n; i += 32)
            {
                var a = Avx.LoadVector256(q + i);
                s0 = AvxVnni.MultiplyWideningAndAdd(s0, a, Avx.LoadVector256(w0 + i));
                s1 = AvxVnni.MultiplyWideningAndAdd(s1, a, Avx.LoadVector256(w1 + i));
                s2 = AvxVnni.MultiplyWideningAndAdd(s2, a, Avx.LoadVector256(w2 + i));
                s3 = AvxVnni.MultiplyWideningAndAdd(s3, a, Avx.LoadVector256(w3 + i));
            }
        }
        else
        {
            var ones = Vector256.Create((short)1);
            for (int i = 0; i < n; i += 32)
            {
                var a = Avx.LoadVector256((sbyte*)q + i);
                var size = Avx2.Abs(a);
                s0 = Avx2.Add(s0, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(size, Avx2.Sign(Avx.LoadVector256(w0 + i), a)), ones));
                s1 = Avx2.Add(s1, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(size, Avx2.Sign(Avx.LoadVector256(w1 + i), a)), ones));
                s2 = Avx2.Add(s2, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(size, Avx2.Sign(Avx.LoadVector256(w2 + i), a)), ones));
                s3 = Avx2.Add(s3, Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(size, Avx2.Sign(Avx.LoadVector256(w3 + i), a)), ones));
            }
        }
        var joined = Avx2.HorizontalAdd(Avx2.HorizontalAdd(s0, s1), Avx2.HorizontalAdd(s2, s3));
        return Sse2.Add(joined.GetLower(), joined.GetUpper());
    }

    /// <summary>Uma saida so. Devolve a soma ja sem o deslocamento.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int One(byte* q, int output)
    {
        sbyte* w = _weights + (long)output * Inputs;
        int i = 0, sum = 0;
        if (AvxVnni.IsSupported)
        {
            var s = Vector256<int>.Zero;
            for (; i <= Inputs - 32; i += 32) s = AvxVnni.MultiplyWideningAndAdd(s, Avx.LoadVector256(q + i), Avx.LoadVector256(w + i));
            sum = Vector256.Sum(s);
            for (; i < Inputs; i++) sum += q[i] * w[i];
            return sum - 127 * _sums![output];
        }
        var total = Vector<int>.Zero;
        for (; i <= Inputs - Vector<sbyte>.Count; i += Vector<sbyte>.Count)
        {
            Vector.Widen(Unsafe.ReadUnaligned<Vector<sbyte>>((sbyte*)q + i), out var a0, out var a1);
            Vector.Widen(Unsafe.ReadUnaligned<Vector<sbyte>>(w + i), out var b0, out var b1);
            Vector.Widen(a0 * b0, out var p0, out var p1);
            Vector.Widen(a1 * b1, out var p2, out var p3);
            total += p0 + p1 + p2 + p3;
        }
        sum = Vector.Sum(total);
        for (; i < Inputs; i++) sum += (sbyte)q[i] * w[i];
        return sum;
    }

    /// <summary>
    /// A saida de maior valor entre as candidatas: a proxima palavra. So as palavras possiveis para a frase entram na
    /// conta (ver Shortlist), e nao o vocabulario inteiro.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public int Best(float* x, ReadOnlySpan<int> candidates, float* bias, byte* scratch, int never)
    {
        float by = _quantize;
        if (by == 0)
        {
            float most = 1e-6f;
            for (int i = 0; i < Inputs; i++) most = Math.Max(most, Math.Abs(x[i]));
            by = 127f / most;
        }
        float back = 1f / (by * _weightScale);
        Quantize(x, scratch, by);
        int best = -1, k = 0;
        float top = float.NegativeInfinity;
        void Consider(int id, float value)
        {
            if (value <= top || id == never) return;
            top = value;
            best = id;
        }
        if (Avx2.IsSupported)
        {
            for (; k <= candidates.Length - 4; k += 4)
            {
                int a = candidates[k], b = candidates[k + 1], c = candidates[k + 2], d = candidates[k + 3];
                var sums = Four(scratch, _weights + (long)a * Inputs, _weights + (long)b * Inputs, _weights + (long)c * Inputs, _weights + (long)d * Inputs, Inputs);
                if (AvxVnni.IsSupported) sums -= Vector128.Create(_sums![a], _sums[b], _sums[c], _sums[d]) * 127;
                var value = Sse2.ConvertToVector128Single(sums) * back + Vector128.Create(bias[a], bias[b], bias[c], bias[d]);
                Consider(a, value[0]);
                Consider(b, value[1]);
                Consider(c, value[2]);
                Consider(d, value[3]);
            }
        }
        for (; k < candidates.Length; k++) Consider(candidates[k], One(scratch, candidates[k]) * back + bias[candidates[k]]);
        return best;
    }

    /// <summary>Os pesos de uma palavra como fracionarios, multiplicados por <paramref name="by"/>: a mesma matriz serve de entrada.</summary>
    public void Embedding(int id, float by, float* into)
    {
        sbyte* w = _weights + (long)id * Inputs;
        float scale = by / _weightScale;
        for (int i = 0; i < Inputs; i++) into[i] = w[i] * scale;
    }
}
