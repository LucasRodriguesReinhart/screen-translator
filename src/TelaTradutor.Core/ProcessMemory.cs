using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace TelaTradutor.Core;

/// <summary>Devolve ao Windows a memoria que o programa segura sem precisar, para quem esta usando o computador.</summary>
public static partial class ProcessMemory
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessWorkingSetSize(nint process, nint least, nint most);

    /// <summary>
    /// So com o programa parado: a coleta completa para as threads por alguns milissegundos, e as paginas que ele voltar
    /// a usar sao trazidas de novo, aos poucos.
    /// </summary>
    public static void GiveBack()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        using var self = Process.GetCurrentProcess();
        SetProcessWorkingSetSize(self.Handle, -1, -1);
    }
}
