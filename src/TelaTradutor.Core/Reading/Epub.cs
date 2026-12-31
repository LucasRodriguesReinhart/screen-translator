using System.IO.Compression;
using System.Text;
using System.Xml;

namespace TelaTradutor.Core.Reading;

/// <summary>Um livro EPUB: um zip com paginas da web dentro e a ordem delas num indice.</summary>
internal static class Epub
{
    public static Book Read(Stream file, string name)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries) entries.TryAdd(entry.FullName.Replace('\\', '/'), entry);
        long room = Book.LargestText;

        var package = Attribute(Text("META-INF/container.xml"), "rootfile", "full-path") ?? entries.Keys.FirstOrDefault(k => k.EndsWith(".opf", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("sem indice");
        var (title, order) = Contents(Text(package) ?? throw new InvalidDataException("sem indice"));
        var root = package.Contains('/') ? package[..(package.LastIndexOf('/') + 1)] : "";
        var paths = order.Select(href => Resolve(root, href)).ToList();
        if (Text("META-INF/encryption.xml") is { } locks && paths.Any(p => locks.Contains(p, StringComparison.OrdinalIgnoreCase)) || entries.ContainsKey("META-INF/rights.xml"))
            throw new ReadingException("Este livro tem proteção contra cópia e só abre no programa de quem vendeu. Abra-o lá e ligue a tradução da tela.");

        var pieces = new List<Piece>();
        foreach (var path in paths)
        {
            if (Text(path) is not { } page) continue;
            pieces.AddRange(Markup.Read(page).Pieces);
        }
        return new Book(title ?? name, pieces);

        string? Text(string path)
        {
            if (!entries.TryGetValue(path, out var entry)) return null;
            // O tamanho anunciado pode mentir: quem conta e o que sai.
            using var source = entry.Open();
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            for (int n; (n = source.Read(buffer)) > 0;)
            {
                if ((room -= n) < 0) throw new ReadingException("Este arquivo é grande demais para ser um livro de texto.");
                memory.Write(buffer, 0, n);
            }
            return TextEncoding.Decode(memory.ToArray());
        }
    }

    private static readonly XmlReaderSettings Safe = new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true };

    private static string? Attribute(string? xml, string element, string attribute)
    {
        if (xml == null) return null;
        using var reader = XmlReader.Create(new StringReader(xml), Safe);
        while (reader.Read())
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == element) return reader.GetAttribute(attribute);
        return null;
    }

    /// <summary>O titulo e as paginas do livro, na ordem de leitura.</summary>
    private static (string? Title, List<string> Order) Contents(string xml)
    {
        string? title = null;
        var pages = new Dictionary<string, string>(StringComparer.Ordinal);
        var order = new List<string>();
        using var reader = XmlReader.Create(new StringReader(xml), Safe);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            switch (reader.LocalName)
            {
                case "title" when title == null && !reader.IsEmptyElement:
                    reader.Read();
                    if (reader.NodeType == XmlNodeType.Text && reader.Value.Trim() is { Length: > 0 } found) title = found;
                    break;
                case "item" when reader.GetAttribute("id") is { } id && reader.GetAttribute("href") is { } href:
                    if (reader.GetAttribute("media-type") is null or "application/xhtml+xml" or "text/html" or "text/x-oeb1-document") pages[id] = href;
                    break;
                case "itemref" when reader.GetAttribute("idref") is { } wanted && reader.GetAttribute("linear") != "no" && pages.TryGetValue(wanted, out var page):
                    order.Add(page);
                    break;
            }
        }
        return (title, order);
    }

    /// <summary>O caminho dentro do zip de um endereco relativo ao indice: "../Text/cap%201.xhtml#inicio".</summary>
    private static string Resolve(string root, string href)
    {
        int mark = href.IndexOf('#');
        var parts = new List<string>();
        foreach (var part in (root + Uri.UnescapeDataString(mark < 0 ? href : href[..mark])).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (part != ".") parts.Add(part);
        }
        return string.Join('/', parts);
    }
}
