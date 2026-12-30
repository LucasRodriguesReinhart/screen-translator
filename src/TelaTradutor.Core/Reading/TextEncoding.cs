using System.Text;

namespace TelaTradutor.Core.Reading;

/// <summary>Descobre como um arquivo de texto foi gravado: os antigos nao dizem, e o erro vira letras trocadas.</summary>
internal static class TextEncoding
{
    static TextEncoding() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>O texto, ou null se os bytes nao sao texto.</summary>
    public static string? Decode(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE })) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF })) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        // Bytes nulos so existem em arquivos que nao sao texto.
        if (bytes.AsSpan(0, Math.Min(bytes.Length, 4096)).Contains((byte)0)) return null;
        if (Strict(65001, bytes) is { } utf8) return utf8;
        // Kana e hangul aparecem em toda frase da lingua deles e quase nunca por acaso na leitura errada.
        if (Strict(932, bytes) is { } japanese && Share(japanese, c => c is >= '\u3041' and <= '\u30FE') > .15) return japanese;
        if (Strict(949, bytes) is { } korean && Share(korean, c => c is >= '가' and <= '힣') > .5) return korean;
        if (Strict(936, bytes) is { } chinese && Share(chinese, c => c is >= '一' and <= '鿿' or >= '\u3000' and <= '\u303F' or >= '\uFF00' and <= '\uFFEF') > .9) return chinese;
        if (Strict(950, bytes) is { } traditional && Share(traditional, c => c is >= '一' and <= '鿿' or >= '\u3000' and <= '\u303F' or >= '\uFF00' and <= '\uFFEF') > .9) return traditional;
        var cyrillic = Encoding.GetEncoding(1251).GetString(bytes);
        if (Share(cyrillic, c => c is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'і' or 'ї') > .9 && cyrillic.Count(c => c is >= 'а' and <= 'я') > bytes.Length / 3) return cyrillic;
        return Encoding.GetEncoding(1252).GetString(bytes);
    }

    private static string? Strict(int page, byte[] bytes)
    {
        try { return Encoding.GetEncoding(page, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes); }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>Quanto das letras fora do ASCII e do grupo.</summary>
    private static double Share(string text, Func<char, bool> group)
    {
        int all = 0, own = 0;
        foreach (char c in text)
        {
            if (c < 128) continue;
            all++;
            if (group(c)) own++;
        }
        return all == 0 ? 0 : (double)own / all;
    }
}
