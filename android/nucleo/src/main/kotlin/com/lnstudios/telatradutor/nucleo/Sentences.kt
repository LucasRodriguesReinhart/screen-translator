package com.lnstudios.telatradutor.nucleo

/** Uma frase e o que a separa da seguinte. */
data class Sentence(val text: String, val gap: String)

/** Parte um paragrafo em frases: os modelos aprenderam frase a frase, e cada uma pode ir para um nucleo do processador. */
object Sentences {
    private const val STOPS = ".!?…"
    private const val WIDE = "。！？"
    private const val CLOSING = "\"'”’»)]」』）】"

    /** Tamanho a partir do qual uma frase sem ponto e partida na virgula ou no espaco. */
    private const val LONGEST = 420
    private const val LONGEST_ASIAN = 160

    private val SHORT = ("mr mrs ms dr st sr jr prof capt gen lt col sgt rev hon vs eg ie approx inc ltd co corp " +
        "sra srta dra ud uds mme mlle mm bzw usw ca nr dott sig av").split(' ').toHashSet()

    /** So abreviam antes de um numero: "No. 5" e uma coisa, "No. You can't." e outra. */
    private val NUMBERED = "no nos vol fig ch pp".split(' ').toHashSet()

    fun split(text: String): List<Sentence> {
        val parts = ArrayList<Sentence>()
        var start = 0

        fun add(whole: String, gap: String) {
            var sentence = whole
            val limit = if (sentence.count { it >= '\u3041' } * 2 > sentence.length) LONGEST_ASIAN else LONGEST
            while (sentence.length > limit) {
                var cut = sentence.lastIndexOfAny(charArrayOf(',', ';', ':', '、', '，', '；'), limit) + 1
                if (cut < limit / 3) cut = sentence.lastIndexOf(' ', limit) + 1
                if (cut < limit / 3) cut = limit
                val head = sentence.substring(0, cut).trimEnd()
                parts += Sentence(head, sentence.substring(head.length, cut))
                sentence = sentence.substring(cut)
            }
            if (sentence.isNotEmpty() || gap.isNotEmpty()) parts += Sentence(sentence, gap)
        }

        fun cut(end: Int) {
            var next = end
            while (next < text.length && text[next].isWhitespace()) next++
            add(text.substring(start, end), text.substring(end, next))
            start = next
        }

        var i = 0
        while (i < text.length) {
            val c = text[i]
            val wide = c in WIDE
            if (c == '\n') {
                cut(i)
                i = maxOf(start, i + 1)
                continue
            }
            if (!wide && c !in STOPS) {
                i++
                continue
            }
            var end = i + 1
            while (end < text.length && (text[end] in STOPS || text[end] in WIDE || text[end] in CLOSING)) end++
            val goesOn = end >= text.length || !wide && (!text[end].isWhitespace() || !ends(text, start, i, end)) ||
                // Fala entre aspas que continua ("「はい。」と言った") e uma frase so.
                wide && end > i + 1 && text[end - 1] !in WIDE && !text[end].isWhitespace() && text[end] !in "「『（"
            if (goesOn) i = end
            else {
                cut(end)
                i = start
            }
        }
        if (start < text.length) add(text.substring(start), "")
        return parts
    }

    /** O ponto termina a frase? Nao em "Mr. Darcy", "J. K. Rowling" nem antes de letra minuscula. */
    private fun ends(text: String, start: Int, stop: Int, end: Int): Boolean {
        var next = end
        while (next < text.length && (text[next].isWhitespace() || text[next] in "\"'“‘«([¿¡-–—")) next++
        if (next >= text.length) return true
        if (text[next].isLowerCase()) return false
        if (text[stop] != '.') return true
        var word = stop
        while (word > start && text[word - 1].isLetter()) word--
        val initial = stop - word == 1 && text[word].isUpperCase() && text[word] != 'I'
        val last = text.substring(word, stop).lowercase()
        return !initial && last !in SHORT && !(last in NUMBERED && text[next].isDigit())
    }
}
