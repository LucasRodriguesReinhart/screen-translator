using TelaTradutor.Core;
using TelaTradutor.Core.Capture;

namespace TelaTradutor.Tests;

/// <summary>
/// Area de trabalho de mentira, com as regras do DXGI: a novidade so sai uma vez, as que chegam
/// juntas se acumulam, e quem espera acorda na hora. O GDI dela sempre entrega a tela atual.
/// </summary>
public sealed class FakeDesktop
{
    private readonly object _gate = new();
    private PixelBuffer? _screen;
    private bool _image, _pointer, _unknown;
    private List<RectI> _changed = new();

    /// <summary>Quantas vezes a imagem foi copiada, por caminho, e quantas vezes o DXGI foi aberto.</summary>
    public int DxgiCopies, GdiCopies, Opened, Acquires;
    /// <summary>Mouse de 1000 avisos por segundo: toda consulta acha o cursor em outro lugar.</summary>
    public volatile bool PointerAlwaysMoving;
    public bool FailOpen, FailAcquire, FailGdi, Unsupported;

    /// <summary>Um programa apresentou um quadro; changed = null: o Windows nao disse onde.</summary>
    public void Present(PixelBuffer? screen, params RectI[]? changed)
    {
        lock (_gate)
        {
            _screen = screen;
            _image = true;
            if (changed == null || changed.Length == 0) _unknown = true; else _changed.AddRange(changed);
            Monitor.PulseAll(_gate);
        }
    }

    public void MovePointer()
    {
        lock (_gate) { _pointer = true; Monitor.PulseAll(_gate); }
    }

    public IMonitorCapturer Dxgi()
    {
        Opened++;
        if (Unsupported) throw new NotSupportedException("monitor girado");
        if (FailOpen) throw new InvalidOperationException("tela bloqueada");
        // Duplicacao nova: o primeiro quadro e a tela toda.
        lock (_gate) if (_screen != null) (_image, _unknown) = (true, true);
        return new Capturer(this, dxgi: true);
    }

    public IMonitorCapturer Gdi() => new Capturer(this, dxgi: false);

    private sealed class Capturer(FakeDesktop desktop, bool dxgi) : IMonitorCapturer
    {
        private bool _held;

        public string Name => dxgi ? "DXGI" : "GDI";
        public bool CanWait => dxgi;
        public double? FrameAgeMs => dxgi ? 1 : null;

        public ScreenNews? Acquire(int ms)
        {
            if (!dxgi) return new ScreenNews(true);
            lock (desktop._gate)
            {
                _held = false;
                desktop.Acquires++;
                desktop._pointer |= desktop.PointerAlwaysMoving;
                if (desktop.FailAcquire) { desktop.FailAcquire = false; throw new InvalidOperationException("duplicacao perdida"); }
                if (!desktop._image && !desktop._pointer && ms > 0) Monitor.Wait(desktop._gate, ms);
                if (!desktop._image)
                {
                    bool pointer = desktop._pointer;
                    desktop._pointer = false;
                    return pointer ? new ScreenNews(false) : null;
                }
                var news = new ScreenNews(true, desktop._unknown ? null : desktop._changed);
                (desktop._image, desktop._pointer, desktop._unknown, desktop._changed) = (false, false, false, new());
                _held = true;
                return news;
            }
        }

        public PixelBuffer Copy()
        {
            lock (desktop._gate)
            {
                if (dxgi && !_held) throw new InvalidOperationException("copia sem quadro na mao");
                if (!dxgi && desktop.FailGdi) throw new InvalidOperationException("BitBlt falhou");
                if (dxgi) desktop.DxgiCopies++; else desktop.GdiCopies++;
                return desktop._screen ?? throw new InvalidOperationException("sem tela");
            }
        }

        public void Dispose() { }
    }
}
