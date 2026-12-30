package com.lnstudios.telatradutor.nucleo

/**
 * Em que lingua esta um texto, sem internet. A escrita ja separa o japones, o coreano, o russo e o arabe; entre as linguas de
 * letras latinas decidem as palavras pequenas, que aparecem em quase toda frase, e as letras que so uma usa. Texto curto demais
 * para dizer ("Continue", "Menu") vale a lingua do que veio antes.
 */
class LanguageGuess {
    private var last: String? = null
    private var doubt: String? = null

    /** A lingua do ultimo texto que nao deixou duvida. */
    val latest: String? @Synchronized get() = last

    /**
     * A lingua do texto; [target] desempata a favor de "ainda precisa traduzir". Uma lingua que falta baixar ([ready] diz que
     * nao) pede mais provas: duas palavras parecidas nao valem um download.
     */
    @Synchronized
    fun of(text: String, target: String, ready: ((String) -> Boolean)? = null): String {
        byScript(text)?.let {
            // So ideogramas, sem nenhum que seja so do chines, logo depois de japones: e japones.
            val language = if (it.startsWith("zh") && last == "ja" && text.none { c -> c in CHINESE }) "ja" else it
            last = language
            return language
        }
        val guess = byWords(text, last)
        var best = guess.language
        var sure = guess.sure
        val score = guess.score
        val absent = best != null && score < 3 && ready?.invoke(best) == false
        if (sure && absent && doubt != best) {
            doubt = best
            best = null
            sure = false
        } else if (absent && !sure) best = null
        if (best != null && sure) return best.also { last = it }
        // Duas linguas na mesma tela (um quadrinho em ingles num navegador em portugues): "THE LAST TRAIN" tem uma palavra do ingles
        // e nenhuma da lingua que veio antes, e isso decide.
        if (best != null && score >= 1 && guess.before == 0.0) return best
        // Uma palavra so que tambem existe na lingua de quem le ("Menu", "Final") nao prova nada: vale o que veio antes.
        return last ?: best ?: if (LanguagePack.code(target) == "en") "es" else "en"
    }

    @Synchronized
    fun forget() {
        last = null
        doubt = null
    }

    /** [before]: os pontos da lingua que veio antes, ou os de quem ficou em segundo, se ele quase empatou. */
    private class Guess(val language: String?, val sure: Boolean, val score: Double, val before: Double)

    private class Language(val code: String, words: String, val letters: String) {
        val words = words.split(' ').toHashSet()
    }

    companion object {
        private fun byScript(text: String): String? = when (val found = Script.guess(text)) {
            "zh" -> if (text.any { it in TRADITIONAL }) "zh-TW" else "zh-CN"
            "ru" -> if (text.any { it in "іїєґІЇЄҐ" }) "uk" else "ru"
            else -> found
        }

        /** sure: ha sinal bastante para a frase valer tambem pelas curtas que vierem depois. */
        private fun byWords(text: String, before: String?): Guess {
            val words = text.lowercase().replace('’', '\'').split(*BREAKS).filter { it.isNotEmpty() }
            var best: String? = null
            var top = 0.0
            var second = 0.0
            var old = 0.0
            for (language in LATIN) {
                var score = 0.0
                for (word in words) {
                    // Palavras de uma letra existem em quase todas.
                    if (word in language.words) score += if (word.length == 1) 0.4 else 1.0
                    if (language.letters.isNotEmpty() && word.any { it in language.letters }) score += 0.8
                }
                if (language.code == before) old = score
                if (score > top) {
                    second = top
                    top = score
                    best = language.code
                } else if (score > second) second = score
            }
            return Guess(best, top >= 2 && top >= second * 1.25 && top >= words.size * 0.15, top, if (top >= second * 1.25) old else second)
        }

        private val BREAKS = " \t\r\n.,;:!?\"“”«»()[]{}…—–-/\\|*#<>0123456789".toCharArray()

        private val LATIN = listOf(
            Language("en", "the of and to in is it you that he was for on are with as his they be at this have from or had by not but what all were we when your can said there " +
                "use an each which she do how their if will up other about out many then them these so some her would make like him into time has look more write go " +
                "see no way could people my than first been call who its now find long down day did get come made may part i'm don't it's i'll can't you're i've that's " +
                "let's what's he's she's we're isn't didn't won't we'll there's just me our us why where here never yes please thank let still very only new old good", ""),
            Language("pt", "o a os as de do da dos das em no na nos nas um uma e que não é para com por mais se eu você ele ela nós eles isso isto este esta esse essa ao à aos às " +
                "seu sua meu minha foi está são tem ter muito também já quando como mas ou sem só até entre depois mesmo sobre vai vou aqui agora ainda bem quem onde " +
                "porque pelo pela nem então tudo nada fazer pode", "ãõç"),
            Language("es", "el la los las de del en un una y que no es para con por más se yo tú usted él ella nosotros ellos eso esto este esta ese esa al su sus mi mis fue está " +
                "son tiene tener muy también ya cuando como pero o sin solo hasta entre después mismo sobre va voy aquí ahora todavía bien quién dónde porque ni " +
                "entonces todo nada hacer puede hay qué cómo lo le les me te nos", "ñ¿¡"),
            Language("fr", "le la les de du des en un une et que ne pas est pour avec par plus se je tu vous il elle nous ils ça ce cette ces au aux son sa ses mon ma mes fut " +
                "sont a avoir très aussi déjà quand comme mais ou sans jusqu'à entre après même sur va ici maintenant encore bien qui où parce ni alors tout rien faire " +
                "peut dans être c'est qu'il j'ai n'est d'un d'une l'on était leur leurs si", "œêèùûîïëç"),
            Language("de", "der die das den dem des ein eine einen einem einer und dass nicht ist für mit von mehr sich ich du sie er wir ihr es zu zum zur auf im in an am bei " +
                "aus nach war sind hat haben sehr auch schon wenn wie aber oder ohne nur bis zwischen vor über wird hier jetzt noch gut wer wo weil dann alles nichts " +
                "machen kann sein mein dein was so doch mir dir mich dich uns", "ßäöü"),
            Language("it", "il lo la i gli le di del della dei delle dello degli in nel nella un una uno e che non è per con più si io tu lei lui noi loro questo questa quello " +
                "quella al alla ai alle suo sua mio mia fu sono ha avere molto anche già quando come ma o senza solo fino tra fra dopo stesso su sul sulla va qui ora " +
                "ancora bene chi dove perché né allora tutto niente fare può c'è dell' cosa ho hai siamo", "ìò"),
            Language("nl", "de het een en van in is dat op te zijn met voor niet aan er maar om ook als dan zij hij ik je jij wij we ze hem haar mijn jouw was heeft hebben had " +
                "worden wordt naar bij uit over door nog wel geen wat wie waar deze dit die of tot zo kan moet zal zou nu hier al meer veel heel goed jullie u", ""),
            Language("pl", "i w na z do że się nie jest to jak ale o po co tak za od przez dla czy tylko już było był była być mnie mi ty ja on ona my wy oni jego jej ich ten ta " +
                "te tego tej tym który która które kiedy gdzie bardzo też jeszcze teraz tu tam może ma mam masz są będzie ze przed pod nad bez", "ąćęłńśźż"),
            Language("tr", "ve bir bu da de için ile ne o çok daha gibi ama var yok ben sen biz siz onlar değil mi mı mu mü kadar sonra önce her şey şu en ki ya veya hem ise " +
                "olarak olan olduğu oldu benim senin onun nasıl neden nerede kim şimdi burada evet hayır", "ğışİ"),
            Language("vi", "và là của có không được cho một những các này đó trong với người tôi bạn anh em cô ấy chúng ta đã sẽ đang rất cũng như khi thì mà ở đến từ ra vào lên " +
                "xuống gì sao tại vì nếu nhưng hay hoặc nhiều hơn", "ơưđạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ"),
            Language("id", "dan yang di ke dari ini itu untuk dengan tidak adalah pada saya kamu anda dia kami kita mereka akan sudah telah bisa dapat ada juga atau tetapi tapi " +
                "karena jika kalau seperti lebih sangat oleh dalam sebagai apa siapa mana kapan bagaimana kenapa mengapa aku nya jangan ya bukan hanya lagi masih " +
                "sekarang semua orang", ""),
        )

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
