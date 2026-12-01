using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using TelaTradutor.Core;

namespace OcrBench;

/// <summary>
/// As paginas de teste degradadas como em fotos, videos e capturas ruins: borrado,
/// JPEG forte, ruido com pouco contraste e tudo reduzido (letras minusculas).
/// </summary>
public static class HardPages
{
    public static List<TestPage> All()
    {
        var result = new List<TestPage>();
        foreach (var page in TestPages.All())
        {
            result.Add(Variant(page, "borrado", Blur(page.Image, 0.34f), 1f));
            result.Add(Variant(page, "jpeg", Jpeg(Blur(page.Image, 0.6f), 4), 1f));
            result.Add(Variant(page, "ruido", Noise(page.Image), 1f));
            const float shrink = 0.45f;
            result.Add(Variant(page, "pequeno", Resize(page.Image, shrink), shrink));
        }
        return result;
    }

    private static TestPage Variant(TestPage page, string kind, PixelBuffer image, float scale) =>
        new($"{page.Name}+{kind}", image, page.Truth.Select(t => t with
        {
            Category = kind,
            Box = new RectI((int)(t.Box.X * scale), (int)(t.Box.Y * scale), (int)Math.Ceiling(t.Box.W * scale), (int)Math.Ceiling(t.Box.H * scale)),
        }).ToList());

    private static Bitmap ToBitmap(PixelBuffer p)
    {
        var bmp = new Bitmap(p.Width, p.Height, PixelFormat.Format32bppArgb);
        var d = bmp.LockBits(new Rectangle(0, 0, p.Width, p.Height), ImageLockMode.WriteOnly, bmp.PixelFormat);
        var data = (byte[])p.Data.Clone();
        for (int i = 3; i < data.Length; i += 4) data[i] = 255;
        Marshal.Copy(data, 0, d.Scan0, data.Length);
        bmp.UnlockBits(d);
        return bmp;
    }

    private static PixelBuffer Draw(Bitmap source, int w, int h)
    {
        using var target = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(target))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, 0, 0, w, h);
        }
        return TestPages.ToBuffer(target);
    }

    /// <summary>Reduz e volta ao tamanho original: perde nitidez como um video comprimido.</summary>
    public static PixelBuffer Blur(PixelBuffer p, float factor)
    {
        using var bmp = ToBitmap(p);
        var small = Draw(bmp, (int)(p.Width * factor), (int)(p.Height * factor));
        using var smallBmp = ToBitmap(small);
        return Draw(smallBmp, p.Width, p.Height);
    }

    public static PixelBuffer Resize(PixelBuffer p, float factor)
    {
        using var bmp = ToBitmap(p);
        return Draw(bmp, (int)(p.Width * factor), (int)(p.Height * factor));
    }

    public static PixelBuffer Jpeg(PixelBuffer p, long quality)
    {
        using var bmp = ToBitmap(p);
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        using var stream = new MemoryStream();
        bmp.Save(stream, codec, parameters);
        stream.Position = 0;
        using var decoded = new Bitmap(stream);
        using var argb = decoded.Clone(new Rectangle(0, 0, decoded.Width, decoded.Height), PixelFormat.Format32bppArgb);
        return TestPages.ToBuffer(argb);
    }

    /// <summary>Contraste reduzido a 45% e ruido de sensor.</summary>
    public static PixelBuffer Noise(PixelBuffer p)
    {
        var rnd = new Random(11);
        var data = (byte[])p.Data.Clone();
        for (int i = 0; i < data.Length; i += 4)
        {
            int n = rnd.Next(-34, 35);
            for (int c = 0; c < 3; c++)
                data[i + c] = (byte)Math.Clamp(128 + (data[i + c] - 128) * 22 / 100 + n, 0, 255);
        }
        return new PixelBuffer(p.Width, p.Height, data);
    }
}
