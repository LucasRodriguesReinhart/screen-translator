using System.Runtime.InteropServices;
using Vortice.DXGI;

namespace TelaTradutor.Core;

/// <summary>
/// Memoria livre da placa de video. Ha duas medidas, e nenhuma basta sozinha:
/// - a de verdade: o total que o DXGI informa menos o que TODOS os programas ocupam, do contador do Windows "GPU Adapter
///   Memory" (o do Gerenciador de Tarefas). E a unica que ve o jogo e o servidor da IA, que e outro processo;
/// - o orcamento que o Windows da a este programa (QueryVideoMemoryInfo): so conta o uso do proprio processo, mas
///   encolhe quando o Windows decide que ele tem de ceder.
/// </summary>
public static partial class VideoMemory
{
    public sealed record Reading(string Adapter, long Total, long Used)
    {
        public long Free => Math.Max(0, Total - Used);
    }

    /// <summary>Bytes livres, ou null quando o Windows nao diz.</summary>
    public static long? Free() => Read()?.Free;

    /// <summary>
    /// Isto fica livre para os outros: abaixo, a leitura devolve as sessoes a mais dela. Menor que os 500 MB em que o
    /// servidor da IA desce, para um nao subir com a memoria que o outro acabou de soltar.
    /// </summary>
    public const int KeepFreeMb = 256;
    private const int SlackAgeMs = 10_000;
    /// <summary>Medida mais velha que isto (a leitura ficou desligada, por exemplo) nao diz nada sobre agora.</summary>
    private const int SlackUselessMs = 30_000;
    private static long _slack, _slackAt = long.MinValue / 2;
    private static int _measuring, _epoch;

    /// <summary>
    /// A folga da leitura em MB: a menor das duas medidas. Negativa = falta memoria. Volta na hora com a ultima medida
    /// (de ate uns 10 segundos) e pede a proxima em segundo plano; antes da primeira, ou se a ultima ficou velha, 0: sem saber
    /// da folga, nada de sessao a mais, nem a menos.
    /// </summary>
    public static long SlackMb()
    {
        long age = Environment.TickCount64 - Volatile.Read(ref _slackAt);
        if (age > SlackAgeMs && Interlocked.Exchange(ref _measuring, 1) == 0)
            _ = Task.Run(() =>
            {
                try { MeasureSlackMb(); }
                finally { Volatile.Write(ref _measuring, 0); }
            });
        return age > SlackUselessMs ? 0 : Volatile.Read(ref _slack);
    }

    /// <summary>O uso da placa acabou de mudar por aqui: a ultima medida nao vale mais.</summary>
    public static void Outdated()
    {
        Interlocked.Increment(ref _epoch);
        Volatile.Write(ref _slackAt, long.MinValue / 2);
    }

    /// <summary>O mesmo, medido agora.</summary>
    public static long MeasureSlackMb()
    {
        long slack = 0;
        int epoch = Volatile.Read(ref _epoch);
        try
        {
            // A placa que o DirectML usa: a de indice 0. Procurada de novo a cada medida (0,1 ms), porque a ordem muda
            // com o programa aberto: monitor principal em outra placa, driver reiniciado.
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            using var first = factory.EnumAdapters1(0, out var found).Success ? found : null;
            using var adapter = first?.QueryInterfaceOrNull<IDXGIAdapter3>();
            if (adapter != null)
            {
                var info = adapter.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
                var about = adapter.Description1;
                long total = (long)(ulong)about.DedicatedVideoMemory;
                // Placa integrada: a memoria "local" dela e a do computador, que o contador da memoria dedicada nao ve.
                long? used = (long)info.Budget > total ? null : DedicatedUsage(Instance(about.Luid.HighPart, about.Luid.LowPart));
                slack = Slack((long)info.Budget - (long)info.CurrentUsage, total - used);
            }
        }
        catch (Exception ex) when (IsMissing(ex)) { }
        // O uso mudou no meio da medida: fica para a proxima.
        if (epoch == Volatile.Read(ref _epoch))
        {
            Volatile.Write(ref _slack, slack);
            Volatile.Write(ref _slackAt, Environment.TickCount64);
        }
        return slack;
    }

    /// <param name="ofBudget">Bytes que faltam para o orcamento deste programa; negativo = passou dele.</param>
    /// <param name="free">Bytes livres de verdade na placa; null = nao se sabe.</param>
    public static long Slack(long ofBudget, long? free) => Math.Min(ofBudget >> 20, free is { } f ? (f >> 20) - KeepFreeMb : long.MaxValue);

    private static string Instance(int high, uint low) => $"luid_0x{high:X8}_0x{low:X8}_";

    private static bool IsMissing(Exception ex) => ex is SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException;

    /// <summary>
    /// A placa com mais memoria propria: e a que o llama.cpp chama de Vulkan0 num computador com uma placa so, ou com ela
    /// e a integrada. Uns 30 ms; chamar fora da thread da interface.
    /// </summary>
    public static Reading? Read()
    {
        try
        {
            if (Largest() is not { } card) return null;
            var used = DedicatedUsage(Instance(card.Luid.HighPart, card.Luid.LowPart));
            return used == null ? null : new Reading(card.Name, card.Total, used.Value);
        }
        catch (Exception ex) when (IsMissing(ex)) { return null; }
    }

    private static (string Name, long Total, (int HighPart, uint LowPart) Luid)? Largest()
    {
        (string, long, (int, uint))? best = null;
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint i = 0; factory.EnumAdapters1(i, out IDXGIAdapter1 adapter).Success; i++)
        {
            using (adapter)
            {
                var about = adapter.Description1;
                long total = (long)(ulong)about.DedicatedVideoMemory;
                if ((about.Flags & AdapterFlags.Software) == 0 && total > (best?.Item2 ?? 0))
                    best = (about.Description, total, (about.Luid.HighPart, about.Luid.LowPart));
            }
        }
        return best;
    }

    private static long? DedicatedUsage(string instance)
    {
        if (PdhOpenQuery(null, 0, out nint query) != 0) return null;
        try
        {
            // "English": o nome do contador nao muda com o idioma do Windows.
            if (PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", 0, out nint counter) != 0 || PdhCollectQueryData(query) != 0) return null;
            uint bytes = 0;
            if (PdhGetFormattedCounterArray(counter, PdhLarge, ref bytes, out _, 0) != PdhMoreData || bytes == 0) return null;
            nint buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (PdhGetFormattedCounterArray(counter, PdhLarge, ref bytes, out uint count, buffer) != 0) return null;
                long? used = null;
                for (int i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<CounterItem>(buffer + i * Marshal.SizeOf<CounterItem>());
                    if (Marshal.PtrToStringUni(item.Name)?.StartsWith(instance, StringComparison.OrdinalIgnoreCase) == true && item.Status is 0 or 1)
                        used = (used ?? 0) + item.Value;
                }
                return used;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { PdhCloseQuery(query); }
    }

    private const uint PdhLarge = 0x400, PdhMoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public nint Name;
        public uint Status;
        public long Value;
    }

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQuery(string? source, nint user, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static partial uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint bytes, out uint count, nint items);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
