using System.Buffers.Binary;
using System.Text;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Quanto um texto de letras latinas se parece com cada lingua: a soma dos pesos dos pedacos das palavras dele, de duas a
/// quatro letras, e das palavras inteiras. Os pesos foram aprendidos com frases curtas de 11 linguas (tools/linguas); o
/// arquivo e o mesmo do app de celular.
/// </summary>
internal static class Tongues
{
    private const int Buckets = 1 << 15;

    public static readonly string[] Codes;
    private static readonly byte[] File;
    private static readonly int Weights;
    private static readonly float[] Bias;
    private static readonly float Unit;

    static Tongues()
    {
        File = Resource("linguas.bin");
        int count = File[4], at = 5 + count * 2;
        Codes = Enumerable.Range(0, count).Select(i => Encoding.ASCII.GetString(File, 5 + i * 2, 2).Trim()).ToArray();
        float Next() { at += 4; return BinaryPrimitives.ReadSingleLittleEndian(File.AsSpan(at - 4)); }
        Unit = Next();
        Bias = new float[count];
        for (int i = 0; i < count; i++) Bias[i] = Next();
        Weights = at;
    }

    internal static byte[] Resource(string name)
    {
        using var stream = typeof(Tongues).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name);
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    /// <summary>As palavras que contam: so letras, em minusculas.</summary>
    public static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        void Close()
        {
            var done = word.ToString().Trim('\'');
            if (done.Length > 0) words.Add(done);
            word.Clear();
        }
        foreach (var piece in text.ToLowerInvariant().Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            // Um endereco, o nome de um perfil ou de uma comunidade nao estao em lingua nenhuma.
            if (piece.AsSpan().IndexOfAny("/@#_") >= 0) continue;
            foreach (char c in piece)
                if (char.IsLetter(c)) word.Append(c);
                else if (c is '\'' or '’') word.Append('\'');
                else Close();
            Close();
        }
        return words;
    }

    /// <summary>A chance de cada lingua, na ordem de <see cref="Codes"/>; null sem nenhuma palavra.</summary>
    public static float[]? Chances(List<string> words)
    {
        if (words.Count == 0) return null;
        var sums = new int[Codes.Length];
        int parts = 0;
        void Add(ReadOnlySpan<char> text)
        {
            uint hash = 0x811C9DC5;
            foreach (char c in text) hash = unchecked((hash ^ c) * 16777619);
            int bucket = (int)((hash ^ (hash >> 15)) & (Buckets - 1));
            for (int l = 0; l < sums.Length; l++) sums[l] += (sbyte)File[Weights + l * Buckets + bucket];
            parts++;
        }
        foreach (var word in words)
        {
            var whole = $"<{word}>";
            Add(whole);
            if (word.Length < 2) continue;
            for (int n = 2; n <= 4 && n < whole.Length; n++)
                for (int i = 0; i + n <= whole.Length; i++) Add(whole.AsSpan(i, n));
        }
        var scores = new float[sums.Length];
        for (int i = 0; i < scores.Length; i++) scores[i] = sums[i] * Unit / MathF.Sqrt(parts) + Bias[i];
        float top = scores.Max(), all = 0;
        for (int i = 0; i < scores.Length; i++) all += scores[i] = MathF.Exp(scores[i] - top);
        for (int i = 0; i < scores.Length; i++) scores[i] /= all;
        return scores;
    }
}
