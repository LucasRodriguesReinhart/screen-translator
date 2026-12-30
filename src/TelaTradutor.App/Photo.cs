using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.Core;
using TelaTradutor.Core.Reading;

namespace TelaTradutor.App;

/// <summary>Abre uma imagem para o leitor de texto. A foto do celular vem deitada, com um aviso de como vira-la.</summary>
internal static class Photo
{
    private static readonly HashSet<string> Kinds = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".avif" };

    public static bool Is(string path) => Kinds.Contains(Path.GetExtension(path));

    public static PixelBuffer Open(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapFrame.Create(file, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            return From(Angle(frame) is var angle and not 0 ? new TransformedBitmap(frame, new RotateTransform(angle)) : frame);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or OverflowException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            throw new ReadingException("O Windows não conseguiu abrir esta imagem. Salve-a como PNG ou JPG e tente de novo.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ReadingException("A imagem não abriu: ela saiu do lugar ou outro programa a está usando.", ex); }
    }

    private static int Angle(BitmapFrame frame)
    {
        try
        {
            return frame.Metadata is BitmapMetadata data && data.GetQuery("System.Photo.Orientation") is ushort way ? way switch { 3 or 4 => 180, 5 or 6 => 90, 7 or 8 => 270, _ => 0 } : 0;
        }
        // Formato que nao guarda isso.
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or IOException or System.Runtime.InteropServices.COMException) { return 0; }
    }

    public static PixelBuffer From(BitmapSource image)
    {
        var plain = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new PixelBuffer(plain.PixelWidth, plain.PixelHeight);
        plain.CopyPixels(pixels.Data, plain.PixelWidth * 4, 0);
        // O que e transparente aparece branco para quem ve a imagem, e preto para quem le os pontos dela.
        var data = pixels.Data;
        for (int i = 3; i < data.Length; i += 4)
        {
            int alpha = data[i];
            if (alpha == 255) continue;
            for (int k = 1; k <= 3; k++) data[i - k] = (byte)((data[i - k] * alpha + 255 * (255 - alpha)) / 255);
            data[i] = 255;
        }
        return pixels;
    }
}
