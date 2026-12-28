using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Texto so com ideogramas ("先生", "最高") nao diz se e japones ou chines, e com o idioma em
/// "automatico" o servico decide cada texto sozinho. No experimento com o Google ele errou o
/// idioma de 4 de 8 palavras japonesas so de kanji e traduziu as 4 errado ("先生" virou "senhores");
/// pedidas como japones, as 4 sairam certas e nenhum dos outros 37 textos enviados dos dois jeitos mudou.
/// Se a sessao vem mostrando hiragana, o jogo e japones, e esses textos sao pedidos como japones.
/// Cada jogo tem a sua (GameContext.Language): o chines jogado depois de um japones comeca do zero.
/// </summary>
public sealed class SessionLanguage
{
    /// <summary>
    /// Interruptor interno, ligado desde que o relatorio do experimento confirmou o ganho.
    /// Desligado, tudo volta a ser pedido em "automatico", como ate a 7.0. O idioma pedido faz
    /// parte da chave do cache, entao ligar ou desligar nao mistura as traducoes guardadas.
    /// </summary>
    public const bool Enabled = true;

    private const int Window = 48, Needed = 3;

    private readonly object _gate = new();
    private readonly Queue<(string Text, bool Japanese)> _recent = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private int _evidence;
    private bool _japanese;

    /// <summary>
    /// Duas letras de hiragana. Uma so nao basta, nem katakana: num jogo chines aparecem "の" de
    /// enfeite, "・" em nomes e ideogramas lidos como katakana parecido (力 e カ, 口 e ロ).
    /// </summary>
    private static bool ShowsJapanese(string text) => text.Count(c => c is >= '\u3041' and <= '\u3096') >= 2;

    /// <summary>
    /// Ideogramas comuns da escrita chinesa simplificada que nao existem em nenhuma tabela japonesa
    /// (conferido contra o JIS), mais pronomes e particulas do chines: um deles basta para o texto nao ser japones.
    /// </summary>
    private static readonly System.Buffers.SearchValues<char> OnlyChinese = System.Buffers.SearchValues.Create(
        "这们吗请戏难还说话时间过对为现发样让给谁边门问见觉认识语谢头买卖车马鸟鱼龙东书长张电脑页剑术师猎险铁银钱队阵风飞传统经验级选择设继续载俩爱战击杀伤药闪类组员务标" +
        "进远动场块虑讶该详谈课误败赢输赛资购费贵备军农净则刚创别办华单历压县变图圆报应归录态户执护换损权杨枪欢汉汤泽测济热爷牵玛环疗监盘积穷窜竞简紧红约纪纯纲纳线练终绍" +
        "结绝维绿缘罗职联脏舰节营虽补计订讨训议记讲许论访证评诉词译试诗诚谋责质贝贫赏趋跃轮软轻较辈辑辽连迟递逻遗释针钟钢铃错锁键镇阅隐顶项顺须顾顿预领频题颜额饭饮饰馆驱" +
        "驻驾骑" +
        "你她您吧呢啊哪咱");

    /// <summary>O texto e chines com certeza?</summary>
    public static bool IsChinese(string text) => text.AsSpan().ContainsAny(OnlyChinese);

    /// <summary>
    /// Conta cada texto japones ou chines uma vez so, por mais ciclos que ele fique na tela. True se a
    /// resposta de SourceFor mudou com ele.
    /// </summary>
    public bool Observe(string text)
    {
        if (TextFilters.GuessLanguage(text) is not ("ja" or "zh")) return false;
        lock (_gate)
        {
            if (!_seen.Add(text)) return false;
            bool japanese = ShowsJapanese(text);
            _recent.Enqueue((text, japanese));
            if (japanese) _evidence++;
            if (_recent.Count > Window)
            {
                var old = _recent.Dequeue();
                _seen.Remove(old.Text);
                if (old.Japanese) _evidence--;
            }
            // Liga com tres textos; so desliga quando nenhum dos ultimos tem hiragana. Entre uma
            // coisa e outra fica como esta: uma lista longa de itens so de kanji nao faz a sessao
            // ir e voltar, o que daria duas traducoes para a mesma palavra.
            bool before = _japanese;
            if (_evidence >= Needed) _japanese = true;
            else if (_evidence == 0) _japanese = false;
            return _japanese != before;
        }
    }

    /// <summary>"ja" para texto sem kana e com mais ideogramas que letras, numa sessao japonesa; senao null (o servico detecta).</summary>
    public string? SourceFor(string text)
    {
        if (TextFilters.GuessLanguage(text) != "zh" || IsChinese(text)) return null;
        lock (_gate) return _japanese ? "ja" : null;
    }
}
