using System.Text.RegularExpressions;

namespace TelaTradutor.Core.Context;

/// <summary>
/// Texto do jogo escrito como frase, que ninguem fala: pergunta de confirmacao ("上書きしてもよろしいですか？"), aviso do
/// sistema ("設定を保存しました") e efeito de item ("体力を回復する。"). A IA de falas erra neles e o tradutor nao. So os jeitos
/// conhecidos: o aviso ou a descricao que nao segue nenhum deles passa por fala. Em japones e, em parte, em chines, com alguem
/// dito na frase (eu, voce, ele) e fala; em ingles e coreano nao ha essa guarda, e uma ou outra fala so espera o tradutor.
/// </summary>
internal static partial class GameNotice
{
    /// <summary>text: ja limpo para o tradutor. language: o palpite local, null = letras latinas.</summary>
    public static bool Is(string text, string? language)
    {
        var t = text.TrimEnd(' ', '.', '!', '?', '。', '…', '！', '？', '」', '』');
        return language switch
        {
            "ja" => !JapanesePeople().IsMatch(t) && Japanese().IsMatch(t),
            // So ideogramas: tanto chines quanto um aviso japones curto.
            "zh" => Chinese().IsMatch(t),
            "ko" => Korean().IsMatch(t),
            null => English().IsMatch(t),
            _ => false,
        };
    }

    [GeneratedRegex("私|俺|僕|君|彼|お前|あなた|あんた|みんな|皆|一緒|どう|何|なに|いつ|誰|だれ|どこ|なぜ|どれ|どちら")]
    private static partial Regex JapanesePeople();

    // A pergunta; o verbo feito de um nome ("保存" + "しました"), menos os que as pessoas dizem de si; e o efeito ("体力を回復する").
    // Aviso e efeito sao uma frase so: depois de outra ("全員集まったな。今夜の作戦を説明する。"), e alguem falando.
    [GeneratedRegex("(よろしいですか|((?<!に)し|やめ|始め|はじめ|続け|戻り|使い|買い|売り|捨て|行い|変え|替え|終え)ますか)$|" +
                    "^[^。！？!?]*((?<!失礼|承知|了解|安心|感動|約束|結婚|感謝|信用|理解|賛成|心配|遠慮|我慢|納得)(?<=[一-鿿ァ-ヶー]{2})(しました|されました|されます|されません|できません|できませんでした)|" +
                    "を[一-鿿ァ-ヶー]{2,}(する|します|できます)|上がりました|がいっぱいです|が足りません|取り消せません|元に戻せません|失われます)$")]
    private static partial Regex Japanese();

    [GeneratedRegex("是否|^(确定|确认|確定|確認).*[吗嗎]$|^已(?![经經])[^我你您他她]*$|(成功|失败|失敗|已满|已滿|不足|无法撤销|無法復原)$|^(恢复|恢復|提高|提升|增加|降低|减少|減少)[^我你您他她]*$")]
    private static partial Regex Chinese();

    [GeneratedRegex("(([가-힣]하|쓰|나가|돌아가)시겠습니까|되었습니다|됐습니다|할 수 없습니다|(저장|획득|실패|완료|설치|삭제|해제|취소)했습니다|(회복|증가|감소|상승)(합니다|시킵니다))$")]
    private static partial Regex Korean();

    // "Do you want to" e "hold" so com o que um botao faz: "Do you want to come with me?" e "Hold the door!" sao fala.
    [GeneratedRegex(@"^(are you sure($| you want to )|(do you (want|wish)|would you like) to (save|quit|exit|continue|load|overwrite|delete|return|start|restart|buy|sell|use|equip|skip|reset)\b|" +
                    @"hold (?!on )[^.!?,]+ to |(press|tap|click|failed to|unable to|not enough|restores|increases|decreases|reduces|grants|raises|lowers) |you('ve| have)? (obtained|received|acquired|unlocked|earned) )|" +
                    @"\b(cannot be undone|will be lost|successfully|was lost|is full|(has|have) been (saved|unlocked|updated|deleted|added|obtained|completed|reset|restored|changed))$", RegexOptions.IgnoreCase)]
    private static partial Regex English();
}
