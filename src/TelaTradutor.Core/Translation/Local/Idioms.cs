using System.Text;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Expressoes que, traduzidas palavra por palavra, nao fazem sentido ("out of your league", "hit the sack", "idk"), trocadas
/// pelo mesmo em ingles simples antes de traduzir. A lista fica em dados/expressoes.txt, a mesma do app de celular, onde o jeito
/// de escrever esta explicado.
/// </summary>
internal static class Idioms
{
    private sealed record Idiom(string Said, string Meant, bool First, bool Last);

    private static readonly HashSet<string> People = new("me|you|him|her|us|them|everyone|everybody|anyone|anybody|someone|somebody|people|myself|yourself".Split('|'));
    private static readonly Dictionary<string, string> Owners = new() { ["my"] = "me", ["your"] = "you", ["his"] = "him", ["her"] = "her", ["our"] = "us", ["their"] = "them" };

    /// <summary>Pela primeira palavra; das mais compridas para as mais curtas.</summary>
    private static readonly Dictionary<string, Idiom[]> Known = Read();

    private static Dictionary<string, Idiom[]> Read()
    {
        var idioms = new List<Idiom>();
        foreach (var line in Encoding.UTF8.GetString(Tongues.Resource("expressoes.txt")).Split('\n'))
        {
            if (line.IndexOf('=') is not (> 0 and var at) || line[0] == '#') continue;
            var said = line[..at];
            bool first = said[0] == '^', last = said[^1] == '$';
            idioms.Add(new(said[(first ? 1 : 0)..(last ? ^1 : ^0)], line[(at + 1)..].TrimEnd('\r'), first, last));
        }
        return idioms.OrderByDescending(i => i.Said.Length).ThenByDescending(i => i.First).ThenByDescending(i => i.Last).GroupBy(i => string.Concat(i.Said.TakeWhile(InWord))).ToDictionary(g => g.Key, g => g.ToArray());
    }

    public static string Plain(string text)
    {
        StringBuilder? to = null;
        int copied = 0, end;
        bool first = true;
        for (int i = 0; i < text.Length; i = end)
        {
            end = i + 1;
            if (!InWord(text[i])) continue;
            while (end < text.Length && InWord(text[end])) end++;
            if (Known.TryGetValue(Low(text, i, end), out var idioms))
                foreach (var idiom in idioms)
                {
                    if (idiom.First && !first || Match(text, i, idiom) is not { } found) continue;
                    to ??= new StringBuilder(text.Length + 32);
                    to.Append(text, copied, i - copied);
                    if (found.Meant[0] == ',') while (to.Length > 0 && to[^1] == ' ') to.Length--;
                    if (first && char.IsUpper(text[i])) to.Append(char.ToUpperInvariant(found.Meant[0])).Append(found.Meant, 1, found.Meant.Length - 1);
                    else to.Append(found.Meant);
                    copied = end = found.End;
                    break;
                }
            first = false;
        }
        return to == null ? text : to.Append(text, copied, text.Length - copied).ToString();
    }

    private static (int End, string Meant)? Match(string text, int from, Idiom idiom)
    {
        var said = idiom.Said;
        int i = from, j = 0;
        string who = "", whose = "";
        while (j < said.Length)
        {
            if (said[j] == '{')
            {
                int end = i;
                while (end < text.Length && char.IsLetter(text[end])) end++;
                var word = Low(text, i, end);
                if (said[j + 2] == 'y')
                {
                    if (!Owners.TryGetValue(word, out who!)) return null;
                    whose = word;
                }
                else if (People.Contains(word)) who = word;
                else return null;
                i = end;
                j += 4;
                continue;
            }
            if (i >= text.Length) return null;
            if (said[j] == ' ')
            {
                if (!char.IsWhiteSpace(text[i])) return null;
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            }
            else if (Low(text[i]) != said[j]) return null;
            else i++;
            j++;
        }
        char close = said[^1];
        if ((InWord(close) || close == '}') && i < text.Length && (char.IsLetterOrDigit(text[i]) || InWord(text[i]) && i + 1 < text.Length && char.IsLetter(text[i + 1]))) return null;
        if (idiom.Last) for (int k = i; k < text.Length; k++) if (char.IsLetterOrDigit(text[k])) return null;
        return (i, idiom.Meant.Contains('{') ? idiom.Meant.Replace("{me}", who).Replace("{my}", whose) : idiom.Meant);
    }

    private static bool InWord(char c) => char.IsLetterOrDigit(c) || c is '\'' or '’';
    private static char Low(char c) => c == '’' ? '\'' : char.ToLowerInvariant(c);
    private static string Low(string text, int from, int to) => string.Create(to - from, (text, from), static (span, s) => { for (int k = 0; k < span.Length; k++) span[k] = Low(s.text[s.from + k]); });
}
