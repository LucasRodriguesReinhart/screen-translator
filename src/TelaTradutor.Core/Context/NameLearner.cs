using TelaTradutor.Core.Text;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Descobre os nomes do jogo pelo que passa na tela, so na memoria desta sessao. Palavra em katakana
/// que e quem fala, vem com tratamento (さん, くん...) ou aparece em varias falas e traduzida sozinha
/// uma vez. Medido no Google: nome volta transliterado e com maiuscula (ユウタ, "Yuta"); palavra
/// comum volta em minuscula (ゲーム, "jogo"; アイテム, "item"). O nome certo fica fixo na sessao; o
/// duvidoso vira sugestao; a palavra comum e esquecida.
/// </summary>
public sealed class NameLearner
{
    private const int SeenEnough = 3, MaxTracked = 600, MaxAsked = 120, AskAtOnce = 6;

    private static readonly string[] Honorifics = { "さん", "くん", "君", "ちゃん", "様", "さま", "殿", "先生", "先輩", "氏" };

    /// <summary>
    /// Emprestimos que soam como a traducao em portugues ou ingles (システム, "sistema"): passariam
    /// por nome na comparacao de som.
    /// </summary>
    private static readonly HashSet<string> Loanwords = new((
        "アイテム システム メニュー カメラ ポーション ピアノ ホテル ゲーム セーブ ロード オプション スタート レベル ステータス スキル クエスト イベント ボス " +
        "モンスター キャラクター キャラ プレイヤー チーム パーティ パーティー ギルド マップ エリア ステージ ダンジョン ドア ベッド テーブル ランプ エンジン ロボット " +
        "コンピューター コンピュータ データ モード ボタン キー コントローラー メッセージ テキスト ニュース ラジオ テレビ ビデオ スポーツ テニス サッカー バナナ チョコレート " +
        "コーヒー ジュース ワイン ビール スープ サラダ ケーキ レストラン バー カフェ クラブ パーク センター タワー ビル エレベーター バス タクシー トラック バイク " +
        "エネルギー パワー マジック マナ エリクサー クリスタル ダイヤモンド ルビー サファイア エメラルド オーブ ポイント コイン ゴールド シルバー ドラゴン ゴブリン スライム " +
        "ゾンビ ヴァンパイア エルフ オーク デーモン マスター リーダー キャプテン キング クイーン プリンス プリンセス ナイト ヒーロー ドクター メイド ガイド ナレーション " +
        "アナウンス ニューゲーム コンティニュー サウンド ミュージック ボリューム タイトル ページ リスト カード コンボ ミッション タイム スコア ランク クラス グループ " +
        "プロフィール パスワード インターネット ネットワーク サーバー オンライン オフライン テスト プロ アマチュア メートル キロ グラム リットル パーセント ユニバーサル").Split(' '));

    private sealed class Candidate
    {
        public int Seen;
        public bool Speaker, Honorific, Asked;
        /// <summary>Grafia proposta; null enquanto a palavra nao foi traduzida sozinha.</summary>
        public string? Proposal;
        public bool InUse;
    }

    private readonly Dictionary<string, Candidate> _words = new(StringComparer.Ordinal);
    private readonly HashSet<string> _notNames = new(StringComparer.Ordinal);
    private int _asked;

    /// <summary>Um texto novo na tela. speaker = ele e o rotulo de quem fala. True se a lista de sugestoes mudou.</summary>
    public bool Observe(string text, bool speaker)
    {
        bool changed = false;
        if (speaker && LooksLikeName(text) && Track(text) is { } label)
        {
            changed = !label.Speaker && label.Proposal != null;
            label.Speaker = true;
            if (!IsKatakanaWord(text)) label.Seen++;
        }
        for (int i = 0; i < text.Length; i++)
        {
            if (!Kana.IsKatakana(text[i])) continue;
            int start = i;
            while (i + 1 < text.Length && Kana.IsKatakana(text[i + 1])) i++;
            var word = text[start..(i + 1)];
            if (!IsKatakanaWord(word) || Track(word) is not { } candidate) continue;
            candidate.Seen++;
            var after = text.AsSpan(i + 1);
            foreach (var honorific in Honorifics) candidate.Honorific |= after.StartsWith(honorific);
        }
        return changed;
    }

    private static bool IsKatakanaWord(string word) => word.Length is >= 2 and <= 10 && word.All(Kana.IsKatakana) && word.Count(c => c != 'ー') >= 2;

    private static bool LooksLikeName(string text) => text.Length is >= 2 and <= 24 && text.Any(char.IsLetter) && !text.Any(char.IsDigit);

    private Candidate? Track(string word)
    {
        if (_notNames.Contains(word) || Loanwords.Contains(word)) return null;
        if (_words.TryGetValue(word, out var known)) return known;
        if (_words.Count >= MaxTracked)
            foreach (var once in _words.Where(w => w.Value is { Seen: <= 1, Proposal: null }).Select(w => w.Key).ToList()) _words.Remove(once);
        return _words.Count >= MaxTracked ? null : _words[word] = new Candidate();
    }

    /// <summary>
    /// Palavras com indicio bastante e ainda sem resposta. O nome no rotulo ja foi traduzido para a
    /// propria legenda: a resposta esta no cache e nao custa pedido.
    /// </summary>
    public IReadOnlyList<string> Unanswered(Func<string, bool> settled)
    {
        List<string>? list = null;
        foreach (var (word, c) in _words)
        {
            if (c.Proposal != null || !(c.Speaker || c.Honorific || c.Seen >= SeenEnough) || settled(word)) continue;
            if (!c.Asked)
            {
                if (_asked >= MaxAsked) continue;
                c.Asked = true;
                _asked++;
            }
            (list ??= new()).Add(word);
            if (list.Count == AskAtOnce) break;
        }
        return list ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <summary>Chegou a traducao da palavra sozinha. True se a lista de sugestoes mudou.</summary>
    public bool Answer(string word, string translation)
    {
        if (!_words.TryGetValue(word, out var c) || c.Proposal != null) return false;
        translation = translation.Trim();
        if (!IsKatakanaWord(word))
        {
            // Rotulo em kanji, hiragana ou letras latinas: nao ha leitura para comparar, entao so sugere.
            c.Proposal = TextFilters.GuessLanguage(word) == null ? word : NameSound.Capitalize(translation);
            return c.Proposal.Length > 0;
        }
        bool name = NameSound.SameName(word, translation), capital = translation.Length > 0 && char.IsUpper(translation[0]);
        if (name)
        {
            c.Proposal = NameSound.Capitalize(translation);
            // "tifa" e "cecil" vieram em minuscula, como as palavras comuns: so o rotulo ou o tratamento desempatam.
            c.InUse = capital || c.Speaker || c.Honorific;
            return true;
        }
        if (c.Speaker || c.Honorific)
        {
            // Nome que tambem e palavra (クラウド, "nuvem"; ジュン, "junho"): so a pessoa sabe. Propoe a leitura.
            c.Proposal = NameSound.Spell(word);
            return true;
        }
        _words.Remove(word);
        if (_notNames.Count < MaxTracked) _notNames.Add(word);
        return false;
    }

    /// <summary>Nomes que ja valem nesta sessao, com a grafia fixada.</summary>
    public IEnumerable<Term> InUse() => _words.Where(w => w.Value.InUse).Select(w => new Term(w.Key, w.Value.Proposal!));

    public IEnumerable<Suggestion> Suggestions() => _words.Where(w => w.Value.Proposal != null)
        .Select(w => new Suggestion(w.Key, w.Value.Proposal!, w.Value.Seen,
            w.Value.Speaker ? SuggestionOrigin.Speaker : w.Value.Honorific ? SuggestionOrigin.Honorific : SuggestionOrigin.Repeated, w.Value.InUse))
        .OrderByDescending(s => s.Seen).ThenBy(s => s.Source, StringComparer.Ordinal);
}
