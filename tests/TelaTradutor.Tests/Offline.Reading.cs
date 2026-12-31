using System.Diagnostics;
using System.Drawing;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation.Local;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests;

/// <summary>
/// Ler no computador, como a pessoa le: abre uma pagina comprida, rola um pouco, rola muito. Mede quanto tempo o texto fica sem
/// traducao, com o leitor e o tradutor de verdade, e confere que quem rolou ate um lugar ve o mesmo que quem abriu a pagina ali.
/// </summary>
public static partial class Offline
{
    private const int PageLeft = 420, PageTop = 90;

    /// <summary>Um site de 1920x1080: barra em cima e menu do lado, parados, e as paginas uma embaixo da outra no meio.</summary>
    private sealed class Site
    {
        private readonly PixelBuffer _frame, _pages;

        public Site(params string[] pages)
        {
            var images = pages.Select(p => PageTests.Load(Path.Combine(PageTests.Folder, p + ".jpg"))).ToList();
            _pages = new PixelBuffer(images[0].Width, images.Sum(i => i.Height));
            int at = 0;
            foreach (var image in images)
            {
                Buffer.BlockCopy(image.Data, 0, _pages.Data, at, image.Width * image.Height * 4);
                at += image.Width * image.Height * 4;
            }
            _frame = Draw(1920, 1080, g =>
            {
                g.Clear(Color.FromArgb(24, 26, 31));
                Text(g, "Reading corner", 30, Color.White, 40, 26);
                Text(g, "New chapters every week", 20, Color.LightGray, 1560, 32);
                string[] menu = { "Home", "Library", "My favorites", "Settings" };
                for (int i = 0; i < menu.Length; i++) Text(g, menu[i], 24, Color.LightGray, 40, 140 + i * 60);
            });
        }

        public int Bottom => _pages.Height - (1080 - PageTop);

        public PixelBuffer At(int top)
        {
            var view = new PixelBuffer(1920, 1080, (byte[])_frame.Data.Clone());
            for (int y = PageTop; y < 1080; y++)
                Buffer.BlockCopy(_pages.Data, (top + y - PageTop) * _pages.Width * 4, view.Data, (y * 1920 + PageLeft) * 4, _pages.Width * 4);
            return view;
        }
    }

    /// <summary>
    /// Uma palavra sozinha numa tela lisa: um menu, um nome, um grito. O leitor leve deixava um terco delas passar, porque aprendeu com fotos.
    /// </summary>
    private static void Alone()
    {
        using var engine = new OcrEngine(Path.Combine(_root, "models"), OcrProfile.Fast, ComputeDevice.Auto);
        var options = new OcrOptions();
        string[] words = ["Play", "On", "What?", "HP", "Settings", "OK", "Yes", "え？", "はい", "ミカ", "武器", "ユウタ", "セーブ", "三人", "うん", "カラ", "え", "元"];
        (Color Back, Color Ink)[] looks = [(Color.FromArgb(36, 44, 64), Color.White), (Color.FromArgb(120, 120, 120), Color.White), (Color.FromArgb(30, 90, 160), Color.White), (Color.FromArgb(200, 180, 150), Color.FromArgb(40, 30, 20))];
        var (missed, wrong) = (new List<string>(), new List<string>());
        foreach (var (back, ink) in looks)
            for (int i = 0; i < words.Length; i++)
            {
                int size = i % 2 == 0 ? 22 : 34;
                var frame = Draw(1280, 720, g => { g.Clear(back); Text(g, words[i], size, ink, 70, 560, words[i][0] < 128 ? "Segoe UI" : "Yu Gothic UI"); });
                var lines = engine.Read(frame, options);
                string text = string.Concat(lines.Select(l => l.Text)).Replace('?', '？'), name = $"{words[i]} ({size} px, fundo {back.R},{back.G},{back.B})";
                if (lines.Count == 0) missed.Add(name);
                else if (text != words[i].Replace('?', '？') || lines.Min(l => l.Confidence) < new AppSettings().MinConfidence) wrong.Add($"{name}: {text} {lines.Min(l => l.Confidence):P0}");
            }
        int all = words.Length * looks.Length;
        Console.WriteLine($"   {all} palavras sozinhas: {missed.Count} nao vistas, {wrong.Count} lidas errado ou com pouca certeza");
        foreach (var line in missed.Concat(wrong)) Console.WriteLine("   " + line);
        Assert(missed.Count == 0, "palavras nao vistas: " + string.Join(", ", missed));
        Assert(wrong.Count <= all / 10, "palavras lidas errado: " + string.Join(", ", wrong));
    }

    private static LocalProvider RealTranslator(out IDisposable owner)
    {
        var http = new HttpClient();
        var engine = new LocalEngine(new LanguagePackStore(Path.Combine(Path.GetTempPath(), "TelaTradutor-previa"), http, LocalTranslationTests.RealLanguages));
        owner = engine;
        return new LocalProvider(engine, null, "pt-BR");
    }

    private static void ReadingAlong()
    {
        var provider = RealTranslator(out var owner);
        using var _ = owner;
        // O tradutor abre o modelo na primeira frase: isso nao e leitura.
        provider.TranslateAsync(new[] { "Good morning." }, null, "pt-BR", default).GetAwaiter().GetResult();
        var problems = new List<string>();
        foreach (var (name, pages) in new[] { ("noticia e forum", new[] { "21-noticia", "22-forum" }), ("quadrinho", new[] { "13-webtoon", "01-comum", "26-tirinha" }) })
        {
            var site = new Site(pages);
            var stops = new List<(string What, PixelBuffer Frame, List<Caption> Captions)>();
            using (var run = new Session(new PixelBuffer(1920, 1080), provider, interval: 300, likeDxgi: true))
            {
                var seen = new List<(long At, List<string> Texts)>();
                run.Published = s => { lock (seen) seen.Add((Stopwatch.GetTimestamp(), s.Captions.Select(c => c.Text).ToList())); };
                run.Wait(s => s.State != EngineState.Off, 60000, "comecar");
                Thread.Sleep(1500);

                void Measure(string what, Action act)
                {
                    lock (seen) seen.Clear();
                    long begin = Stopwatch.GetTimestamp();
                    act();
                    long stop = Stopwatch.GetTimestamp();
                    var quiet = Stopwatch.StartNew();
                    int count = -1;
                    while (quiet.ElapsedMilliseconds < 2000 || run.Latest.Captions.Count == 0)
                    {
                        Thread.Sleep(20);
                        lock (seen) if (seen.Count != count) { count = seen.Count; quiet.Restart(); }
                        if (Stopwatch.GetElapsedTime(stop).TotalSeconds > 40) throw new Exception("a tela nunca fica pronta: " + what);
                    }
                    List<(long At, List<string> Texts)> all;
                    lock (seen) all = seen.ToList();
                    var final = run.Latest.Captions.Select(c => c.Text).ToList();
                    double Ready(double share)
                    {
                        int needed = (int)Math.Ceiling(final.Count * share);
                        foreach (var (at, texts) in all)
                            if (at >= stop && final.Count(texts.Contains) >= needed) return Stopwatch.GetElapsedTime(stop, at).TotalMilliseconds;
                        return -1;
                    }
                    // Enquanto se mexe: quanto da tela, em media, esta traduzido.
                    double during = 0, span = Stopwatch.GetElapsedTime(begin, stop).TotalMilliseconds;
                    for (int i = 0; i < all.Count && all[i].At < stop; i++)
                        during += all[i].Texts.Count * Stopwatch.GetElapsedTime(all[i].At, i + 1 < all.Count ? Math.Min(all[i + 1].At, stop) : stop).TotalMilliseconds;
                    Console.WriteLine($"   {name}, {what}: 1a legenda {Ready(0.01):F0} ms, metade {Ready(0.5):F0} ms, tudo {Ready(1):F0} ms; {final.Count} legendas" +
                        (span > 100 ? $"; andando, {during / span:F1} legendas na tela" : ""));
                    stops.Add((what, run.Frame, run.Latest.Captions.ToList()));
                    // O que ja estava traduzido anda com a pagina, sem esperar leitura nenhuma. Folga larga: o computador da prova e lento.
                    if (span > 100 && during / span < 3) problems.Add($"{name}, {what}: a pagina anda sem traducao ({during / span:F1} legendas)");
                    if (what == "rolar 120" && Ready(0.5) is < 0 or > 600) problems.Add($"{name}, {what}: {Ready(0.5):F0} ms para o que ja estava na tela");
                }

                Measure("abrir", () => run.Frame = site.At(0));
                Measure("rolar 120", () => run.Frame = site.At(120));
                Measure("rolar 400", () => run.Frame = site.At(520));
                Measure("rolar devagar 900 em 1,5 s", () => { for (int i = 1; i <= 90; i++) { run.Frame = site.At(520 + i * 10); Thread.Sleep(16); } });
                Measure("rolar depressa 1500 em 0,5 s", () => { for (int i = 1; i <= 30; i++) { run.Frame = site.At(1420 + i * 50); Thread.Sleep(16); } });
                Measure("voltar 700", () => run.Frame = site.At(2220));
            }
            // Quem rolou ate ali ve o mesmo que quem abriu a pagina ali.
            foreach (var (what, frame, captions) in stops)
            {
                using var fresh = new Session(frame, provider, interval: 300, likeDxgi: true);
                var still = Stopwatch.StartNew();
                int count = -1;
                while (still.ElapsedMilliseconds < 700 || fresh.Latest.Captions.Count == 0)
                {
                    Thread.Sleep(20);
                    lock (fresh.History) if (fresh.History.Count != count) { count = fresh.History.Count; still.Restart(); }
                }
                var there = fresh.Latest.Captions;
                string Say(Caption c) => $"{c.Box.X},{c.Box.Y},{c.Box.W},{c.Box.H} \"{c.Text}\"";
                bool In(Caption c, IEnumerable<Caption> list) => list.Any(o => o.Text == c.Text && Math.Abs(o.Box.X - c.Box.X) <= 8 && Math.Abs(o.Box.Y - c.Box.Y) <= 8 && Math.Abs(o.FontPx - c.FontPx) <= 2);
                foreach (var c in captions.Where(c => !In(c, there))) Console.WriteLine($"   {name}, {what}: so rolando: {Say(c)}");
                foreach (var c in there.Where(c => !In(c, captions))) Console.WriteLine($"   {name}, {what}: so abrindo ali: {Say(c)}");
                static string Plain(Caption c) => string.Join(' ', c.Text.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries));
                var (rolled, opened) = (captions.Select(Plain).ToHashSet(), there.Select(Plain).ToHashSet());
                // Um texto cortado na beira da tela pode ser lido de dois jeitos.
                int apart = Math.Max(rolled.Except(opened).Count(), opened.Except(rolled).Count());
                if (apart > 1) problems.Add($"{name}, {what}: {apart} textos diferentes de quem abriu a pagina ali");
            }
        }
        Assert(problems.Count == 0, string.Join("; ", problems));
    }
}
