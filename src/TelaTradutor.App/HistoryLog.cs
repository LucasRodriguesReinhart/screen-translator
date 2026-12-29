using System.Collections.ObjectModel;
using System.Text;
using TelaTradutor.Core.Pipeline;

namespace TelaTradutor.App;

public sealed record HistoryEntry(DateTime At, string Original, string Translation, string? Language, string Target = "")
{
    /// <summary>A chave do jogo em que a fala apareceu: e nele que uma correcao vale. null = nenhum jogo aberto.</summary>
    public string? Game { get; init; }
    /// <summary>A traducao que uma correcao da pessoa substituiu.</summary>
    public string? Before { get; init; }
    public string Time => At.ToString("HH:mm");

    /// <summary>A mesma fala do mesmo jogo, ainda que a traducao tenha mudado.</summary>
    public bool Same(HistoryEntry other) => Original == other.Original && Target == other.Target && Game == other.Game;
}

/// <summary>
/// O que ja foi traduzido nesta sessao, do mais novo ao mais antigo. Fica so na memoria:
/// fechar o programa apaga tudo.
/// </summary>
public sealed class HistoryLog
{
    public const int Limit = 500;
    private readonly HashSet<string> _visible = new(StringComparer.Ordinal);

    public ObservableCollection<HistoryEntry> Entries { get; } = new();

    /// <summary>Guarda as traducoes que acabaram de aparecer; devolve a principal delas.</summary>
    public HistoryEntry? Add(Snapshot snapshot, string? game = null) => Add(snapshot.Regions, DateTime.Now, snapshot.Target, game);

    public HistoryEntry? Add(IReadOnlyList<RegionReport> regions, DateTime now, string target = "", string? game = null)
    {
        HistoryEntry? main = null;
        var visible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in regions.OrderBy(r => r.Bounds.Y).ThenBy(r => r.Bounds.X))
        {
            if (r.Translation is not { Length: > 0 } translation || !IsWorthKeeping(r.Original) ||
                string.Equals(translation, r.Original, StringComparison.OrdinalIgnoreCase)) continue;
            visible.Add(r.Original);
            if (_visible.Contains(r.Original))
            {
                // Continua na tela desde a leitura anterior; a legenda pode ter sido trocada (IA, nome novo, correcao).
                for (int i = 0; i < Math.Min(Entries.Count, 40); i++)
                    if (Entries[i].Original == r.Original)
                    {
                        // Com a legenda rapida a lingua chega depois da legenda, com a resposta do tradutor.
                        var updated = Entries[i] with { Translation = translation, Language = r.Language ?? Entries[i].Language };
                        if (updated != Entries[i]) Entries[i] = updated;
                        break;
                    }
                continue;
            }
            var entry = new HistoryEntry(now, r.Original, translation, r.Language, target) { Game = game };
            // O mesmo texto volta muito (menus): sobe para o topo em vez de repetir. Fala que
            // cresceu substitui o pedaco anterior.
            for (int i = 0; i < Math.Min(Entries.Count, 40); i++)
                if (Entries[i].Game == game && (Entries[i].Original == r.Original || i < 4 && r.Original.StartsWith(Entries[i].Original, StringComparison.Ordinal)))
                {
                    if (Entries[i].Same(entry)) entry = entry with { Before = Entries[i].Before };
                    Entries.RemoveAt(i);
                    break;
                }
            Entries.Insert(0, entry);
            if (main == null || entry.Original.Length >= main.Original.Length) main = entry;
        }
        _visible.Clear();
        _visible.UnionWith(visible);
        while (Entries.Count > Limit) Entries.RemoveAt(Entries.Count - 1);
        return main;
    }

    /// <summary>Troca a traducao de um texto que ja esta na lista (correcao, "Traduzir de novo"), no lugar em que ele esta.</summary>
    public void Rewrite(HistoryEntry entry, string translation, string? before)
    {
        // A linha pode ter sido refeita ou mudado de lugar enquanto a pessoa escrevia: vale o texto.
        for (int i = 0; i < Entries.Count; i++)
            if (Entries[i].Same(entry))
            {
                Entries[i] = Entries[i] with { Translation = translation, Before = before };
                return;
            }
    }

    /// <summary>Letras soltas e numeros nao valem uma linha no historico.</summary>
    private static bool IsWorthKeeping(string text) => text.Count(char.IsLetter) >= 2;

    public void Clear()
    {
        Entries.Clear();
        _visible.Clear();
    }

    public static string AsText(IEnumerable<HistoryEntry> entries)
    {
        var sb = new StringBuilder();
        foreach (var e in entries.Reverse()) sb.Append('[').Append(e.Time).Append("] ").AppendLine(e.Original).AppendLine(e.Translation).AppendLine();
        return sb.ToString().TrimEnd();
    }
}
