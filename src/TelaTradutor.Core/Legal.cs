namespace TelaTradutor.Core;

/// <summary>
/// Os termos de uso e a politica de privacidade. O texto e um so para o PC, o celular e o GitHub:
/// <c>dados/termos.md</c> e <c>dados/privacidade.md</c>. O celular le os mesmos arquivos (Legal.kt).
/// </summary>
public static class Legal
{
    /// <summary>Sobe quando algo importante muda nos textos: o programa mostra de novo e pergunta outra vez.</summary>
    public const int Version = 1;
    public const string Contact = "https://github.com/LucasRodriguesReinhart/screen-translator/issues";

    public enum Document { Terms, Privacy }
    public enum Kind { Title, Heading, Text, Item }

    /// <summary>Um trecho seguido, em negrito ou nao.</summary>
    public readonly record struct Run(string Text, bool Bold);
    public sealed record Part(Kind Kind, IReadOnlyList<Run> Runs)
    {
        public string Text => string.Concat(Runs.Select(r => r.Text));
    }

    public static IReadOnlyList<Part> Read(Document which)
    {
        using var stream = typeof(Legal).Assembly.GetManifestResourceStream(which == Document.Terms ? "termos.md" : "privacidade.md")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static IReadOnlyList<Part> Parse(string text)
    {
        var parts = new List<Part>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var (kind, words) = line.StartsWith("## ") ? (Kind.Heading, line[3..]) : line.StartsWith("# ") ? (Kind.Title, line[2..])
                : line.StartsWith("- ") ? (Kind.Item, line[2..]) : (Kind.Text, line);
            parts.Add(new Part(kind, words.Split("**").Select((piece, i) => new Run(piece, i % 2 == 1)).Where(r => r.Text.Length > 0).ToList()));
        }
        return parts;
    }
}
