using System.Text.Json;
using TelaTradutor.Core.Context.Ai;

namespace TelaTradutor.Tests;

/// <summary>
/// --ia-bancada pasta: refaz, com as gravacoes da bancada, as duas contas que sustentam as travas da IA. (1) O pedido
/// que o programa monta e igual, byte a byte, a cada pedido gravado; (2) quantas respostas gravadas cada trava recusa,
/// e quantas dessas os juizes davam por boas. Nao sobe servidor nenhum.
/// </summary>
public static class AiBench
{
    private static readonly HashSet<string> Frozen = ["I1", "I0", "H1", "H0"], FirstFreeze = ["I1a", "H1a"];

    // Antes desta hora "I1" e "H1" ainda nao levavam o genero dos nomes nem a descricao do jogo.
    private const string SecondFreeze = "2026-12-28T02:35:05";

    public static int Run(string folder)
    {
        var requests = new Dictionary<string, AiRequest>();
        foreach (var file in new[] { "dev.json", "cenas.json", "prova_usada.json" })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, file)));
            Collect(doc.RootElement, requests);
            if (doc.RootElement.TryGetProperty("scenes", out var scenes))
                foreach (var scene in scenes.EnumerateArray()) CollectScene(scene, requests);
        }
        var verdicts = Verdicts(folder);

        int sent = 0, equal = 0, replies = 0, bare = 0;
        var seen = new Dictionary<(string Id, string System, string Raw), (string Text, AiRejection Why)>();
        foreach (var file in Directory.GetFiles(Path.Combine(folder, "raw"), "*.jsonl"))
            foreach (var line in File.ReadLines(file))
            {
                using var doc = JsonDocument.Parse(line);
                var row = doc.RootElement;
                if (!row.TryGetProperty("meta", out var meta) || meta.ValueKind != JsonValueKind.Object || !Text(meta, "id", out string id)) continue;
                if (!requests.TryGetValue(id, out var request) || !Text(row, "content", out string content)) continue;
                Text(meta, "system", out string system);
                var whole = request;
                var payload = row.GetProperty("request");
                // Fala sem letra nenhuma ("……") o programa nem pede.
                bool known = (Frozen.Contains(system) || FirstFreeze.Contains(system)) && ProtocolOf(system).Supports(request);
                if (FirstFreeze.Contains(system) || string.CompareOrdinal(row.GetProperty("ts").GetString(), SecondFreeze) < 0) request = WithoutGenderAndGame(request);
                if (system.EndsWith('0')) request = Alone(request);
                else if (known && request is { Speaker: null, Previous.Count: 0, Terms.Count: 0, Game: null })
                {
                    // A bancada mandou a forma com contexto mesmo sem contexto nenhum; o programa usa a forma simples.
                    known = false;
                    bare++;
                }
                if (known && !(meta.TryGetProperty("cache", out var cache) && cache.ValueKind == JsonValueKind.True))
                {
                    sent++;
                    if (ProtocolOf(system).Build(request) == payload.GetRawText()) equal++;
                    else if (sent - equal <= 5) Console.WriteLine($"DIFERENTE {Path.GetFileName(file)} {system} {id}\n  {payload.GetRawText()}\n  {ProtocolOf(system).Build(request)}");
                }
                replies++;
                Text(row, "finish", out string finish);
                if (!known && Text(meta, "variant", out string variant)) system = variant;
                if (!known) request = whole;
                var reply = known ? ProtocolOf(system).Parse(content, finish, request) : OutputChecks.Validate(Extract(payload, content), request);
                seen.TryAdd((id, system, content), (reply.Text ?? Extract(payload, content), reply.Rejection));
            }

        Console.WriteLine($"pedidos congelados gravados: {sent}; iguais byte a byte: {equal}; sem contexto nenhum, fora da conta: {bare}");
        Console.WriteLine($"respostas gravadas: {replies}; textos diferentes por item e sistema: {seen.Count}");
        foreach (var group in seen.GroupBy(s => s.Value.Why).OrderByDescending(g => g.Count()))
        {
            Console.WriteLine($"\n== {(group.Key == AiRejection.None ? "aceitas" : group.Key.ToString())}: {group.Count()}");
            if (group.Key == AiRejection.None) continue;
            foreach (var one in group.GroupBy(s => (s.Key.Id, s.Value.Text)).OrderBy(g => g.Key.Id))
            {
                string judged = one.Select(s => verdicts.GetValueOrDefault((s.Key.Id, s.Key.System))).FirstOrDefault(v => v != null) ?? "sem juiz";
                Console.WriteLine($"{one.Key.Id,-12} [{judged}] {string.Join(",", one.Select(s => s.Key.System).Distinct().Take(3))}\n    {requests[one.Key.Id].Text.ReplaceLineEndings(" ")}\n    {one.Key.Text.ReplaceLineEndings(" | ")}");
            }
        }
        var judgedRows = seen.Where(s => verdicts.ContainsKey((s.Key.Id, s.Key.System))).ToList();
        int good = judgedRows.Count(s => !verdicts[(s.Key.Id, s.Key.System)].Contains("errado"));
        var lost = judgedRows.Where(s => s.Value.Why != AiRejection.None && !verdicts[(s.Key.Id, s.Key.System)].Contains("errado")).ToList();
        Console.WriteLine($"\njulgadas: {judgedRows.Count}; servem: {good}; servem e foram recusadas: {lost.Count} ({string.Join(", ", lost.Select(l => l.Key.System + "/" + l.Key.Id + "=" + l.Value.Why))})");
        return sent > 0 && sent == equal ? 0 : 1;
    }

    private static ChatProtocol ProtocolOf(string system) => system[0] == 'I' ? ChatProtocols.IndexTranslate : ChatProtocols.HyMt;

    private static AiRequest Alone(AiRequest r) => r with { Speaker = null, Previous = [], Terms = [], Game = null };

    private static AiRequest WithoutGenderAndGame(AiRequest r) =>
        r with { Terms = r.Terms.Select(t => t with { Gender = AiGender.None }).ToList(), Game = null };

    // Formas que o ajuste testou e o programa nao usa: so o texto interessa, para dar mais casos as travas.
    private static string Extract(JsonElement payload, string content)
    {
        var last = payload.GetProperty("messages").EnumerateArray().Last();
        string prefill = last.GetProperty("role").GetString() == "assistant" ? last.GetProperty("content").GetString()! : "";
        if (prefill.Length > 0 && content.StartsWith(prefill, StringComparison.Ordinal)) content = content[prefill.Length..];
        return prefill.EndsWith('"') ? content.Split('"')[0] : prefill.Length > 0 ? content.Trim().Split('\n')[0] : content.Trim();
    }

    private static void Collect(JsonElement e, Dictionary<string, AiRequest> into)
    {
        if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Collect(x, into);
        if (e.ValueKind != JsonValueKind.Object) return;
        if (Text(e, "id", out string id) && Text(e, "source", out _)) into[id] = Read(e);
        else foreach (var p in e.EnumerateObject()) Collect(p.Value, into);
    }

    // Cena da medicao de tempo: cada fala leva como contexto as que vieram antes dela.
    private static void CollectScene(JsonElement scene, Dictionary<string, AiRequest> into)
    {
        var all = Read(scene, "");
        var turns = scene.GetProperty("lines").EnumerateArray().Select(ReadTurn).ToList();
        for (int i = 0; i < turns.Count; i++)
            into[$"{scene.GetProperty("id").GetString()}-{i + 1:00}"] = all with { Text = turns[i].Source, Speaker = turns[i].Speaker, Previous = turns.Take(i).ToList() };
    }

    private static AiTurn ReadTurn(JsonElement e) =>
        new(Text(e, "speaker", out string who) ? who : null, e.GetProperty("source").GetString()!, Text(e, "shown", out string shown) ? shown : "");

    /// <summary>Item no formato da bancada e da prova.</summary>
    public static AiRequest Read(JsonElement item, string? text = null)
    {
        static IEnumerable<JsonElement> List(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
        static string? Value(JsonElement e, string name) => Text(e, name, out string v) ? v : null;
        return new AiRequest(Value(item, "lang") ?? "", "pt-BR", text ?? Value(item, "source")!, Value(item, "speaker"),
            List(item, "previous").Select(ReadTurn).ToList(),
            List(item, "glossary").Select(g => new AiTerm(Value(g, "source")!, Value(g, "target")!,
                Value(g, "gender") switch { "f" => AiGender.Feminine, "m" => AiGender.Masculine, _ => AiGender.None })).ToList(),
            Value(item, "game"));
    }

    private static bool Text(JsonElement e, string name, out string value)
    {
        value = e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        return value.Length > 0;
    }

    private static Dictionary<(string, string), string> Verdicts(string folder)
    {
        var all = new Dictionary<(string, string), string>();
        using var key = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "chave.json")));
        foreach (int judge in new[] { 1, 2, 3, 4 })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, $"juiz-{judge}.json")));
            foreach (var item in doc.RootElement.GetProperty("items").EnumerateObject())
                foreach (var letter in item.Value.EnumerateObject())
                    foreach (var system in key.RootElement.GetProperty("items").GetProperty(item.Name).GetProperty(letter.Name).EnumerateArray())
                    {
                        var at = (item.Name, system.GetString()!);
                        string v = letter.Value.GetProperty("v").GetString()!;
                        all[at] = all.TryGetValue(at, out string? before) ? before + "/" + v : v;
                    }
        }
        return all;
    }
}
