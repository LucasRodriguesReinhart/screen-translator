using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Arquivo de pesos do Marian, como a Mozilla publica para o Firefox ("intgemm.alphas"). Fica mapeado: os pesos sao
/// lidos direto do disco conforme o uso, sem copia, e o Windows pode devolver essa memoria quando faltar.
/// </summary>
internal sealed unsafe class MarianFile : IDisposable
{
    public readonly record struct Tensor(nint Data, int Rows, int Cols, long Bytes, ulong Type);

    private const ulong Int8 = 0x4101, Float32 = 0x404;

    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte* _start;
    private readonly Dictionary<string, Tensor> _tensors = new(StringComparer.Ordinal);

    public string Config { get; }

    public MarianFile(string path)
    {
        long length = new FileInfo(path).Length;
        _map = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _start);
        try { Config = Parse(length); }
        catch { Dispose(); throw; }
    }

    private string Parse(long length)
    {
        long at = 0;
        long Take(long bytes)
        {
            if (bytes < 0 || at + bytes > length) throw new InvalidDataException("Arquivo de tradução incompleto.");
            long here = at;
            at += bytes;
            return here;
        }
        ulong ReadLong() => *(ulong*)(_start + Take(8));

        if (ReadLong() != 1) throw new InvalidDataException("Arquivo de tradução em formato desconhecido.");
        ulong count = ReadLong();
        if (count is 0 or > 4096) throw new InvalidDataException("Arquivo de tradução em formato desconhecido.");

        var headers = new (long Name, ulong Type, long Dims, long Bytes)[count];
        for (int i = 0; i < headers.Length; i++) headers[i] = ((long)ReadLong(), ReadLong(), (long)ReadLong(), (long)ReadLong());
        var names = new string[count];
        for (int i = 0; i < names.Length; i++)
        {
            long bytes = headers[i].Name;
            names[i] = Encoding.UTF8.GetString(_start + Take(bytes), (int)Math.Max(0, bytes - 1));
        }
        var shapes = new (int Rows, int Cols)[count];
        for (int i = 0; i < shapes.Length; i++)
        {
            long dims = headers[i].Dims;
            var shape = (int*)(_start + Take(dims * 4));
            shapes[i] = dims switch { 0 => (1, 1), 1 => (1, shape[0]), 2 => (shape[0], shape[1]), _ => throw new InvalidDataException("Arquivo de tradução em formato desconhecido.") };
        }
        Take((long)ReadLong());

        string config = "";
        for (int i = 0; i < names.Length; i++)
        {
            byte* data = _start + Take(headers[i].Bytes);
            if (names[i].StartsWith("special:", StringComparison.Ordinal)) config = Encoding.UTF8.GetString(data, (int)headers[i].Bytes).TrimEnd('\0');
            else _tensors[names[i]] = new Tensor((nint)data, shapes[i].Rows, shapes[i].Cols, headers[i].Bytes, headers[i].Type);
        }
        return config;
    }

    public bool Has(string name) => _tensors.ContainsKey(name);

    private Tensor Get(string name, ulong type, long bytes) =>
        !_tensors.TryGetValue(name, out var t) || t.Type != type || t.Bytes < bytes * t.Rows * t.Cols
            ? throw new InvalidDataException($"Arquivo de tradução sem a parte \"{name}\".") : t;

    /// <summary>Vetor de fracionarios (desvios e normalizacoes).</summary>
    public float* Floats(string name, int length)
    {
        var t = Get(name, Float32, sizeof(float));
        if (t.Rows * t.Cols != length) throw new InvalidDataException($"Arquivo de tradução com medida errada em \"{name}\".");
        return (float*)t.Data;
    }

    /// <summary>
    /// Matriz de inteiros de 8 bits. O arquivo a guarda ja virada, com os pesos de cada saida em sequencia, e a escala
    /// logo depois do ultimo peso.
    /// </summary>
    public Int8Matrix Matrix(string name, string? alpha, bool turned = true)
    {
        var t = Get(name, Int8, 1);
        long weights = (long)t.Rows * t.Cols;
        if (t.Bytes < weights + sizeof(float)) throw new InvalidDataException($"Arquivo de tradução com medida errada em \"{name}\".");
        float scale = *(float*)(t.Data + (nint)weights);
        return new Int8Matrix((sbyte*)t.Data, turned ? t.Rows : t.Cols, turned ? t.Cols : t.Rows, alpha == null ? 0 : *Floats(alpha, 1), scale);
    }

    public void Dispose()
    {
        if (_start != null) _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _map.Dispose();
    }
}
