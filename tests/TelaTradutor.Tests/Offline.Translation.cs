using System.Diagnostics;
using System.Drawing;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>Cenarios do caminho da traducao (o ciclo e a leitura ficam em Offline.cs).</summary>
public static partial class Offline
{
    private static PixelBuffer CounterFrame(int score, int hp) => Draw(1280, 720, g =>
    {
        g.Clear(Color.FromArgb(18, 24, 38));
        Text(g, "Quest: find the lost sword", 24, Color.Gold, 30, 30);
        Text(g, "Press E to open the door", 20, Color.White, 980, 590);
        Text(g, $"Score: {score}", 26, Color.White, 30, 520);
        Text(g, $"HP {hp} / 300", 26, Color.White, 30, 590);
    });

    private static bool IsCounter(string text) => text.StartsWith("Score") || text.StartsWith("HP");

    /// <summary>
    /// Placar e vida mudando de valor: um pedido por molde, nao um por valor, e a legenda do
    /// valor novo sai na mesma leitura, sem ficar um tempo vazia esperando o tradutor.
    /// </summary>
    private static void Counters()
    {
        const int values = 10;
        var provider = new FakeProvider { DelayMs = 250 };
        using var run = new Session(CounterFrame(1250, 120), provider, interval: 100, likeDxgi: true);
        run.Wait(s => s.Displayed >= 4 && s.Pending == 0, 60000, "primeira tela");
        lock (run.History) run.History.Clear();

        var delays = new List<long>();
        for (int i = 1; i < values; i++)
        {
            int score = 1250 + i * 37, hp = 120 - i * 7;
            var watch = Stopwatch.StartNew();
            run.Frame = CounterFrame(score, hp);
            run.Wait(s => s.Captions.Any(c => c.Text.Contains(score.ToString())) && s.Captions.Any(c => c.Text.Contains($"HP {hp} ")),
                10000, $"legendas de {score} e {hp}");
            delays.Add(watch.ElapsedMilliseconds);
            Thread.Sleep(250);
        }

        List<Snapshot> seen;
        lock (run.History) seen = run.History.ToList();
        List<string> sent;
        lock (provider.Batches) sent = provider.Batches.SelectMany(b => b).Where(IsCounter).ToList();
        var read = seen.SelectMany(s => s.Regions).Select(r => r.Original).Where(IsCounter).Distinct().ToList();
        int patterns = read.Append("Score: 1250").Append("HP 120 / 300")
            .Select(t => NumberTemplate.Pattern(TextFilters.ForTranslation(t), "pt-BR")).Distinct().Count();
        // Trecho do contador lido e ainda sem legenda: e o que o jogador veria piscar a cada valor.
        int waiting = seen.Sum(s => s.Regions.Count(r => IsCounter(r.Original) && r.Translation == null));
        int wrong = seen.Sum(s => s.Regions.Count(r => IsCounter(r.Original) && r.Translation != null &&
                                                      r.Translation != "pt:" + TextFilters.ForTranslation(r.Original)));
        delays.Sort();
        Console.WriteLine($"   {values} valores de placar e de vida ({read.Count} textos lidos apos o primeiro): {sent.Count} pedidos ao tradutor, {patterns} moldes");
        Console.WriteLine($"   da troca do numero ate as duas legendas novas: mediana {delays[delays.Count / 2]} ms, maximo {delays[^1]} ms");
        Console.WriteLine($"   leituras com o contador sem legenda: {waiting}; legendas com numero errado: {wrong}");
        Equal(0, wrong, "legenda com numero que nao e o da tela");
        Equal(patterns, sent.Count, "pedidos (um por molde)");
        Equal(0, waiting, "contador sem legenda esperando o tradutor");
    }
}
