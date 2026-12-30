package com.lnstudios.telatradutor.nucleo

import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.exp
import kotlin.math.sqrt

/**
 * Quanto um texto de letras latinas se parece com cada lingua: a soma dos pesos dos pedacos das palavras dele, de duas a quatro
 * letras, e das palavras inteiras. Os pesos foram aprendidos com frases curtas de 11 linguas (tools/linguas); o arquivo e o mesmo do
 * programa de PC.
 */
internal object Tongues {
    val codes: List<String>
    private val weights: ByteArray
    private val bias: FloatArray
    private val unit: Float
    private const val BUCKETS = 1 shl 15
    private const val FIRST = 0x811C9DC5.toInt()
    private const val PRIME = 16777619

    init {
        val data = Tongues::class.java.getResourceAsStream("/linguas.bin")!!.use { it.readBytes() }
        val from = ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN)
        val count = data[4].toInt()
        codes = List(count) { String(data, 5 + it * 2, 2, Charsets.US_ASCII).trim() }
        from.position(5 + count * 2)
        unit = from.getFloat()
        bias = FloatArray(count) { from.getFloat() }
        weights = data.copyOfRange(from.position(), data.size)
    }

    /** As palavras que contam: so letras, em minusculas. */
    fun words(text: String): List<String> {
        val words = ArrayList<String>()
        val word = StringBuilder()
        fun close() { word.trim('\'').let { if (it.isNotEmpty()) words += it.toString() }; word.clear() }
        // Um endereco, o nome de um perfil ou de uma comunidade nao estao em lingua nenhuma.
        for (piece in text.lowercase().split(' ', '\n')) {
            if (piece.any { it == '/' || it == '@' || it == '#' || it == '_' }) continue
            for (c in piece) if (c.isLetter()) word.append(c) else if (c == '\'' || c == '’') word.append('\'') else close()
            close()
        }
        return words
    }

    /** A chance de cada lingua, na ordem de [codes]; null sem nenhuma palavra. */
    fun chances(words: List<String>): FloatArray? {
        if (words.isEmpty()) return null
        val sums = IntArray(codes.size)
        var parts = 0
        fun add(text: String, from: Int, to: Int) {
            var hash = FIRST
            for (i in from until to) hash = (hash xor text[i].code) * PRIME
            val bucket = (hash xor (hash ushr 15)) and BUCKETS - 1
            for (l in sums.indices) sums[l] += weights[l * BUCKETS + bucket]
            parts++
        }
        for (word in words) {
            val whole = "<$word>"
            add(whole, 0, whole.length)
            if (word.length > 1) for (n in 2..4) if (n < whole.length) for (i in 0..whole.length - n) add(whole, i, i + n)
        }
        val scores = FloatArray(sums.size) { sums[it] * unit / sqrt(parts.toFloat()) + bias[it] }
        val top = scores.max()
        for (i in scores.indices) scores[i] = exp(scores[i] - top)
        val all = scores.sum()
        for (i in scores.indices) scores[i] /= all
        return scores
    }
}

/**
 * Em que lingua esta um texto, sem internet. A escrita ja separa o japones, o coreano, o russo e o arabe; entre as linguas de letras
 * latinas decide [Tongues]. Um texto curto quase nunca diz sozinho ("HUH?", "Final", "Season 2"): ai vale a lingua do resto da pagina, e
 * na duvida ele e estrangeiro. Traduzir o que ja estava na lingua da pessoa nao muda nada; deixar de traduzir a fala deixa a pagina pela
 * metade.
 */
class LanguageGuess {
    /** A lingua estrangeira do que se leu por ultimo. */
    private var last: String? = null
    private var doubt: String? = null

    val latest: String? @Synchronized get() = last

    /** Olha a pagina inteira antes de decidir cada texto dela: as frases compridas dizem a lingua das curtas. */
    @Synchronized
    fun page(texts: List<String>, target: String, ready: ((String) -> Boolean)? = null) {
        val own = LanguagePack.code(target)
        val points = FloatArray(Tongues.codes.size)
        for (text in texts) {
            if (byScript(text) != null) continue
            val words = Tongues.words(text)
            val chances = Tongues.chances(words) ?: continue
            val top = chances.indices.maxBy { chances[it] }
            if (Tongues.codes[top] != own && believable(top, chances, words, ready)) points[top] += chances[top] * words.sumOf { it.length }
        }
        val best = points.indices.maxBy { points[it] }
        if (points[best] >= 8) last = Tongues.codes[best]
    }

    /** Uma lingua que falta baixar ([ready] diz que nao) pede mais provas: duas palavras parecidas nao valem um download. */
    private fun believable(index: Int, chances: FloatArray, words: List<String>, ready: ((String) -> Boolean)?): Boolean {
        val letters = words.sumOf { it.length }
        return if (ready?.invoke(Tongues.codes[index]) == false) chances[index] >= .93f && words.size >= 3 && letters >= 14 else chances[index] >= .8f && letters >= 6
    }

    @Synchronized
    fun of(text: String, target: String, ready: ((String) -> Boolean)? = null): String {
        byScript(text)?.let {
            // So ideogramas, sem nenhum que seja so do chines, logo depois de japones: e japones.
            val language = if (it.startsWith("zh") && last == "ja" && text.none { c -> c in CHINESE }) "ja" else it
            last = language
            return language
        }
        val own = LanguagePack.code(target)
        val usual = last ?: if (own == "en") "es" else "en"
        val words = Tongues.words(text)
        val chances = Tongues.chances(words) ?: return usual
        var best = usual
        var most = -1f
        for ((i, code) in Tongues.codes.withIndex()) {
            val weight = when {
                code == usual -> 2.5f
                code == own -> 1f
                believable(i, chances, words, ready) -> 1f
                ready?.invoke(code) == false -> {
                    // A segunda frase curta na mesma lingua confirma a primeira.
                    if (chances[i] < .75f || words.size < 2) continue
                    if (doubt != code) { doubt = code; continue }
                    1f
                }
                else -> .4f
            }
            // "Responder" e igual nas duas linguas: tambem conta para a da pessoa.
            val points = chances[i] * weight + if (code == own && words.sumOf { it.length } >= 5) chances.getOrElse(Tongues.codes.indexOf(COUSINS[own])) { 0f } / 2 else 0f
            if (points > most) { most = points; best = code }
        }
        if (best != usual && usual == "en" && Spelling.common(words)) best = usual
        val index = Tongues.codes.indexOf(best)
        if (best != own && index >= 0 && believable(index, chances, words, ready)) last = best
        return best
    }

    /** A lingua do texto, se ele diz por si; null na duvida. */
    fun surely(text: String): String? {
        byScript(text)?.let { return it }
        val words = Tongues.words(text)
        val chances = Tongues.chances(words) ?: return null
        val top = chances.indices.maxBy { chances[it] }
        return if (chances[top] >= .9f && words.sumOf { it.length } >= 8) Tongues.codes[top] else null
    }

    @Synchronized
    fun forget() {
        last = null
        doubt = null
    }

    companion object {
        private val COUSINS = mapOf("pt" to "es", "es" to "pt")

        private fun byScript(text: String): String? = when (val found = Script.guess(text)) {
            "zh" -> if (text.any { it in TRADITIONAL }) "zh-TW" else "zh-CN"
            "ru" -> if (text.any { it in "іїєґІЇЄҐ" }) "uk" else "ru"
            else -> found
        }

        /** Letras do chines tradicional que o simplificado trocou por outras. */
        private val TRADITIONAL = (
            "這們嗎請戲難還說話時間過對為現發樣讓給誰邊門問見覺認識語謝頭買賣車馬鳥魚龍東書長張電腦頁劍術師獵險鐵銀錢隊陣風飛傳統經驗級選擇設繼續載倆愛戰擊殺傷藥閃類組員務標" +
                "進遠動場塊虛訝該詳談課誤敗贏輸賽資購費貴備軍農淨則剛創別辦華單歷壓縣變圖圓報應歸錄態執護換損權楊槍歡漢湯澤測濟熱爺牽環療監盤積窮競簡緊紅約紀純綱線練終紹結絕維綠" +
                "緣羅職聯髒艦節營雖補計訂討訓議記講許論訪證評訴詞譯試詩誠謀責質貝貧賞躍輪軟輕較輩輯遼連遲遞邏遺釋針鐘鋼鈴錯鎖鍵鎮閱隱頂項順須顧頓預領頻題顏額飯飲飾館驅駐駕騎"
            ).toHashSet()

        /** Letras que so o chines usa, e o japones nao. */
        private val CHINESE = (
            "这们吗请戏难还说话时间过对为现发样让给谁边门问见觉认识语谢头买卖车马鸟鱼龙东书长张电脑页剑术师猎险铁银钱队阵风飞传统经验级选择设继续载俩爱战击杀伤药闪类组员务标" +
                "进远动场块虑讶该详谈课误败赢输赛资购费贵备军农净则刚创别办华单历压县变图圆报应归录态户执护换损权杨枪欢汉汤泽测济热爷牵玛环疗监盘积穷窜竞简紧红约纪纯纲纳线练终绍" +
                "结绝维绿缘罗职联脏舰节营虽补计订讨训议记讲许论访证评诉词译试诗诚谋责质贝贫赏趋跃轮软轻较辈辑辽连迟递逻遗释针钟钢铃错锁键镇阅隐顶项顺须顾顿预领频题颜额饭饮饰馆驱" +
                "驻驾骑你她您吧呢啊哪咱"
            ).toHashSet()
    }
}
