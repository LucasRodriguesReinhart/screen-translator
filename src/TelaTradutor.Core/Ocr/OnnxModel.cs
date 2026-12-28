using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;

namespace TelaTradutor.Core.Ocr;

public enum ComputeDevice { Auto, Cpu, Gpu }

/// <summary>
/// Modelo ONNX com DirectML quando disponivel e retorno automatico para CPU.
///
/// Na placa de video ha a sessao geral, que aceita qualquer formato de entrada, e, para os
/// formatos mais usados, sessoes proprias, que so rodam um formato cada (ver
/// <see cref="ShapePlan"/>). Nenhuma sessao e criada durante uma leitura: so em
/// <see cref="Tend"/>, em segundo plano. Medido e descartado: fixar as dimensoes no modelo
/// (AddFreeDimensionOverrideByName) deixa a sessao propria de 2 a 10 ms mais rapida por
/// linha, mas segura outra copia dos pesos na RAM (uns 240 MB por sessao, contra 135).
/// </summary>
public sealed class OnnxModel : IDisposable
{
    /// <summary>Le a saida direto da memoria do ONNX Runtime, valida so durante a chamada.</summary>
    public delegate T Reader<T>(ReadOnlySpan<float> data, ReadOnlySpan<long> shape);

    private readonly SessionFactory _create;
    private IModelSession _session;
    private readonly Dictionary<long, IModelSession> _own = new();
    private readonly ShapePlan _plan;
    private readonly int _ownSlots;
    private readonly Func<long> _freeMb;
    private readonly object _gate = new();
    private Task _tending = Task.CompletedTask;
    private ModelWork _work;
    private bool _disposed;

    public bool UsingGpu { get; private set; }
    public string? GpuFailure { get; private set; }

    /// <summary>Trabalho acumulado desde a criacao (rodar e ler a saida).</summary>
    public ModelWork Work { get { lock (_gate) return _work; } }

    /// <summary>O modelo esta na placa de video e pode manter sessoes proprias.</summary>
    public bool Pooled => UsingGpu && _ownSlots > 0;

    /// <summary>Para o diagnostico: os formatos de entrada que rodam sem recompilar.</summary>
    public string Sessions { get { lock (_gate) return UsingGpu ? _plan.Describe() : "CPU"; } }

    /// <param name="ownSlots">Quantas sessoes proprias o modelo pode manter na placa de video.</param>
    /// <param name="sessions">Troca as sessoes de verdade, nos testes.</param>
    public OnnxModel(string path, ComputeDevice device, int ownSlots = 0, Func<SessionFactory, SessionFactory>? sessions = null)
        : this(sessions?.Invoke(OrtSession.Factory(path)) ?? OrtSession.Factory(path), device, ownSlots, VideoMemory.SlackMb) { }

    /// <param name="freeMb">Folga de memoria de video em MB (ver <see cref="VideoMemory"/>).</param>
    public OnnxModel(SessionFactory create, ComputeDevice device, int ownSlots, Func<long> freeMb)
    {
        _freeMb = freeMb;
        _create = create;
        _ownSlots = ownSlots;
        _plan = new ShapePlan(ownSlots);
        IModelSession? session = null;
        if (device != ComputeDevice.Cpu)
        {
            try
            {
                session = create(true);
                UsingGpu = true;
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException)
            {
                GpuFailure = ex.Message;
            }
        }
        _session = session ?? create(false);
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
            if (_own.TryGetValue(ShapePlan.Key(shape), out var own))
            {
                try
                {
                    return Timed(own, input, shape, read, slow: false);
                }
                catch (OnnxRuntimeException)
                {
                    // So a sessao propria sai de cena: o formato volta para a sessao geral.
                    DropOwn(shape);
                    _plan.Failed(shape, Environment.TickCount64);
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
                foreach (var session in _own.Values) session.Dispose();
                _own.Clear();
                _session.Dispose();
                _session = _create(false);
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
    /// arrumacao que o uso recente pede (sessao propria para o formato mais pedido,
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

    private void DropOwn(int[] shape)
    {
        if (!_own.Remove(ShapePlan.Key(shape), out var session)) return;
        session.Dispose();
        _plan.Removed(shape);
    }

    private void Arrange(ShapePlan.Decision next)
    {
        // Sai a menos usada antes de entrar a nova: as duas juntas passariam do limite de memoria.
        if (next.Evict != null)
            lock (_gate) DropOwn(next.Evict);
        if (next.Job == ShapePlan.Job.Drop) return;
        var shape = next.Shape!;
        bool own = next.Job == ShapePlan.Job.AddOwn;
        IModelSession? session = null;
        try
        {
            session = _create(true);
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
            // Marcado para nao tentar de novo a cada pausa da tela, so de tempos em tempos.
            if (session == null) _plan.Failed(shape, Environment.TickCount64);
            else if (_disposed || !UsingGpu) session.Dispose();
            else if (own)
            {
                _own[ShapePlan.Key(shape)] = session;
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
            foreach (var session in _own.Values) session.Dispose();
            _own.Clear();
            _session.Dispose();
        }
    }
}
