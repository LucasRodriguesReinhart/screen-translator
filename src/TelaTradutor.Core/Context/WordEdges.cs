using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// O trecho achado e mesmo a palavra, ou so um pedaco de outra? Japones e chines nao poem espaco entre
/// as palavras: sem isto, 光 (Hikari) trocaria tambem o meio de 観光 e de 光る. Na duvida, nao e: a frase
/// vai como esta na tela, em vez de ir com uma palavra estragada.
/// </summary>
internal static class WordEdges
{
    internal static readonly string[] Honorifics =
    {
        "さん", "くん", "ちゃん", "君", "様", "さま", "殿", "先輩", "先生", "씨", "님", "小姐", "大人", "哥", "姐",
    };

    /// <summary>O que se cola a um nome de duas letras ou mais sem virar outra palavra (勇者達, 王国軍).</summary>
    private const string KanjiSuffixes = "達等側軍家城国隊団族製";

    private static readonly string[] LongParticles =
    {
        "から", "まで", "より", "なら", "なの", "など", "なん", "だけ", "だっ", "です", "でし", "じゃ", "こそ", "さえ",
    };

    /// <summary>
    /// afterTerm = outro termo termina onde este comeca; termFollows = outro termo comeca onde este acaba.
    /// </summary>
    public static bool IsWhole(string text, int start, int length, bool afterTerm, Func<int, bool> termFollows)
    {
        int end = start + length;
        if (start > 0 && !afterTerm && !Opens(text, start, length)) return false;
        return end == text.Length || Closes(text, end, length) || !IsJoined(text[end - 1], text[end]) && termFollows(end);
    }

    /// <summary>Letras da mesma palavra em escrita que se separa a olho: latina (Ana em Banana) e katakana (レン em フレンド).</summary>
    private static bool IsJoined(char a, char b) => Kana.IsKatakana(a) && Kana.IsKatakana(b) || IsSpaced(a) && IsSpaced(b);

    private static bool Opens(string text, int start, int length)
    {
        char before = text[start - 1], first = text[start];
        if (IsJoined(before, first)) return false;
        // Em chines tudo e ideograma, e a vizinhanca nao diz nada; um ideograma sozinho ali quase nunca e nome.
        if (IsHan(before) && IsHan(first)) return length > 1 && !HasKana(text);
        if (IsHangul(before) && IsHangul(first)) return false;
        if (IsHiragana(before) && IsHiragana(first)) return length > 2 && "はがをにのともへでやかねよ".Contains(before);
        return true;
    }

    private static bool Closes(string text, int end, int length)
    {
        char last = text[end - 1], next = text[end];
        if (IsJoined(last, next)) return false;
        var after = text.AsSpan(end);
        if (StartsWithAny(after, Honorifics)) return true;
        if (IsHan(last) && IsHan(next)) return length > 1 && (!HasKana(text) || KanjiSuffixes.Contains(next));
        // 光る e 愛している sao outras palavras; 光は e 愛が, nao. Nome com mais letras nao ganha terminacao de verbo.
        if (IsHiragana(next) && (IsHiragana(last) || IsHan(last) && length == 1)) return IsParticle(after);
        if (IsHangul(last) && IsHangul(next)) return IsKoreanParticle(last, after, length);
        return true;
    }

    private static bool IsParticle(ReadOnlySpan<char> after)
    {
        if (StartsWithAny(after, LongParticles)) return true;
        if (!"はがをにのともへでだねよ".Contains(after[0])) return false;
        // 上がる, 奏でる, 重ねて: a particula aparente era a terminacao do verbo.
        return after.Length == 1 || !"るれりらっ".Contains(after[1]) && !(after[0] is 'で' or 'ね' && after[1] is 'て' or 'た');
    }

    /// <summary>
    /// A particula coreana muda conforme o nome acaba em consoante ou vogal, o que ja separa muita
    /// coincidencia: 강이 e "o rio", 강가 e outra palavra (a margem).
    /// </summary>
    private static bool IsKoreanParticle(char last, ReadOnlySpan<char> after, int length)
    {
        // 아 e 야 chamam a pessoa e fecham a palavra: "하늘아, 가자", mas nao "하늘아래".
        if (after[0] is '아' or '야') return after.Length == 1 || !IsHangul(after[1]);
        bool consonant = (last - '가') % 28 != 0;
        if ((consonant ? "이은을과" : "가는를와").Contains(after[0]) || "의에".Contains(after[0])) return true;
        // Depois de uma silaba so, estas formam palavras comuns (별로, 강도).
        return length > 1 && (after[0] == '로' || "도만께들인입".Contains(after[0]) || !consonant && "라랑였".Contains(after[0]) ||
            StartsWithAny(after, "으로", "한테", "까지", "부터", "처럼", "보다", "하고", "조차", "마저", "밖에"));
    }

    private static bool StartsWithAny(ReadOnlySpan<char> text, params string[] options)
    {
        foreach (var option in options) if (text.StartsWith(option)) return true;
        return false;
    }

    /// <summary>Letra ou numero de escrita que separa as palavras com espaco.</summary>
    private static bool IsSpaced(char c) => char.IsLetterOrDigit(c) && !TextGrouper.IsCjk(c) && !IsHangul(c);
    internal static bool IsHangul(char c) => c is >= '가' and <= '힣';
    private static bool IsHiragana(char c) => c is >= 'ぁ' and <= 'ゖ';
    internal static bool IsHan(char c) => c is >= '㐀' and <= '鿿' or '々';
    /// <summary>De ぁ a ヺ: o ponto "・" fica de fora, porque aparece em nomes escritos em chines.</summary>
    internal static bool HasKana(string text) => text.AsSpan().ContainsAnyInRange('ぁ', 'ヺ');
}
