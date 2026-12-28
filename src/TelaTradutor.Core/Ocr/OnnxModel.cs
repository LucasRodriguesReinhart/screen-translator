using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;

namespace TelaTradutor.Core.Ocr;

public enum ComputeDevice { Auto, Cpu, Gpu }

/// <summary>
/// Modelo ONNX com DirectML quando disponivel e retorno automatico para CPU.
///
/// Na placa de video ha a sessao geral, que aceita qualquer formato de entrada, e, para os
/// formatos mais usados, sessoes de formato fixo (ver <see cref="ShapePlan"/>). Nenhuma
/// sessao e criada durante uma leitura: so em <see cref="Tend"/>, em segundo plano.
/// </summary>
public sealed class OnnxModel : IDisposable
{
    /// <summary>Le a saida direto da memoria do ONNX Runtime, valida so durante a chamada.</summary>
    public delegate T Reader<T>(ReadOnlySpan<float> data, ReadOnlySpan<long> shape);

    private readonly SessionFactory _create;
    private IModelSession _session;
    private readonly Dictionary<long, IModelSession> _fixed = new();
    private readonly ShapePlan _plan;
    private readonly int _fixedSlots;
    private readonly Func<long> _freeMb;
    private readonly object _gate = new();
    private Task _tending = Task.CompletedTask;
    private ModelWork _work;
    private bool _disposed;

    public bool UsingGpu { get; private set; }
    public string? GpuFailure { get; private set; }

    /// <summary>Trabalho acumulado desde a criacao (rodar e ler a saida).</summary>
    public ModelWork Work { get { lock (_gate) return _work; } }

    /// <summary>O modelo esta na placa de video e pode manter sessoes de formato fixo.</summary>
    public bool Pooled => UsingGpu && _fixedSlots > 0;

    /// <summary>Para o diagnostico: os formatos de entrada que rodam sem recompilar.</summary>
    public string Sessions { get { lock (_gate) return UsingGpu ? _plan.Describe() : "CPU"; } }

    /// <param name="fixedSlots">Quantas sessoes de formato fixo o modelo pode manter na placa de video.</param>
    public OnnxModel(string path, ComputeDevice device, int fixedSlots = 0)
        : this(OrtSession.Factory(path), device, fixedSlots, VideoMemory.FreeMb) { }

    /// <param name="freeMb">Folga de memoria de video em MB (ver <see cref="VideoMemory"/>).</param>
    public OnnxModel(SessionFactory create, ComputeDevice device, int fixedSlots, Func<long> freeMb)
    {
        _freeMb = freeMb;
        _create = create;
        _fixedSlots = fixedSlots;
        _plan = new ShapePlan(fixedSlots);
        IModelSession? session = null;
        if (device != ComputeDevice.Cpu)
        {
            try
            {
                session = create(true, null);
                UsingGpu = true;
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException)
            {
                GpuFailure = ex.Message;
            }
        }
        _session = session ?? create(false, null);
    }

    /// <summary>
    /// Estas linhas, todas com o formato <paramref name="shape"/> (uma linha), devem rodar
    /// uma a uma? Sim quando ha caminho rapido para ele. Se nao ha, fica anotado o pedido:
    /// os formatos mais pedidos ganham sessao propria em <see cref="Tend"/>, a nao ser os
    /// grandes demais para isso (<paramref name="mayOwn"/> falso).
    /// </summary>
    public bool OneByOne(int[] shape, int lines, bool mayOwn = true)
    {
        lock (_gate) return UsingGpu && _plan.OneByOne(shape, lines, mayOwn);
    }

    public T Run<T>(float[] input, int[] shape, Reader<T> read)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_fixed.TryGetValue(ShapePlan.Key(shape), out var own))
            {
                try
                {
                    return Timed(own, input, shape, read, slow: false);
                }
                catch (OnnxRuntimeException)
                {
                    // So a sessao propria sai de cena: o formato volta para a sessao geral.
                    DropFixed(shape);
                    _plan.Failed(shape);
                }
            }
            try
            {
                return Timed(_session, input, shape, read, UsingGpu && _plan.RanGeneral(shape, Environment.TickCount64));
            }
            catch (OnnxRuntimeException ex) when (UsingGpu)
            {
                // Falha do driver ou memoria de video: continua em CPU.
                GpuFailure = ex.Message;
                foreach (var session in _fixed.Values) session.Dispose();
                _fixed.Clear();
                _session.Dispose();
                _session = _create(false, null);
                UsingGpu = false;
                return Timed(_session, input, shape, read, slow: false);
            }
        }
    }

    private T Timed<T>(IModelSession session, float[] input, int[] shape, Reader<T> read, bool slow)
    {
        long start = Stopwatch.GetTimestamp(), ran = 0;
        var result = session.Run(input, shape, (data, dims) =>
        {
            ran = Stopwatch.GetTimestamp();
            return read(data, dims);
        });
        _work.RunMs += Stopwatch.GetElapsedTime(start, ran).TotalMilliseconds;
        _work.DecodeMs += Stopwatch.GetElapsedTime(ran).TotalMilliseconds;
        _work.Runs++;
        if (slow) _work.SlowRuns++;
        return result;
    }

    /// <summary>
    /// Para chamar com a tela calma: faz, em segundo plano e uma de cada vez, a proxima
    /// arrumacao que o uso recente pede (sessao de formato fixo para o formato mais pedido,
    /// ou outro formato guardado pela sessao geral). As leituras continuam enquanto isso.
    /// </summary>
    public Task Tend()
    {
        lock (_gate)
        {
            if (!_tending.IsCompleted) return _tending;
            var next = _disposed || !UsingGpu ? default : _plan.Next(Environment.TickCount64, _freeMb());
            return next.Job == ShapePlan.Job.None ? Task.CompletedTask : _tending = Task.Run(() => Arrange(next));
        }
    }

    private void DropFixed(int[] shape)
    {
        if (!_fixed.Remove(ShapePlan.Key(shape), out var session)) return;
        session.Dispose();
        _plan.Removed(shape);
    }

    private void Arrange(ShapePlan.Decision next)
    {
        // Sai a menos usada antes de entrar a nova: as duas juntas passariam do limite de memoria.
        if (next.Evict != null)
            lock (_gate) DropFixed(next.Evict);
        if (next.Job == ShapePlan.Job.Drop) return;
        var shape = next.Shape!;
        bool own = next.Job == ShapePlan.Job.AddFixed;
        IModelSession? session = null;
        try
        {
            session = _create(true, own ? shape : null);
            // A primeira execucao e a que compila: fica feita aqui, fora de qualquer leitura.
            session.Run(new float[shape.Aggregate(1, (a, b) => a * b)], shape, (data, dims) => 0);
        }
        catch (Exception)
        {
            // Qualquer que seja o motivo (memoria de video curta, por exemplo), e so um atalho
            // que nao saiu: o formato segue na sessao geral, como antes.
            session?.Dispose();
            session = null;
        }
        lock (_gate)
        {
            // Marcado para nao tentar de novo a cada pausa da tela.
            if (session == null) _plan.Failed(shape);
            else if (_disposed || !UsingGpu) session.Dispose();
            else if (own)
            {
                _fixed[ShapePlan.Key(shape)] = session;
                _plan.Added(shape);
            }
            else
            {
                // A sessao geral antiga leva embora a reserva de memoria que tinha crescido.
                _session.Dispose();
                _session = session;
                _plan.Reseated(shape);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var session in _fixed.Values) session.Dispose();
            _fixed.Clear();
            _session.Dispose();
        }
    }
}
