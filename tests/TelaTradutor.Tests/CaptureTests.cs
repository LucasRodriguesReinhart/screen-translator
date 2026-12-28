using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Pipeline;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Captura e espera pela tela, com tela e relogio de mentira.</summary>
public static class CaptureTests
{
    private static readonly RectI Inside = new(10, 10, 20, 20), Outside = new(300, 10, 20, 20);

    private sealed class Rig
    {
        public readonly FakeDesktop Desktop = new();
        public readonly ScreenCaptureService Service;
        public long Now = 1_000_000;

        public Rig(bool filter = false)
        {
            Desktop.Present(Frame());
            Service = new ScreenCaptureService(Desktop.Dxgi, Desktop.Gdi, _ => { }, () => Now);
            if (filter) Service.Matters = changed => LiveTranslator.Touches(changed, new RectI(0, 0, 100, 100), () => Array.Empty<RectI>());
        }

        public static PixelBuffer Frame() => new(4, 4);

        /// <summary>Deixa o tempo passar como o ciclo: uma captura a cada 300 ms.</summary>
        public void Run(int seconds)
        {
            for (int i = 0; i < seconds * 1000 / 300; i++)
            {
                Now += 300;
                Desktop.Present(Frame());
                Service.Capture();
            }
        }
    }

    public static void Run()
    {
        Test("captura: falhas passageiras do DXGI, varias na mesma sessao, nunca o aposentam", () =>
        {
            var rig = new Rig();
            rig.Run(2);
            for (int i = 1; i <= 6; i++)
            {
                rig.Desktop.FailAcquire = true;
                rig.Run(1);
                Equal(i, rig.Service.Failures, "falhas contadas");
                rig.Run(7);
                Equal("DXGI", rig.Service.Backend, $"caminho depois da falha {i}");
            }
        });

        Test("captura: o aviso de falha some depois de 30 s sem outra", () =>
        {
            var rig = new Rig();
            rig.Run(2);
            Assert(!rig.Service.FailedRecently, "nada falhou ainda");
            rig.Desktop.FailAcquire = true;
            rig.Run(1);
            Assert(rig.Service.FailedRecently, "acabou de falhar");
            rig.Run(31);
            Assert(!rig.Service.FailedRecently, "ja passou");
            Equal(1, rig.Service.Failures, "a conta do diagnostico fica");
        });

        Test("captura: o monitor lido segue a janela escolhida e a resolucao de agora", () =>
        {
            MonitorInfo first = new("A", new RectI(0, 0, 1920, 1080), true, 1), second = new("B", new RectI(1920, 0, 2560, 1440), false, 1.25);
            var both = new[] { first, second };
            var window = new AppSettings { CaptureMode = CaptureMode.Window };
            Equal(second, LiveTranslator.MonitorFor(window, first, both, new RectI(1800, 100, 800, 600)), "a maior parte dela esta no outro");
            Equal(first, LiveTranslator.MonitorFor(window, first, both, new RectI(1520, 100, 800, 600)), "metade em cada um: fica onde estava");
            Equal(second, LiveTranslator.MonitorFor(window, second, both, new RectI(1520, 100, 800, 600)), "metade em cada um: fica onde estava");
            Equal(second, LiveTranslator.MonitorFor(window, second, both, new RectI(-32000, -32000, 160, 30)), "minimizada: fica onde estava");
            Equal(second, LiveTranslator.MonitorFor(window, second, both, null), "fechada: fica onde estava");
            Equal(first, LiveTranslator.MonitorFor(window, second, new[] { first }, null), "o monitor foi desligado");
            var smaller = first with { Bounds = new RectI(0, 0, 1280, 720) };
            Equal(smaller, LiveTranslator.MonitorFor(window, first, new[] { smaller, second }, null), "a resolucao mudou");
            Equal(smaller, LiveTranslator.MonitorFor(new AppSettings(), first, new[] { smaller, second }, null), "a resolucao mudou, tela inteira");
            Equal(second, LiveTranslator.MonitorFor(new AppSettings { MonitorDevice = "B" }, first, both, null), "o das preferencias");
            Equal(first, LiveTranslator.MonitorFor(window, first, Array.Empty<MonitorInfo>(), null), "sem monitor nenhum por um instante");
        });

        Test("captura: tela bloqueada por muito tempo, volta ao DXGI em ate 30 s e sem insistir", () =>
        {
            var rig = new Rig();
            rig.Run(2);
            rig.Desktop.FailAcquire = rig.Desktop.FailOpen = true;
            int before = rig.Desktop.Opened;
            rig.Run(600);
            Equal("GDI", rig.Service.Backend, "enquanto isso, GDI");
            int tries = rig.Desktop.Opened - before;
            Assert(tries is >= 15 and <= 25, $"tentativas em 10 minutos: {tries}");
            rig.Desktop.FailOpen = false;
            rig.Run(31);
            Equal("DXGI", rig.Service.Backend, "caminho depois de liberada");
            before = rig.Desktop.Opened;
            rig.Desktop.FailAcquire = true;
            rig.Run(2);
            Equal("DXGI", rig.Service.Backend, "a falha seguinte recomeca da espera curta");
        });

        Test("captura: GDI que falha nao apressa a proxima tentativa do DXGI", () =>
        {
            var rig = new Rig();
            rig.Service.Capture();
            rig.Desktop.FailAcquire = rig.Desktop.FailOpen = rig.Desktop.FailGdi = true;
            int before = rig.Desktop.Opened;
            int errors = 0;
            for (int i = 0; i < 30; i++)
            {
                rig.Now += 30;
                rig.Desktop.Present(Rig.Frame());
                try { rig.Service.Capture(); } catch (InvalidOperationException) { errors++; }
            }
            Equal(before, rig.Desktop.Opened, "tentativas do DXGI antes da hora");
            Equal(30, errors, "quem chama fica sabendo que nao ha captura");
            rig.Desktop.FailGdi = rig.Desktop.FailOpen = false;
            rig.Run(2);
            Equal("DXGI", rig.Service.Backend, "caminho no fim");
        });

        Test("captura: monitor que o DXGI nao entrega e conferido de novo so a cada minuto", () =>
        {
            var rig = new Rig { Desktop = { Unsupported = true } };
            rig.Run(300);
            Assert(rig.Desktop.Opened is >= 4 and <= 6, $"tentativas em 5 minutos: {rig.Desktop.Opened}");
            rig.Desktop.Unsupported = false;
            rig.Run(61);
            Equal("DXGI", rig.Service.Backend, "monitor desgirado");
        });

        Test("captura: quadro achado na espera e entregue uma vez so, e a falha durante a espera acorda o ciclo", () =>
        {
            var rig = new Rig();
            Assert(rig.Service.Capture() != null, "primeiro quadro");
            Equal(ScreenSignal.Nothing, rig.Service.Wait(1), "nada novo");
            var frame = Rig.Frame();
            rig.Desktop.Present(frame);
            Equal(ScreenSignal.Frame, rig.Service.Wait(1), "quadro novo");
            Equal(ScreenSignal.Frame, rig.Service.Wait(1), "continua guardado");
            Assert(ReferenceEquals(frame, rig.Service.Capture()), "a captura entrega o que a espera achou");
            Assert(rig.Service.Capture() == null, "e nao repete");
            Equal(2, rig.Desktop.DxgiCopies, "copias");
            Equal(0, rig.Desktop.GdiCopies, "sem GDI");
            rig.Desktop.FailAcquire = true;
            Equal(ScreenSignal.Frame, rig.Service.Wait(1), "falha na espera");
            Assert(rig.Service.Capture() != null && rig.Service.Backend == "GDI" && !rig.Service.CanWait, "o GDI assume, sem espera");
        });

        Test("captura: cursor, janela propria e mudanca fora da area nao copiam a tela", () =>
        {
            var rig = new Rig(filter: true);
            rig.Service.Capture();
            for (int i = 0; i < 5; i++)
            {
                rig.Desktop.MovePointer();
                Equal(ScreenSignal.Irrelevant, rig.Service.Wait(1), "so o cursor");
                rig.Desktop.Present(Rig.Frame(), Outside);
                Equal(ScreenSignal.Irrelevant, rig.Service.Wait(1), "mudou fora da area");
                rig.Desktop.Present(Rig.Frame(), Outside);
                Assert(rig.Service.Capture() == null, "nada que interesse");
            }
            Equal(1, rig.Desktop.DxgiCopies, "copias ate aqui");
            rig.Desktop.Present(Rig.Frame(), Outside);
            rig.Desktop.Present(Rig.Frame(), Inside);
            Equal(ScreenSignal.Frame, rig.Service.Wait(1), "duas mudancas acumuladas, uma dentro");
            Assert(rig.Service.Capture() != null, "essa e copiada");
            rig.Desktop.Present(Rig.Frame());
            Assert(rig.Service.Capture() != null, "sem os retangulos, conta como a tela toda");
        });

        Test("captura: depois de uma pausa ou de trocar de area, nada de antes e entregue", () =>
        {
            var rig = new Rig(filter: true);
            rig.Service.Capture();
            rig.Service.Forget();
            Assert(rig.Service.Capture() == null, "quem chama esta em dia: nada a entregar");
            Equal(0, rig.Desktop.GdiCopies, "nem pelo GDI");

            // Quadro achado na espera, e so depois a janela sensivel e percebida.
            var secret = Rig.Frame();
            rig.Desktop.Present(secret, Inside);
            Equal(ScreenSignal.Frame, rig.Service.Wait(1), "quadro guardado");
            rig.Service.Forget();
            var after = Rig.Frame();
            rig.Desktop.Present(after, Inside);
            Assert(ReferenceEquals(after, rig.Service.Capture()), "a pausa joga fora o quadro guardado");

            // Pulado por estar fora da area; a area muda e nada mais e apresentado.
            var moved = Rig.Frame();
            rig.Desktop.Present(moved, Outside);
            Assert(rig.Service.Capture() == null, "pulado");
            rig.Service.Forget();
            Assert(ReferenceEquals(moved, rig.Service.Capture()), "a area nova e lida da tela atual");
            Equal(1, rig.Desktop.GdiCopies, "uma copia pelo GDI");
            Assert(rig.Service.Capture() == null, "e so uma vez");
        });

        Test("captura: so interessa o que muda na area e fora das janelas do programa", () =>
        {
            var area = new RectI(100, 100, 200, 200);
            var own = new[] { new RectI(120, 120, 50, 50) };
            bool Touches(params RectI[] changed) => LiveTranslator.Touches(changed, area, () => own);
            Assert(!Touches(), "nada mudou");
            Assert(!Touches(new RectI(0, 0, 100, 400)), "encostado por fora");
            Assert(Touches(new RectI(0, 0, 101, 101)), "um pixel dentro");
            Assert(!Touches(new RectI(130, 130, 10, 10), new RectI(0, 0, 50, 50)), "janela do programa e fora da area");
            Assert(Touches(new RectI(130, 130, 41, 10)), "passa da janela do programa");
            Assert(Touches(new RectI(130, 130, 10, 10), new RectI(200, 200, 5, 5)), "um deles interessa");
            bool asked = false;
            LiveTranslator.Touches(new[] { new RectI(0, 0, 50, 50) }, area, () => { asked = true; return own; });
            Assert(!asked, "fora da area nem pergunta ao Windows pelas janelas");
        });
    }
}
