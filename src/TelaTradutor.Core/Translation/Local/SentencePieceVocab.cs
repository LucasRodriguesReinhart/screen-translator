using System.Globalization;
using System.Text;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Vocabulario do SentencePiece (modelo "unigram"): parte o texto nos pedacos que o tradutor conhece e junta a
/// resposta de volta. Letra que nao esta no vocabulario vai byte a byte, e assim nomes raros nao se perdem.
/// </summary>
internal sealed class SentencePieceVocab
{
    public const int End = 0, Unknown = 1;
    public const char Space = '\u2581';

    private readonly string[] _pieces;
    private readonly float[] _scores;
    private readonly int[] _bytes = new int[256];
    /// <summary>Valor do byte de cada pedaco "&lt;0xNN&gt;", ou -1.</summary>
    private readonly short[] _byteOf;
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _index;
    private readonly int _longest;
    private readonly float _unknownScore;

    public int Count => _pieces.Length;
    public string Piece(int id) => _pieces[id];
    public bool StartsWord(int id) => _pieces[id].StartsWith(Space);
    /// <summary>O pedaco com este texto exato; Unknown se nao ha.</summary>
    public int Find(string piece) => _index.TryGetValue(piece, out int id) ? id : Unknown;

    public SentencePieceVocab(ReadOnlySpan<byte> model)
    {
        var pieces = new List<(string Text, float Score, int Kind)>(32_000);
        while (!model.IsEmpty)
        {
            var (field, wire) = Tag(ref model);
            if (field == 1 && wire == 2) pieces.Add(Piece(Block(ref model)));
            else Skip(ref model, wire);
        }
        if (pieces.Count < 260) throw new InvalidDataException("Vocabulário de tradução vazio.");

        _pieces = new string[pieces.Count];
        _scores = new float[pieces.Count];
        _byteOf = new short[pieces.Count];
        Array.Fill(_bytes, Unknown);
        Array.Fill(_byteOf, (short)-1);
        var index = new Dictionary<string, int>(pieces.Count, StringComparer.Ordinal);
        float lowest = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            var (text, score, kind) = pieces[i];
            _pieces[i] = text;
            _scores[i] = score;
            if (kind == 6)
            {
                byte value = byte.Parse(text.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                _bytes[value] = i;
                _byteOf[i] = value;
            }
            else if (kind == 1)
            {
                index[text] = i;
                _longest = Math.Max(_longest, text.Length);
                lowest = Math.Min(lowest, score);
            }
        }
        _index = index.GetAlternateLookup<ReadOnlySpan<char>>();
        _unknownScore = lowest - 10;
    }

    private static ulong Varint(ref ReadOnlySpan<byte> data)
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (data.IsEmpty) break;
            byte b = data[0];
            data = data[1..];
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }
        throw new InvalidDataException("Vocabulário de tradução incompleto.");
    }

    private static (int Field, int Wire) Tag(ref ReadOnlySpan<byte> data)
    {
        ulong tag = Varint(ref data);
        return ((int)(tag >> 3), (int)(tag & 7));
    }

    private static ReadOnlySpan<byte> Block(ref ReadOnlySpan<byte> data)
    {
        ulong length = Varint(ref data);
        if (length > (ulong)data.Length) throw new InvalidDataException("Vocabulário de tradução incompleto.");
        var block = data[..(int)length];
        data = data[(int)length..];
        return block;
    }

    private static void Skip(ref ReadOnlySpan<byte> data, int wire)
    {
        int bytes = wire switch { 1 => 8, 5 => 4, _ => 0 };
        if (wire == 0) Varint(ref data);
        else if (wire == 2) Block(ref data);
        else if (bytes == 0 || bytes > data.Length) throw new InvalidDataException("Vocabulário de tradução incompleto.");
        else data = data[bytes..];
    }

    private static (string, float, int) Piece(ReadOnlySpan<byte> data)
    {
        string text = "";
        float score = 0;
        int kind = 1;
        while (!data.IsEmpty)
        {
            var (field, wire) = Tag(ref data);
            if (field == 1 && wire == 2) text = Encoding.UTF8.GetString(Block(ref data));
            else if (field == 2 && wire == 5 && data.Length >= 4)
            {
                score = BitConverter.ToSingle(data[..4]);
                data = data[4..];
            }
            else if (field == 3 && wire == 0) kind = (int)Varint(ref data);
            else Skip(ref data, wire);
        }
        return (text, score, kind);
    }

    /// <summary>Mesma limpeza do treino (NFKC, sem caracteres de controle, um espaco so entre palavras).</summary>
    private static string Clean(string text)
    {
        // O treino deixou o "～" do japones como esta.
        var normal = string.Join('～', text.Split('～').Select(t => t.Normalize(NormalizationForm.FormKC)));
        var clean = new StringBuilder(normal.Length + 1);
        bool pending = true;
        foreach (var rune in normal.EnumerateRunes())
        {
            bool control = Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate;
            if (Rune.IsWhiteSpace(rune) || rune.Value is Space or 0x200B) pending = true;
            else if (!control)
            {
                if (pending) clean.Append(Space);
                pending = false;
                clean.Append(rune.ToString());
            }
        }
        return clean.ToString();
    }

    /// <summary>Os pedacos do texto, com o fim de frase no final.</summary>
    public List<int> Encode(string text)
    {
        var clean = Clean(text);
        int n = clean.Length;
        var best = new float[n + 1];
        var from = new int[n + 1];
        var piece = new int[n + 1];
        Array.Fill(best, float.NegativeInfinity);
        best[0] = 0;
        for (int i = 0; i < n; i++)
        {
            if (float.IsNegativeInfinity(best[i])) continue;
            int one = char.IsHighSurrogate(clean[i]) && i + 1 < n ? 2 : 1;
            bool known = false;
            int most = Math.Min(_longest, n - i);
            for (int length = 1; length <= most; length++)
            {
                if (!_index.TryGetValue(clean.AsSpan(i, length), out int id)) continue;
                known |= length == one;
                Offer(i, i + length, best[i] + _scores[id], id);
            }
            if (!known) Offer(i, i + one, best[i] + _unknownScore, Unknown);
        }

        var ids = new List<int>(n / 3 + 4);
        for (int at = n; at > 0; at = from[at])
        {
            if (piece[at] != Unknown) { ids.Add(piece[at]); continue; }
            var bytes = Encoding.UTF8.GetBytes(clean[from[at]..at]);
            for (int b = bytes.Length - 1; b >= 0; b--) ids.Add(_bytes[bytes[b]]);
        }
        ids.Reverse();
        ids.Add(End);
        return ids;

        void Offer(int start, int end, float score, int id)
        {
            if (score <= best[end]) return;
            best[end] = score;
            from[end] = start;
            piece[end] = id;
        }
    }

    public string Decode(IReadOnlyList<int> ids)
    {
        var text = new StringBuilder(ids.Count * 5);
        var bytes = new List<byte>();
        foreach (int id in ids)
        {
            if (id == End) break;
            if (_byteOf[id] >= 0) { bytes.Add((byte)_byteOf[id]); continue; }
            Flush();
            if (id != Unknown) text.Append(_pieces[id]);
        }
        Flush();
        return text.Replace(Space, ' ').ToString().Trim();

        void Flush()
        {
            if (bytes.Count == 0) return;
            text.Append(Encoding.UTF8.GetString(bytes.ToArray()));
            bytes.Clear();
        }
    }
}
