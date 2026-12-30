using System.Diagnostics;
using System.Runtime.InteropServices;
using TelaTradutor.Core.Native;

namespace TelaTradutor.Core.Capture;

public sealed record MonitorInfo(string DeviceName, RectI Bounds, bool Primary, double Scale)
{
    public string Label => $"Monitor {DeviceName.Replace(@"\\.\DISPLAY", "")}{(Primary ? " (principal)" : "")} - {Bounds.W}x{Bounds.H} {Scale * 100:F0}%";
}

public sealed record WindowInfo(IntPtr Handle, string Title, string ProcessName)
{
    public string Label => $"{Title} [{ProcessName}]";
}

public static class DesktopInfo
{
    public static List<MonitorInfo> Monitors()
    {
        var list = new List<MonitorInfo>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref Win32.RECT _, IntPtr _) =>
        {
            var info = new Win32.MONITORINFOEX { cbSize = Marshal.SizeOf<Win32.MONITORINFOEX>() };
            if (Win32.GetMonitorInfo(monitor, ref info))
            {
                double scale = Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
                list.Add(new MonitorInfo(info.szDevice, info.rcMonitor.ToRectI(), (info.dwFlags & 1) != 0, scale));
            }
            return true;
        }, IntPtr.Zero);
        return list.OrderByDescending(m => m.Primary).ThenBy(m => m.DeviceName).ToList();
    }

    public static List<WindowInfo> Windows()
    {
        var list = new List<WindowInfo>();
        int own = Environment.ProcessId;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd)) return true;
            if ((Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOOLWINDOW) != 0) return true;
            if (Win32.DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            var title = Win32.Title(hwnd);
            if (title.Length == 0) return true;
            Win32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == own) return true;
            list.Add(new WindowInfo(hwnd, title, ProcessName(pid)));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>O programa que ocupa esta area proibe a captura da janela dele (leitores de livro com protecao, por exemplo): ela chega preta.</summary>
    public static bool Protected(RectI area)
    {
        bool hidden = false;
        // Da janela da frente para a de tras: decide a primeira, fora as nossas, que cobre a maior parte da area.
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd)) return true;
            if (Win32.DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            Win32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == Environment.ProcessId || area.CoveredBy(Win32.VisibleBounds(hwnd)) < .5) return true;
            hidden = Win32.GetWindowDisplayAffinity(hwnd, out uint affinity) && affinity != 0;
            return false;
        }, IntPtr.Zero);
        return hidden;
    }

    /// <summary>A janela escolhida pela pessoa, se esta aberta: a do titulo guardado ou, com outro titulo, a unica do programa.</summary>
    public static WindowInfo? Find(string process, string title)
    {
        var same = Windows().Where(w => w.ProcessName == process).ToList();
        return same.FirstOrDefault(w => w.Title == title) ?? (same.Count == 1 ? same[0] : null);
    }

    private static readonly HashSet<IntPtr> Own = new();

    /// <summary>O programa registra as proprias janelas para nao reagir as animacoes delas.</summary>
    public static void RegisterOwn(IntPtr hwnd) { lock (Own) Own.Add(hwnd); }
    public static void UnregisterOwn(IntPtr hwnd) { lock (Own) Own.Remove(hwnd); }

    /// <summary>Limites (pixels da area de trabalho) das janelas do programa que estao visiveis, e se ficam sempre no topo.</summary>
    public static List<(RectI Bounds, bool Topmost)> OwnWindows()
    {
        IntPtr[] handles;
        lock (Own) handles = Own.ToArray();
        return handles.Where(h => Win32.IsWindowVisible(h) && !Win32.IsIconic(h))
            .Select(h => (Bounds: Win32.VisibleBounds(h), Topmost: (Win32.GetWindowLong(h, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOPMOST) != 0))
            .Where(w => !w.Bounds.IsEmpty).ToList();
    }

    private static readonly Dictionary<uint, (string Name, long Stamp)> Names = new();

    public static string ProcessName(uint pid)
    {
        lock (Names)
        {
            long now = Environment.TickCount64;
            if (Names.TryGetValue(pid, out var cached) && now - cached.Stamp < 10_000) return cached.Name;
            string name = "";
            try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            Names[pid] = (name, now);
            return name;
        }
    }

    /// <summary>Caminho do executavel, ou null se o Windows nao deixa ver.</summary>
    public static string? ProcessPath(uint pid)
    {
        var handle = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var path = new System.Text.StringBuilder(1024);
            int length = path.Capacity;
            return Win32.QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : null;
        }
        finally { Win32.CloseHandle(handle); }
    }

    /// <summary>Janela de topo visivel em um ponto (ignora a camada transparente).</summary>
    public static (IntPtr Root, uint ProcessId) WindowAt(int x, int y)
    {
        var hwnd = Win32.WindowFromPoint(new Win32.POINT { X = x, Y = y });
        if (hwnd == IntPtr.Zero) return (IntPtr.Zero, 0);
        var root = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
        if (root == IntPtr.Zero) root = hwnd;
        Win32.GetWindowThreadProcessId(root, out uint pid);
        return (root, pid);
    }
}
