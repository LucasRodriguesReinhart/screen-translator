using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using TelaTradutor.App;
using TelaTradutor.Core;
using static TelaTradutor.Tests.Program;

namespace TelaTradutor.Tests.Janelas;

/// <summary>A base da marca: letras embutidas, icones, paletas e a luz.</summary>
internal static class BrandScenarios
{
    /// <summary>O arquivo de onde o WPF tirou a letra: se a familia nao for achada, vem uma do Windows.</summary>
    internal static GlyphTypeface Glyphs(string key, FontWeight weight)
    {
        var family = (FontFamily)Application.Current.FindResource(key);
        Assert(new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal).TryGetGlyphTypeface(out var glyphs), key + ": sem letra");
        return glyphs;
    }

    private static string FontFile(string key, FontWeight weight) =>
        Path.GetFileName(Uri.UnescapeDataString(Glyphs(key, weight).FontUri.AbsolutePath)).ToLowerInvariant();

    private static Color Tone(string key) => ((SolidColorBrush)Application.Current.FindResource(key)).Color;

    private static Color Hex(string color) => (Color)ColorConverter.ConvertFromString(color);

    /// <summary>O contraste entre duas cores, pela conta da WCAG.</summary>
    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte value) => value / 255.0 is var v && v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static void Run(HiddenWindows.Bench bench)
    {
        Test("marca: as letras embutidas carregam (LN Caminho e Archivo 400, 600 e 700)", () =>
        {
            Equal("lncaminho-titulo.ttf", FontFile("LetraTitulo", FontWeights.ExtraBold));
            Equal("archivo-400.ttf", FontFile("LetraTexto", FontWeights.Normal));
            Equal("archivo-600.ttf", FontFile("LetraTexto", FontWeights.SemiBold));
            Equal("archivo-700.ttf", FontFile("LetraTexto", FontWeights.Bold));
        });

        Test("marca: todos os icones desenham dentro da caixa de 24", () =>
        {
            int count = 0;
            foreach (var name in Icons.Names)
            {
                var icon = Icons.Get(name);
                var bounds = icon.Light == null ? icon.Base.Bounds : Rect.Union(icon.Base.Bounds, icon.Light.Bounds);
                Assert(bounds is { Left: >= 0, Top: >= 0, Right: <= 24, Bottom: <= 24 } && bounds.Width > 6 && bounds.Height > 1, $"{name}: {bounds}");
                count++;
            }
            Equal(52, count, "icones");
        });

        Test("marca: Dia e Noite tem as mesmas cores com nome, e a luz troca no programa inteiro", () =>
        {
            ResourceDictionary Palette(string name) => new() { Source = new Uri($"/TelaTradutor;component/Brand/Palette.{name}.xaml", UriKind.Relative) };
            var day = Palette("Dia").Keys.Cast<string>().Order().ToList();
            Equal(string.Join(" ", day), string.Join(" ", Palette("Noite").Keys.Cast<string>().Order()), "chaves");
            Equal(24, day.Count, "chaves");

            int changes = 0;
            void Count() => changes++;
            ThemeManager.Changed += Count;
            try
            {
                ThemeManager.Apply(AppTheme.Light, AccentColor.Coral);
                Equal(Hex("#FF5236"), Tone("Luz"), "luz");
                Equal(Hex("#05081A"), Tone("LuzTinta"), "texto sobre a luz");
                Equal(Hex("#C3402F"), Tone("LuzTexto"), "luz como texto, de dia");
                Equal(Hex("#FF5236"), Tone("MolduraFoco"), "foco na moldura, de dia");
                Equal(Hex("#FFFFFF"), Tone("Fundo"), "fundo de dia");
                ThemeManager.Apply(AppTheme.Dark, AccentColor.Coral);
                Equal(Hex("#FFA798"), Tone("LuzTexto"), "luz como texto, de noite");
                Equal(Hex("#FFA798"), Tone("MolduraFoco"), "foco na moldura, de noite: a luz clara");
                Equal(Hex("#05081A"), Tone("Fundo"), "fundo de noite");
                Equal(Hex("#FF5236"), Tone("Luz"), "a luz continua depois de trocar o tema");
                ThemeManager.Apply(AppTheme.Dark, AccentColor.Coral);
                Equal(2, changes, "avisa so quando algo muda");
                foreach (var accent in Enum.GetValues<AccentColor>())
                {
                    ThemeManager.Apply(AppTheme.Dark, accent);
                    Equal(ThemeManager.Light(accent), Tone("Luz"), accent.ToString());
                    double contrast = Contrast(Tone("LuzTinta"), Tone("Luz"));
                    Assert(contrast >= 4.5, $"{accent}: texto sobre a luz com contraste {contrast:F2}");
                    double ring = Contrast(Tone("MolduraFoco"), Tone("Moldura"));
                    Assert(ring >= 3, $"{accent}: o anel de foco se ve na moldura, contraste {ring:F2}");
                }
            }
            finally
            {
                ThemeManager.Changed -= Count;
                ThemeManager.Apply(AppTheme.Light, AccentColor.Blue);
            }
            Equal(Hex("#2A4DFF"), Tone("Luz"), "azul de volta");
            // A barra de rolagem parada e a linha do deslizante se veem sobre o fundo, nos dois temas.
            foreach (var palette in new[] { Palette("Dia"), Palette("Noite") })
            {
                double rail = Contrast(((SolidColorBrush)palette["Trilho"]).Color, ((SolidColorBrush)palette["Fundo"]).Color);
                Assert(rail >= 3, $"trilho com contraste {rail:F2}");
            }
            bench.NoErrors();
        });

        Test("marca: o corte tem a inclinacao do N e, com as animacoes reduzidas, tudo vai direto ao fim", () =>
        {
            Equal(0.768, Cut.Slope, "inclinacao");
            // Dentro do recorte ate a diagonal, que passa por x = 100 no topo e desce 0,768 para a direita por pixel.
            var edge = Cut.Edge(400, 200, new TranslateTransform(100, 0));
            foreach (double y in new[] { 1.0, 100, 199 })
            {
                double x = 100 + 0.768 * y;
                Assert(edge.FillContains(new Point(x - 1, y)) && !edge.FillContains(new Point(x + 1, y)), "a borda em y = " + y);
            }

            var box = new System.Windows.Shapes.Rectangle { Width = 40, Height = 40, Opacity = 1 };
            box.Measure(new Size(40, 40));
            box.Arrange(new Rect(0, 0, 40, 40));
            bool done = false;
            Motion.Reduced = true;
            try
            {
                Motion.To(box, UIElement.OpacityProperty, 0.25, 500, Motion.Sai, done: () => done = true);
                Equal(0.25, box.Opacity, "valor final na hora");
                Assert(done && !box.HasAnimatedProperties, "nada fica andando");
                Cut.Reveal(box);
                Assert(box.Clip == null, "sem corte: o conteudo aparece inteiro");
            }
            finally { Motion.Reduced = false; }
        });

        Test("marca: na lista suspensa um nome comprido termina em reticencias, em vez de rolar para o lado", () =>
        {
            // A lista nao e aberta: aberta, ela apareceria no monitor de quem usa o computador.
            var combo = new System.Windows.Controls.ComboBox { ItemsSource = new[] { "curto" } };
            var window = HiddenWindows.Host(combo);
            combo.ApplyTemplate();
            var popup = (System.Windows.Controls.Primitives.Popup)combo.Template.FindName("PART_Popup", combo);
            var scroll = (System.Windows.Controls.ScrollViewer)((System.Windows.Controls.Border)popup.Child).Child;
            scroll.ApplyTemplate();
            Equal(System.Windows.Controls.ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility, "sem rolagem para o lado");

            var item = new System.Windows.Controls.ComboBoxItem { Content = "Um título de janela muito, muito comprido, que não cabe na largura da lista de janelas" };
            item.Measure(new Size(200, 44));
            item.Arrange(new Rect(0, 0, 200, 44));
            var text = HiddenWindows.Find<System.Windows.Controls.TextBlock>(item).Single();
            Assert(text.TextTrimming == TextTrimming.CharacterEllipsis && Tips.IsCut(text), "cortado com reticencias");
            Equal((string)item.Content, text.ToolTip as string, "o nome inteiro fica na dica");
            window.Close();
        });

        // Pedir uma chave que nao existe nao da erro (DynamicResource, SetResourceReference): a peca so fica sem cor.
        Test("marca: toda chave de recurso que o programa pede existe nas duas paletas, no tema ou na propria pagina", () =>
        {
            ResourceDictionary Load(string name) => new() { Source = new Uri($"/TelaTradutor;component/Brand/{name}.xaml", UriKind.Relative) };
            var known = Load("Palette.Dia").Keys.OfType<string>().Intersect(Load("Palette.Noite").Keys.OfType<string>())
                .Concat(Load("Theme").Keys.OfType<string>()).ToHashSet();
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "src", "TelaTradutor.App"))) folder = folder.Parent;
            Assert(folder != null, "nao achei as fontes do programa a partir de " + AppContext.BaseDirectory);
            var sources = Directory.EnumerateFiles(Path.Combine(folder!.FullName, "src", "TelaTradutor.App"), "*", SearchOption.AllDirectories)
                .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.Contains(@"\obj\") && !f.Contains(@"\bin\")).ToList();
            var missing = new List<string>();
            int asked = 0;
            foreach (var file in sources)
            {
                string text = File.ReadAllText(file);
                // As chaves da propria janela ou pagina valem para o XAML e para o codigo dela.
                string markup = file.EndsWith(".cs") ? file[..^3] : file;
                var local = File.Exists(markup) ? Regex.Matches(File.ReadAllText(markup), "x:Key=\"(\\w+)\"").Select(m => m.Groups[1].Value).ToHashSet() : new HashSet<string>();
                // E as do dicionario que ela junta as suas.
                if (File.Exists(markup))
                    foreach (Match shared in Regex.Matches(File.ReadAllText(markup), "Source=\"/TelaTradutor;component/Brand/(\\w+)\\.xaml\"")) local.UnionWith(Load(shared.Groups[1].Value).Keys.OfType<string>());
                var keys = file.EndsWith(".xaml")
                    ? Regex.Matches(text, @"\{(?:DynamicResource|StaticResource)\s+(\w+)\}").Select(m => m.Groups[1].Value)
                    : Regex.Matches(text, @"(?:SetResourceReference|FindResource)\((.*?)\);").SelectMany(m => Regex.Matches(m.Groups[1].Value, "\"(\\w+)\"")).Select(m => m.Groups[1].Value);
                foreach (var key in keys)
                {
                    asked++;
                    if (!known.Contains(key) && !local.Contains(key)) missing.Add($"{Path.GetFileName(file)}: {key}");
                }
            }
            Assert(asked > 300, $"so {asked} pedidos de recurso achados: a busca nao esta lendo as fontes");
            Assert(missing.Count == 0, "chaves que nao existem: " + string.Join(", ", missing.Distinct()));
        });
    }
}
