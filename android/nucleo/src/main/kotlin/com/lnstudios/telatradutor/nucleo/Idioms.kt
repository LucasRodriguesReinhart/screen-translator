package com.lnstudios.telatradutor.nucleo

/**
 * Expressoes que, traduzidas palavra por palavra, nao fazem sentido ("out of your league", "hit the sack", "idk"), trocadas pelo mesmo em
 * ingles simples antes de traduzir. A lista fica em dados/expressoes.txt, a mesma do programa de PC, onde o jeito de escrever esta explicado.
 */
internal object Idioms {
    private class Idiom(val said: String, val meant: String, val first: Boolean, val last: Boolean)

    private val people = "me|you|him|her|us|them|everyone|everybody|anyone|anybody|someone|somebody|people|myself|yourself".split('|').toHashSet()
    private val owners = mapOf("my" to "me", "your" to "you", "his" to "him", "her" to "her", "our" to "us", "their" to "them")

    /** Pela primeira palavra; das mais compridas para as mais curtas. */
    private val known: Map<String, List<Idiom>> by lazy {
        val lines = Idioms::class.java.getResourceAsStream("/expressoes.txt")!!.bufferedReader().readLines()
        lines.filter { '=' in it && !it.startsWith("#") }.map {
            val said = it.substringBefore('=')
            Idiom(said.removePrefix("^").removeSuffix("$"), it.substringAfter('='), said.startsWith("^"), said.endsWith("$"))
        }.sortedWith(compareByDescending<Idiom> { it.said.length }.thenByDescending { it.first }.thenByDescending { it.last }).groupBy { idiom -> idiom.said.takeWhile { inWord(it) } }
    }

    fun plain(text: String): String {
        var out: StringBuilder? = null
        var copied = 0
        var first = true
        var i = 0
        while (i < text.length) {
            if (!inWord(text[i])) { i++; continue }
            var end = i
            while (end < text.length && inWord(text[end])) end++
            val found = known[low(text, i, end)]?.firstNotNullOfOrNull { idiom -> if (idiom.first && !first) null else match(text, i, idiom) }
            if (found != null) {
                val to = out ?: StringBuilder(text.length + 32).also { out = it }
                to.append(text, copied, i)
                if (found.meant[0] == ',') while (to.isNotEmpty() && to.last() == ' ') to.setLength(to.length - 1)
                to.append(if (first && text[i].isUpperCase()) found.meant.replaceFirstChar(Char::uppercaseChar) else found.meant)
                copied = found.end
                end = found.end
            }
            first = false
            i = end
        }
        return out?.append(text, copied, text.length)?.toString() ?: text
    }

    private class Found(val end: Int, val meant: String)

    private fun match(text: String, from: Int, idiom: Idiom): Found? {
        val said = idiom.said
        var i = from
        var j = 0
        var who = ""
        var whose = ""
        while (j < said.length) {
            if (said[j] == '{') {
                var end = i
                while (end < text.length && text[end].isLetter()) end++
                val word = low(text, i, end)
                if (said[j + 2] == 'y') { who = owners[word] ?: return null; whose = word } else { if (word !in people) return null; who = word }
                i = end
                j += 4
                continue
            }
            if (i >= text.length) return null
            if (said[j] == ' ') {
                if (!text[i].isWhitespace()) return null
                while (i < text.length && text[i].isWhitespace()) i++
            } else if (low(text[i]) != said[j]) return null else i++
            j++
        }
        val close = said.last()
        if ((inWord(close) || close == '}') && i < text.length && (text[i].isLetterOrDigit() || inWord(text[i]) && i + 1 < text.length && text[i + 1].isLetter())) return null
        if (idiom.last && (i until text.length).any { text[it].isLetterOrDigit() }) return null
        return Found(i, if ('{' in idiom.meant) idiom.meant.replace("{me}", who).replace("{my}", whose) else idiom.meant)
    }

    private fun inWord(c: Char) = c.isLetterOrDigit() || c == '\'' || c == '’'
    private fun low(c: Char) = if (c == '’') '\'' else c.lowercaseChar()
    private fun low(text: String, from: Int, to: Int) = String(CharArray(to - from) { low(text[from + it]) })
}
