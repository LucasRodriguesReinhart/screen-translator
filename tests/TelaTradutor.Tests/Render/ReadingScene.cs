using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App.Overlay;
using TelaTradutor.Core;
using TelaTradutor.Core.Layout;
using TelaTradutor.Core.Ocr;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Tests.Render;

/// <summary>O que o publico le: uma pagina de livro, um quadrinho e um video com legenda. A aparencia do texto e lida dos pontos da imagem, como na tela de verdade.</summary>
internal sealed class ReadingScene
{
    public const int Width = 1100, Height = 720;
    private sealed record Piece(string[] Lines, string Translation, double X, double Y, double Font, double Step, string Family, int Weight, int Ink, TextAlignment Align = TextAlignment.Left, int Outline = -1);

    private readonly List<Piece> _pieces;
    private readonly Action<DrawingContext> _back;
    private ReadingScene(Action<DrawingContext> back, params Piece[] pieces) => (_back, _pieces) = (back, pieces.ToList());

    private static SolidColorBrush Paint(int rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    public static ReadingScene Book(bool night) => new(
        dc =>
        {
            dc.DrawRectangle(Paint(night ? 0x0C0C0E : 0xD9D4C8), null, new Rect(0, 0, Width, Height));
            dc.DrawRectangle(Paint(night ? 0x17171A : 0xF7F0E1), null, new Rect(170, 24, 760, Height));
        },
        new(["Chapter Two"], "Capítulo dois", 250, 70, 34, 40, "Georgia", 700, night ? 0xF2F2F5 : 0x2A2118),
        new(["The harbour lights went out one by one, and the old keeper",
             "counted them from the window as he had done every night since",
             "the storm. He did not light the lamp. There was enough moon",
             "to see the table, the letter, and the two cups."],
            "As luzes do porto se apagaram uma a uma, e o velho faroleiro as contou da janela, como fazia todas as noites desde a tempestade. Não acendeu o lampião. Havia lua suficiente para ver a mesa, a carta e as duas xícaras.",
            250, 150, 20, 31, "Times New Roman", 400, night ? 0xD8D8DE : 0x33291E),
        new(["“You could have told me,” she said, without turning around.",
             "“I would have waited.”"],
            "“Você podia ter me contado”, disse ela, sem se virar. “Eu teria esperado.”", 250, 296, 20, 31, "Times New Roman", 400, night ? 0xD8D8DE : 0x33291E),
        new(["He folded the letter twice and put it back in the drawer, under",
             "the maps nobody used any more, and only then did he answer."],
            "Ele dobrou a carta duas vezes e a guardou de novo na gaveta, embaixo dos mapas que ninguém mais usava, e só então respondeu.", 250, 380, 20, 31, "Times New Roman", 400, night ? 0xD8D8DE : 0x33291E),
        new(["Waiting is easy", "when you do not know", "what you are waiting for."],
            "Esperar é fácil quando não se sabe o que se espera.", 550, 480, 22, 34, "Georgia", 700, night ? 0xFFB066 : 0xB4540A, TextAlignment.Center),
        new(["The sea said nothing. It never did, on nights like that."], "O mar não disse nada. Nunca dizia, em noites como aquela.", 250, 610, 20, 31, "Times New Roman", 400, night ? 0xD8D8DE : 0x33291E));

    public static ReadingScene Comic() => new(
        dc =>
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2F, 0x7B, 0xF2), Color.FromRgb(0xFF, 0xC4, 0x8A), 90), null, new Rect(0, 0, Width, Height));
            dc.DrawEllipse(Paint(0xFFE3A8), null, new Point(820, 420), 90, 90);
            dc.DrawGeometry(Paint(0x1D3F7A), null, Geometry.Parse("M0,560 L180,470 360,540 560,450 760,560 900,500 1100,580 1100,720 0,720Z"));
            var pen = new Pen(Paint(0x101010), 3);
            dc.DrawEllipse(Brushes.White, pen, new Point(260, 170), 190, 105);
            dc.DrawRoundedRectangle(Brushes.White, pen, new Rect(600, 70, 380, 130), 60, 60);
            dc.DrawRectangle(Paint(0xFFF2B8), pen, new Rect(40, 620, 420, 70));
        },
        new(["WHO LEFT THE", "GATE OPEN?!"], "QUEM DEIXOU O PORTÃO ABERTO?!", 260, 140, 26, 34, "Arial", 700, 0x101010, TextAlignment.Center),
        new(["IT WASN'T ME. I SWEAR", "I WAS ASLEEP."], "NÃO FUI EU. EU JURO QUE ESTAVA DORMINDO.", 790, 100, 22, 32, "Arial", 700, 0x101010, TextAlignment.Center),
        new(["Meanwhile, far from the city..."], "Enquanto isso, longe da cidade...", 60, 642, 20, 26, "Arial", 400, 0x3A2A08),
        new(["THE LAST TRAIN"], "O ÚLTIMO TREM", 640, 300, 44, 54, "Arial", 700, 0xFFFFFF, TextAlignment.Left, 0x14305E),
        new(["I used to know every star by name."], "Eu já soube o nome de cada estrela.", 780, 640, 28, 36, "Arial", 700, 0xFFFFFF, TextAlignment.Center, 0x000000));

    private (FormattedText Text, Point At) Set(Piece piece, int line)
    {
        var text = new FormattedText(piece.Lines[line], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(piece.Family), FontStyles.Normal, FontWeight.FromOpenTypeWeight(piece.Weight), FontStretches.Normal), piece.Font, Paint(piece.Ink), 1);
        double x = piece.Align == TextAlignment.Center ? piece.X - text.Width / 2 : piece.X;
        return (text, new Point(x, piece.Y + line * piece.Step + (piece.Step - text.Height) / 2));
    }

    public void Draw(DrawingContext dc)
    {
        _back(dc);
        foreach (var piece in _pieces)
            for (int i = 0; i < piece.Lines.Length; i++)
            {
                var (text, at) = Set(piece, i);
                if (piece.Outline >= 0) dc.DrawGeometry(null, new Pen(Paint(piece.Outline), piece.Font / 6) { LineJoin = PenLineJoin.Round }, text.BuildGeometry(at));
                dc.DrawText(text, at);
            }
    }

    /// <summary>O que o leitor acharia, com a folga que o detector de texto deixa em volta de cada linha.</summary>
    public List<TextBlock> Blocks() => _pieces.Select(piece =>
    {
        int height = (int)Math.Round(piece.Font * 1.4);
        var lines = piece.Lines.Select((words, i) =>
        {
            var (text, at) = Set(piece, i);
            var box = new RectI((int)at.X - height / 8, (int)(at.Y + text.Height / 2) - height / 2, (int)text.Width + height / 4, height);
            return new OcrLine { Text = words, Bounds = box, Box = RotatedBox.FromRect(box), Confidence = 1, DetectionScore = 1 };
        }).ToList();
        return new TextBlock
        {
            Text = string.Join(" ", piece.Lines), Translation = piece.Translation, State = BlockState.Translated, Confidence = 1, LineHeight = height, Lines = lines,
            Bounds = lines.Aggregate(default(RectI), (all, line) => all.Union(line.Bounds)),
        };
    }).ToList();

    public static PixelBuffer Frame(BitmapSource image)
    {
        var frame = new PixelBuffer(image.PixelWidth, image.PixelHeight);
        image.CopyPixels(frame.Data, image.PixelWidth * 4, 0);
        return frame;
    }

    /// <summary>Le a aparencia de cada texto e poe as traducoes por cima, com o mesmo codigo da tela.</summary>
    public static List<Caption> Captions(PixelBuffer frame, List<TextBlock> blocks, LayoutOptions options)
    {
        foreach (var block in blocks) LiveTranslator.ReadLook(frame, block);
        var captions = LayoutEngine.Arrange(frame.Bounds, blocks, new WpfTextMeasurer("pt-BR"), options).Captions;
        LiveTranslator.Back(captions, blocks, frame);
        return captions;
    }
}
