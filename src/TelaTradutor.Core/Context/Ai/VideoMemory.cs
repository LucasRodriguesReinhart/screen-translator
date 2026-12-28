using System.Runtime.InteropServices;
using Vortice.DXGI;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Memoria livre da placa de video: o total que o DXGI informa menos o que TODOS os programas ocupam, do contador do
/// Windows "GPU Adapter Memory" (o do Gerenciador de Tarefas). O QueryVideoMemoryInfo do DXGI nao serve aqui: ele so
/// conta o uso do proprio processo, e o orcamento que devolve quase nao se mexe quando um jogo enche a placa.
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
    /// A placa com mais memoria propria: e a que o llama.cpp chama de Vulkan0 num computador com uma placa so, ou com ela
    /// e a integrada. Uns 30 ms; chamar fora da thread da interface.
    /// </summary>
    public static Reading? Read()
    {
        try
        {
            if (Largest() is not { } card) return null;
            var used = DedicatedUsage($"luid_0x{card.Luid.HighPart:X8}_0x{card.Luid.LowPart:X8}_");
            return used == null ? null : new Reading(card.Name, card.Total, used.Value);
        }
        catch (Exception ex) when (ex is SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException) { return null; }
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
