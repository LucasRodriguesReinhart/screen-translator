using Microsoft.ML.OnnxRuntime;

namespace TelaTradutor.Core.Ocr;

/// <summary>Uma copia carregada do modelo, na placa de video ou na CPU.</summary>
public interface IModelSession : IDisposable
{
    /// <summary>Roda o modelo e entrega a saida a <paramref name="read"/>, valida so durante a chamada.</summary>
    T Run<T>(float[] input, int[] shape, OnnxModel.Reader<T> read);
}

/// <summary>
/// Cria uma sessao do modelo. Existe para os testes trocarem o ONNX Runtime por sessoes de mentira.
/// </summary>
public delegate IModelSession SessionFactory(bool gpu);

/// <summary>Sessao de verdade, do ONNX Runtime.</summary>
internal sealed class OrtSession : IModelSession
{
    private readonly InferenceSession _session;
    private readonly string[] _inputs, _outputs;
    private readonly RunOptions _run = new();

    static OrtSession() => PreloadDirectML();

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

    private OrtSession(InferenceSession session)
    {
        _session = session;
        _inputs = new[] { session.InputMetadata.Keys.First() };
        _outputs = new[] { session.OutputMetadata.Keys.First() };
    }

    /// <summary>Quantos nucleos a leitura pode ocupar no processador: metade, para o jogo ou o navegador nao parar.</summary>
    public static int Cores => Math.Clamp(Environment.ProcessorCount / 2, 1, 8);

    /// <summary>A fabrica das sessoes de um arquivo de modelo.</summary>
    /// <param name="many">No processador, quem chama roda varias entradas ao mesmo tempo: cada uma fica com um nucleo so.</param>
    public static SessionFactory Factory(string path, bool many = false)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Modelo de OCR ausente: " + path);
        return gpu =>
        {
            using var o = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            };
            if (gpu)
            {
                // Sem isto, as threads do ONNX ficavam girando em vazio entre uma leitura e
                // outra, disputando CPU com o jogo.
                o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
                // Na placa de video a CPU so prepara os dados.
                o.IntraOpNumThreads = 2;
                o.EnableMemoryPattern = false;
                o.AppendExecutionProvider_DML(0);
            }
            else
            {
                // Sem a arena, a memoria dos quadros grandes volta ao sistema apos cada leitura.
                o.EnableCpuMemArena = false;
                o.IntraOpNumThreads = many ? 1 : Cores;
                // Durante a leitura as threads esperam girando (medido: 10 a 25% mais rapido); acabou, param na hora.
                o.AddSessionConfigEntry("session.force_spinning_stop", "1");
            }
            return new OrtSession(new InferenceSession(path, o));
        };
    }

    public T Run<T>(float[] input, int[] shape, OnnxModel.Reader<T> read)
    {
        // Sem copias: a entrada e o proprio vetor, e a saida e lida onde o ONNX Runtime a deixou
        // (medido: 1 a 2,5 ms a menos por linha lida e nenhum vetor grande novo por execucao).
        using var value = OrtValue.CreateTensorValueFromMemory(input, Array.ConvertAll(shape, d => (long)d));
        using var results = _session.Run(_run, _inputs, new[] { value }, _outputs);
        return read(results[0].GetTensorDataAsSpan<float>(), results[0].GetTensorTypeAndShape().Shape);
    }

    public void Dispose()
    {
        _session.Dispose();
        _run.Dispose();
    }
}
