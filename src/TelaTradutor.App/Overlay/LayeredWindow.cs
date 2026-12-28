using System.ComponentModel;
using System.Runtime.InteropServices;
using TelaTradutor.Core;
using TelaTradutor.Core.Native;

namespace TelaTradutor.App.Overlay;

/// <summary>
/// Janela Win32 transparente por cor-chave. E o unico tipo testado que, ao mesmo
/// tempo, deixa o mouse atravessar e aceita ser excluida da captura de tela
/// (janelas com transparencia por pixel recusam a exclusao).
/// </summary>
public sealed class LayeredWindow : IDisposable
{
    /// <summary>Cor 0xRRGGBB que o Windows torna transparente.</summary>
    public const int KeyColor = 0x010001;

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize, style;
        public WndProc lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public int fErase;
        public Win32.RECT rcPaint;
        public int fRestore, fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string name, int style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr hwnd, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr hwnd, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr hwnd, ref Win32.RECT rect, bool erase);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);

    private const string ClassName = "TelaTradutorLegendas";
    private static readonly WndProc Procedure = Dispatch;
    private static readonly Dictionary<IntPtr, LayeredWindow> Windows = new();
    private static bool _registered;

    private IntPtr _memory, _bitmap, _previous, _bits;
    private RectI _bounds;
    private bool _visible;

    public IntPtr Handle { get; private set; }
    public bool ExcludedFromCapture { get; }

    public LayeredWindow(bool excludeFromCapture)
    {
        Register();
        const int popup = unchecked((int)0x80000000);
        int style = Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOPMOST | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
        Handle = CreateWindowEx(style, ClassName, "TelaTradutor - legendas", popup, 0, 0, 1, 1,
            IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        if (Handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Não foi possível criar a camada de legendas.");
        Windows[Handle] = this;
        SetOpacity(1);
        if (excludeFromCapture)
            ExcludedFromCapture = Win32.SetWindowDisplayAffinity(Handle, Win32.WDA_EXCLUDEFROMCAPTURE);
    }

    private static void Register()
    {
        if (_registered) return;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Procedure,
            hInstance = GetModuleHandle(null), lpszClassName = ClassName,
        };
        if (RegisterClassEx(ref wc) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        _registered = true;
    }

    private static IntPtr Dispatch(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case 0x0084: return -1;      // WM_NCHITTEST -> HTTRANSPARENT
            case 0x0021: return 3;       // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            case 0x0014: return 1;       // WM_ERASEBKGND
            case 0x000F when Windows.TryGetValue(hwnd, out var window):
                window.Paint();
                return 0;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    public void SetOpacity(double opacity) =>
        SetLayeredWindowAttributes(Handle, ToColorRef(KeyColor), (byte)Math.Clamp(Math.Round(opacity * 255), 1, 255), 0x1 | 0x2);

    private static uint ToColorRef(int rgb) => (uint)((rgb & 0xFF) << 16 | (rgb & 0xFF00) | (rgb >> 16 & 0xFF));

    /// <summary>Posiciona sobre o monitor (pixels fisicos) e aloca o quadro.</summary>
    public void SetBounds(RectI bounds)
    {
        if (Handle == IntPtr.Zero || bounds == _bounds) return;
        bool resized = bounds.W != _bounds.W || bounds.H != _bounds.H;
        _bounds = bounds;
        if (resized)
        {
            FreeBitmap();
            var screen = Win32.GetDC(IntPtr.Zero);
            _memory = Win32.CreateCompatibleDC(screen);
            var header = new Win32.BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<Win32.BITMAPINFOHEADER>(), biWidth = bounds.W, biHeight = -bounds.H,
                biPlanes = 1, biBitCount = 32,
            };
            _bitmap = Win32.CreateDIBSection(_memory, ref header, 0, out _bits, IntPtr.Zero, 0);
            Win32.ReleaseDC(IntPtr.Zero, screen);
            if (_bitmap == IntPtr.Zero) throw new InvalidOperationException("Sem memória para a camada de legendas.");
            _previous = Win32.SelectObject(_memory, _bitmap);
            Fill(new RectI(0, 0, bounds.W, bounds.H), KeyColor);
        }
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, bounds.X, bounds.Y, bounds.W, bounds.H, Win32.SWP_NOACTIVATE);
    }

    public unsafe void Fill(RectI area, int rgb)
    {
        if (_bits == IntPtr.Zero) return;
        area = area.Intersect(new RectI(0, 0, _bounds.W, _bounds.H));
        for (int y = area.Y; y < area.Bottom; y++)
            new Span<int>((void*)(_bits + (nint)(y * _bounds.W + area.X) * 4), area.W).Fill(rgb);
    }

    /// <summary>Copia um bloco ja composto (0x00RRGGBB por pixel) para o quadro.</summary>
    public void Copy(int[] pixels, RectI area)
    {
        for (int y = 0; y < area.H; y++) CopyRow(pixels, area, y, 0, area.W);
    }

    /// <summary>
    /// Copia a faixa que o corte do N descobre ao andar de um ponto a outro (0 = nada, 1 = tudo)
    /// e devolve a area que mudou. A borda desce para a direita, como a diagonal do N.
    /// </summary>
    public RectI CopyCut(int[] pixels, RectI area, double from, double to, bool rightToLeft)
    {
        double lean = Cut.Slope * area.H, sweep = area.W + lean;
        int left = area.W, right = 0;
        for (int y = 0; y < area.H; y++)
        {
            int Edge(double at) => Math.Clamp((int)Math.Round(rightToLeft ? area.W - sweep * at + Cut.Slope * y : sweep * at - lean + Cut.Slope * y), 0, area.W);
            int start = Edge(rightToLeft ? to : from), end = Edge(rightToLeft ? from : to);
            // No fim, a linha inteira: o arredondamento nao pode deixar um pixel do original a vista.
            if (to >= 1) (start, end) = rightToLeft ? (0, end) : (start, area.W);
            if (start >= end) continue;
            CopyRow(pixels, area, y, start, end);
            left = Math.Min(left, start);
            right = Math.Max(right, end);
        }
        return right > left ? new RectI(area.X + left, area.Y, right - left, area.H) : default;
    }

    private unsafe void CopyRow(int[] pixels, RectI area, int row, int start, int end)
    {
        int y = area.Y + row;
        start = Math.Max(start, -area.X);
        end = Math.Min(end, _bounds.W - area.X);
        if (_bits == IntPtr.Zero || start >= end || y < 0 || y >= _bounds.H) return;
        pixels.AsSpan(row * area.W + start, end - start)
            .CopyTo(new Span<int>((void*)(_bits + (nint)(y * _bounds.W + area.X + start) * 4), end - start));
    }

    /// <summary>Le o quadro (para os testes).</summary>
    internal unsafe int PixelAt(int x, int y) => ((int*)_bits)[y * _bounds.W + x];

    public void Invalidate(RectI area)
    {
        var r = new Win32.RECT { Left = area.X, Top = area.Y, Right = area.Right, Bottom = area.Bottom };
        InvalidateRect(Handle, ref r, false);
    }

    private void Paint()
    {
        var hdc = BeginPaint(Handle, out var ps);
        if (hdc != IntPtr.Zero && _memory != IntPtr.Zero)
        {
            var r = ps.rcPaint;
            Win32.BitBlt(hdc, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, _memory, r.Left, r.Top, Win32.SRCCOPY);
        }
        EndPaint(Handle, ref ps);
    }

    public void Show()
    {
        if (Handle == IntPtr.Zero) return;
        if (!_visible) ShowWindow(Handle, 8); // SW_SHOWNA: sem roubar o foco
        _visible = true;
        // Outras janelas "sempre no topo" podem passar por cima: reafirma a ordem.
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOACTIVATE | Win32.SWP_NOMOVE | Win32.SWP_NOSIZE);
        UpdateWindow(Handle);
    }

    public void Hide()
    {
        if (Handle == IntPtr.Zero || !_visible) return;
        ShowWindow(Handle, 0);
        _visible = false;
    }

    private void FreeBitmap()
    {
        if (_memory != IntPtr.Zero)
        {
            if (_previous != IntPtr.Zero) Win32.SelectObject(_memory, _previous);
            if (_bitmap != IntPtr.Zero) Win32.DeleteObject(_bitmap);
            Win32.DeleteDC(_memory);
        }
        _memory = _bitmap = _previous = _bits = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        var handle = Handle;
        Handle = IntPtr.Zero;
        DestroyWindow(handle);
        Windows.Remove(handle);
        FreeBitmap();
    }
}
