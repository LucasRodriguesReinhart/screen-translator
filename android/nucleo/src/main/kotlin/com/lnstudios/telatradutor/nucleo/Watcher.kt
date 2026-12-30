package com.lnstudios.telatradutor.nucleo

import kotlin.math.abs
import kotlin.math.max

/**
 * Decide, pelos resumos da tela (ver [Eye.sign]), quando ler, quando guardar as legendas e quando so conferir o que apareceu em volta.
 * As legendas aparecem na propria captura: por isso, embaixo delas, o que vale e a comparacao com a tela ja com as legendas.
 * Os tempos sao em milissegundos de um relogio que so anda para a frente. Uma thread so.
 */
class Watcher(width: Int, height: Int, private val cell: Int = CELL) {
    enum class Order {
        Nothing,
        /** A tela mudou: tirar as legendas ja e largar o que estiver sendo lido. */
        Hide,
        /** Ler a tela inteira no proximo quadro sem legendas. */
        Read,
        /** Ler de novo sem tirar as legendas: algo mudou longe delas. */
        Around,
    }

    private enum class State { Moving, Reading, Showing }

    private val columns = (width + cell - 1) / cell
    private val rows = (height + cell - 1) / cell
    private val total = columns * rows
    private var state = State.Moving
    private var movedAt = Long.MIN_VALUE
    private var began = 0L
    private var wholeAt = Long.MIN_VALUE

    /** Lida sem ter parado. */
    private var restless = false
    private var last: ByteArray? = null

    /** A tela como foi lida e, embaixo das legendas, como ficou com elas. */
    private var reference: ByteArray? = null
    private val covered = BooleanArray(total)
    private val ignored = BooleanArray(total)
    private var coveredCount = 0
    private var coversSettled = false
    private var shift: Shift? = null
    private var shownAt = 0L
    private var readAt = 0L
    private var around = false
    private var pause = AROUND

    /** Quando chamar [tick], se nenhum quadro chegar antes. */
    var wakeAt = Long.MAX_VALUE
        private set

    /** Partes da tela que nao contam: as barras do sistema, o botao do aplicativo. */
    fun ignore(boxes: List<Box>) {
        ignored.fill(false)
        boxes.forEach { mark(it, ignored) }
    }

    private fun mark(box: Box, into: BooleanArray) {
        if (box.isEmpty) return
        for (r in max(0, box.y / cell)..minOf(rows - 1, (box.bottom - 1) / cell))
            for (c in max(0, box.x / cell)..minOf(columns - 1, (box.right - 1) / cell)) into[r * columns + c] = true
    }

    /** Comeca de novo: nada na tela, nada lido. */
    fun reset(now: Long) {
        state = State.Moving
        movedAt = now
        began = now
        wholeAt = Long.MIN_VALUE
        last = null
        reference = null
        pause = AROUND
        wakeAt = now + SETTLE
    }

    /** Chegou um quadro. O resumo passa a ser do Watcher. */
    fun frame(signature: ByteArray, now: Long): Order {
        val before = last
        last = signature
        when (state) {
            State.Moving -> {
                val moved = if (before == null) total else changed(before, signature)
                if (moved > QUIET) movedAt = now
                if (moved > total * MOST) wholeAt = now
                return tick(now)
            }
            State.Reading -> return if (changed(reference!!, signature) > most) hide(now) else Order.Nothing
            State.Showing -> {
                if (!coversSettled) {
                    if (now < shownAt + FADE) return if (shift == null && changed(reference!!, signature) > most) hide(now) else Order.Nothing
                    if (!settle(signature)) return hide(now)
                }
                var under = 0
                var apart = 0
                val old = reference!!
                for (i in 0 until total) {
                    if (ignored[i] || !differs(old, signature, i, covered[i])) continue
                    if (covered[i]) under++ else apart++
                }
                if (under > max(2, coveredCount / 12) || apart > most) return hide(now)
                if (apart > QUIET) {
                    around = true
                    if (before == null || changed(before, signature) > QUIET) movedAt = now
                } else around = false
                return tick(now)
            }
        }
    }

    /** O tempo passou sem quadro novo: a tela parou. */
    fun tick(now: Long): Order {
        wakeAt = Long.MAX_VALUE
        when (state) {
            State.Moving -> {
                if (last == null) return Order.Nothing
                // Rolando, a tela inteira muda: espera mais do que por um desenho que se mexe num canto.
                val at = minOf(movedAt + SETTLE, began + if (wholeAt >= began && now - wholeAt < SETTLE) PATIENCE_WHOLE else PATIENCE)
                if (now < at) { wakeAt = at; return Order.Nothing }
                restless = now < movedAt + SETTLE
                begin(now, State.Reading)
                return Order.Read
            }
            State.Reading -> return Order.Nothing
            State.Showing -> {
                if (!coversSettled) {
                    if (now < shownAt + FADE) { wakeAt = shownAt + FADE; return Order.Nothing }
                    if (last?.let(::settle) == false) return hide(now)
                }
                if (!around) return Order.Nothing
                val at = max(readAt + pause, minOf(movedAt + SETTLE, readAt + pause + PATIENCE))
                if (now < at) { wakeAt = at; return Order.Nothing }
                around = false
                readAt = now
                pause = minOf(pause * 2, AROUND_MOST)
                val seen = last!!
                val old = reference!!
                for (i in 0 until total) if (!covered[i]) copy(seen, old, i)
                return Order.Around
            }
        }
    }

    /** Alguem de fora viu a tela se mexer. Logo depois de as legendas aparecerem, pode ser um resto do movimento que as trouxe. */
    fun moved(now: Long): Order {
        if (state == State.Moving) { movedAt = now; wakeAt = minOf(now + SETTLE, began + PATIENCE_WHOLE); return Order.Nothing }
        return if (now - readAt < SETTLE) Order.Nothing else hide(now)
    }

    private fun begin(now: Long, next: State) {
        state = next
        readAt = now
        reference = last!!.copyOf()
    }

    private fun hide(now: Long): Order {
        state = State.Moving
        movedAt = now
        began = now
        pause = AROUND
        around = false
        wakeAt = now + SETTLE
        return Order.Hide
    }

    /** As legendas desta leitura foram para a tela, cobrindo [boxes]. [news]: ha alguma que nao estava antes. [shift]: com elas o tom da tela mudou. */
    fun shown(boxes: List<Box>, news: Boolean, now: Long, shift: Shift? = null) {
        if (state == State.Moving) return
        this.shift = shift
        state = State.Showing
        covered.fill(false)
        boxes.forEach { mark(it, covered) }
        coveredCount = covered.count { it }
        coversSettled = coveredCount == 0 && shift == null
        shownAt = now
        // Um pedaco da tela que se mexe sem trazer texto (um video, um anuncio) e conferido cada vez mais de longe em longe.
        if (news) pause = AROUND
        wakeAt = if (coversSettled) Long.MAX_VALUE else now + FADE
    }

    /** Falso: enquanto o tom mudava, a tela tambem mudou. */
    private fun settle(signature: ByteArray): Boolean {
        coversSettled = true
        val old = reference!!
        val moved = shift?.let { shift -> (0 until total).count { !ignored[it] && !covered[it] && (shift.far(old[it * 2].toInt() and 255, signature[it * 2].toInt() and 255, false) > 7 || shift.far(old[it * 2 + 1].toInt() and 255, signature[it * 2 + 1].toInt() and 255, true) > 9) } } ?: 0
        for (i in 0 until total) if (covered[i] || shift != null) copy(signature, old, i)
        shift = null
        return moved <= most
    }

    private fun copy(from: ByteArray, to: ByteArray, i: Int) {
        to[i * 2] = from[i * 2]
        to[i * 2 + 1] = from[i * 2 + 1]
    }

    /** Numa tela que nunca para, so o que ha embaixo das legendas diz que o texto e outro. */
    private val most get() = if (restless) total.toDouble() else total * MOST

    private fun changed(a: ByteArray, b: ByteArray): Int {
        var n = 0
        for (i in 0 until total) if (!ignored[i] && !(state == State.Showing && covered[i]) && differs(a, b, i, false)) n++
        return n
    }

    private fun differs(a: ByteArray, b: ByteArray, i: Int, faint: Boolean): Boolean {
        val light = abs((a[i * 2].toInt() and 255) - (b[i * 2].toInt() and 255))
        val rough = abs((a[i * 2 + 1].toInt() and 255) - (b[i * 2 + 1].toInt() and 255))
        // Pela legenda passa so um quinto do que ha embaixo.
        return if (faint) light > 1 || rough > 1 else light > 5 || rough > 6
    }

    companion object {
        const val CELL = 24

        /** A tela esta parada quando nada muda por este tempo. */
        const val SETTLE = 90L

        /** Numa tela que nunca para (um jogo, um video), le assim mesmo depois disto. */
        const val PATIENCE = 700L
        const val PATIENCE_WHOLE = 1500L

        /** Quanto as legendas levam para aparecer inteiras, mais um quadro da captura. */
        const val FADE = 260L

        /** O descanso entre duas leituras em volta das legendas. */
        const val AROUND = 700L
        const val AROUND_MOST = 6000L

        /** Ate quantos quadradinhos mudam por um cursor piscando, um relogio. */
        const val QUIET = 2

        /** Parte da tela que muda quando ela e outra, ou rolou. */
        const val MOST = .12
    }
}
