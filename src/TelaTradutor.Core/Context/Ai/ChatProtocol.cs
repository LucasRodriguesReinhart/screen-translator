using System.Globalization;
using System.Text;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context.Ai;

/// <summary>
/// Forma de pedido de um modelo: monta o corpo do POST /v1/chat/completions e le a resposta.
/// Os pedidos do Index-Translate e do Hy-MT3 saem iguais, byte a byte, aos que a bancada mediu.
/// </summary>
public abstract class ChatProtocol
{
    public abstract string Name { get; }

    /// <summary>
    /// Corpo JSON do pedido, ou null quando o pedido nao se faz: lingua de destino fora da tabela ou fala sem
    /// letra nem numero (nada que o contexto possa melhorar). O servidor local dispensa o nome do modelo.
    /// </summary>
    public string? Build(AiRequest request, string? model = null)
    {
        if (!Supports(request)) return null;
        var form = Compose(request);
        var sb = new StringBuilder(1024).Append('{');
        if (!string.IsNullOrWhiteSpace(model))
        {
            sb.Append("\"model\": ");
            PyJson.AppendString(sb, model.Trim());
            sb.Append(", ");
        }
        sb.Append(form.Options).Append(", \"messages\": [");
        AppendMessage(sb, "system", form.System, first: true);
        AppendMessage(sb, "user", form.User, first: form.System == null);
        AppendMessage(sb, "assistant", form.Prefill, first: false);
        return sb.Append("]}").ToString();
    }

    /// <summary>Texto pronto para a legenda, ou o motivo da recusa. Nunca lanca.</summary>
    public AiReply Parse(string? content, string? finishReason, AiRequest request)
    {
        if (!Supports(request)) return AiReply.Rejected(AiRejection.Unsupported);
        if (OutputChecks.IsTruncated(finishReason)) return AiReply.Rejected(AiRejection.Truncated);
        if (content == null || finishReason != "stop") return AiReply.Rejected(AiRejection.Malformed);
        var form = Compose(request);
        string text = OutputChecks.StripThinking(StripPrefill(content, form.Prefill));
        string? read = form.Shape switch
        {
            ReplyShape.JsonTail => ReadJsonTail(text),
            ReplyShape.FirstLine => text.Trim().Split('\n')[0],
            ReplyShape.SingleLine => text.Trim().Contains('\n') ? null : text,
            _ => text,
        };
        if (read == null) return AiReply.Rejected(AiRejection.Malformed);
        var reply = OutputChecks.Validate(read, request);
        return reply.Accepted && Misreads(request, reply.Text!) ? AiReply.Rejected(AiRejection.Misread) : reply;
    }

    /// <summary>
    /// Se esta forma de pedido atende a fala. Quem chama nao precisa perguntar antes: um pedido nao atendido volta
    /// na hora com o motivo Unsupported, sem ir ao servidor.
    /// </summary>
    public virtual bool Supports(AiRequest request) =>
        AiLanguages.Target(request.TargetLanguage) != null && (request.Text ?? "").Any(char.IsLetterOrDigit);

    private protected static bool IsMeasured(AiRequest request) =>
        AiLanguages.IsMeasured(AiContext.SourceOf(request), AiLanguages.Target(request.TargetLanguage));

    private protected abstract Form Compose(AiRequest request);

    /// <summary>Engano de leitura proprio de um modelo, que as travas gerais nao tem como ver.</summary>
    private protected virtual bool Misreads(AiRequest request, string text) => false;

    private protected enum ReplyShape { Text, JsonTail, FirstLine, SingleLine }

    private protected sealed record Form(string Options, string User, ReplyShape Shape, string? Prefill = null, string? System = null);

    private static void AppendMessage(StringBuilder sb, string role, string? content, bool first)
    {
        if (content == null) return;
        if (!first) sb.Append(", ");
        sb.Append("{\"role\": \"").Append(role).Append("\", \"content\": ");
        PyJson.AppendString(sb, content);
        sb.Append('}');
    }

    // O llama.cpp devolve o preenchimento seguido da continuacao; servidor que devolve so a continuacao tambem serve.
    private static string StripPrefill(string content, string? prefill)
    {
        if (string.IsNullOrEmpty(prefill)) return content;
        if (content.StartsWith(prefill, StringComparison.Ordinal)) return content[prefill.Length..];
        string head = prefill.Trim(), body = content.TrimStart();
        return body.StartsWith(head, StringComparison.Ordinal) ? body[head.Length..] : content;
    }

    // O modelo escreve dentro de uma string JSON aberta: vale ate a primeira aspa sem barra.
    private static string? ReadJsonTail(string content)
    {
        int end = 0;
        while (end < content.Length && content[end] != '"') end += content[end] == '\\' ? 2 : 1;
        // Barra solta no fim: a resposta foi cortada no meio de um escape.
        if (end > content.Length) return null;
        if (end < content.Length && content[(end + 1)..].Trim(' ', '\n', '\r', '\t', '}', '"').Length > 0) return null;
        return PyJson.Unescape(content[..end]);
    }
}

/// <summary>Escolhe a forma de pedido pelo nome do modelo.</summary>
public static class ChatProtocols
{
    public static readonly ChatProtocol IndexTranslate = new IndexTranslateProtocol();
    public static readonly ChatProtocol HyMt = new HyMtProtocol();
    public static readonly ChatProtocol General = new GeneralProtocol();

    public static ChatProtocol For(string? modelName)
    {
        string name = modelName ?? "";
        if (name.Contains("index-translate", StringComparison.OrdinalIgnoreCase)) return IndexTranslate;
        if (name.Contains("hy-mt", StringComparison.OrdinalIgnoreCase)) return HyMt;
        return General;
    }
}

/// <summary>O que entra no pedido alem da fala: as 2 ultimas falas, quem fala, os termos que aparecem e o jogo.</summary>
internal sealed class AiContext
{
    public const int WindowSize = 2;

    private static readonly char[] LineBreaks = ['\n', '\r', '\v', '\f', '\x1c', '\x1d', '\x1e', '\x85', '\u2028', '\u2029'];

    private readonly AiRequest _request;

    public IReadOnlyList<AiTurn> Window { get; }
    public string? Speaker { get; }
    public IReadOnlyList<AiTerm> Terms { get; }
    public string? Game { get; }

    /// <summary>Lingua base de origem: a informada, ou o palpite pela escrita quando ela nao esta na tabela.</summary>
    public AiLanguage? Source { get; }

    public bool Any => Window.Count > 0 || Speaker != null || Terms.Count > 0 || Game != null;

    public AiContext(AiRequest request)
    {
        _request = request;
        // Sem buraco: o modelo le as linhas como falas seguidas, e pular uma sem legenda trocaria quem respondeu a quem.
        Window = (request.Previous ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t.Source))
            .TakeLast(WindowSize)
            .Reverse().TakeWhile(t => !string.IsNullOrWhiteSpace(t.Shown)).Reverse()
            .Select(t => t with { Speaker = Clean(t.Speaker) })
            .ToList();
        Speaker = Clean(request.Speaker);
        Game = Clean(request.Game) is { } game ? OneLine(game) : null;
        Source = SourceOf(request);

        // So os termos que aparecem na janela, na fala nova ou entre quem fala; o primeiro de cada origem vale.
        var places = Window.Select(t => t.Source).Append(request.Text).Append(Speaker ?? "").Concat(Window.Select(t => t.Speaker ?? "")).ToList();
        var terms = new List<AiTerm>();
        foreach (var term in request.Terms ?? [])
        {
            if (string.IsNullOrWhiteSpace(term.Source) || string.IsNullOrWhiteSpace(term.Target)) continue;
            if (terms.Any(t => t.Source == term.Source)) continue;
            if (places.Any(p => p.Contains(term.Source, StringComparison.OrdinalIgnoreCase))) terms.Add(term);
        }
        Terms = terms;
    }

    public static AiLanguage? SourceOf(AiRequest request) =>
        AiLanguages.Source(request.SourceLanguage) ?? AiLanguages.Source(TextFilters.GuessLanguage(request.Text ?? ""));

    /// <summary>Nome de quem fala na lingua de destino: o do glossario, quando ha; senao o proprio nome.</summary>
    public string TargetName(string speaker) =>
        (_request.Terms ?? []).FirstOrDefault(t => t.Source == speaker && !string.IsNullOrWhiteSpace(t.Target))?.Target ?? speaker;

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Quebra de linha dentro de uma fala vira espaco (formas de pedido por linha).</summary>
    public static string OneLine(string text) =>
        string.Join(" ", text.Split(LineBreaks).Select(x => x.Trim()).Where(x => x.Length > 0));
}

/// <summary>Escrita JSON igual a do json.dumps(..., ensure_ascii=False) do Python, que gerou os pedidos medidos.</summary>
internal static class PyJson
{
    public static void AppendString(StringBuilder sb, string value)
    {
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    public static string Quote(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        AppendString(sb, value);
        return sb.ToString();
    }

    /// <summary>Desfaz os escapes de um trecho de string JSON; tolera escape desconhecido.</summary>
    public static string Unescape(string body)
    {
        var sb = new StringBuilder(body.Length);
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (c == '\r') continue;
            if (c != '\\') { sb.Append(c); continue; }
            if (++i >= body.Length) break;
            switch (body[i])
            {
                case 'n': sb.Append('\n'); break;
                case 'r': break;
                case 't': sb.Append('\t'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u' when i + 4 < body.Length && ushort.TryParse(body.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code):
                    sb.Append((char)code);
                    i += 4;
                    break;
                default: sb.Append(body[i]); break;
            }
        }
        return sb.ToString();
    }
}
