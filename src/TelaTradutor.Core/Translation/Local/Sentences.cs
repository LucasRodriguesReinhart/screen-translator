namespace TelaTradutor.Core.Translation.Local;

/// <summary>Parte um paragrafo em frases: os modelos aprenderam frase a frase, e cada uma pode ir para um nucleo do processador.</summary>
internal static class Sentences
{
    /// <summary>Uma frase e o que a separa da seguinte.</summary>
    public readonly record struct Part(string Text, string Gap);

    private const string Stops = ".!?…", WideStops = "。！？", Closing = "\"'”’»)]」』）】";
    /// <summary>Tamanho a partir do qual uma frase sem ponto e partida na virgula ou no espaco.</summary>
    private const int Longest = 420, LongestAsian = 160;

    private static readonly HashSet<string> Short = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "dr", "st", "sr", "jr", "prof", "capt", "gen", "lt", "col", "sgt", "rev", "hon", "vs", "eg", "ie", "approx", "inc", "ltd", "co", "corp",
        "sra", "srta", "dra", "ud", "uds", "mme", "mlle", "mm", "bzw", "usw", "ca", "nr", "dott", "sig", "av",
    };

    /// <summary>So abreviam antes de um numero: "No. 5" e uma coisa, "No. You can't." e outra.</summary>
    private static readonly HashSet<string> Numbered = new(StringComparer.OrdinalIgnoreCase) { "no", "nos", "vol", "fig", "ch", "pp" };

    public static List<Part> Split(string text)
    {
        var parts = new List<Part>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            bool wide = WideStops.Contains(text[i]);
            if (text[i] == '\n') { Cut(i); continue; }
            if (!wide && !Stops.Contains(text[i])) continue;
            int end = i + 1;
            while (end < text.Length && (Stops.Contains(text[end]) || WideStops.Contains(text[end]) || Closing.Contains(text[end]))) end++;
            if (end >= text.Length || !wide && (!char.IsWhiteSpace(text[end]) || !Ends(text, start, i, end))) { i = end - 1; continue; }
            // Fala entre aspas que continua ("「はい。」と言った") e uma frase so.
            if (wide && end > i + 1 && !WideStops.Contains(text[end - 1]) && !char.IsWhiteSpace(text[end]) && !"「『（".Contains(text[end])) { i = end - 1; continue; }
            Cut(end);
            i = start - 1;
        }
        if (start < text.Length) Add(text[start..], "");
        return parts;

        void Cut(int end)
        {
            int next = end;
            while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
            Add(text[start..end], text[end..next]);
            start = next;
        }

        void Add(string sentence, string gap)
        {
            int limit = TextIsAsian(sentence) ? LongestAsian : Longest;
            while (sentence.Length > limit)
            {
                int cut = sentence.LastIndexOfAny([',', ';', ':', '、', '，', '；'], limit) + 1;
                if (cut < limit / 3) cut = sentence.LastIndexOf(' ', limit) + 1;
                if (cut < limit / 3) cut = limit;
                var head = sentence[..cut].TrimEnd();
                parts.Add(new Part(head, sentence[head.Length..cut]));
                sentence = sentence[cut..];
            }
            if (sentence.Length > 0 || gap.Length > 0) parts.Add(new Part(sentence, gap));
        }
    }

    private static bool TextIsAsian(string text) => text.Count(c => c >= '\u3041') * 2 > text.Length;

    /// <summary>O ponto termina a frase? Nao em "Mr. Darcy", "J. K. Rowling" nem antes de letra minuscula.</summary>
    private static bool Ends(string text, int start, int stop, int end)
    {
        int next = end;
        while (next < text.Length && (char.IsWhiteSpace(text[next]) || "\"'“‘«([¿¡-–—".Contains(text[next]))) next++;
        if (next >= text.Length) return true;
        if (char.IsLower(text[next])) return false;
        if (text[stop] != '.') return true;
        int word = stop;
        while (word > start && char.IsLetter(text[word - 1])) word--;
        int length = stop - word;
        return !(length == 1 && char.IsUpper(text[word]) && text[word] != 'I') && !Short.Contains(text[word..stop]) && !(Numbered.Contains(text[word..stop]) && char.IsDigit(text[next]));
    }
}
