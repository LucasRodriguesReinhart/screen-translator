package com.lnstudios.telatradutor.nucleo

import java.io.Closeable
import java.io.File
import java.text.Normalizer

/** O motor em C++ (pasta motor). Os textos vao em UTF-8; erro chega como IOException. */
internal object Marian {
    init { System.loadLibrary("motor") }

    @JvmStatic external fun open(model: ByteArray, from: ByteArray, to: ByteArray?, shortlist: ByteArray): Long
    @JvmStatic external fun close(handle: Long)
    @JvmStatic external fun encode(handle: Long, clean: ByteArray): IntArray

    /** [corrections]: grupos de tres numeros (passo, pedaco, 1 = usar este / 0 = qualquer um menos este). */
    @JvmStatic external fun run(handle: Long, ids: IntArray, corrections: IntArray): IntArray

    /** Os pedacos em UTF-8, com 1 antes de cada um e mais um 0 antes dos que comecam palavra. */
    @JvmStatic external fun words(handle: Long, ids: IntArray): ByteArray
    @JvmStatic external fun find(handle: Long, piece: ByteArray): Int
    @JvmStatic external fun punish(handle: Long, id: Int, points: Float)
}

/** Um par de linguas aberto. Pode traduzir em varias threads ao mesmo tempo; so fecha depois que todas acabarem. */
internal class PairTranslator(folder: File, pack: LanguagePack) : Closeable {
    private var handle: Long
    private val brazilian = Brazilian.appliesTo(pack.target)
    private val english = pack.source == "en"
    private var subject = UNKNOWN
    private var subjectFirst = UNKNOWN

    init {
        fun path(role: PackRole) = pack.files.firstOrNull { it.role == role }?.let { File(folder, it.fileName).path.toByteArray() }
        handle = Marian.open(path(PackRole.Model)!!, path(PackRole.Vocabulary)!!, path(PackRole.TargetVocabulary), path(PackRole.Shortlist)!!)
        if (brazilian) {
            for ((word, points) in Brazilian.costs)
                for (form in setOf(word, word.replaceFirstChar(Char::uppercaseChar), word.uppercase())) {
                    val id = find(form)
                    if (id != UNKNOWN) Marian.punish(handle, id, points)
                }
            subject = find(Brazilian.SUBJECT)
            subjectFirst = find(Brazilian.SUBJECT.replaceFirstChar(Char::uppercaseChar))
        }
    }

    private fun find(word: String) = Marian.find(handle, (SPACE + word).toByteArray())

    /** Traduz uma frase. */
    fun translate(original: String): String {
        if (!english) return answer(original)
        val (sentence, shaken) = English.steady(English.mend(original))
        return answer(sentence).let { if (shaken) English.shake(it) else it }
    }

    private fun answer(said: String): String {
        if (brazilian) Brazilian.phrase(said)?.let { return it }
        val sentence = if (english && brazilian) Idioms.plain(said) else said
        val ids = Marian.encode(handle, clean(sentence).toByteArray())
        if (ids.size <= 1) return ""
        if (!brazilian) return text(words(Marian.run(handle, ids, NOTHING)))
        val order = english && Brazilian.forbids(sentence)
        var corrections = NOTHING
        repeat(ROUNDS) {
            val output = Marian.run(handle, ids, corrections)
            val words = words(output)
            corrections += correct(output, words, order) ?: return Brazilian.fix(text(words), sentence)
        }
        return Brazilian.fix(text(words(Marian.run(handle, ids, corrections))), sentence)
    }

    private class Word(val start: Int, val text: String)

    private fun words(output: IntArray): List<Word> {
        val raw = Marian.words(handle, output)
        val words = ArrayList<Word>()
        val current = java.io.ByteArrayOutputStream()
        var start = 0
        var piece = -1
        fun close() {
            if (piece >= start) words += Word(start, current.toString("UTF-8").replace(SPACE, " "))
            current.reset()
        }
        for (b in raw) when (b.toInt()) {
            0 -> if (piece >= 0) { close(); start = piece + 1 }
            1 -> piece++
            else -> current.write(b.toInt())
        }
        close()
        return words
    }

    private fun text(words: List<Word>) = words.joinToString("") { it.text }.trim()

    /** Procura a primeira palavra errada da resposta e diz como refaze-la. */
    private fun correct(output: IntArray, words: List<Word>, order: Boolean): IntArray? {
        for (i in words.indices) {
            if (Brazilian.judge(words[i].text, if (i > 0) words[i - 1].text else "") == Fault.None) continue
            // "Nao me deixes!": numa ordem nao ha sujeito a por, e a palavra se acerta depois.
            if (order && Brazilian.isForbidding(words.subList(maxOf(0, i - 2), i + 1).joinToString("") { it.text })) continue
            var first = i
            while (first > 0 && Brazilian.comesAfterSubject(words[first - 1].text)) first--
            // Ja dito ha pouco ("voce deveria ter me contado"): repetir o sujeito no meio da locucao nao conserta.
            val said = words.subList(maxOf(0, first - 4), first).any { it.text.trim().equals(Brazilian.SUBJECT, ignoreCase = true) }
            val opens = first == 0 || words[first - 1].text.trimEnd().lastOrNull().let { it != null && it in ".!?…:\"“" }
            val id = if (opens) subjectFirst else subject
            return if (!said && id != UNKNOWN) intArrayOf(words[first].start, id, 1) else intArrayOf(words[i].start, output[words[i].start], 0)
        }
        return null
    }

    override fun close() {
        if (handle != 0L) Marian.close(handle)
        handle = 0
    }

    companion object {
        private const val UNKNOWN = 1
        private const val SPACE = "\u2581"

        /** Quantas vezes uma frase e refeita por causa de uma palavra que nao serve. */
        private const val ROUNDS = 3
        private val NOTHING = IntArray(0)

        /** Mesma limpeza do treino (NFKC, sem caracteres de controle, um espaco so entre palavras, marcado no comeco de cada uma). */
        fun clean(text: String): String {
            // O treino deixou o "～" do japones como esta.
            val normal = if ('～' in text) text.split('～').joinToString("～") { Normalizer.normalize(it, Normalizer.Form.NFKC) } else Normalizer.normalize(text, Normalizer.Form.NFKC)
            val clean = StringBuilder(normal.length + 8)
            var pending = true
            var i = 0
            while (i < normal.length) {
                val code = normal.codePointAt(i)
                i += Character.charCount(code)
                if (Character.isWhitespace(code) || Character.isSpaceChar(code) || code == 0x2581 || code == 0x200B) {
                    pending = true
                    continue
                }
                when (Character.getType(code).toByte()) { Character.CONTROL, Character.FORMAT, Character.SURROGATE -> continue }
                if (pending) clean.append(SPACE)
                pending = false
                clean.appendCodePoint(code)
            }
            return clean.toString()
        }
    }
}

/** Avisa quem esta trabalhando que o resultado nao serve mais: a pagina virou, o livro fechou. */
class Stop {
    @Volatile var stopped = false
        private set

    fun stop() { stopped = true }

    fun check() { if (stopped) throw Stopped() }
}

class Stopped : RuntimeException() {
    // Nao e um erro: sem o custo de montar a pilha.
    override fun fillInStackTrace(): Throwable = this
}

/** Leva um texto inteiro por um ou dois modelos: parte em frases, traduz cada uma e junta como estava. */
internal object LocalText {
    /** Uma frase de um texto, pronta para ir a qualquer thread. */
    class Work(private val route: List<PairTranslator>, val sentence: String) {
        @Volatile var answer = sentence
        fun run() {
            var text = sentence
            for (model in route) {
                if (text.isEmpty()) break
                text = begin(model.translate(text), text)
            }
            answer = text
        }
    }

    /** As frases por traduzir e como junta-las depois. */
    class Plan(val works: List<Work>, private val finish: () -> String) { fun result() = finish() }

    fun plan(text: String, route: List<PairTranslator>, target: String): Plan {
        if (route.isEmpty()) return Plan(emptyList()) { text }
        // Quadrinhos vem todos em maiusculas, e os modelos aprenderam com texto comum: "THE KING IS DEAD" saia errado.
        val capitals = capitals(text)
        val parts = Sentences.split(English.whole(if (capitals >= 4) calm(text) else text))
        val works = parts.map { Work(route, it.text) }
        val spaced = LanguagePack.code(target).substringBefore('-') !in setOf("ja", "zh")
        return Plan(works) {
            val answer = StringBuilder(text.length * 2)
            for (i in parts.indices) {
                answer.append(works[i].answer)
                if (i == parts.lastIndex) break
                val gap = parts[i].gap
                answer.append(if ('\n' in gap) gap else if (!spaced) "" else gap.ifEmpty { " " })
            }
            answer.toString().trim().let { if (spaced) quotes(it, text) else it }.let { if (capitals >= 2) it.uppercase() else it }
        }
    }

    /**
     * Quantas letras maiusculas tem um texto escrito todo nelas; 0 se ele nao e assim. Uma ou outra minuscula e engano do leitor de
     * texto: "THE KlNG IS DEAD".
     */
    fun capitals(text: String): Int {
        var upper = 0
        var lower = 0
        for (c in text) if (c.isUpperCase()) upper++ else if (c.isLetter()) lower++
        return if (lower * 6 <= upper) upper else 0
    }

    /** Minusculas, com maiuscula no comeco das frases e no "I" do ingles. */
    fun calm(text: String): String {
        val letters = text.lowercase().toCharArray()
        var start = true
        for (i in letters.indices) {
            val c = letters[i]
            if (c.isLetter()) {
                val alone = c == 'i' && (i == 0 || !letters[i - 1].isLetter() && letters[i - 1] != '\'' && letters[i - 1] != '’') && (i + 1 == letters.size || !letters[i + 1].isLetter())
                if (start || alone) letters[i] = c.uppercaseChar()
                start = false
            } else if (c in ".!?…\n") start = true
        }
        return String(letters)
    }

    /** As aspas do livro continuam curvas: os modelos as vezes devolvem retas. */
    fun quotes(answer: String, original: String): String {
        if ('"' !in answer || original.none { it in "“”‘" } && answer.none { it in "“”" }) return answer
        val letters = answer.toCharArray()
        var inner = false
        for (i in letters.indices) {
            val last = i == letters.lastIndex
            if (letters[i] == '"') letters[i] = if (i == 0 || letters[i - 1].isWhitespace() || letters[i - 1] in "([‘" || letters[i - 1] in "—–" && !last && letters[i + 1].isLetterOrDigit()) '“' else '”'
            // A fala dentro da fala: “Ele disse ‘corra' e sumiu.”
            else if (letters[i] == '‘') inner = true
            else if (letters[i] == '\'' && inner && (last || !letters[i + 1].isLetter())) { letters[i] = '’'; inner = false }
        }
        return String(letters)
    }

    /** A resposta comeca com maiuscula se o original comecava, ou se ele e de uma escrita que nao tem maiusculas. */
    fun begin(answer: String, original: String): String {
        val first = answer.indexOfFirst { it.isLetter() }
        if (first < 0 || !answer[first].isLowerCase()) return answer
        val letter = original.firstOrNull { it.isLetter() } ?: return answer
        return if (letter.isLowerCase()) answer else answer.substring(0, first) + answer[first].uppercaseChar() + answer.substring(first + 1)
    }
}
