using TelaTradutor.Core.Context;

namespace TelaTradutor.Core.Translation;

/// <summary>Um texto a traduzir e os termos do jogo que aparecem nele (null = nenhum).</summary>
public readonly record struct TermedText(string Text, TermHits? Terms);

/// <summary>
/// Traduz frases com nomes e termos fixos. Em japones, chines e coreano o termo vai ja escrito em
/// letras latinas ("Cloudは..."): o portugues sai com artigo e concordancia certos, mas nome que tambem
/// e palavra pode ser traduzido (Rain virou "a chuva"). Por isso a resposta e conferida, e quem falhou
/// vai de novo com marcadores ([[0]]), que nunca se perderam em 258 usos medidos, e ao lado, no mesmo
/// pedido, sem protecao nenhuma. Frase em letras latinas vai direto com marcadores.
/// </summary>
public static class TermTranslation
{
    public static async Task<IReadOnlyList<TranslationResult>> TranslateAsync(ITranslationProvider provider,
        IReadOnlyList<TermedText> texts, string? source, string target, CancellationToken ct)
    {
        var sent = texts.Select(t => t.Terms == null || !provider.AppliesTerms ? t.Text
            : (t.Terms.Asian != null ? t.Terms.Written() : t.Terms.Marked()) ?? t.Text).ToList();
        var results = (await provider.TranslateAsync(sent, source, target, ct).ConfigureAwait(false)).ToArray();
        if (!provider.AppliesTerms) return results;

        var again = new List<(int Index, string Text, bool Marked)>();
        for (int i = 0; i < texts.Count; i++)
        {
            // Texto em letras latinas que ja tinha "[[": foi sem marcador, nao ha o que conferir.
            if (texts[i].Terms is not { } terms || terms.Asian == null && sent[i] == texts[i].Text) continue;
            var kept = terms.Asian == null ? terms.Unmark(results[i].Text)
                : terms.Repair(results[i].Text) is var repaired && terms.KeptIn(repaired) ? repaired : null;
            if (kept != null) { results[i] = results[i] with { Text = kept }; continue; }
            if (terms.Asian != null && terms.Marked() is { } marked) again.Add((i, marked, true));
            again.Add((i, texts[i].Text, false));
        }
        var solved = new HashSet<int>();
        foreach (var part in again.Chunk(Math.Max(2, provider.MaxItems / 2 * 2)))
        {
            IReadOnlyList<TranslationResult> answers;
            try { answers = await provider.TranslateAsync(part.Select(p => p.Text).ToList(), source, target, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is TranslationException || ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                // O que ja voltou certo fica. O que faltava conferir mostra a primeira resposta, so ate o servico voltar.
                foreach (int index in again.Select(a => a.Index).Where(i => !solved.Contains(i)).Distinct())
                    results[index] = results[index] with { Text = texts[index].Terms!.Asian != null ? results[index].Text : texts[index].Terms!.Salvage(results[index].Text) ?? "", FromBackup = true };
                var failure = ex as TranslationException;
                throw new TranslationException(failure?.Message ?? $"{provider.Name}: o serviço demorou demais para responder.", failure?.RateLimited ?? false, failure?.BadCredentials ?? false, ex) { Partial = results };
            }
            for (int k = 0; k < part.Length; k++)
            {
                var (index, _, marked) = part[k];
                if (solved.Contains(index)) continue;
                var text = marked ? texts[index].Terms!.Unmark(answers[k].Text) : answers[k].Text;
                if (string.IsNullOrWhiteSpace(text)) continue;
                results[index] = answers[k] with { Text = text };
                solved.Add(index);
            }
        }
        return results;
    }
}
