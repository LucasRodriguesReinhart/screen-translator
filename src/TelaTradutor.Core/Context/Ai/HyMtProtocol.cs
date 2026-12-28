using System.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Hy-MT3. Com contexto (H1): o pedido padrao do modelo com as falas em linhas "Nome: fala" e a resposta ja
/// preenchida com as traducoes mostradas e o rotulo de quem fala; o modelo escreve so a ultima linha.
/// Sem nada alem da fala (H0): o pedido padrao do modelo.
/// </summary>
public sealed class HyMtProtocol : ChatProtocol
{
    // Amostragem gulosa; a parada na quebra de linha fecha a fala nova (a forma com contexto e por linha).
    private const string PlainOptions = """
        "stream": false, "max_tokens": 256, "cache_prompt": false, "temperature": 0, "top_k": 1, "top_p": 1.0, "min_p": 0, "repeat_penalty": 1.0
        """;
    private const string LineOptions = PlainOptions + """
        , "stop": ["\n"]
        """;

    public override string Name => "hy-mt";

    public override bool Supports(AiRequest request) => base.Supports(request) && IsMeasured(request);

    private protected override Form Compose(AiRequest request)
    {
        var context = new AiContext(request);
        string target = AiLanguages.Target(request.TargetLanguage)!.English;
        if (!context.Any)
            return new Form(PlainOptions, Instruction(target, strict: false) + request.Text, ReplyShape.Text);

        // Dois-pontos de largura cheia nas linguas que escrevem assim: o rotulo fica como o jogo o mostraria.
        string colon = context.Source?.Code is "ja" or "zh" ? "：" : ": ";
        var user = new StringBuilder();
        if (context.Terms.Count > 0)
        {
            user.Append("Reference the following translations:\n");
            user.AppendJoin("\n", context.Terms.Select(t => $"{t.Source} translates to {t.Target}{Gender(t)}"));
            user.Append("\n\n");
        }
        if (context.Game != null)
            user.Append("The text is dialogue from a game described by the player as: ").Append(context.Game).Append(".\n");
        user.Append(Instruction(target, strict: context.Terms.Count > 0));

        var prefill = new StringBuilder();
        foreach (var turn in context.Window)
        {
            user.Append(Label(turn.Speaker, colon)).Append(AiContext.OneLine(turn.Source)).Append('\n');
            prefill.Append(Label(turn.Speaker == null ? null : context.TargetName(turn.Speaker), ": "))
                .Append(AiContext.OneLine(turn.Shown)).Append('\n');
        }
        user.Append(Label(context.Speaker, colon)).Append(AiContext.OneLine(request.Text));
        prefill.Append(Label(context.Speaker == null ? null : context.TargetName(context.Speaker), ": "));
        return new Form(LineOptions, user.ToString(), ReplyShape.FirstLine, prefill.Length > 0 ? prefill.ToString() : null);
    }

    private static string Instruction(string target, bool strict) =>
        $"Translate the following text into {target}. Note that {(strict ? "you must ONLY output" : "you should only output")} the translated result without any additional explanation:\n\n";

    private static string Label(string? name, string colon) => name == null ? "" : name + colon;

    private static string Gender(AiTerm term) => term.Gender switch
    {
        AiGender.Feminine => " (feminine)",
        AiGender.Masculine => " (masculine)",
        _ => "",
    };
}
