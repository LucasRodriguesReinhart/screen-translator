using Microsoft.ML.OnnxRuntime;

namespace TelaTradutor.Core.Ocr;

/// <summary>Uma copia carregada do modelo, na placa de video ou na CPU.</summary>
public interface IModelSession : IDisposable
{
    /// <summary>Roda o modelo e entrega a saida a <paramref name="read"/>, valida so durante a chamada.</summary>
    T Run<T>(float[] input, int[] shape, OnnxModel.Reader<T> read);
}

/// <summary>
/// Cria uma sessao do modelo. <paramref name="fixedShape"/> so vale na placa de video: o
/// unico formato de entrada que a sessao vai aceitar (null = qualquer um). Existe para os
/// testes trocarem o ONNX Runtime por sessoes de mentira.
/// </summary>
public delegate IModelSession SessionFactory(bool gpu, int[]? fixedShape);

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

    /// <summary>A fabrica das sessoes de um arquivo de modelo.</summary>
    public static SessionFactory Factory(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Modelo de OCR ausente: " + path);
        // Nome de cada dimensao livre da entrada ("" nas que o modelo ja fixa), lido da
        // primeira sessao criada (a geral, sempre antes de qualquer uma de formato fixo).
        string[] dimensions = Array.Empty<string>();
        return (gpu, fixedShape) =>
        {
            using var o = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            };
            // Sem isto, as threads do ONNX ficavam girando em vazio entre uma leitura e
            // outra, disputando CPU com o jogo.
            o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
            if (gpu)
            {
                // Na placa de video a CPU so prepara os dados.
                o.IntraOpNumThreads = 2;
                o.EnableMemoryPattern = false;
                // Com todas as dimensoes conhecidas o DirectML compila o modelo inteiro uma vez so.
                for (int i = 0; fixedShape != null && i < dimensions.Length; i++)
                    if (dimensions[i].Length > 0) o.AddFreeDimensionOverrideByName(dimensions[i], fixedShape[i]);
                o.AppendExecutionProvider_DML(0);
            }
            else
            {
                // Sem a arena, a memoria dos quadros grandes volta ao sistema apos cada leitura.
                o.EnableCpuMemArena = false;
                // Deixa nucleos livres para o jogo/aplicativo em uso.
                o.IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
            }
            var session = new OrtSession(new InferenceSession(path, o));
            var input = session._session.InputMetadata[session._inputs[0]];
            if (dimensions.Length == 0)
                dimensions = input.Dimensions.Select((d, i) => d > 0 ? "" : input.SymbolicDimensions[i] ?? "").ToArray();
            // Um nome de dimensao que o modelo nao tem e ignorado sem aviso: confere.
            if (fixedShape != null && !input.Dimensions.SequenceEqual(fixedShape))
            {
                session.Dispose();
                throw new InvalidOperationException("O modelo não aceitou o formato fixo.");
            }
            return session;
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
