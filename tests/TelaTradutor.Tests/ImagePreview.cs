using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Text;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Tests;

/// <summary>
/// Passa imagens (capturas de tela salvas) pelo programa inteiro: leitura, agrupamento, traducao neste computador e desenho das
/// legendas por cima, sem abrir nada na tela.
/// Uso: --preview entrada.png saida.png; ou --paginas pasta [preciso], para as paginas conhecidas (PageTests), com a conferencia do que
/// saiu errado. Le como o perfil Automatico, o de quase todo mundo, ou como o de Precisao.
/// </summary>
public static class ImagePreview
{
    public static int Run(string input, string output)
    {
        using var reader = new Reader();
        var page = reader.Show(input, print: true);
        PageTests.Save(page, output);
        return 0;
    }

    /// <summary>As paginas conhecidas, lidas de verdade. No fim, as linhas lidas, para virar o linhas.txt da conferencia rapida.</summary>
    public static int Pages(string folder, bool precise, int part, int parts)
    {
        using var reader = new Reader(precise);
        var wrong = new List<string>();
        foreach (var file in Directory.GetFiles(PageTests.Folder, "*.jpg").Order().Where((_, i) => i % parts == part))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            Console.WriteLine($"== {name}");
            var page = reader.Show(file, print: true);
            foreach (var line in reader.Lines) Console.WriteLine($"LINHA {name}|{line.Bounds.X},{line.Bounds.Y},{line.Bounds.W},{line.Bounds.H}{(line.Leans ? FormattableString.Invariant($",{line.Box.Angle * 180 / MathF.PI:0.0}") : "")}|{line.Text}");
            wrong.AddRange(PageTests.Check(name, page));
            Directory.CreateDirectory(folder);
            PageTests.Save(page, Path.Combine(folder, $"pagina-{name}.jpg"));
        }
        foreach (var one in wrong) Console.WriteLine("FALTA " + one);
        Console.WriteLine($"{wrong.Count} textos errados");
        return wrong.Count == 0 ? 0 : 1;
    }

    private sealed class Reader : IDisposable
    {
        private readonly OcrEngine _ocr;
        private readonly HttpClient _http = new();
        private readonly LocalEngine _engine;
        public List<OcrLine> Lines { get; private set; } = [];

        public Reader(bool precise = false)
        {
            var root = AppContext.BaseDirectory;
            while (!Directory.Exists(Path.Combine(root, "models"))) root = Path.GetDirectoryName(root.TrimEnd('\\'))!;
            _ocr = new OcrEngine(Path.Combine(root, "models"), precise ? OcrProfile.Accurate : OcrProfile.Fast, ComputeDevice.Auto);
            _engine = new LocalEngine(new LanguagePackStore(Path.Combine(Path.GetTempPath(), "TelaTradutor-previa"), _http, LocalTranslationTests.RealLanguages));
        }

        public PageTests.Page Show(string file, bool print)
        {
            var image = PageTests.Load(file);

            Lines = _ocr.Read(image, new OcrOptions { DenoiseDetect = true, ExtraScripts = [OcrScript.Korean, OcrScript.Cyrillic, OcrScript.Arabic] });
            var page = PageTests.Read(image, Lines, texts => _engine.TranslateAsync(texts, null, "pt-BR").GetAwaiter().GetResult().Select(r => r.Text).ToList());
            if (print)
                foreach (var b in page.Blocks.OrderBy(b => b.Bounds.Y).ThenBy(b => b.Bounds.X))
                {
                    var shown = page.Layout.Captions.FirstOrDefault(c => c.BlockId == b.Id) is { } caption ? $"{caption.FontPx:F0} px, {caption.Weight}{(caption.Paper != null ? ", no balao" : "")}, cor {b.Foreground:X6}, contorno {b.Outline:X}, linha {b.LineHeight}, fundo {(caption.Behind is not { } behind ? "nenhum" : behind.IsFlat ? "liso" : behind.IsDrawing ? "desenho" : "malha")} em {caption.Box.X},{caption.Box.Y},{caption.Box.W},{caption.Box.H}" : page.Layout.NotShown.GetValueOrDefault(b.Id) ?? b.Reason ?? b.State.ToString();
                    Console.WriteLine($"  [{b.Bounds.X},{b.Bounds.Y}] {b.Confidence:F2} {b.Text} -> {b.Translation} ({shown})");
                }
            return page;
        }

        public void Dispose() { _ocr.Dispose(); _engine.Dispose(); _http.Dispose(); }
    }
}
