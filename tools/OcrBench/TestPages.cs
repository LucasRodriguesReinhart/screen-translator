using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using TelaTradutor.Core;

namespace OcrBench;

public sealed record Truth(string Category, RectI Box, string Text);
public sealed record TestPage(string Name, PixelBuffer Image, List<Truth> Truth);

/// <summary>Paginas sinteticas com gabarito exato de texto e posicao.</summary>
public static class TestPages
{
    public static List<TestPage> All() => new() { JapaneseUi(), JapaneseOnArt(), JapaneseVertical(), Latin(), OtherScripts() };

    private static TestPage Page(string name, int w, int h, Color back, Action<Graphics, List<Truth>> draw)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var truth = new List<Truth>();
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(back);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            draw(g, truth);
        }
        return new TestPage(name, ToBuffer(bmp), truth);
    }

    public static PixelBuffer ToBuffer(Bitmap bmp)
    {
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var buffer = new PixelBuffer(bmp.Width, bmp.Height);
        for (int y = 0; y < bmp.Height; y++)
            Marshal.Copy(data.Scan0 + y * data.Stride, buffer.Data, y * bmp.Width * 4, bmp.Width * 4);
        bmp.UnlockBits(data);
        return buffer;
    }

    private static void Line(Graphics g, List<Truth> truth, string category, string text, string font, float px,
        Color color, int x, int y, FontStyle style = FontStyle.Regular)
    {
        using var f = new Font(font, px, style, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        var format = StringFormat.GenericTypographic;
        var size = g.MeasureString(text, f, 4000, format);
        g.DrawString(text, f, b, x, y, format);
        truth.Add(new Truth(category, new RectI(x, y, (int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height)), text));
    }

    private static void Outlined(Graphics g, List<Truth> truth, string category, string text, string font, float px,
        Color fill, Color edge, int x, int y)
    {
        using var path = new GraphicsPath();
        using var family = new FontFamily(font);
        path.AddString(text, family, (int)FontStyle.Bold, px, new Point(x, y), StringFormat.GenericTypographic);
        using var pen = new Pen(edge, Math.Max(3, px / 8)) { LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(fill);
        g.DrawPath(pen, path);
        g.FillPath(brush, path);
        var r = Rectangle.Round(path.GetBounds());
        truth.Add(new Truth(category, new RectI(r.X, r.Y, r.Width, r.Height), text));
    }

    private static TestPage JapaneseUi() => Page("ja_interface", 1280, 720, Color.White, (g, t) =>
    {
        var sizes = new[] { 12f, 14f, 16f, 20f, 28f, 40f };
        var texts = new[]
        {
            "今日はいい天気ですね", "設定を保存してもよろしいですか？", "新しいアカウントを作成する",
            "東京都の人口は約1400万人です", "ダウンロードが完了しました", "冒険を始めよう",
        };
        for (int i = 0; i < sizes.Length; i++)
        {
            Line(g, t, sizes[i] <= 14 ? "ja_pequeno" : "ja_interface", texts[i], "Yu Gothic UI", sizes[i], Color.Black, 40, 30 + i * 70);
            Line(g, t, sizes[i] <= 14 ? "ja_pequeno" : "ja_interface", texts[(i + 3) % 6], "Yu Gothic UI", sizes[i], Color.FromArgb(60, 60, 60), 620, 30 + i * 70);
        }
        g.FillRectangle(new SolidBrush(Color.FromArgb(24, 26, 32)), 0, 470, 1280, 250);
        Line(g, t, "ja_escuro", "続けるには任意のキーを押してください", "Yu Gothic UI", 18, Color.Gainsboro, 40, 500);
        Line(g, t, "ja_escuro", "装備を変更しますか", "MS Gothic", 22, Color.FromArgb(140, 230, 170), 40, 550);
        Line(g, t, "ja_escuro", "残り時間 03:25 スコア 12800", "Yu Gothic UI", 15, Color.Silver, 40, 600);
        Line(g, t, "ja_escuro", "図書館で漢字の勉強をしている", "SimSun", 24, Color.White, 600, 640);
    });

    private static TestPage JapaneseOnArt() => Page("ja_imagem", 1280, 720, Color.SteelBlue, (g, t) =>
    {
        using (var grad = new LinearGradientBrush(new Rectangle(0, 0, 1280, 720), Color.FromArgb(250, 190, 90), Color.FromArgb(40, 50, 130), 55f))
            g.FillRectangle(grad, 0, 0, 1280, 720);
        var rnd = new Random(7);
        for (int i = 0; i < 220; i++)
        {
            using var b = new SolidBrush(Color.FromArgb(60, rnd.Next(256), rnd.Next(256), rnd.Next(256)));
            g.FillEllipse(b, rnd.Next(1280), rnd.Next(720), rnd.Next(20, 120), rnd.Next(20, 120));
        }
        Outlined(g, t, "ja_arte", "伝説の勇者が目覚める", "Yu Gothic UI", 54, Color.White, Color.Black, 60, 50);
        Outlined(g, t, "ja_arte", "期間限定セール開催中！", "Yu Gothic", 40, Color.Yellow, Color.DarkRed, 640, 180);
        Outlined(g, t, "ja_arte", "喫茶店の営業時間", "MS Gothic", 30, Color.White, Color.Navy, 80, 300);
        g.FillEllipse(Brushes.White, 620, 330, 560, 140);
        Line(g, t, "ja_balao", "ねえ、一緒に帰らない？", "Yu Gothic", 30, Color.Black, 700, 380, FontStyle.Bold);
        Outlined(g, t, "ja_arte", "危険区域につき立入禁止", "SimSun", 34, Color.FromArgb(255, 80, 70), Color.White, 100, 520);
        Line(g, t, "ja_arte", "桜の季節がやってきました", "NSimSun", 26, Color.White, 660, 600);
    });

    private static TestPage JapaneseVertical() => Page("ja_vertical", 900, 700, Color.FromArgb(248, 244, 232), (g, t) =>
    {
        var columns = new[] { "吾輩は猫である", "名前はまだ無い", "春はあけぼの", "夏目漱石の作品", "雨ニモマケズ" };
        var fonts = new[] { "SimSun", "NSimSun", "Yu Gothic", "Yu Gothic UI", "SimSun" };
        var sizes = new[] { 36f, 30f, 26f, 22f, 44f };
        int x = 780;
        for (int c = 0; c < columns.Length; c++)
        {
            using var f = new Font(fonts[c], sizes[c], GraphicsUnit.Pixel);
            float step = sizes[c] * 1.12f, y = 60;
            foreach (var ch in columns[c])
            {
                var s = ch.ToString();
                var size = g.MeasureString(s, f, 200, StringFormat.GenericTypographic);
                g.DrawString(s, f, Brushes.Black, x + (sizes[c] - size.Width) / 2, y, StringFormat.GenericTypographic);
                y += step;
            }
            t.Add(new Truth("ja_vertical", new RectI(x, 60, (int)sizes[c], (int)(y - 60)), columns[c]));
            x -= 160;
        }
    });

    private static TestPage Latin() => Page("latim", 1280, 720, Color.White, (g, t) =>
    {
        var texts = new (string Cat, string Text)[]
        {
            ("en", "The quick brown fox jumps over the lazy dog."),
            ("en", "Press any key to continue your adventure"),
            ("en", "Settings were saved successfully"),
            ("de", "Die Straße ist wegen Bauarbeiten gesperrt"),
            ("fr", "Où est la bibliothèque, s'il vous plaît ?"),
            ("es", "¿Cuánto cuesta el billete de autobús?"),
        };
        var sizes = new[] { 11f, 12f, 14f, 18f, 26f };
        int y = 20;
        foreach (var px in sizes)
        {
            for (int i = 0; i < 3; i++)
            {
                var item = texts[(i + (int)px) % texts.Length];
                Line(g, t, px <= 14 ? "latim_pequeno" : "latim", item.Text, "Segoe UI", px, Color.Black, 40, y);
                y += (int)(px * 2.1f);
            }
        }
        g.FillRectangle(new SolidBrush(Color.FromArgb(30, 30, 30)), 700, 0, 580, 720);
        y = 40;
        foreach (var (cat, text) in texts)
        {
            Line(g, t, "latim_escuro", text, "Consolas", 15, Color.LightGray, 720, y);
            y += 60;
        }
        Line(g, t, "latim_escuro", "GAME OVER", "Impact", 64, Color.OrangeRed, 800, 520);
    });

    private static TestPage OtherScripts() => Page("outros", 1100, 600, Color.White, (g, t) =>
    {
        Line(g, t, "zh_hans", "今天天气很好，我们去公园吧", "Microsoft YaHei", 26, Color.Black, 40, 40);
        Line(g, t, "zh_hant", "請勿在圖書館內大聲喧嘩", "Microsoft JhengHei", 26, Color.Black, 40, 110);
        Line(g, t, "ko", "오늘은 날씨가 정말 좋네요", "Malgun Gothic", 26, Color.Black, 40, 180);
        Line(g, t, "ko", "게임을 저장하시겠습니까", "Malgun Gothic", 18, Color.Black, 40, 250);
        Line(g, t, "ru", "Добро пожаловать в нашу библиотеку", "Segoe UI", 24, Color.Black, 40, 310);
        Line(g, t, "ru", "Сохранить изменения перед выходом", "Arial", 16, Color.Black, 40, 380);
        Line(g, t, "ar", "مرحبا بكم في المكتبة", "Segoe UI", 28, Color.Black, 600, 440);
        Line(g, t, "ar", "هل تريد حفظ التغييرات", "Arial", 22, Color.Black, 40, 450);
    });
}
