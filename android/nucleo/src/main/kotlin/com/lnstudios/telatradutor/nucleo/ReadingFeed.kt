package com.lnstudios.telatradutor.nucleo

import java.util.concurrent.Executor

/**
 * Traduz um livro na ordem em que ele e lido: primeiro o que esta na tela, depois um trecho a frente, para a rolagem e a voz nunca
 * esperarem. O livro inteiro nao: seriam minutos de processador e bateria para paginas que talvez ninguem abra.
 * As chamadas e os avisos acontecem na thread de [main]; o trabalho, na de [background].
 */
class ReadingFeed(
    private val pieces: List<Piece>,
    private val background: Executor,
    private val main: Executor,
    /** null no lugar de uma traducao: a lingua desse trecho ainda nao esta no aparelho, e ele fica no original ate [again]. */
    private val translate: (List<String>, Stop) -> List<String?>,
) {
    private val done = arrayOfNulls<String>(pieces.size)
    private val stop = Stop()
    private val asked = ArrayDeque<Int>()
    private val later = HashSet<Int>()
    private var first = 0
    private var last = -1

    var working = false
        private set

    /** Chegaram as traducoes destes trechos. */
    var arrived: ((List<Int>) -> Unit)? = null

    /** O tradutor falhou. Ele tenta de novo no proximo [look]. */
    var failed: ((Exception) -> Unit)? = null

    /** A traducao de um trecho, ou null se ainda nao chegou. */
    operator fun get(index: Int) = done[index]

    /** O trecho esta no original so ate a lingua dele chegar. */
    fun isLater(index: Int) = index in later

    /** Chegou um idioma: o que esperava por ele volta para a fila. */
    fun again() {
        for (i in later) done[i] = null
        later.clear()
        if (!working) next()
    }

    /** Traducoes guardadas da leitura anterior. */
    fun restore(index: Int, text: String) { if (index in done.indices) done[index] = text }

    /** O que esta a vista agora. */
    fun look(first: Int, last: Int) {
        this.first = first.coerceIn(0, maxOf(0, pieces.lastIndex))
        this.last = last.coerceIn(-1, pieces.lastIndex)
        if (!working) next()
    }

    /** Trechos fora da tela que a pessoa vai ver em outra parte (a lista de capitulos). */
    fun ask(indexes: Iterable<Int>) {
        asked += indexes
        if (!working) next()
    }

    private fun next() {
        if (stop.stopped) return
        val batch = batch()
        working = batch.isNotEmpty()
        if (!working) return
        background.execute {
            var texts: List<String?>? = null
            var failure: Exception? = null
            try { texts = translate(batch.map { pieces[it].text }, stop) } catch (_: Stopped) { return@execute } catch (e: Exception) { failure = e }
            main.execute {
                if (stop.stopped) return@execute
                if (texts != null) {
                    for ((k, i) in batch.withIndex()) {
                        if (texts[k] == null) later += i
                        done[i] = texts[k]?.trim().orEmpty().ifEmpty { pieces[i].text }
                    }
                    arrived?.invoke(batch)
                    next()
                } else {
                    working = false
                    failed?.invoke(failure!!)
                }
            }
        }
    }

    /** Os proximos trechos: os da tela, os pedidos, os da frente e por fim os de tras. */
    internal fun batch(): List<Int> {
        val batch = ArrayList<Int>()
        fun ready(i: Int) = done[i] != null || pieces[i].kind == PieceKind.Break
        if ((first..last).all(::ready)) {
            while (batch.size < BATCH && asked.isNotEmpty()) asked.removeFirst().let { if (it in done.indices && !ready(it) && it !in batch) batch += it }
            if (batch.isNotEmpty()) return batch
        }
        var chars = 0
        // Anda enquanto cabe na ida e ate "far" letras depois do que esta a vista. Falso = a ida encheu.
        fun walk(from: Int, step: Int, seen: Int, far: Int): Boolean {
            var left = far
            var i = from
            while (i in pieces.indices && left > 0) {
                if ((i - seen) * step > 0) left -= pieces[i].text.length + 40
                if (!ready(i)) {
                    if (batch.isNotEmpty() && chars + pieces[i].text.length > BATCH_CHARS) return false
                    batch += i
                    chars += pieces[i].text.length
                    if (batch.size == BATCH) return false
                }
                i += step
            }
            return true
        }
        if (walk(first, 1, last, AHEAD)) walk(first - 1, -1, first, BEHIND)
        return batch
    }

    fun close() {
        stop.stop()
        arrived = null
        failed = null
    }

    private companion object {
        /** Uma ida ao tradutor: pequena, para o que acabou de aparecer nao esperar o que esta longe. */
        const val BATCH = 6
        const val BATCH_CHARS = 1600

        /** Quanto fica pronto depois da ultima linha a vista (umas seis telas de celular) e antes da primeira. */
        const val AHEAD = 5000
        const val BEHIND = 1200
    }
}
