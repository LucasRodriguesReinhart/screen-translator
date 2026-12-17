using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace TelaTradutor.Tests;

/// <summary>
/// Jogo de mentira para testes manuais na tela: cena com movimento e falas em japones
/// digitadas letra a letra. Clique ou Enter avanca. A faixa no topo mostra se a janela
/// esta com o foco. Uso: --jogo
/// </summary>
public static class FakeGame
{
    private static readonly string[] Lines =
    {
        "昨日の夜、あの森で不思議な光を見たんだ。", "本当に？私も一緒に行っていい？", "もちろん。でも夜の森は危ないから気をつけて。",
        "見て、古い扉がある。鍵がかかっているみたい。", "この鍵を使ってみよう。",
    };

    private sealed class Scene : FrameworkElement
    {
        public int Line, Letters, Tick;
        public bool HasFocus;

        private static void Text(DrawingContext dc, string text, double size, Brush brush, double x, double y) =>
            dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Yu Gothic UI Semibold"), size, brush, 1.0), new Point(x, y));

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x3A, 0x55), Color.FromRgb(0x46, 0x5B, 0x6E), 90), null, new Rect(0, 0, w, h));
            for (int i = 0; i < 14; i++) // vaga-lumes
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(150, 0xF3, 0xE2, 0x9A)), null,
                    new Point((i * 131 + Tick * (1 + i % 3)) % w, 170 + i * 53 % 200 + 12 * Math.Sin(Tick / 9.0 + i)), 4, 4);
            dc.DrawRectangle(HasFocus ? Brushes.SeaGreen : Brushes.Firebrick, null, new Rect(0, 0, w, 10));
            Text(dc, "アイテム", 26, Brushes.White, 60, 50);
            Text(dc, "装備を変更する", 26, Brushes.White, 60, 110);
            Text(dc, "セーブする", 26, Brushes.White, w - 220, 50);
            var box = new Rect(40, h - 210, w - 80, 170);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x17, 0x1F, 0x33)), new Pen(Brushes.LightSteelBlue, 2), box, 10, 10);
            Text(dc, Lines[Line][..Math.Min(Letters, Lines[Line].Length)], 32, Brushes.White, box.X + 30, box.Y + 28);
        }
    }

    public static int Run()
    {
        var scene = new Scene();
        var window = new Window { Title = "Jogo de teste", Content = scene, Width = 1180, Height = 760, Left = 20, Top = 20, WindowStartupLocation = WindowStartupLocation.Manual };
        void Next() { scene.Line = (scene.Line + 1) % Lines.Length; scene.Letters = 0; }
        window.MouseLeftButtonDown += (_, _) => { if (window.IsActive) Next(); };
        window.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Return) Next(); };
        window.Activated += (_, _) => scene.HasFocus = true;
        window.Deactivated += (_, _) => scene.HasFocus = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) => { scene.Tick++; scene.Letters++; scene.InvalidateVisual(); };
        timer.Start();
        new Application().Run(window);
        return 0;
    }
}
