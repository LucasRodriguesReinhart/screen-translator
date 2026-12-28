using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Processo filho sem janela nenhuma, preso a este programa: se o programa fechar, cair ou for encerrado a forca, o
/// Windows encerra o filho junto (Job Object com KILL_ON_JOB_CLOSE). Dispose encerra na hora.
/// </summary>
internal sealed class HiddenProcess : IDisposable
{
    private const uint KillOnJobClose = 0x2000, DieOnUnhandledException = 0x400;
    private const int ExtendedLimitInformation = 9;
    private const uint FailCriticalErrors = 0x1, NoGpFaultErrorBox = 0x2;
    private static readonly object ErrorModeGate = new();

    private readonly Process _process;
    private readonly SafeFileHandle _job;

    public int Id { get; }
    public Task Exited { get; }
    public int? ExitCode => _process.HasExited ? _process.ExitCode : null;

    private HiddenProcess(Process process, SafeFileHandle job)
    {
        _process = process;
        _job = job;
        Id = process.Id;
        Exited = process.WaitForExitAsync();
    }

    /// <summary>Cada linha que o filho escreve vai para 'output', em threads do pool. Lanca Win32Exception se nao der para iniciar.</summary>
    public static HiddenProcess Start(string exe, IEnumerable<string> arguments, Action<IDictionary<string, string?>> environment, Action<string> output)
    {
        var info = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(exe)),
        };
        environment(info.Environment);
        var job = CreateJob();
        var process = new Process { StartInfo = info };
        try
        {
            process.OutputDataReceived += (_, e) => { if (e.Data != null) output(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) output(e.Data); };
            lock (ErrorModeGate)
            {
                // O filho herda este modo: sem ele, uma DLL que falta abriria uma caixa de erro do Windows por cima do jogo.
                uint before = SetErrorMode(FailCriticalErrors | NoGpFaultErrorBox);
                SetErrorMode(before | FailCriticalErrors | NoGpFaultErrorBox);
                try { process.Start(); }
                finally { SetErrorMode(before); }
            }
            if (!AssignProcessToJobObject(job, process.SafeHandle) && !process.HasExited)
            {
                var error = new Win32Exception();
                process.Kill();
                throw error;
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return new HiddenProcess(process, job);
        }
        catch
        {
            job.Dispose();
            process.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        // Fechar o job encerra o filho; a espera garante que os arquivos dele ja estao livres.
        _job.Dispose();
        try { _process.WaitForExit(3000); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
        _process.Dispose();
    }

    private static SafeFileHandle CreateJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (job.IsInvalid) throw new Win32Exception();
        var limits = new ExtendedLimits { Basic = { LimitFlags = KillOnJobClose | DieOnUnhandledException } };
        if (!SetInformationJobObject(job, ExtendedLimitInformation, ref limits, Marshal.SizeOf<ExtendedLimits>()))
        {
            var error = new Win32Exception();
            job.Dispose();
            throw error;
        }
        return job;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimits limits, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);
}
