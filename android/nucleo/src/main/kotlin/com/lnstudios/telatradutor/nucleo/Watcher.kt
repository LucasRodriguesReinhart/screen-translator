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

    /** A parte coberta que antes nao estava. */
    private val fresh = BooleanArray(total)
    private val ignored = BooleanArray(total)
    private var coveredCount = 0
    private var coversSettled = false
    private var shift: Shift? = null

    /** As legendas foram mandadas para a tela; e quando a janela delas acabou de aparecer, se ja se sabe. */
    private var shownAt = 0L
    private var drawnAt = Long.MAX_VALUE

    /** O ultimo quadro em que a parte coberta ainda mudava: a captura chega um pouco depois da janela. */
    private var fadedAt = 0L

    /** O maior intervalo entre dois quadros em que ela mudava; e quando, pela primeira vez, as legendas pareceram inteiras. */
    private var lull = 0L
    private var wholeSince = Long.MAX_VALUE

    /** Como a tela devia ficar com as legendas novas, se embaixo delas nada mudou. [promised]: alguem ainda esta fazendo a conta. */
    private var expected: ByteArray? = null
    private var promised = false

    /** A tela como foi lida, sem as legendas novas; e como estava quando a conta nao fechou. */
    private var clean: ByteArray? = null
    private var doubted: ByteArray? = null
    private var mistakes = 0
    private var readAt = 0L

    /** Mudou alguma coisa longe das legendas, e desde quando. */
    private var around = false
    private var aroundAt = 0L
    private var pause = AROUND

    /** O maior intervalo que se viu entre dois quadros de um mesmo movimento, esquecido aos poucos; e quanto durou a ultima leitura. */
    private var rhythm = 0L
    private var took = 0L

    /**
     * Parada por este tempo, a tela esta parada. Num aparelho lento os quadros de uma passagem de pagina chegam tao separados que ela
     * parece ter acabado: a leitura comecaria no meio, seria largada, e a certa esperaria por ela, porque uma leitura nao se interrompe.
     * Onde ler e rapido, o engano custa menos do que a espera.
     */
    private val still get() = (rhythm * 3 / 2).coerceIn(SETTLE, (took / 2).coerceIn(SETTLE, STEADY))

    /** O que levou a ultima ordem, para as provas. */
    var why = ""
        private set

    /** Para as provas: quanto a tela ficou longe do esperado cada vez que as legendas acabaram de aparecer. */
    var measured: ((String) -> Unit)? = null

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
        wakeAt = now + still
    }

    /** Mais um quadro do mesmo movimento. */
    private fun step(now: Long) { if (now - movedAt in rhythm + 1..HASTE) rhythm = now - movedAt }

    /** Chegou um quadro. O resumo passa a ser do Watcher. */
    fun frame(signature: ByteArray, now: Long): Order {
        val before = last
        last = signature
        when (state) {
            State.Moving -> {
                val moved = if (before == null) total else changed(before, signature)
                if (moved > QUIET) {
                    if (before != null) step(now)
                    movedAt = now
                }
                if (moved > total * MOST) wholeAt = now
                return tick(now)
            }
            State.Reading -> {
                if (changed(reference!!, signature) <= most) return Order.Nothing
                step(now)
                return hide(now, "mudou durante a leitura")
            }
            State.Showing -> {
                if (!coversSettled) {
                    if (before != null && fading(before, signature)) {
                        if (fadedAt > shownAt) lull = max(lull, now - fadedAt)
                        fadedAt = now
                    }
                    if (shift == null && (changed(reference!!, signature) > most || kept(signature))) return hide(now, "mudou enquanto as legendas apareciam")
                    if (now < settledAt(signature, now)) return tick(now)
                    settle(signature)?.let { return hide(now, it) }
                }
                var under = 0
                var apart = 0
                val old = reference!!
                for (i in 0 until total) {
                    if (ignored[i] || !differs(old, signature, i, covered[i])) continue
                    if (covered[i]) under++ else apart++
                }
                val beneath = under > max(2, coveredCount / 12)
                if (apart > most || beneath && !finishing(signature)) return hide(now, "$under de $coveredCount embaixo das legendas, $apart fora")
                if (beneath) for (i in 0 until total) if (covered[i]) copy(signature, old, i)
                if (apart > QUIET) {
                    if (!around) aroundAt = now
                    if (!around || before == null || changed(before, signature) > QUIET) movedAt = now
                    around = true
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
                val at = minOf(movedAt + still, began + if (wholeAt >= began && now - wholeAt < still) PATIENCE_WHOLE else PATIENCE)
                if (now < at) { wakeAt = at; return Order.Nothing }
                restless = now < movedAt + still
                begin(now, State.Reading)
                return Order.Read
            }
            State.Reading -> return Order.Nothing
            State.Showing -> {
                if (!coversSettled) {
                    val at = settledAt(last!!, now)
                    if (now < at) { wakeAt = at; return Order.Nothing }
                    settle(last!!)?.let { return hide(now, it) }
                }
                if (!around) return Order.Nothing
                val at = max(readAt + pause, minOf(movedAt + still, max(readAt + pause, aroundAt) + PATIENCE))
                if (now < at) { wakeAt = at; return Order.Nothing }
                around = false
                readAt = now
                pause = minOf(pause * 2, AROUND_MOST)
                val seen = last!!
                val old = reference!!
                for (i in 0 until total) if (!covered[i]) copy(seen, old, i)
                clean = old.copyOf()
                return Order.Around
            }
        }
    }

    /** Alguem de fora viu a tela se mexer. Logo depois de as legendas aparecerem, pode ser um resto do movimento que as trouxe. */
    fun moved(now: Long): Order {
        if (state == State.Moving) { movedAt = now; wakeAt = minOf(now + still, began + PATIENCE_WHOLE); return Order.Nothing }
        return if (now - readAt < SETTLE) Order.Nothing else hide(now, "aviso de que rolou")
    }

    private fun begin(now: Long, next: State) {
        why = "a tela parou"
        state = next
        readAt = now
        reference = last!!.copyOf()
        clean = last
    }

    private fun hide(now: Long, reason: String): Order {
        why = "$reason, ${now - shownAt} ms depois de mostrar"
        state = State.Moving
        movedAt = now
        began = now
        pause = AROUND
        around = false
        wakeAt = now + still
        return Order.Hide
    }

    /**
     * As legendas desta leitura foram para a tela, cobrindo [boxes]. [news]: ha alguma que nao estava antes. [shift]: com elas o tom da
     * tela mudou. [promised]: [expect] vem logo.
     */
    fun shown(boxes: List<Box>, news: Boolean, now: Long, shift: Shift? = null, promised: Boolean = false) {
        if (state == State.Moving) return
        if (state == State.Reading) { took = now - readAt; rhythm -= rhythm / 4 }
        expected = null
        this.promised = promised
        this.shift = shift
        val before = if (state == State.Showing) covered.copyOf() else null
        state = State.Showing
        covered.fill(false)
        boxes.forEach { mark(it, covered) }
        for (i in 0 until total) fresh[i] = news && covered[i] && before?.get(i) != true
        coveredCount = covered.count { it }
        coversSettled = coveredCount == 0 && shift == null
        shownAt = now
        drawnAt = Long.MAX_VALUE
        fadedAt = now
        lull = 0
        wholeSince = Long.MAX_VALUE
        // Um pedaco da tela que se mexe sem trazer texto (um video, um anuncio) e conferido cada vez mais de longe em longe.
        if (news) pause = AROUND
        wakeAt = if (coversSettled) Long.MAX_VALUE else now + LATE
    }

    /** A janela das legendas acabou de aparecer: daqui a pouco a captura ja a mostra inteira. */
    fun drawn(now: Long) {
        if (state != State.Showing || coversSettled) return
        drawnAt = now
        wakeAt = now + CATCH
    }

    /**
     * Como a tela deve ficar com as legendas novas. Elas levam um tempo para aparecer, e so depois da para guardar o que se ve embaixo
     * delas: quem vira a pagina nesse meio tempo deixaria a traducao da outra em cima da nova.
     */
    fun expect(signature: ByteArray, now: Long) {
        if (state != State.Showing || coversSettled) return
        expected = signature
        promised = false
        if (drawnAt != Long.MAX_VALUE) wakeAt = max(now, drawnAt + CATCH)
    }

    /** Embaixo das novas a tela nao e a que foi lida. */
    private fun strange(signature: ByteArray): Boolean {
        val wanted = expected ?: return false
        var due = 0
        var far = 0
        val gaps = IntArray(2 * GAPS)
        for (i in 0 until total) {
            if (!fresh[i] || ignored[i]) continue
            due++
            val light = abs((wanted[i * 2].toInt() and 255) - (signature[i * 2].toInt() and 255))
            val rough = abs((wanted[i * 2 + 1].toInt() and 255) - (signature[i * 2 + 1].toInt() and 255))
            gaps[minOf(light, GAPS - 1)]++
            gaps[GAPS + minOf(rough, GAPS - 1)]++
            if (light > LIGHT || rough > ROUGH) far++
        }
        measured?.invoke("$far de $due longe do esperado; brilho ${gaps.take(GAPS)}, textura ${gaps.drop(GAPS)}")
        if (far <= max(2, due / 12) || waiting(signature) || arriving(signature)) return false
        if (mistakes >= MISTAKES) return false
        // A mesma tela de novo, e de novo a conta nao fecha: errada esta a conta neste aparelho, e nao a tela.
        val before = doubted
        doubted = clean
        if (before != null && (0 until total).count { !ignored[it] && differs(before, clean!!, it, false) } <= QUIET) mistakes++
        return mistakes < MISTAKES
    }

    /** Mudou o que ha embaixo das legendas que ja estavam na tela. */
    private fun kept(signature: ByteArray): Boolean {
        val old = reference!!
        var due = 0
        var under = 0
        for (i in 0 until total) if (covered[i] && !fresh[i] && !ignored[i]) { due++; if (differs(old, signature, i, true)) under++ }
        return due > 0 && under > max(2, due / 12)
    }

    /**
     * As legendas ja pareciam inteiras, e o ultimo passo delas so chegou agora: a tela ficou como devia, e mais perto disso do que
     * estava. A pagina mudando a levaria para longe.
     */
    private fun finishing(signature: ByteArray): Boolean {
        val wanted = expected ?: return false
        val old = reference!!
        fun gap(of: ByteArray, k: Int) = abs((wanted[k].toInt() and 255) - (of[k].toInt() and 255))
        var due = 0
        var far = 0
        var before = 0
        var after = 0
        for (i in 0 until total) if (fresh[i] && !ignored[i]) {
            due++
            if (gap(signature, i * 2) > LIGHT || gap(signature, i * 2 + 1) > ROUGH) far++
            before += gap(old, i * 2) + gap(old, i * 2 + 1)
            after += gap(signature, i * 2) + gap(signature, i * 2 + 1)
        }
        return after < before && far <= max(2, due / 12) && !kept(signature)
    }

    /**
     * Quando da para guardar como a tela ficou com as legendas. Num aparelho lento a janela demora a aparecer, e a captura mais ainda:
     * cedo demais, o proprio aparecer delas pareceria a pagina mudando, e elas sairiam e voltariam sem parar.
     */
    private fun settledAt(signature: ByteArray, now: Long): Long {
        val late = shownAt + LATE
        if (promised || drawnAt == Long.MAX_VALUE || waiting(signature) || arriving(signature)) return late
        // O ultimo passo tambem pode demorar a chegar: guardar a tela antes dele faria dele uma mudanca da pagina.
        if (wholeSince == Long.MAX_VALUE) wholeSince = now
        val still = max(STILL, max(lull * 2, rhythm))
        return minOf(late, max(drawnAt + CATCH, minOf(fadedAt + still, max(drawnAt, wholeSince) + max(FADING, still))))
    }

    /** As legendas ou o tom novo ainda nao chegaram na captura: quase tudo o que deviam mudar continua igual. */
    private fun waiting(signature: ByteArray): Boolean {
        val old = reference!!
        var due = 0
        var same = 0
        val shift = shift
        if (shift == null) {
            for (i in 0 until total) if (fresh[i] && !ignored[i]) { due++; if (!differs(old, signature, i, true)) same++ }
            return due > 0 && same > due * .9
        }
        for (i in 0 until total) {
            if (ignored[i] || covered[i]) continue
            val light = old[i * 2].toInt() and 255
            if (abs(shift.light(light) - light) < 6) continue
            due++
            if (abs((signature[i * 2].toInt() and 255) - light) < 3) same++
        }
        return same * 2 > due
    }

    /**
     * As legendas estao chegando na captura: o que se ve esta no caminho entre a tela como foi lida e como ela deve ficar, e todos os
     * quadradinhos no mesmo ponto dele. Numa pagina nova cada um estaria num lugar diferente, quase todos fora do caminho.
     */
    private fun arriving(signature: ByteArray): Boolean {
        val wanted = expected ?: return false
        val old = reference!!
        val shift = shift
        fun was(i: Int) = old[i * 2].toInt() and 255
        fun due(i: Int) = wanted[i * 2].toInt() and 255
        fun seen(i: Int) = signature[i * 2].toInt() and 255
        // O tom chega junto com a legenda, que vai encobrindo o que ja mudou de tom: no meio do caminho sobra isto dele, e menos na beira
        // dela, que e transparente.
        fun bend(i: Int) = if (shift == null) 0f else shift.light(was(i)) - was(i)
        fun line(i: Int, share: Float) = was(i) + (due(i) - was(i)) * share
        fun far(share: Float, room: Int): Boolean {
            var n = 0
            var cells = 0
            for (i in 0 until total) if (fresh[i] && !ignored[i]) {
                cells++
                val gap = seen(i) - line(i, share)
                val more = bend(i) * share * (1 - share)
                if (abs(gap - gap.coerceIn(minOf(0f, more), max(0f, more))) > room) n++
            }
            return n > max(2, cells / 12)
        }
        if (!far(1f, 1)) return false
        // Em que ponto do caminho a tela fica mais perto do que se ve.
        var share = .5f
        repeat(if (shift == null) 1 else 4) {
            var top = 0f
            var bottom = 0f
            for (i in 0 until total) if (fresh[i] && !ignored[i]) {
                val slope = due(i) - was(i) + bend(i) * (1 - 2 * share)
                top += (seen(i) - line(i, share) - bend(i) * share * (1 - share)) * slope
                bottom += slope * slope
            }
            if (bottom < 1) return false
            share = (share + top / bottom).coerceIn(0f, 1f)
        }
        return share < ARRIVED && !far(share, LIGHT + 2)
    }

    private fun fading(a: ByteArray, b: ByteArray): Boolean {
        var n = 0
        for (i in 0 until total) if (covered[i] && !ignored[i] && differs(a, b, i, true)) n++
        return n > QUIET
    }

    /** As legendas acabaram de aparecer: guarda a tela como ficou. Se enquanto isso a pagina virou outra, diz o que se viu. */
    private fun settle(signature: ByteArray): String? {
        if (strange(signature)) return "mudou embaixo das legendas que apareciam"
        coversSettled = true
        val old = reference!!
        val moved = shift?.let { shift -> (0 until total).count { !ignored[it] && !covered[it] && (shift.far(old[it * 2].toInt() and 255, signature[it * 2].toInt() and 255, false) > 7 || shift.far(old[it * 2 + 1].toInt() and 255, signature[it * 2 + 1].toInt() and 255, true) > 9) } } ?: 0
        for (i in 0 until total) if (covered[i] || shift != null) copy(signature, old, i)
        shift = null
        return if (moved > most) "mudou junto com o tom" else null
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

        /** Num aparelho lento, ate isto. */
        const val STEADY = 250L

        /** Dois quadros mais separados do que isto ja nao sao o mesmo movimento. */
        const val HASTE = 300L

        /** Numa tela que nunca para (um jogo, um video), le assim mesmo depois disto. */
        const val PATIENCE = 700L
        const val PATIENCE_WHOLE = 1500L

        /** Da janela pronta ate ela sair na captura: uns quadros. */
        const val CATCH = 60L

        /** Embaixo das legendas nada mudou por este tempo, ou mais num aparelho lento: elas acabaram de aparecer. */
        const val STILL = 50L

        /** Num video, o que ha embaixo delas nunca para: nao espera mais do que isto. */
        const val FADING = 350L

        /** Sem noticia da janela, ou sem ela na captura, guarda assim mesmo. */
        const val LATE = 2500L

        /** O descanso entre duas leituras em volta das legendas. */
        const val AROUND = 700L
        const val AROUND_MOST = 6000L

        /** O quanto a tela com as legendas pode ficar longe da conta: os arredondamentos da soma das duas. */
        const val LIGHT = 2
        const val ROUGH = 3
        private const val GAPS = 8

        /** A parte das legendas que ja chegou na captura, quando se pode dizer que chegaram. */
        private const val ARRIVED = .98f

        /** Depois de tantos alarmes falsos, a conta deixa de valer. */
        const val MISTAKES = 2

        /** Ate quantos quadradinhos mudam por um cursor piscando, um relogio. */
        const val QUIET = 2

        /** Parte da tela que muda quando ela e outra, ou rolou. */
        const val MOST = .12
    }
}
