using System.Runtime.InteropServices;
using TelaTradutor.Core.Native;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace TelaTradutor.Core.Capture;

/// <summary>Captura um monitor inteiro em pixels fisicos.</summary>
public interface IMonitorCapturer : IDisposable
{
    string Name { get; }
    /// <summary>Quadro atual, ou null quando nada foi apresentado desde a ultima chamada.</summary>
    PixelBuffer? Capture();
}

/// <summary>DXGI Desktop Duplication: sem borda amarela no Windows 10 e com baixo custo.</summary>
public sealed class DxgiCapturer : IMonitorCapturer
{
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIOutputDuplication _duplication;
    private ID3D11Texture2D? _staging;
    private bool _first = true;
    private bool _disposed;

    public string Name => "DXGI Desktop Duplication";

    /// <summary>Quanto tempo o ultimo quadro entregue ja tinha quando foi pego (ms desde a apresentacao).</summary>
    public double FrameAgeMs { get; private set; }

    public DxgiCapturer(string deviceName)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1 adapter).Success; a++)
        {
            using (adapter)
            {
                for (uint o = 0; adapter.EnumOutputs(o, out IDXGIOutput output).Success; o++)
                {
                    using (output)
                    {
                        var description = output.Description;
                        if (!string.Equals(description.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) continue;
                        if (description.Rotation != ModeRotation.Identity && description.Rotation != ModeRotation.Unspecified)
                            throw new NotSupportedException("Monitor rotacionado: usando captura GDI.");

                        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
                            new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_0 }, out ID3D11Device? device).CheckError();
                        _device = device!;
                        _context = _device.ImmediateContext;
                        using var output1 = output.QueryInterface<IDXGIOutput1>();
                        _duplication = output1.DuplicateOutput(_device);
                        return;
                    }
                }
            }
        }
        throw new InvalidOperationException("Monitor não encontrado no DXGI: " + deviceName);
    }

    public PixelBuffer? Capture()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var result = _duplication.AcquireNextFrame(_first ? 500u : 0u, out var info, out IDXGIResource? resource);
        if (result == Vortice.DXGI.ResultCode.WaitTimeout) return null;
        result.CheckError();
        try
        {
            // LastPresentTime zero = nenhum quadro novo (so o cursor, ou o primeiro
            // retorno ainda vazio logo apos criar a duplicacao).
            if (info.LastPresentTime == 0) return null;
            // LastPresentTime usa o mesmo relogio do Stopwatch (QueryPerformanceCounter).
            FrameAgeMs = System.Diagnostics.Stopwatch.GetElapsedTime(info.LastPresentTime).TotalMilliseconds;
            using var texture = resource!.QueryInterface<ID3D11Texture2D>();
            var d = texture.Description;
            if (d.Format != Format.B8G8R8A8_UNorm)
                throw new NotSupportedException("Formato de tela não suportado (HDR?): " + d.Format);
            if (_staging == null || _staging.Description.Width != d.Width || _staging.Description.Height != d.Height)
            {
                _staging?.Dispose();
                var s = d;
                s.Usage = ResourceUsage.Staging;
                s.BindFlags = BindFlags.None;
                s.CPUAccessFlags = CpuAccessFlags.Read;
                s.MiscFlags = ResourceOptionFlags.None;
                s.MipLevels = 1;
                s.ArraySize = 1;
                _staging = _device.CreateTexture2D(s);
            }
            _context.CopyResource(_staging, texture);
            var map = _context.Map(_staging, 0, MapMode.Read);
            try
            {
                var frame = new PixelBuffer((int)d.Width, (int)d.Height);
                int row = frame.Width * 4;
                for (int y = 0; y < frame.Height; y++)
                    Marshal.Copy(map.DataPointer + (nint)(y * map.RowPitch), frame.Data, y * row, row);
                _first = false;
                return frame;
            }
            finally { _context.Unmap(_staging, 0); }
        }
        finally
        {
            resource?.Dispose();
            _duplication.ReleaseFrame();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _staging?.Dispose();
        _duplication.Dispose();
        _context.Dispose();
        _device.Dispose();
    }
}

/// <summary>Captura GDI, usada quando o DXGI nao esta disponivel (RDP, rotacao, HDR).</summary>
public sealed class GdiCapturer : IMonitorCapturer
{
    private readonly RectI _bounds;

    public GdiCapturer(RectI bounds) => _bounds = bounds;

    public string Name => "GDI BitBlt";

    public PixelBuffer? Capture()
    {
        var screen = Win32.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) throw new InvalidOperationException("O Windows não forneceu a tela.");
        IntPtr memory = IntPtr.Zero, bitmap = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            memory = Win32.CreateCompatibleDC(screen);
            var header = new Win32.BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<Win32.BITMAPINFOHEADER>(),
                biWidth = _bounds.W, biHeight = -_bounds.H, biPlanes = 1, biBitCount = 32,
            };
            bitmap = Win32.CreateDIBSection(memory, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) throw new InvalidOperationException("Sem memória para o quadro.");
            old = Win32.SelectObject(memory, bitmap);
            if (!Win32.BitBlt(memory, 0, 0, _bounds.W, _bounds.H, screen, _bounds.X, _bounds.Y, Win32.SRCCOPY | Win32.CAPTUREBLT))
                throw new InvalidOperationException("BitBlt falhou (erro " + Marshal.GetLastWin32Error() + "). Tela bloqueada ou protegida?");
            var frame = new PixelBuffer(_bounds.W, _bounds.H);
            Marshal.Copy(bits, frame.Data, 0, frame.Data.Length);
            return frame;
        }
        finally
        {
            if (old != IntPtr.Zero) Win32.SelectObject(memory, old);
            if (bitmap != IntPtr.Zero) Win32.DeleteObject(bitmap);
            if (memory != IntPtr.Zero) Win32.DeleteDC(memory);
            Win32.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    public void Dispose() { }
}

/// <summary>DXGI com recuperacao automatica e retorno para GDI.</summary>
public sealed class ScreenCaptureService : IDisposable
{
    private readonly MonitorInfo _monitor;
    private readonly Action<string> _log;
    private IMonitorCapturer? _capturer;
    private int _dxgiFailures;
    private long _retryDxgiAt;
    private bool _forceGdi;
    private bool _delivered;

    public string Backend => _capturer?.Name ?? "-";
    public MonitorInfo Monitor => _monitor;
    public int Failures { get; private set; }
    /// <summary>Idade do quadro que <see cref="Capture"/> acabou de entregar; null se nao veio do DXGI.</summary>
    public double? FrameAgeMs { get; private set; }

    public ScreenCaptureService(MonitorInfo monitor, Action<string> log, bool forceGdi = false)
    {
        _monitor = monitor;
        _log = log;
        _forceGdi = forceGdi;
    }

    private IMonitorCapturer Create()
    {
        if (!_forceGdi && _dxgiFailures < 3)
        {
            try { return new DxgiCapturer(_monitor.DeviceName); }
            catch (Exception ex)
            {
                _dxgiFailures++;
                _retryDxgiAt = Environment.TickCount64 + 15_000;
                _log("Captura DXGI indisponível: " + ex.Message);
            }
        }
        return new GdiCapturer(_monitor.Bounds);
    }

    public PixelBuffer? Capture()
    {
        // Depois de uma falha transitoria (UAC, troca de resolucao) volta ao DXGI.
        if (_capturer is GdiCapturer && !_forceGdi && _dxgiFailures < 3 && Environment.TickCount64 > _retryDxgiAt)
        {
            _capturer.Dispose();
            _capturer = null;
        }
        _capturer ??= Create();
        try
        {
            var frame = _capturer.Capture();
            FrameAgeMs = frame != null && _capturer is DxgiCapturer dxgi ? dxgi.FrameAgeMs : null;
            // Tela parada: o DXGI pode demorar a entregar o primeiro quadro.
            if (frame == null && !_delivered) frame = new GdiCapturer(_monitor.Bounds).Capture();
            _delivered |= frame != null;
            return frame;
        }
        catch (Exception ex)
        {
            Failures++;
            _log($"Falha de captura ({_capturer.Name}): {ex.Message}");
            bool wasDxgi = _capturer is DxgiCapturer;
            FrameAgeMs = null;
            _capturer.Dispose();
            _capturer = null;
            if (!wasDxgi) throw;
            if (ex is NotSupportedException) _dxgiFailures = 3; else _dxgiFailures++;
            _retryDxgiAt = Environment.TickCount64 + 5_000;
            _capturer = new GdiCapturer(_monitor.Bounds);
            return _capturer.Capture();
        }
    }

    public void Dispose()
    {
        _capturer?.Dispose();
        _capturer = null;
    }
}
