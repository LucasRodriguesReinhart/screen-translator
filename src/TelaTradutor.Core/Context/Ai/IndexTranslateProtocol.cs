using System.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Index-Translate-2B. Com contexto (I1): as falas da janela e a nova num JSON por chave, as restricoes numeradas
/// do modelo, e a resposta ja preenchida com o que foi mostrado, para o modelo escrever so a fala nova.
/// Sem nada alem da fala (I0): o pedido padrao do modelo.
/// </summary>
public sealed class IndexTranslateProtocol : ChatProtocol
{
    // Amostragem gulosa e pensamento desligado (sem isso o modelo gasta o limite de tokens raciocinando);
    // as paradas fecham a string JSON sem cortar aspas de dentro da fala.
    private const string PlainOptions = """
        "stream": false, "max_tokens": 256, "cache_prompt": false, "temperature": 0, "chat_template_kwargs": {"enable_thinking": false}
        """;
    private const string JointOptions = """
        "stream": false, "max_tokens": 256, "cache_prompt": false, "temperature": 0, "stop": ["\"}", "\"\n", "\", \""], "chat_template_kwargs": {"enable_thinking": false}
        """;

    public override string Name => "index-translate";

    public override bool Supports(AiRequest request) => base.Supports(request) && IsMeasured(request);

    // "X nara" fala de X; este modelo as vezes le como hipotese ("Se fosse o Arashi, ele ja teria saido").
    private protected override bool Misreads(AiRequest request, string text) =>
        request.Text.Contains("なら", StringComparison.Ordinal)
        && (text.StartsWith("Se fosse", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Se for", StringComparison.OrdinalIgnoreCase));

    private protected override Form Compose(AiRequest request)
    {
        var context = new AiContext(request);
        string source = context.Source!.Chinese;
        string target = AiLanguages.Target(request.TargetLanguage)!.Chinese;
        if (!context.Any)
            return new Form(PlainOptions, $"请将以下{source}文本翻译为{target}，直接输出翻译结果，不要进行任何解释。\n\n{request.Text}", ReplyShape.Text);

        var window = context.Window;
        int last = window.Count + 1;
        var lines = new StringBuilder("{");
        var prefill = new StringBuilder("{");
        for (int i = 0; i < window.Count; i++)
        {
            lines.Append('"').Append(i + 1).Append("\": ");
            PyJson.AppendString(lines, window[i].Source);
            lines.Append(", ");
            prefill.Append('"').Append(i + 1).Append("\": ");
            PyJson.AppendString(prefill, window[i].Shown);
            prefill.Append(", ");
        }
        lines.Append('"').Append(last).Append("\": ");
        PyJson.AppendString(lines, request.Text);
        lines.Append('}');
        prefill.Append('"').Append(last).Append("\": \"");

        var rules = new List<string> { "【硬性要求】保留源文中的 JSON 格式标记不变" };
        if (context.Terms.Count > 0)
            rules.Add("【硬性要求】专名/术语对照: " + string.Join("、", context.Terms.Select(t => $"{t.Source}→{t.Target}")));
        if (window.Count > 0)
            rules.Add("【注意】各条是同一场对话中连续的台词，后一句省略的主语和指代要根据前一句来确定");
        var gendered = context.Terms.Where(t => t.Gender != AiGender.None).ToList();
        if (gendered.Count > 0)
            rules.Add("【硬性要求】人物性别: "
                + string.Join("；", gendered.Select(t => $"{t.Source}（{t.Target}）是{Sex(t)}"))
                + "。凡是指该人物、或该人物说到自己时，译文中的形容词、分词和代词都要用相应的性别");
        if (gendered.FirstOrDefault(t => t.Source == context.Speaker) is { } self)
            rules.Add($"【硬性要求】第{last}句是{self.Source}（{Sex(self)}）自己说的话，说到自己时要用{(self.Gender == AiGender.Feminine ? "阴性" : "阳性")}形式");
        var speakers = new List<string>();
        for (int i = 0; i < window.Count; i++)
            if (window[i].Speaker != null) speakers.Add($"{i + 1}={window[i].Speaker}");
        if (context.Speaker != null) speakers.Add($"{last}={context.Speaker}");
        if (speakers.Count > 0) rules.Add("【注意】各条的说话人: " + string.Join("；", speakers));
        if (context.Speaker != null && window.Count > 0 && window[^1].Speaker is { } before)
            rules.Add(before == context.Speaker
                ? $"【注意】第{last - 1}句和第{last}句是同一个人（{context.Speaker}）说的"
                : $"【注意】第{last}句的说话人（{context.Speaker}）和第{last - 1}句的说话人（{before}）不是同一个人，不要沿用前一句说话人的性别");
        if (context.Game != null) rules.Add("【注意】游戏背景（玩家填写）: " + context.Game);

        string user = $"请将以下{source}游戏对白翻译成{target}，并且严格遵循所有约束要求。\n\n【源文】\n{lines}\n\n【约束要求】\n"
            + string.Join("\n", rules.Select((rule, i) => $"{i + 1}. {rule}"))
            + "\n\n请以相同的 JSON 格式输出翻译结果，key 保持不变，value 为对应译文。只输出 JSON，不要有任何额外说明。";
        return new Form(JointOptions, user, ReplyShape.JsonTail, prefill.ToString());
    }

    private static string Sex(AiTerm term) => term.Gender == AiGender.Feminine ? "女性" : "男性";
}
