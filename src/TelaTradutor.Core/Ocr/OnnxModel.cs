using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace TelaTradutor.Core.Ocr;

public enum ComputeDevice { Auto, Cpu, Gpu }

/// <summary>Sessao ONNX com DirectML quando disponivel e retorno automatico para CPU.</summary>
public sealed class OnnxModel : IDisposable
{
    private InferenceSession _session;
    private readonly string _path;
    private readonly object _gate = new();
    private bool _disposed;

    public bool UsingGpu { get; private set; }
    public string? GpuFailure { get; private set; }

    static OnnxModel() => PreloadDirectML();

    /// <summary>
    /// O Windows 10 tem um DirectML.dll antigo em System32, que o ONNX Runtime
    /// pegaria quando o nosso nao esta ao lado do .exe (publicacao em arquivo unico,
    /// em que as DLLs nativas sao extraidas para outra pasta). Carregar antes, pelo
    /// caminho completo, garante a versao empacotada.
    /// </summary>
    private static void PreloadDirectML()
    {
        var folders = (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Prepend(AppContext.BaseDirectory);
        var system = Environment.SystemDirectory;
        foreach (var folder in folders)
        {
            if (folder.StartsWith(system, StringComparison.OrdinalIgnoreCase)) continue;
            var candidate = Path.Combine(folder, "DirectML.dll");
            if (File.Exists(candidate) && System.Runtime.InteropServices.NativeLibrary.TryLoad(candidate, out _)) return;
        }
    }

    public OnnxModel(string path, ComputeDevice device)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Modelo de OCR ausente: " + path);
        _path = path;
        if (device != ComputeDevice.Cpu)
        {
            try
            {
                using var o = Options();
                // Na placa de video a CPU so prepara os dados: sem isto, as threads do ONNX
                // ficavam girando em vazio entre uma leitura e outra, disputando CPU com o jogo.
                o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
                o.IntraOpNumThreads = 2;
                o.EnableMemoryPattern = false;
                o.AppendExecutionProvider_DML(0);
                _session = new InferenceSession(path, o);
                UsingGpu = true;
                return;
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException)
            {
                GpuFailure = ex.Message;
            }
        }
        _session = CpuSession();
    }

    private static SessionOptions Options() => new()
    {
        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
        LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
    };

    private InferenceSession CpuSession()
    {
        using var o = Options();
        // Sem a arena, a memoria dos quadros grandes volta ao sistema apos cada leitura.
        o.EnableCpuMemArena = false;
        // Deixa nucleos livres para o jogo/aplicativo em uso.
        o.IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        return new InferenceSession(_path, o);
    }

    public (float[] Data, int[] Shape) Run(float[] input, int[] shape)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                return RunCore(input, shape);
            }
            catch (OnnxRuntimeException ex) when (UsingGpu)
            {
                // Falha do driver ou memoria de video: continua em CPU.
                GpuFailure = ex.Message;
                _session.Dispose();
                _session = CpuSession();
                UsingGpu = false;
                return RunCore(input, shape);
            }
        }
    }

    private (float[], int[]) RunCore(float[] input, int[] shape)
    {
        var tensor = new DenseTensor<float>(input, shape);
        var name = _session.InputMetadata.Keys.First();
        using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(name, tensor) });
        var output = results[0].AsTensor<float>();
        var dims = output.Dimensions.ToArray();
        var data = output is DenseTensor<float> dense ? dense.Buffer.ToArray() : output.ToArray();
        return (data, dims);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _session.Dispose();
        }
    }
}
