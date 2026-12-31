using TelaTradutor.Core.Context;
using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Translation.Local;

/// <summary>
/// Em que lingua esta um texto, sem internet. A escrita ja separa o japones, o coreano, o russo e o arabe; entre as
/// linguas de letras latinas decide <see cref="Tongues"/>. Um texto curto quase nunca diz sozinho ("HUH?", "Final",
/// "Season 2"): ai vale a lingua do resto da pagina, e na duvida ele e estrangeiro. Traduzir o que ja estava na lingua da
/// pessoa nao muda nada; deixar de traduzir a fala deixa a pagina pela metade.
/// </summary>
internal sealed class LanguageGuess
{
    /// <summary>Letras do chines tradicional que o simplificado trocou por outras.</summary>
    private static readonly System.Buffers.SearchValues<char> OnlyTraditional = System.Buffers.SearchValues.Create(
        "這們嗎請戲難還說話時間過對為現發樣讓給誰邊門問見覺認識語謝頭買賣車馬鳥魚龍東書長張電腦頁劍術師獵險鐵銀錢隊陣風飛傳統經驗級選擇設繼續載倆愛戰擊殺傷藥閃類組員務標進遠動場塊虛訝該詳談課誤敗贏輸賽資購費貴備軍農淨則剛創別辦華單歷壓縣變圖圓報應歸錄態執護換損權楊槍歡漢湯澤測濟熱爺牽環療監盤積窮競簡緊紅約紀純綱線練終紹結絕維綠緣羅職聯髒艦節營雖補計訂討訓議記講許論訪證評訴詞譯試詩誠謀責質貝貧賞躍輪軟輕較輩輯遼連遲遞邏遺釋針鐘鋼鈴錯鎖鍵鎮閱隱頂項順須顧頓預領頻題顏額飯飲飾館驅駐駕騎");

    private readonly object _gate = new();
    /// <summary>A lingua estrangeira do que se leu por ultimo.</summary>
    private string? _last;
    /// <summary>Lingua que falta baixar e apareceu numa frase curta: a segunda frase nela confirma.</summary>
    private string? _doubt;

    /// <summary>
    /// Olha a pagina inteira antes de decidir cada texto dela: as frases compridas dizem a lingua das curtas.
    /// <paramref name="ready"/> diz se o que falta para traduzir de uma lingua ja esta no computador.
    /// </summary>
    public void Page(IEnumerable<string> texts, string target, Func<string, bool>? ready = null)
    {
        var own = LanguagePack.Code(target);
        var points = new float[Tongues.Codes.Length];
        foreach (var text in texts)
        {
            if (ByScript(text) != null) continue;
            var words = Tongues.Words(text);
            if (Tongues.Chances(words) is not { } chances) continue;
            int top = Top(chances);
            if (Tongues.Codes[top] != own && Believable(top, chances, words, ready)) points[top] += chances[top] * words.Sum(w => w.Length);
        }
        int best = Top(points);
        if (points[best] >= 8) lock (_gate) _last = Tongues.Codes[best];
    }

    /// <summary>Uma lingua que falta baixar pede mais provas: duas palavras parecidas nao valem um download.</summary>
    private static bool Believable(int index, float[] chances, List<string> words, Func<string, bool>? ready)
    {
        int letters = words.Sum(w => w.Length);
        return ready?.Invoke(Tongues.Codes[index]) == false ? chances[index] >= .93f && words.Count >= 3 && letters >= 14 : chances[index] >= .8f && letters >= 6;
    }

    /// <summary>A lingua do texto; na duvida, a estrangeira que se vinha lendo.</summary>
    public string Of(string text, string target, Func<string, bool>? ready = null)
    {
        lock (_gate)
        {
            if (ByScript(text) is { } script)
                // So ideogramas, sem nenhum que seja so do chines, logo depois de japones: e japones ("最高", "説明書").
                return _last = script.StartsWith("zh", StringComparison.Ordinal) && _last == "ja" && !SessionLanguage.IsChinese(text) ? "ja" : script;
            var own = LanguagePack.Code(target);
            var usual = _last ?? (own == "en" ? "es" : "en");
            var words = Tongues.Words(text);
            if (Tongues.Chances(words) is not { } chances) return usual;
            var best = usual;
            float most = -1;
            int letters = words.Sum(w => w.Length);
            for (int i = 0; i < chances.Length; i++)
            {
                var code = Tongues.Codes[i];
                float weight = 1;
                if (code == usual) weight = 2.5f;
                else if (code != own && !Believable(i, chances, words, ready))
                {
                    if (ready?.Invoke(code) == false)
                    {
                        // A segunda frase curta na mesma lingua confirma a primeira.
                        if (chances[i] < .75f || words.Count < 2) continue;
                        if (_doubt != code) { _doubt = code; continue; }
                    }
                    else weight = .4f;
                }
                float points = chances[i] * weight;
                // "Responder" e igual nas duas linguas: tambem conta para a da pessoa.
                if (code == own && letters >= 5 && Cousin(own) is { } cousin) points += chances[Array.IndexOf(Tongues.Codes, cousin)] / 2;
                if (points > most) (most, best) = (points, code);
            }
            if (best != usual && usual == "en" && Spelling.Common(words)) best = usual;
            int index = Array.IndexOf(Tongues.Codes, best);
            if (best != own && index >= 0 && Believable(index, chances, words, ready)) _last = best;
            return best;
        }
    }

    /// <summary>A lingua do texto, se ele diz por si; null na duvida.</summary>
    public static string? Surely(string text)
    {
        if (ByScript(text) is { } script) return script;
        var words = Tongues.Words(text);
        if (Tongues.Chances(words) is not { } chances) return null;
        int top = Top(chances);
        return chances[top] >= .9f && words.Sum(w => w.Length) >= 8 ? Tongues.Codes[top] : null;
    }

    /// <summary>Dois textos em linguas diferentes, uma delas a da pessoa: um menu do programa em cima do texto de alguem.</summary>
    public static bool Differ(string a, string b, string target) => Surely(a) is { } one && Surely(b) is { } two && one != two && LanguagePack.Code(target) is var own && (LanguagePack.Code(one) == own || LanguagePack.Code(two) == own);

    private static string? Cousin(string code) => code switch { "pt" => "es", "es" => "pt", _ => null };

    private static int Top(float[] values)
    {
        int top = 0;
        for (int i = 1; i < values.Length; i++) if (values[i] > values[top]) top = i;
        return top;
    }

    private static string? ByScript(string text) => TextFilters.GuessLanguage(text) switch
    {
        "zh" => text.AsSpan().ContainsAny(OnlyTraditional) ? "zh-TW" : "zh-CN",
        "ru" => text.AsSpan().ContainsAny("іїєґІЇЄҐ") ? "uk" : "ru",
        var other => other ?? (text.Any(c => c is >= '\u0900' and <= '\u097F') ? "hi" : null),
    };
}
