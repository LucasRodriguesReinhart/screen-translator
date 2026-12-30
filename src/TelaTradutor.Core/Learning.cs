using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.Core;

/// <summary>O que o caderno de treino nao pode guardar: textos com jeito de dado pessoal. Na duvida, fica de fora. O celular tem as mesmas regras (Lessons.kt).</summary>
public static partial class Personal
{
    [GeneratedRegex(@"[\w.+-]+\s?@\s?[\w-]+\.\w+|(?:^|[\s(,;:])@\w{2,}", RegexOptions.CultureInvariant)] private static partial Regex Address();
    [GeneratedRegex(@"https?:|www\.|\b[\w-]+\.(?:com|net|org|br|io|gg|me|tv|app|dev|link|ly)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Site();
    /// <summary>Telefone, documento, cartao, conta.</summary>
    [GeneratedRegex(@"\d(?:[\s().,/+-]{0,2}\d){6,}", RegexOptions.CultureInvariant)] private static partial Regex Number();
    /// <summary>Codigo, chave, placa, serie: letras e numeros misturados.</summary>
    [GeneratedRegex(@"\b(?=\w*\d)(?=\w*[A-Za-z])\w{8,}\b", RegexOptions.CultureInvariant)] private static partial Regex Code();
    [GeneratedRegex(@"\b(?:senha|password|passcode|pin|cpf|cnpj|rg|cvv|token|otp|verification code|c[oó]digo de verifica[cç][aã]o|security code)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Secret();

    public static bool Inside(string text) => Address().IsMatch(text) || Site().IsMatch(text) || Number().IsMatch(text) || Code().IsMatch(text) || Secret().IsMatch(text);
}

/// <summary>
/// Reconhecer um texto que a pessoa ja corrigiu: so letras e numeros contam. O leitor troca um ponto ou quebra a linha em outro
/// lugar, e a fala continua a mesma. O sinal de pergunta conta: "You did it" e "You did it?" nao dizem o mesmo.
/// </summary>
public static class Corrected
{
    public static string Key(string text)
    {
        var letters = new StringBuilder(text.Length);
        int last = -1, ask = -1;
        for (int i = 0; i < text.Length; i++)
            if (char.IsLetterOrDigit(text[i])) { letters.Append(char.ToLowerInvariant(text[i])); last = i; }
            else if (text[i] is '?' or '？') ask = i;
        // Sem letra nenhuma, o proprio texto: "…" e "!?" tambem podem ter correcao.
        if (last < 0) return text.Trim();
        return ask > last ? letters.Append('?').ToString() : letters.ToString();
    }

    /// <summary>A correcao com a caixa do texto na tela: a fala em maiusculas continua em maiusculas.</summary>
    public static string Fit(string correction, string original) => LocalText.Capitals(original) >= 2 ? correction.ToUpperInvariant() : correction;
}

/// <summary>Um texto, como o programa o traduziu ("" = foi outro servico) e como a pessoa corrigiu (null = nao corrigiu).</summary>
public sealed record Lesson(string Original, string Translation, string? Correction, string From, string To);

/// <summary>
/// O caderno de treino: pares de texto e traducao para ensinar o tradutor, guardados so com a permissao da pessoa e so neste
/// computador. Sem imagem, data nem nome do programa, e sem o que parece dado pessoal. Nada sai daqui sozinho: a pessoa manda o
/// arquivo, se quiser. Um trecho por linha, em JSON, no mesmo formato do celular; <c>tools/tradutor</c> le os dois.
/// </summary>
public sealed class TrainingNotebook
{
    public const int Limit = 5000, Longest = 1000;
    public const string FileName = "caderno-de-treino.txt";

    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly object _gate = new();
    private Dictionary<string, (long Order, Lesson Lesson)>? _pages;
    private long _next;
    private int _written;
    /// <summary>O que acabou de aparecer espera a leitura seguinte: uma fala que ainda cresce entra uma vez so, inteira.</summary>
    private List<Lesson> _fresh = new();

    public string Path { get; }

    public TrainingNotebook(string? path = null) => Path = path ?? System.IO.Path.Combine(UserFolders.Local, FileName);

    public int Count { get { lock (_gate) { Settle(null); return Pages.Count; } } }

    /// <summary>Do mais novo para o mais antigo.</summary>
    public IReadOnlyList<Lesson> All { get { lock (_gate) { Settle(null); return Pages.Values.OrderByDescending(p => p.Order).Select(p => p.Lesson).ToList(); } } }

    /// <summary>Anota o que foi traduzido por este computador. So chame com a permissao ligada.</summary>
    public void Note(IEnumerable<Lesson> lessons)
    {
        lock (_gate)
        {
            var now = lessons.ToList();
            if (now.Count > 0) Settle(now);
        }
    }

    /// <summary>A pessoa corrigiu: o par entra na hora, no lugar do que havia.</summary>
    public void Correct(Lesson lesson)
    {
        if (!Fits(lesson)) return;
        lock (_gate)
        {
            _fresh.RemoveAll(one => Key(one) == Key(lesson));
            Pages[Key(lesson)] = (_next++, lesson);
            Save();
        }
    }

    /// <summary>A pessoa desfez a correcao.</summary>
    public void Uncorrect(string original, string to)
    {
        lock (_gate)
        {
            var key = to + ":" + Corrected.Key(original);
            if (!Pages.TryGetValue(key, out var page) || page.Lesson.Correction == null) return;
            Pages.Remove(key);
            Save();
        }
    }

    /// <summary>Escreve o que ainda esperava.</summary>
    public void Flush() { lock (_gate) Settle(null); }

    /// <summary>Acaba com o caderno. False = o arquivo esta preso por outro programa e continua no disco.</summary>
    public bool Clear()
    {
        lock (_gate)
        {
            _fresh = new();
            _pages = new();
            _written = 0;
            return UserFile.Delete(Path);
        }
    }

    private static string Key(Lesson lesson) => lesson.To + ":" + Corrected.Key(lesson.Original);

    /// <summary>Serve para ensinar: tem palavras, mudou de lingua, nao e grande demais e nao parece dado de ninguem.</summary>
    private static bool Fits(Lesson l) => l.Original.Length is >= 2 and <= Longest && l.Original.Count(char.IsLetter) >= 2 && (l.Correction ?? l.Translation).Trim().Length > 0
        && !string.Equals(l.From.Split('-')[0], l.To.Split('-')[0], StringComparison.OrdinalIgnoreCase)
        && !Personal.Inside(l.Original) && !Personal.Inside(l.Translation) && !(l.Correction is { } right && Personal.Inside(right));

    private void Settle(List<Lesson>? next)
    {
        var ready = _fresh.Where(old => next == null || !next.Any(one => one.To == old.To && one.Original.Length > old.Original.Length && one.Original.StartsWith(old.Original, StringComparison.Ordinal))).ToList();
        _fresh = next ?? new();
        var lines = new StringBuilder();
        int added = 0;
        foreach (var lesson in ready)
        {
            if (!Fits(lesson) || !Pages.TryAdd(Key(lesson), (_next, lesson))) continue;
            _next++;
            added++;
            lines.Append(Json(lesson)).Append('\n');
        }
        if (added == 0) return;
        if (Pages.Count > Limit)
            foreach (var old in Pages.OrderBy(p => p.Value.Order).Take(Pages.Count - Limit).Select(p => p.Key).ToList()) Pages.Remove(old);
        if (_written + added > Limit * 2) Save();
        else
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                File.AppendAllText(Path, lines.ToString());
                _written += added;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private Dictionary<string, (long Order, Lesson Lesson)> Pages
    {
        get
        {
            if (_pages != null) return _pages;
            _pages = new();
            byte[]? bytes = null;
            try { bytes = UserFile.Read(Path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (bytes == null) return _pages;
            foreach (var line in Encoding.UTF8.GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                _written++;
                try
                {
                    var o = JsonNode.Parse(line)!.AsObject();
                    var lesson = new Lesson((string)o["o"]!, (string?)o["t"] ?? "", (string?)o["c"], (string?)o["de"] ?? "", (string)o["para"]!);
                    _pages[Key(lesson)] = (_next++, lesson);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or NullReferenceException or ArgumentNullException or FormatException) { }
            }
            return _pages;
        }
    }

    /// <summary>Escreve ao lado e troca: se o computador desligar no meio, o arquivo antigo continua inteiro.</summary>
    private void Save()
    {
        try
        {
            if (Pages.Count == 0) { UserFile.Delete(Path); _written = 0; return; }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path + ".novo", string.Concat(Pages.Values.OrderBy(p => p.Order).Select(p => Json(p.Lesson) + "\n")));
            File.Move(Path + ".novo", Path, overwrite: true);
            _written = Pages.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string Json(Lesson l)
    {
        var o = new JsonObject { ["o"] = l.Original, ["t"] = l.Translation, ["de"] = l.From, ["para"] = l.To };
        if (l.Correction != null) o["c"] = l.Correction;
        return o.ToJsonString(Plain);
    }
}
