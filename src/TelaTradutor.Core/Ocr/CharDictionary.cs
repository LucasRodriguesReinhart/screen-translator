using System.Text;

namespace TelaTradutor.Core.Ocr;

/// <summary>Le a lista "character_dict" embutida no inference.yml do PaddleOCR.</summary>
public static class CharDictionary
{
    public static List<string> Load(string ymlPath)
    {
        var result = new List<string>();
        bool inside = false;
        foreach (var line in File.ReadLines(ymlPath, Encoding.UTF8))
        {
            if (!inside)
            {
                inside = line.TrimEnd().EndsWith("character_dict:", StringComparison.Ordinal);
                continue;
            }
            var trimmed = line.TrimStart(' ');
            if (!trimmed.StartsWith("- ", StringComparison.Ordinal)) break;
            result.Add(Unquote(trimmed[2..]));
        }
        if (result.Count == 0) throw new InvalidDataException("Dicionário de caracteres vazio: " + ymlPath);
        return result;
    }

    public static string Unquote(string v)
    {
        if (v.Length >= 2 && v[0] == '\'' && v[^1] == '\'') return v[1..^1].Replace("''", "'");
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"')
        {
            var sb = new StringBuilder();
            for (int i = 1; i < v.Length - 1; i++)
            {
                char c = v[i];
                if (c != '\\' || i + 1 >= v.Length - 1) { sb.Append(c); continue; }
                char n = v[++i];
                int hex = n switch { 'x' => 2, 'u' => 4, 'U' => 8, _ => 0 };
                if (hex > 0 && i + hex < v.Length)
                {
                    sb.Append(char.ConvertFromUtf32(Convert.ToInt32(v.Substring(i + 1, hex), 16)));
                    i += hex;
                }
                else sb.Append(n switch { 'n' => '\n', 't' => '\t', '_' => ' ', _ => n });
            }
            return sb.ToString();
        }
        return v;
    }
}
