using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TelaTradutor.Core.Native;

namespace TelaTradutor.Tests;

/// <summary>
/// Janela de teste executada em outro processo e comandada pela entrada padrao:
/// "image caminho", "english", "many", "video", "game", "scale N", "blank", "exit".
/// </summary>
public static class TestPageHost
{
    public const string Title = "TT-Pagina-de-Teste";
    public const int Width = 1280, Height = 720, X = 60, Y = 60;

    private sealed class Surface : FrameworkElement
    {
        public string Mode = "blank";
        public BitmapSource? Image;
        public double Zoom = 1;
        public int Tick;
        public int Subtitle;

        public static readonly string[] Subtitles =
        {
            "I will never give up on my dream.", "The train leaves at seven o'clock tonight.",
            "Where did you hide the ancient map?", "We should wait for the storm to pass.",
        };

        public static readonly string[] English =
        {
            "The quick brown fox jumps over the lazy dog.", "Your changes have been saved successfully.",
            "Please restart the computer to finish the update.", "This website uses cookies to improve your experience.",
            "Download the latest version of the application.",
        };

        private static void Text(DrawingContext dc, string text, double size, Brush brush, double x, double y, string font = "Segoe UI")
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(font), size, brush, 1.0);
            dc.DrawText(ft, new Point(x, y));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, TestPageHost.Width, TestPageHost.Height));
            switch (Mode)
            {
                case "image" when Image != null:
                    dc.DrawImage(Image, new Rect(0, 0, Image.PixelWidth, Image.PixelHeight));
                    break;
                case "english":
                    dc.PushTransform(new ScaleTransform(Zoom, Zoom));
                    for (int i = 0; i < English.Length; i++) Text(dc, English[i], 18, Brushes.Black, 60, 50 + i * 80);
                    dc.Pop();
                    break;
                case "many":
                    var words = new[] { "Open file", "Save changes", "Network settings", "Delete account", "Show history", "Print preview",
                        "Sound options", "Start download", "Help center", "Log out now", "Change password", "Send message" };
                    for (int row = 0; row < 20; row++)
                        for (int col = 0; col < 5; col++)
                            Text(dc, $"{words[(row * 5 + col) % words.Length]} {(char)('A' + col)}{(char)('A' + row)}", 14, Brushes.Black, 24 + col * 250, 14 + row * 35);
                    break;
                case "video":
                    dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, TestPageHost.Width, TestPageHost.Height));
                    // "Filme" em movimento acima da area da legenda.
                    for (int i = 0; i < 12; i++)
                        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb((byte)(40 + i * 17), 60, (byte)(200 - i * 12))), null,
                            new Point((Tick * (3 + i) + i * 117) % TestPageHost.Width, 80 + i * 38), 36, 36);
                    Text(dc, Subtitles[Subtitle % Subtitles.Length], 30, Brushes.White, 300, 630);
                    break;
                case "game":
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(20, 30, 50)), null, new Rect(0, 0, TestPageHost.Width, TestPageHost.Height));
                    for (int i = 0; i < 40; i++)
                        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(50, (byte)(60 + i * 4), 80)), null,
                            new Rect((i * 97 + Tick * 6) % TestPageHost.Width, 140 + i * 11 % 420, 28, 28));
                    Text(dc, "Quest: find the lost sword", 24, Brushes.Gold, 30, 30);
                    Text(dc, "Press E to open the door", 22, Brushes.White, 470, 660);
                    Text(dc, "体力がなくなりました", 26, Brushes.OrangeRed, 920, 40, "Yu Gothic UI");
                    break;
            }
        }
    }

    public static int Run()
    {
        var surface = new Surface();
        var window = new Window
        {
            Title = Title, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true,
            ShowInTaskbar = true, Content = surface, Width = Width, Height = Height, Left = X, Top = Y,
            ShowActivated = false,
        };
        window.SourceInitialized += (_, _) => Win32.SetWindowPos(new WindowInteropHelper(window).Handle, Win32.HWND_TOPMOST,
            X, Y, Width, Height, Win32.SWP_NOACTIVATE);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            surface.Tick++;
            if (surface.Mode is "video" or "game") surface.InvalidateVisual();
        };
        timer.Start();

        var app = new Application();
        var reader = new Thread(() =>
        {
            string? line;
            while ((line = Console.ReadLine()) != null && line != "exit")
            {
                var command = line;
                app.Dispatcher.Invoke(() =>
                {
                    var parts = command.Split(' ', 2);
                    switch (parts[0])
                    {
                        case "image":
                            var bitmap = new BitmapImage();
                            bitmap.BeginInit();
                            bitmap.CacheOption = BitmapCacheOption.OnLoad;
                            bitmap.UriSource = new Uri(Path.GetFullPath(parts[1]));
                            bitmap.EndInit();
                            surface.Image = bitmap;
                            surface.Mode = "image";
                            break;
                        case "scale": surface.Zoom = double.Parse(parts[1], CultureInfo.InvariantCulture); surface.Mode = "english"; break;
                        case "subtitle": surface.Subtitle = int.Parse(parts[1]); surface.Mode = "video"; break;
                        default: surface.Mode = parts[0]; surface.Zoom = 1; break;
                    }
                    surface.InvalidateVisual();
                });
                Console.WriteLine("done");
            }
            app.Dispatcher.Invoke(app.Shutdown);
        }) { IsBackground = true };
        reader.Start();
        app.Run(window);
        return 0;
    }
}
