using System.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Modelo de uso geral num servidor da propria pessoa: instrucao de sistema curta, as falas anteriores como
/// contexto que nao se traduz, e a resposta so com a traducao. So campos que qualquer servidor compativel aceita.
/// </summary>
public sealed class GeneralProtocol : ChatProtocol
{
    private const string Options = """
        "stream": false, "max_tokens": 256, "temperature": 0
        """;

    public override string Name => "general";

    private protected override Form Compose(AiRequest request)
    {
        var context = new AiContext(request);
        string target = AiLanguages.Target(request.TargetLanguage)!.English;
        string from = context.Source == null ? "" : $" from {context.Source.English}";
        string system = $"You translate video game dialogue{from} into {target}. Translate only the text after \"Translate:\". "
            + "The other lines are context: use them to understand who is speaking and what the pronouns refer to, and never translate or repeat them. "
            + "Answer with the translation alone, on one line, with no quotes, notes or speaker name.";

        var user = new StringBuilder();
        if (context.Game != null) user.Append("Game (described by the player): ").Append(context.Game).Append('\n');
        if (context.Terms.Count > 0)
            user.Append("Names and terms: ").AppendJoin("; ", context.Terms.Select(t => $"{t.Source} = {t.Target}{Gender(t)}")).Append('\n');
        if (context.Window.Count > 0)
        {
            user.Append("Previous lines (already translated, context only):\n");
            foreach (var turn in context.Window)
                user.Append(turn.Speaker == null ? "" : turn.Speaker + ": ")
                    .Append(AiContext.OneLine(turn.Source)).Append(" => ").Append(AiContext.OneLine(turn.Shown)).Append('\n');
        }
        if (context.Speaker != null) user.Append("Speaker of the line to translate: ").Append(context.Speaker).Append('\n');
        user.Append("Translate:\n").Append(AiContext.OneLine(request.Text));
        return new Form(Options, user.ToString(), ReplyShape.SingleLine, System: system);
    }

    private static string Gender(AiTerm term) => term.Gender switch
    {
        AiGender.Feminine => " (feminine)",
        AiGender.Masculine => " (masculine)",
        _ => "",
    };
}
