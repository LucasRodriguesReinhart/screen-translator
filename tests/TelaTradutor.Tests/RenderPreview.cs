using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;

namespace TelaTradutor.Tests;

/// <summary>
/// Desenha as janelas em imagens sem nunca mostra-las na tela (nada aparece para
/// quem esta usando o computador). Uso: --render pasta
/// </summary>
public static class RenderPreview
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var app = new App.App();
        app.InitializeComponent();
        var temp = Path.Combine(Path.GetTempPath(), "tt-render-" + Guid.NewGuid());
        Directory.CreateDirectory(temp);
        var settings = new SettingsService(Path.Combine(temp, "settings.json"));
        var window = new MainWindow(settings, new DiagnosticsService(temp));
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        var host = new Border { Background = (Brush)app.FindResource("Bg"), Child = root, Width = 430, Height = 760 };
        host.SetValue(TextElement.FontFamilyProperty, new FontFamily("Segoe UI"));
        host.SetValue(TextElement.FontSizeProperty, 13.0);

        var visualType = typeof(MainWindow).GetNestedType("VisualMode", BindingFlags.NonPublic)!;
        void Mode(string name) => typeof(MainWindow).GetMethod("SetVisual", Any)!.Invoke(window, new[] { Enum.Parse(visualType, name) });
        void Show(Snapshot s) => typeof(MainWindow).GetMethod("Show", Any, new[] { typeof(Snapshot) })!.Invoke(window, new object[] { s });

        var running = new Snapshot
        {
            State = EngineState.Running, Message = "Traduzindo o que aparece na tela.", Blocks = 12, Translated = 11, Displayed = 11,
            CaptureStatus = "DXGI Desktop Duplication", Device = "GPU (DirectML), modelo preciso", TranslatorName = "Google (gratuito, não oficial)",
            Translator = ServiceHealth.Online,
        };
        Pump(800);
        Save(host, Path.Combine(folder, "1-desligado.png"));

        typeof(MainWindow).GetMethod("AskConsent", Any)!.Invoke(window, null);
        Pump(400);
        Save(host, Path.Combine(folder, "2-permissao.png"));
        typeof(MainWindow).GetMethod("CloseConsent", Any)!.Invoke(window, new object[] { false });
        Pump(300);

        Mode("Starting");
        foreach (var ms in new[] { 120, 250, 400 })
        {
            Pump(ms == 120 ? 120 : 140);
            Save(host, Path.Combine(folder, $"3-preparando-{ms}ms.png"));
        }
        Show(running);
        Mode("On");
        foreach (var ms in new[] { 150, 350, 900 })
        {
            Pump(ms == 150 ? 150 : ms - 150);
            Save(host, Path.Combine(folder, $"4-ligando-{ms}ms.png"));
        }
        Mode("Busy");
        Pump(700);
        Save(host, Path.Combine(folder, "5-traduzindo.png"));
        Mode("Problem");
        Show(running with { State = EngineState.Running, Translator = ServiceHealth.Offline, Message = "Google: sem conexão. Verifique a internet." });
        Mode("Problem");
        Pump(600);
        Save(host, Path.Combine(folder, "6-problema.png"));

        // Configuracoes, aba por aba.
        var config = new SettingsWindow(settings);
        var configRoot = (FrameworkElement)config.Content;
        config.Content = null;
        var configHost = new Border { Background = (Brush)app.FindResource("Bg"), Child = configRoot, Width = 520, Height = 600 };
        var tabs = FindChild<TabControl>(configRoot)!;
        for (int i = 0; i < tabs.Items.Count; i++)
        {
            tabs.SelectedIndex = i;
            Pump(250);
            Save(configHost, Path.Combine(folder, $"7-config-{i + 1}.png"));
        }

        // Legendas como aparecem sobre a tela.
        var rasterize = typeof(TelaTradutor.App.Overlay.OverlayWindow).GetMethod("Rasterize", BindingFlags.Static | BindingFlags.NonPublic)!;
        var samples = new[]
        {
            new Caption(1, new RectI(0, 0, 300, 26), "Hoje o tempo está bom, não é?", 15, false, default, 0, 0, false),
            new Caption(2, new RectI(0, 0, 300, 26), "Pressione qualquer tecla", 15, true, default, 0x202020, 0xFFFFFF, false),
            new Caption(3, new RectI(0, 0, 300, 26), "Saída (?)", 15, false, default, 0, 0, true),
        };
        var sheet = new WriteableBitmap(320, 110, 96, 96, PixelFormats.Bgr32, null);
        for (int i = 0; i < samples.Length; i++)
        {
            var pixels = (int[])rasterize.Invoke(null, new object[] { samples[i], true, false })!;
            sheet.WritePixels(new Int32Rect(10, 8 + i * 34, 300, 26), pixels, 300 * 4, 0);
        }
        Encode(sheet, Path.Combine(folder, "8-legendas.png"));

        Directory.Delete(temp, true);
        return 0;
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is T found) return found;
            if (FindChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    /// <summary>Deixa as animacoes e o layout andarem por algum tempo.</summary>
    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Save(FrameworkElement element, string path)
    {
        element.Measure(new Size(element.Width, element.Height));
        element.Arrange(new Rect(0, 0, element.Width, element.Height));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)element.Width, (int)element.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        Encode(bitmap, path);
    }

    private static void Encode(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
