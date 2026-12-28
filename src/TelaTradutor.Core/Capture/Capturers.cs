using System.Runtime.InteropServices;
using TelaTradutor.Core.Native;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace TelaTradutor.Core.Capture;

/// <summary>
/// Uma novidade da tela. Image = false: so o cursor se mexeu. Changed: retangulos do monitor que
/// podem ter mudado (fora deles nada mudou); null = nao se sabe, conta como a tela toda.
/// </summary>
public sealed record ScreenNews(bool Image, IReadOnlyList<RectI>? Changed = null);

/// <summary>Captura um monitor inteiro em pixels fisicos.</summary>
public interface IMonitorCapturer : IDisposable
{
    string Name { get; }
    /// <summary>Acquire espera de verdade pela proxima mudanca da tela.</summary>
    bool CanWait { get; }
    /// <summary>Quanto tempo o quadro da ultima Copy ja tinha (ms desde a apresentacao); null = nao se sabe.</summary>
    double? FrameAgeMs { get; }
    /// <summary>
    /// Solta a novidade anterior e pega a seguinte, esperando ate <paramref name="ms"/>; null se nada
    /// aconteceu. A imagem fica guardada para <see cref="Copy"/> ate a proxima chamada.
    /// </summary>
    ScreenNews? Acquire(int ms);
    PixelBuffer Copy();
}

/// <summary>DXGI Desktop Duplication: sem borda amarela no Windows 10 e com baixo custo.</summary>
public sealed class DxgiCapturer : IMonitorCapturer
{
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIOutputDuplication _duplication;
    private ID3D11Texture2D? _staging;
    private IDXGIResource? _image;
    private bool _holding, _disposed;
    private long _presentedAt;

    public string Name => "DXGI Desktop Duplication";
    public bool CanWait => true;
    public double? FrameAgeMs { get; private set; }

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
                        try
                        {
                            using var output1 = output.QueryInterface<IDXGIOutput1>();
                            _duplication = output1.DuplicateOutput(_device);
                        }
                        catch
                        {
                            // Com a tela bloqueada isto falha a cada tentativa: sem soltar, cada uma deixaria um dispositivo.
                            _context.Dispose();
                            _device.Dispose();
                            throw;
                        }
                        return;
                    }
                }
            }
        }
        throw new InvalidOperationException("Monitor não encontrado no DXGI: " + deviceName);
    }

    public ScreenNews? Acquire(int ms)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // O quadro so e solto aqui, logo antes do seguinte: enquanto ele esta na mao, o Windows
        // apenas anota o que mudou; solto, copiaria cada apresentacao do jogo para ninguem.
        Release();
        var result = _duplication.AcquireNextFrame((uint)ms, out var info, out _image);
        if (result == Vortice.DXGI.ResultCode.WaitTimeout) return null;
        result.CheckError();
        _holding = true;
        // LastPresentTime zero = nenhum quadro novo (so o cursor, ou o primeiro
        // retorno ainda vazio logo apos criar a duplicacao).
        if (info.LastPresentTime == 0) return new ScreenNews(false);
        _presentedAt = info.LastPresentTime;
        return new ScreenNews(true, ChangedRects(info.TotalMetadataBufferSize));
    }

    private void Release()
    {
        _image?.Dispose();
        _image = null;
        if (!_holding) return;
        _holding = false;
        _duplication.ReleaseFrame();
    }

    /// <summary>Tudo o que o Windows redesenhou ou moveu (origem e destino); null se ele nao disse.</summary>
    private List<RectI>? ChangedRects(uint bytes)
    {
        if (bytes == 0) return null;
        var moves = new OutduplMoveRect[bytes / Marshal.SizeOf<OutduplMoveRect>() + 1];
        var dirty = new Vortice.RawRect[bytes / Marshal.SizeOf<Vortice.RawRect>() + 1];
        if (_duplication.GetFrameMoveRects((uint)(moves.Length * Marshal.SizeOf<OutduplMoveRect>()), moves, out uint movedBytes).Failure ||
            _duplication.GetFrameDirtyRects((uint)(dirty.Length * Marshal.SizeOf<Vortice.RawRect>()), dirty, out uint dirtyBytes).Failure) return null;
        var list = new List<RectI>();
        foreach (var r in dirty.AsSpan(0, (int)(dirtyBytes / Marshal.SizeOf<Vortice.RawRect>())))
            list.Add(RectI.FromEdges(r.Left, r.Top, r.Right, r.Bottom));
        foreach (var m in moves.AsSpan(0, (int)(movedBytes / Marshal.SizeOf<OutduplMoveRect>())))
        {
            var to = RectI.FromEdges(m.DestinationRect.Left, m.DestinationRect.Top, m.DestinationRect.Right, m.DestinationRect.Bottom);
            list.Add(to);
            list.Add(new RectI(m.SourcePoint.X, m.SourcePoint.Y, to.W, to.H));
        }
        return list;
    }

    public PixelBuffer Copy()
    {
        using var texture = _image!.QueryInterface<ID3D11Texture2D>();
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
            // LastPresentTime usa o mesmo relogio do Stopwatch (QueryPerformanceCounter).
            FrameAgeMs = System.Diagnostics.Stopwatch.GetElapsedTime(_presentedAt).TotalMilliseconds;
            var frame = new PixelBuffer((int)d.Width, (int)d.Height);
            int row = frame.Width * 4;
            for (int y = 0; y < frame.Height; y++)
                Marshal.Copy(map.DataPointer + (nint)(y * map.RowPitch), frame.Data, y * row, row);
            return frame;
        }
        finally { _context.Unmap(_staging, 0); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _image?.Dispose();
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
    public bool CanWait => false;
    public double? FrameAgeMs => null;

    /// <summary>O GDI nao avisa quando a tela muda: sempre ha o que copiar.</summary>
    public ScreenNews? Acquire(int ms) => new(true);

    public PixelBuffer Copy()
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
