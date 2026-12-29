using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Legenda rapida: este texto e alguem falando, mesmo sem contexto nenhum e sem ponto final (muitos jogos nao poem)?
/// Menu, rotulo, botao e aviso do jogo (GameNotice) ficam so com o tradutor, que os responde em menos de 100 ms. Os sinais, do mais forte ao mais
/// fraco: quem fala, letras que apareceram uma a uma, pontuacao de fala e, sem nada disso, o jeito de terminar a frase em
/// cada lingua, longe de lista. Na duvida e menu: a fala so espera o tradutor, como sempre esperou.
/// </summary>
public static class SpokenLine
{
    private const int ShortestWithoutStop = 5;

    /// <summary>screen: tudo o que esta na tela, para saber se o texto faz parte de uma lista.</summary>
    public static bool Is(TextBlock block, IReadOnlyList<TextBlock> screen)
    {
        if (block.IsLabel || block.ReadingOnly) return false;
        var text = TextFilters.CleanForTranslation(block.Text);
        int letters = text.Count(char.IsLetter);
        if (letters < 2) return false;
        if (block.Speaker != null) return true;
        if (IsProgress(text)) return false;
        if (block.GrowingSince != 0) return true;
        var language = TextFilters.GuessLanguage(text);
        if (GameNotice.Is(text, language)) return false;
        bool latin = language == null, stops = HasSpeechStop(text);
        var words = latin ? EnglishWords.Split(text) : [];
        // "あと2人いるはずだ。" e fala; "HPが50回復。" e placar, e so o fim da frase diz qual e qual.
        if (text.Any(char.IsDigit))
            return stops && text.AsSpan().IndexOfAny(":/|%+=<>") < 0 && (latin ? EnglishWords.HasPeople(words) && !EnglishWords.IsTitle(words) : EndsLikeSpeech(text.TrimEnd(Stops), language));
        if (stops)
            // "Saved.", "Level up!" e "New Record!" sao aviso; "GAME OVER!" tambem, e fala toda em maiusculas e mais comprida.
            return !latin || words.Count >= 4 && TextFilters.IsCapitals(text) || (words.Count >= 3 || EnglishWords.HasPeople(words)) && !EnglishWords.IsTitle(words) ||
                   EnglishWords.IsShout(text, words);

        if (letters < ShortestWithoutStop || text.AsSpan().IndexOfAny(":/|%+=<>") >= 0 || IsInList(block, screen)) return false;
        return latin ? EnglishWords.IsSpoken(words) : EndsLikeSpeech(text, language);
    }

    private static readonly char[] Stops = ['.', '!', '?', '。', '…', '」', '』', '"', '\'', ')', '”', '’', '♪', ' '];

    private static bool EndsLikeSpeech(string text, string? language) => text.Length > 1 && language switch
    {
        "ja" => EndsLikeJapaneseSpeech(text),
        "zh" => IsChineseSpeech(text),
        "ko" => IsKoreanSpeech(text),
        _ => false,
    };

    /// <summary>Ponto, exclamacao, interrogacao, reticencias ou aspas de fala. Dois-pontos e rotulo ("名前：").</summary>
    private static bool HasSpeechStop(string text) =>
        text[^1] is '」' or '』' || text.TrimEnd('"', '\'', ')', '”', '’', '♪', ' ') is { Length: > 0 } t && ".!?。…".Contains(t[^1]);

    /// <summary>"セーブ中...", "저장 중...", "Now Loading...": espera, e nao fala que ficou no ar. Os pontos costumam aparecer um a um.</summary>
    private static bool IsProgress(string text)
    {
        var t = text.TrimEnd('.', '…', '。', ' ', '・');
        return t.Length > 0 && (t.Length < text.Length && t[^1] is '中' or '중' || t.EndsWith("loading", StringComparison.OrdinalIgnoreCase) || t.EndsWith("saving", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Mais dois textos do mesmo tamanho, sem ponto final, alinhados com este em coluna ou em fila: e item de lista.</summary>
    private static bool IsInList(TextBlock block, IReadOnlyList<TextBlock> screen)
    {
        var a = block.Bounds;
        int h = Math.Max(1, block.LineHeight);
        return screen.Count(other =>
        {
            if (other == block || other.IsLabel || other.Vertical != block.Vertical || Math.Abs(other.LineHeight - h) > h / 4) return false;
            var b = other.Bounds;
            bool column = Math.Abs(a.CenterY - b.CenterY) <= h * 8 && (Math.Abs(a.X - b.X) <= h / 2 || Math.Abs(a.CenterX - b.CenterX) <= h / 2);
            bool row = Math.Abs(a.CenterY - b.CenterY) <= h / 2;
            return (column || row) && !TextGrouper.EndsSentence(other.Text);
        }) >= 2;
    }

    // ---------------------------------------------------------------- o fim da frase, lingua por lingua

    /// <summary>
    /// Fins que so a fala tem. Item de menu acaba em substantivo ou no verbo do dicionario ("装備を変更する"), e as palavras
    /// que imitam um fim de fala ficam de fora pela letra de antes: はじめから, 明るさ, なぞ, ゆびわ, さかな, あいだ.
    /// </summary>
    private static readonly string[] Japanese =
    [
        "よ", "だね", "よね", "いね", "るね", "すね", "ったね", "んね", "だな", "よな", "るな", "いな", "のかな", "るかな", "いかな", "うかな", "たかな", "かしら",
        "だぞ", "るぞ", "いぞ", "たぞ", "くぞ", "すぞ", "だぜ", "るぜ", "いぜ", "たぜ", "くぜ", "すぜ", "わね", "わよ", "だわ", "るわ", "たわ", "ないわ", "すわ",
        "のか", "るか", "すか", "ないか", "うか", "のさ", "なの", "るの", "たの", "んだ", "のだ", "ようだ", "そうだ", "はずだ", "つもりだ", "めだ", "だろ", "だろう", "だった", "でしょう", "でしょ",
        "です", "ます", "ました", "ません", "でした", "った", "んで", "ないで", "って", "くれ", "くれる", "ください", "ちゃう", "ちゃった", "てる", "てた", "せて", "れて", "けて", "して",
        "ないから", "いいから", "だから", "るから", "たから", "すから", "だけど", "るけど", "いけど", "たけど", "すけど", "けれど", "のに", "じゃない", "かもしれない", "くない", "てない", "がない", "はない",
    ];

    private static bool EndsLikeJapaneseSpeech(string text)
    {
        var t = text.TrimEnd('」', '』', '♪', '~', '〜', '～', 'ー', ' ');
        // "敵だ", "魔法使いだ": o verbo ser grudado num nome.
        bool isIt = t.Length > 2 && t[^1] == 'だ' && (t[^2] is >= '一' and <= '鿿' or >= 'ァ' and <= 'ヶ' || t[^2] == 'い' && t[^3] != 'あ');
        return isIt || Japanese.Any(end => t.EndsWith(end, StringComparison.Ordinal));
    }

    /// <summary>Particula de fala no fim, ou um pronome que nao e so o dono de algo ("我的背包") nem pedaco de outra palavra ("其他", "自我").</summary>
    private static bool IsChineseSpeech(string text)
    {
        if ("吗嗎呢吧啊呀啦嘛喔哦".Contains(text[^1])) return true;
        for (int i = 0; i < text.Length; i++)
            if ("我你您他她咱".Contains(text[i]) && !(i > 0 && "其吉自".Contains(text[i - 1])) && !(i + 1 < text.Length && text[i + 1] == '的')) return true;
        return false;
    }

    /// <summary>
    /// Verbo conjugado no fim, e duas palavras ou mais. Os botoes acabam em 기 ou em substantivo, e os substantivos que
    /// imitam um verbo (언어, 메시지, 페이지, 필요, 가게, 노래, 사용자, 테마) nao estao aqui.
    /// </summary>
    private static readonly string[] Korean =
    [
        "니다", "니까", "을까", "할까", "일까", "는데", "은데", "인데", "던데", "거든", "잖아", "구나", "거야", "이야", "뭐야", "어야", "해야", "아니야", " 해", "야해", "말해", "사랑해", "조심해", "부탁해", "미안해",
        "가자", "하자", "보자", "나자", "줘", " 마", "같아", "좋아", "많아", "싶어", "겠네", "했네", "었네", "았네", "이네", "좋네", "겠지", "했지", "었지", "았지", "하지", "했니", "었니", "았니", "있니", "없니", "겠니",
        "겠군", "었군", "았군", "는군", "했군", "이라고", "다고", "냐고", "면서", "으면", "라고",
    ];

    private static bool IsKoreanSpeech(string text)
    {
        if (!text.Contains(' ')) return false;
        char last = text[^1], before = text[^2];
        // A ultima consoante da silaba anterior: ㅆ ou ㅄ antes de 어/다 (했어, 없어, 있다) e ㄹ antes de 게/래 (갈게, 할래).
        int final = before is >= '가' and <= '힣' ? (before - '가') % 28 : 0;
        return last is '어' or '다' && final is 20 or 18 || last is '게' or '래' or '걸' && final == 8 || last == '죠' ||
               last == '요' && !"필개중주수동소".Contains(before) || Korean.Any(end => text.EndsWith(end, StringComparison.Ordinal));
    }
}
