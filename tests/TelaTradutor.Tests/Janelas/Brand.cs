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
            Equal(55, count, "icones");
        });

        Test("marca: Dia e Noite tem as mesmas cores com nome, e a luz troca no programa inteiro", () =>
        {
            ResourceDictionary Palette(string name) => new() { Source = new Uri($"/TelaTradutor;component/Brand/Palette.{name}.xaml", UriKind.Relative) };
            var day = Palette("Dia").Keys.Cast<string>().Order().ToList();
            Equal(string.Join(" ", day), string.Join(" ", Palette("Noite").Keys.Cast<string>().Order()), "chaves");
            Equal(20, day.Count, "chaves");

            int changes = 0;
            void Count() => changes++;
            ThemeManager.Changed += Count;
            try
            {
                ThemeManager.Apply(AppTheme.Light, AccentColor.Coral);
                Equal(Hex("#FF5236"), Tone("Luz"), "luz");
                Equal(Hex("#05081A"), Tone("LuzTinta"), "texto sobre a luz");
                Equal(Hex("#C3402F"), Tone("LuzTexto"), "luz como texto, de dia");
                Equal(Hex("#FFFFFF"), Tone("Fundo"), "fundo de dia");
                ThemeManager.Apply(AppTheme.Dark, AccentColor.Coral);
                Equal(Hex("#FFA798"), Tone("LuzTexto"), "luz como texto, de noite");
                Equal(Hex("#05081A"), Tone("Fundo"), "fundo de noite");
                Equal(Hex("#FF5236"), Tone("Luz"), "a luz continua depois de trocar o tema");
                ThemeManager.Apply(AppTheme.Dark, AccentColor.Coral);
                Equal(2, changes, "avisa so quando algo muda");
                foreach (var accent in Enum.GetValues<AccentColor>())
                {
                    ThemeManager.Apply(AppTheme.Dark, accent);
                    Equal(ThemeManager.Light(accent), Tone("Luz"), accent.ToString());
                }
            }
            finally
            {
                ThemeManager.Changed -= Count;
                ThemeManager.Apply(AppTheme.Light, AccentColor.Blue);
            }
            Equal(Hex("#2A4DFF"), Tone("Luz"), "azul de volta");
            bench.NoErrors();
        });
    }
}
