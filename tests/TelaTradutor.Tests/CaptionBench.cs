using System.Diagnostics;
using System.Reflection;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Tests;

/// <summary>
/// Quanto custa desenhar as legendas sobre uma tela cheia (20 legendas em 1920 x 1080), numa
/// camada longe de qualquer monitor. Uso: --legendas-tempo [repeticoes].
/// </summary>
public static class CaptionBench
{
    private static readonly string[] Lines =
    {
        "Finalmente nos encontramos. Conte o que aconteceu na floresta do norte.", "Objetivo: ir à floresta do norte", "Equipamento",
        "Itens", "Mapa", "Salvar", "Opções", "Você conseguiu a chave da torre!", "Não dá para voltar agora, a ponte caiu.", "Mina",
    };

    public static int Run(int rounds)
    {
        QuietApp.Start();
        var screen = new RectI(0, 0, 1920, 1080);
        var style = new CaptionStyle(1, MatchColors: false, Dark: true);
        var measurer = new WpfTextMeasurer("pt-BR");
        using var overlay = new OverlayWindow();
        overlay.Cover(screen.Offset(-30000, -30000));
        var open = typeof(OverlayWindow).GetMethod("Open", BindingFlags.Instance | BindingFlags.NonPublic)!;

        // Cada rodada muda o numero no fim das falas: desenho novo, como numa cena nova do jogo.
        List<TextBlock> Blocks(int round) => Enumerable.Range(0, 20).Select(i => new TextBlock
        {
            Text = "原文", Translation = $"{Lines[i % Lines.Length]} {round}", Confidence = 1, LineHeight = 20 + i % 4 * 4, Lines = new List<OcrLine>(),
            Bounds = new RectI(40 + i % 4 * 460, 40 + i / 4 * 190, 120 + i % 3 * 130, 30), State = BlockState.Translated, Background = 0x203040, Foreground = 0xFFFFFF,
        }).ToList();

        List<double> layoutNew = new(), layoutSame = new(), full = new(), one = new(), first = new(), frame = new(), reveal = new(), alone = new();
        for (int round = 0; round < rounds + 20; round++)
        {
            double Time(Action action)
            {
                long start = Stopwatch.GetTimestamp();
                action();
                return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            var blocks = Blocks(round);
            LayoutResult layout = null!;
            double a = Time(() => layout = LayoutEngine.Arrange(screen, blocks, measurer, new LayoutOptions()));
            double b = Time(() => LayoutEngine.Arrange(screen, blocks, measurer, new LayoutOptions()));
            Program.Equal(20, layout.Captions.Count, "legendas");
            overlay.ClearNow();
            double c = Time(() => overlay.Render(layout.Captions, style));
            double pure = Time(() => { foreach (var caption in layout.Captions) OverlayWindow.Rasterize(caption, style); });
            blocks[0].Translation += "!";
            var changed = LayoutEngine.Arrange(screen, blocks, measurer, new LayoutOptions()).Captions;
            double d = Time(() => overlay.Render(changed, style));

            overlay.ClearNow();
            foreach (var block in blocks) block.Translation += ".";
            var some = LayoutEngine.Arrange(screen, blocks, measurer, new LayoutOptions()).Captions.Take(10).ToList();
            double e = Time(() => overlay.Render(some, style, animate: true));
            double sum = 0;
            for (int i = 2; i <= 10; i++)
            {
                double step = Time(() => open.Invoke(overlay, new object[] { i / 10.0 }));
                sum += step;
                if (round >= 20) frame.Add(step);
            }
            if (round < 20) continue; // aquecimento
            layoutNew.Add(a); layoutSame.Add(b); full.Add(c); alone.Add(pure); one.Add(d); first.Add(e); reveal.Add(sum);
        }
        void Print(string name, List<double> values)
        {
            values.Sort();
            Console.WriteLine($"{name,-44} mediana {DiagnosticsService.Percentile(values.ToArray(), 0.5),7:F3} ms   p95 {DiagnosticsService.Percentile(values.ToArray(), 0.95),7:F3} ms");
        }
        Print("posicionar 20 textos novos", layoutNew);
        Print("posicionar os mesmos 20 de novo", layoutSame);
        Print("desenhar a tela cheia (20 novas)", full);
        Print("so os desenhos, um por um", alone);
        Print("trocar 1 legenda de 20", one);
        Print("10 novas com abertura: primeiro quadro", first);
        Print("10 novas com abertura: cada quadro seguinte", frame);
        Print("10 novas com abertura: soma dos 9 quadros", reveal);
        return 0;
    }
}
