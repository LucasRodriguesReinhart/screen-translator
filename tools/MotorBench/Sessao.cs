using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace MotorBench;

/// <summary>
/// Sessao ONNX crua, criada com as mesmas opcoes do OnnxModel, para medir um formato de
/// entrada fora do motor. Com <c>fixa</c>, as dimensoes livres do modelo ficam presas
/// nesse formato (a sessao so aceita ele).
/// </summary>
public sealed class Sessao : IDisposable
{
    private static readonly Dictionary<string, string[]> Simbolos = new();
    private readonly InferenceSession _sessao;
    private readonly string[] _entradas, _saidas;
    private readonly RunOptions _run = new();

    public double CriacaoMs { get; }
    /// <summary>Todas as dimensoes da entrada ficaram concretas (um nome errado e ignorado sem aviso).</summary>
    public bool Fixa { get; }

    public static string Caminho(string modelo) => Path.Combine(Cfg.Modelos, modelo, "inference.onnx");

    public Sessao(string modelo, bool gpu = true, int[]? fixa = null)
    {
        var relogio = Stopwatch.StartNew();
        using var o = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
        };
        o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        // Chaves de sessao a mais, para experimentos: MOTORBENCH_CHAVES="chave=valor,chave=valor".
        foreach (var chave in (Environment.GetEnvironmentVariable("MOTORBENCH_CHAVES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            o.AddSessionConfigEntry(chave.Split('=')[0], chave.Split('=')[1]);
        if (fixa != null)
        {
            var nomes = NomesDasDimensoes(modelo);
            for (int i = 0; i < fixa.Length; i++)
                if (nomes[i].Length > 0) o.AddFreeDimensionOverrideByName(nomes[i], fixa[i]);
        }
        if (gpu)
        {
            o.IntraOpNumThreads = 2;
            o.EnableMemoryPattern = false;
            o.AppendExecutionProvider_DML(0);
        }
        else
        {
            o.EnableCpuMemArena = false;
            o.IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        }
        _sessao = new InferenceSession(Caminho(modelo), o);
        CriacaoMs = relogio.Elapsed.TotalMilliseconds;
        _entradas = new[] { _sessao.InputMetadata.Keys.First() };
        _saidas = new[] { _sessao.OutputMetadata.Keys.First() };
        Fixa = _sessao.InputMetadata[_entradas[0]].Dimensions.All(d => d > 0);
    }

    /// <summary>Nome simbolico de cada dimensao da entrada ("" nas que ja sao fixas no modelo).</summary>
    private static string[] NomesDasDimensoes(string modelo)
    {
        lock (Simbolos)
        {
            if (Simbolos.TryGetValue(modelo, out var nomes)) return nomes;
            using var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_DISABLE_ALL };
            using var s = new InferenceSession(Caminho(modelo), o);
            var meta = s.InputMetadata.Values.First();
            return Simbolos[modelo] = meta.Dimensions.Select((d, i) => d > 0 ? "" : meta.SymbolicDimensions[i] ?? "").ToArray();
        }
    }

    /// <summary>A chamada da versao 7.0: DenseTensor + NamedOnnxValue + copia da saida.</summary>
    public (float[] Data, int[] Shape) RunCopiando(float[] input, int[] shape)
    {
        var tensor = new DenseTensor<float>(input, shape);
        using var results = _sessao.Run(new[] { NamedOnnxValue.CreateFromTensor(_entradas[0], tensor) });
        var output = results[0].AsTensor<float>();
        var dims = output.Dimensions.ToArray();
        var data = output is DenseTensor<float> dense ? dense.Buffer.ToArray() : output.ToArray();
        return (data, dims);
    }

    public delegate void Leitor(ReadOnlySpan<float> dados, ReadOnlySpan<long> forma);

    /// <summary>
    /// OrtValue sobre o vetor gerenciado (sem copiar a entrada); a saida e lida na memoria
    /// nativa, valida so durante <paramref name="ler"/>.
    /// </summary>
    public void RunSemCopia(float[] input, long[] shape, Leitor ler)
    {
        using var entrada = OrtValue.CreateTensorValueFromMemory(input, shape);
        using var saidas = _sessao.Run(_run, _entradas, new[] { entrada }, _saidas);
        ler(saidas[0].GetTensorDataAsSpan<float>(), saidas[0].GetTensorTypeAndShape().Shape);
    }

    public void Dispose()
    {
        _run.Dispose();
        _sessao.Dispose();
    }
}
