using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Que palavras da lingua de destino podem sair de cada palavra da origem. Com ela o tradutor escolhe entre algumas
/// centenas de palavras a cada passo, e nao entre dezenas de milhares.
/// </summary>
internal sealed class Shortlist
{
    /// <summary>
    /// As palavras mais usadas, que podem sair sempre. O arquivo diz 50, e com tao poucas a palavra certa as vezes fica de
    /// fora e o tradutor monta uma que nao existe com os pedacos que sobraram ("a lampada aaatou"). Com 8 mil, quase toda
    /// frase sai igual a que sairia do vocabulario inteiro, em dois tercos do tempo dele.
    /// </summary>
    private const int Usual = 8000;

    private const ulong Magic = 0xF11A48D5013417F5;

    private readonly byte[] _file;
    private readonly int _always, _words, _starts, _lists, _listCount;
    private readonly bool _shared;

    /// <param name="shared">Origem e destino usam o mesmo vocabulario.</param>
    public Shortlist(byte[] file, bool shared)
    {
        _file = file;
        _shared = shared;
        if (file.Length < 48 || Long(0) != Magic) throw new InvalidDataException("Lista de palavras da tradução em formato desconhecido.");
        _always = Math.Max(Usual, checked((int)Long(16)));
        _words = checked((int)Long(32));
        _listCount = checked((int)Long(40));
        _starts = 48;
        _lists = checked(_starts + _words * 8);
        if (_words < 2 || file.Length < _lists + (long)_listCount * 4) throw new InvalidDataException("Lista de palavras da tradução incompleta.");
    }

    private ulong Long(int at) => BinaryPrimitives.ReadUInt64LittleEndian(_file.AsSpan(at));

    /// <summary>As candidatas para uma frase, em ordem crescente e sem repeticao.</summary>
    public int[] For(List<int> source, int vocabulary)
    {
        var chosen = new System.Collections.BitArray(vocabulary);
        int count = 0;
        void Add(int id)
        {
            if ((uint)id >= (uint)vocabulary || chosen[id]) return;
            chosen[id] = true;
            count++;
        }
        for (int id = 0; id < _always; id++) Add(id);
        var lists = MemoryMarshal.Cast<byte, int>(_file.AsSpan(_lists, _listCount * 4));
        foreach (int word in source)
        {
            // O proprio pedaco sempre pode sair igual: nomes, numeros e siglas.
            if (_shared) Add(word);
            if ((uint)word >= (uint)(_words - 1)) continue;
            int start = (int)Math.Min(Long(_starts + word * 8), (ulong)_listCount);
            int end = (int)Math.Min(Long(_starts + (word + 1) * 8), (ulong)_listCount);
            for (int i = start; i < end; i++) Add(lists[i]);
        }
        var result = new int[count];
        for (int id = 0, k = 0; k < count; id++) if (chosen[id]) result[k++] = id;
        return result;
    }
}
