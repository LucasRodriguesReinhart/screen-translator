package com.lnstudios.telatradutor.nucleo

/**
 * A palavra inglesa que o leitor de texto leu errado, e que o tradutor nao entende. Com uma letra trocada ("kinq", "tomorro", "undersland"), vira a palavra comum
 * mais parecida, se so uma servir; grudada em outra ("ofcourse", "earlytonight"), se separa. A lista fica em dados/palavras.txt, a mesma do programa de PC, feita por tools/tradutor/palavras.py: palavras comuns, com o
 * quanto sao comuns, e as raras, nomes e girias que esta regra trocaria por engano.
 */
internal object Spelling {
    private const val UNKNOWN = -1
    private const val RARE = 0
    /** A escolhida tem de ser 8 vezes mais comum que a segunda: a nota sobe duas a cada vez que o numero dobra. */
    private const val CLEARLY = 6
    /** A nota de quem pode estar grudada numa palavra pequena. */
    private const val OFTEN = 10

    // Em bytes, e nao num mapa de textos: ocupa dez vezes menos memoria.
    private val list: ByteArray by lazy { Spelling::class.java.getResourceAsStream("/palavras.txt")!!.use { it.readBytes() } }
    private val lines: IntArray by lazy {
        val starts = IntArray(list.count { it == '\n'.code.toByte() } + 2)
        var n = 1
        for (i in list.indices) if (list[i] == '\n'.code.toByte()) starts[n++] = i + 1
        starts[n] = list.size + 1
        starts
    }

    private val alike = pairs("nrmu nh bh iljt ltf rt ceo aeo as vyu vw gqy dcl kx ij sz bd ao pq mw ir")
    /** Em maiusculas, estas tambem se parecem: "GOFS" e "GOES". */
    private val alikeLoud = pairs("nrmu nh bh iljt ltf rt ceo aeo as vyu vw gqy dcl kx ij sz bd ao pq mw ir ef do oq cg pr")
    private fun pairs(groups: String) = HashMap<Char, String>().apply {
        for (group in groups.split(' ')) for (c in group) this[c] = ((this[c] ?: "") + group).filter { it != c }.toSet().joinToString("")
    }
    private val twice = "mn nm rn nr nn mm ll il li ti it rr ii rm mr ri ir lt tl un nu hn vv ss ee oo fl fi tt jj ij".split(' ').toHashSet()
    private val joined = listOf("rn" to "m", "cl" to "d", "vv" to "w", "ii" to "u", "li" to "h", "lc" to "k", "nn" to "m", "ni" to "m", "in" to "m")

    // As palavras pequenas, que ligam as outras: so com elas se separa o que veio grudado.
    private val small = ("the and you for not are was his her him she who how why can did get got had has let may now one our out say see too two all any but way new off own ask " +
        "put yes yet of in on to is it he we me my be do go no so up at as if by or an us am this that with from have will what when then than they them your " +
        "just like know want need here there where were been being would could should about into over even ever never always still only really again tonight " +
        "today tomorrow think thought going because before after must might does more much very some please make take come back down finally actually myself " +
        "yourself himself herself itself these those their which while until since every other said tell told look right well also already maybe each such both " +
        "same another without everything something nothing anything someone everyone anyone nobody somebody everybody between through around against during " +
        "under together though although enough").split(' ').toHashSet()
    // Depois de quais o "a" sozinho gruda: "sucha".
    private val leads = "such what have had make take give got with like just that need want find wait half quite only were buy tell into than is was not for of in on as at".split(' ').toHashSet()

    // Endereco, usuario, palavra com hifen ou apostrofo e palavra com numero ficam.
    private val word = Regex("(?<![\\p{L}\\p{N}'’@#_/\\\\&.-])[A-Za-z]{4,}(?![\\p{L}\\p{N}'’@_/\\\\-]|\\.\\p{L})")

    // "thinkin'", "DOIN'": o apostrofo no lugar do "g".
    private val dropped = Regex("(?<![\\p{L}\\p{N}'’-])([A-Za-z]{2,}in)['’](?!\\p{L})", RegexOption.IGNORE_CASE)

    private val brief = ("a i ago hey huh ugh uh um ah oh ow ouch hmm mhm die dad mom son bro sis gun war lie run eat boy sir mad hit try bad guy god kid man men big far few job lot set sad sit red win pay end day old new sun sky sea ice hot dog cat pig cow car bus bed bag box cup egg arm " +
        "leg eye ear lip hip toe gas oil law tax art age air bet bit cut dig dry fat fit fix fly fun hat hug ill key kit kiss map mud net nut odd pen pet pie pit pop pot raw rat rib rob rub rug sew shy sin sip six ten tea tie tip top toy van wet wig yep yeah nope wow").split(' ').toHashSet()

    /**
     * Se todas as palavras sao comuns em ingles. Uma palavra so quase nao diz a lingua: "Liar.", "Escape!" e "Grandpa" passavam por
     * portugues, e o balao ficava sem traduzir.
     */
    fun common(words: List<String>): Boolean {
        var seen = 0
        for (said in words) {
            val cut = said.indexOf('\'')
            if (cut >= 0 && said.substring(cut + 1) !in tails) return false
            val word = if (cut < 0) said else if (said.endsWith("n't")) continue else said.substring(0, cut)
            if (word in brief || word.length > 3 && grade(word, 0, lines.size - 2) > RARE) seen += word.length else if (word !in small) return false
        }
        return seen > 1
    }
    private val tails = setOf("s", "m", "re", "ll", "ve", "d", "t", "em")

    fun mend(text: String): String = word.replace(dropped.replace(text) { found ->
        val said = found.groupValues[1]
        if (drops(said.lowercase())) said + if (said.last() == 'N') "G" else "g" else found.value
    }) { found ->
        val said = found.value
        val plain = said.all { it.isLowerCase() }
        val loud = !plain && said.all { it.isUpperCase() }
        // Uma palavra em maiusculas no meio das outras e sigla.
        if (!plain && if (loud) text.any { it.isLowerCase() } else !said.drop(1).all { it.isLowerCase() }) return@replace said
        val low = said.lowercase()
        // No meio da frase, com maiuscula, e nome, a nao ser o "I" grudado: "Ifinally".
        val better = (if (plain || loud || opens(text, found.range.first)) better(low, if (plain) RARE else if (said.length == 4) 8 else 2, loud)
            else if (low[0] == 'i') apart(low)?.takeIf { it.startsWith("i ") } else null) ?: return@replace said
        if (loud) better.uppercase() else if (plain && !better.startsWith("i ")) better else better.replaceFirstChar(Char::uppercaseChar)
    }

    private fun opens(text: String, at: Int): Boolean {
        val before = text.substring(0, at).trimEnd()
        return before.isEmpty() || before.last() in ".!?…:\"“”«»—–-*([\n"
    }

    /** "thinkin": quem fala que come o "g". */
    private fun drops(said: String) = said.length > 3 && said.endsWith("in") && grade(said, 0, lines.size - 2) <= RARE && grade(said + "g", 0, lines.size - 2) > RARE

    /** O que [said] devia ser, ou nada: ja e palavra, ou nao ha como saber. Uma palavra comum so serve com nota maior que [grade]. */
    fun better(said: String, grade: Int, loud: Boolean): String? =
        if (grade(said, 0, lines.size - 2) != UNKNOWN) null else if (drops(said)) said + "g" else apart(said) ?: closest(said, grade, loud) ?: split(said, false)

    /** "ofcourse", "whatareyou": so palavras pequenas. */
    private fun apart(said: String): String? = if (grade(said, 0, lines.size - 2) != UNKNOWN) null else split(said, true)

    /** As partes de uma palavra grudada: de duas a quatro, as menos que der, todas pequenas ou, sem [all], uma delas comum ("earlytonight"). */
    private fun split(said: String, all: Boolean): String? {
        var best: List<String>? = null
        fun go(at: Int, parts: List<String>, free: Boolean) {
            if (at == said.length) {
                val old = best
                if (parts.size > 1 && (old == null || parts.size < old.size || parts.size == old.size && parts.minOf { it.length } > old.minOf { it.length })) best = parts
                return
            }
            if (parts.size == 4) return
            for (end in at + 1..said.length) {
                val part = said.substring(at, end)
                if (part in small || part == "i" && at == 0 || part == "a" && end == said.length && at > 0 && parts.last() in leads) go(end, parts + part, free)
                else if (free && part.length > 3 && grade(part, 0, lines.size - 2) > OFTEN) go(end, parts + part, false)
            }
        }
        go(0, emptyList(), !all)
        return best?.takeIf { (it.size > 2 || it[0] != it[1]) && (it[0] != "i" || it[1] in small) }?.joinToString(" ")
    }

    /**
     * A palavra comum mais parecida com [said], ou nada: nenhuma serve, ou mais de uma serve. Podia estar escrito ali: letras parecidas trocadas, uma letra
     * a mais, uma a menos, duas que viraram uma, duas fora de ordem.
     */
    private fun closest(said: String, grade: Int, loud: Boolean): String? {
        val alike = if (loud) alikeLoud else alike
        val last = lines.size - 2
        var best: String? = null
        var first = RARE
        var second = RARE
        fun weigh(other: String, low: Int, high: Int) {
            if (other == best || other == said) return
            val found = grade(other, low, high)
            if (found > first) { second = first; first = found; best = other } else if (found > second) second = found
        }
        // As linhas que comecam como a palavra ate a letra da vez: so nelas pode estar o que muda dali em diante.
        var low = 0
        var high = last
        var lowBefore = 0
        var highBefore = last
        for (i in said.indices) {
            val head = said.substring(0, i)
            val tail = said.substring(i + 1)
            if (i > 0) weigh(said.substring(0, i - 1) + said[i] + said[i - 1] + tail, lowBefore, highBefore)
            if (low > high) break
            alike[said[i]]?.forEach { weigh(head + it + tail, low, high) }
            if (i + 1 < said.length && said.substring(i, i + 2) in twice) { weigh(head + tail, low, high); weigh(said.substring(0, i + 1) + said.substring(i + 2), low, high) }
            for ((two, one) in joined) {
                if (said.startsWith(two, i)) weigh(head + one + said.substring(i + 2), low, high)
                if (said[i] == one[0]) weigh(head + two + tail, low, high)
            }
            lowBefore = low
            highBefore = high
            low = bound(i, said[i], lowBefore, highBefore)
            high = bound(i, said[i] + 1, low, highBefore) - 1
            if (low <= high) for (letter in if (said.length < 5) "iltrfj" else "abcdefghijklmnopqrstuvwxyz") weigh(head + said[i] + letter + tail, low, high)
        }
        return best.takeIf { first > grade && (second == RARE || first - second >= CLEARLY) }
    }

    /** A letra [i] da palavra na linha, ou 0 se ela acaba antes. */
    private fun letter(line: Int, i: Int): Int {
        val at = lines[line] + i
        return if (at < lines[line + 1] - 1 && list[at] >= 'a'.code) list[at].toInt() else 0
    }

    /** A primeira linha, das que comecam igual ate a letra [i], em que ela e [from] ou vem depois. */
    private fun bound(i: Int, from: Char, first: Int, last: Int): Int {
        var low = first
        var high = last + 1
        while (low < high) { val middle = (low + high) ushr 1; if (letter(middle, i) < from.code) low = middle + 1 else high = middle }
        return low
    }

    /** O quanto [word] e comum (de 1 para cima), RARE se e uma das que ficam como estao, ou UNKNOWN. */
    private fun grade(word: String, first: Int, last: Int): Int {
        var low = first
        var high = last
        while (low <= high) {
            val middle = (low + high) ushr 1
            var i = 0
            while (i < word.length && letter(middle, i) == word[i].code) i++
            val left = letter(middle, i)
            if (i == word.length && left == 0) return if (lines[middle] + i < lines[middle + 1] - 1) list[lines[middle] + i] - 'A'.code + 1 else RARE
            if (i == word.length || left > word[i].code) high = middle - 1 else low = middle + 1
        }
        return UNKNOWN
    }
}
