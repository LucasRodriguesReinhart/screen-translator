package com.lnstudios.telatradutor.nucleo

import com.lnstudios.telatradutor.nucleo.Watcher.Order
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Uma tela de mentira de 45 x 80 quadradinhos: o que o Watcher manda fazer em cada situacao de leitura. */
class WatcherTest {
    private val columns = 45
    private val rows = 80
    private val watcher = Watcher(columns * 24, rows * 24)
    private var now = 1000L

    /** [seed] muda a tela inteira; [paint] muda pedacos. */
    private fun screen(seed: Int, paint: (Int, Int) -> Int? = { _, _ -> null }) = ByteArray(columns * rows * 2) { i ->
        val cell = i / 2
        ((paint(cell % columns, cell / columns) ?: ((cell * 31 + seed * 97) % 200)) + i % 2).toByte()
    }

    /** Deixa o tempo passar chamando tick quando o Watcher pede. */
    private fun pass(ms: Long): List<Order> {
        val until = now + ms
        val orders = ArrayList<Order>()
        while (watcher.wakeAt <= until) {
            now = maxOf(now, watcher.wakeAt)
            watcher.tick(now).let { if (it != Order.Nothing) orders += it }
        }
        now = until
        return orders
    }

    private fun frame(signature: ByteArray): Order = watcher.frame(signature, now)
    private val caption = Box(0, 24 * 60, columns * 24, 24 * 10)

    private fun readAndShow(signature: ByteArray, withCaptions: ByteArray = signature) {
        watcher.reset(now)
        frame(signature)
        assertEquals(listOf(Order.Read), pass(200))
        watcher.shown(listOf(caption), true, now)
        assertEquals(Order.Nothing, frame(withCaptions))
        pass(130)
        watcher.drawn(now)
        pass(400)
    }

    private fun covered(seed: Int, under: Int = 100) = screen(seed) { _, y -> if (y in 60..69) under else null }

    @Test fun `le quando a tela para, e so uma vez`() {
        watcher.reset(now)
        for (i in 0..10) { assertEquals(Order.Nothing, frame(screen(i))); assertTrue(pass(16).isEmpty()) }
        assertEquals(listOf(Order.Read), pass(120))
        assertTrue("parada, nada a fazer", pass(60_000).isEmpty())
    }

    @Test fun `rolar esconde na hora e le de novo ao parar`() {
        readAndShow(screen(1), covered(1))
        assertTrue(pass(10_000).isEmpty())
        assertEquals("legenda igual, tela igual", Order.Nothing, frame(covered(1)))
        assertEquals(Order.Hide, frame(screen(2)))
        pass(16); frame(screen(3)); pass(16); frame(screen(4))
        assertEquals(listOf(Order.Read), pass(150))
    }

    @Test fun `trocar so o texto embaixo da legenda tambem esconde`() {
        readAndShow(screen(1), covered(1))
        assertEquals("um quinto do texto novo passa pela legenda", Order.Hide, frame(covered(1, 104)))
    }

    @Test fun `mudar durante a leitura cancela`() {
        watcher.reset(now)
        frame(screen(1))
        assertEquals(listOf(Order.Read), pass(100))
        assertEquals(Order.Nothing, frame(screen(1) { x, y -> if (x < 3 && y < 3) 7 else null }))
        assertEquals(Order.Hide, frame(screen(2)))
        watcher.shown(listOf(caption), true, now)
        assertEquals("a resposta atrasada nao vale", listOf(Order.Read), pass(200))
    }

    @Test fun `uma mensagem nova longe das legendas e lida sem tirar o resto`() {
        readAndShow(screen(1), covered(1))
        fun message(value: Int) = screen(1) { x, y -> if (y in 60..69) 100 else if (y in 5..7 && x < 20) value else null }
        assertEquals(Order.Nothing, frame(message(3)))
        assertEquals(listOf(Order.Around), pass(1500))
        watcher.shown(listOf(caption, Box(0, 120, 480, 72)), true, now)
        watcher.drawn(now + 130)
        assertTrue(pass(5000).isEmpty())
    }

    @Test fun `um video num canto e conferido cada vez menos`() {
        readAndShow(screen(1), covered(1))
        var reads = 0
        for (i in 0 until 900) {
            fun video() = screen(1) { x, y -> if (y in 60..69) 100 else if (y in 5..12 && x < 20) i * 13 % 200 else null }
            if (frame(video()) == Order.Around) { reads++; watcher.shown(listOf(caption), false, now); watcher.drawn(now) }
            for (order in pass(33)) { assertEquals(Order.Around, order); reads++; watcher.shown(listOf(caption), false, now); watcher.drawn(now) }
        }
        assertTrue("$reads leituras em 30 s", reads in 3..8)
    }

    @Test fun `cursor piscando e o botao do aplicativo nao contam`() {
        watcher.ignore(listOf(Box(0, 0, 240, 240)))
        readAndShow(screen(1), covered(1))
        for (i in 0 until 40) {
            assertEquals(Order.Nothing, frame(screen(1) { x, y -> if (y in 60..69) 100 else if (x < 10 && y < 10) i * 40 % 200 else if (x == 30 && y == 30) i % 2 * 90 else null }))
            assertTrue(pass(250).isEmpty())
        }
    }

    @Test fun `num aparelho lento a janela demora a aparecer, e isso nao e a pagina mudando`() {
        for (tone in listOf(false, true)) {
            watcher.reset(now)
            frame(screen(1))
            assertEquals(listOf(Order.Read), pass(200))
            val limit = .8f
            val dark = Shade(0, .16f)
            /** O quadro com a legenda e o tom aparecendo aos poucos. */
            fun seen(share: Float) = ByteArray(columns * rows * 2) { i ->
                val value = screen(1)[i].toInt() and 255
                val under = i / 2 / columns in 60..69
                val shade = if (tone) Shade(0, dark.alpha * share) else Shade.None
                ((value * shade.times(limit)) * (if (under) 1 - share else 1f) + if (under) 100 * share else 0f).toInt().toByte()
            }
            watcher.shown(listOf(caption), true, now, if (tone) Shift(Shade.None, dark, limit) else null)
            val orders = ArrayList<Order>()
            orders += frame(seen(0f))
            orders += pass(700)
            orders += frame(seen(0f))
            orders += pass(200)
            watcher.drawn(now)
            orders += pass(150)
            for (step in 1..5) { orders += frame(seen(step / 5f)); orders += pass(40) }
            orders += pass(5000)
            assertTrue("tom $tone: $orders", orders.all { it == Order.Nothing })
            assertEquals("rolou", Order.Hide, frame(screen(2)))
        }
    }

    @Test fun `um jogo que nunca para tambem e lido, e a legenda fica enquanto a fala e a mesma`() {
        watcher.reset(now)
        val orders = ArrayList<Order>()
        fun game(i: Int, under: Int?) = screen(i) { _, y -> if (y in 60..69) under ?: 50 else null }
        var i = 0
        while (Order.Read !in orders && i < 200) { orders += frame(game(i++, null)); orders += pass(33) }
        assertTrue("em ${i * 33} ms", i * 33 < 1700)
        watcher.shown(listOf(caption), true, now)
        watcher.drawn(now + 130)
        repeat(60) { assertEquals(Order.Nothing, frame(game(i++, 100))); assertTrue(pass(33).none { it == Order.Hide }) }
        assertEquals("fala nova", Order.Hide, frame(game(i, 110)))
    }

    /** Le, mostra e espera as legendas aparecerem; [seen] e a tela quando elas acabam de aparecer, e [expected] como ela devia estar. */
    private fun appear(clean: ByteArray, seen: ByteArray, expected: ByteArray): List<Order> {
        val orders = ArrayList<Order>()
        frame(clean)
        orders += pass(200)
        watcher.shown(listOf(caption), true, now, promised = true)
        orders += pass(130)
        watcher.drawn(now)
        orders += frame(seen)
        watcher.expect(expected, now)
        repeat(150) {
            val more = pass(20)
            orders += more
            // Sem as legendas, a captura volta a mostrar so a pagina.
            if (Order.Hide in more) orders += frame(clean)
        }
        return orders.filter { it != Order.Nothing }
    }

    @Test fun `virar a pagina enquanto as legendas aparecem e notado so pelo que passa por elas`() {
        watcher.reset(now)
        assertEquals(listOf(Order.Read), appear(screen(1), covered(1), covered(1, 101)))
        watcher.reset(now)
        assertEquals("fora das legendas nada mudou", listOf(Order.Read, Order.Hide, Order.Read), appear(screen(1), covered(1, 108), covered(1)))
        assertEquals("a pagina nova", emptyList<Order>(), appear(screen(3), covered(3), covered(3)).drop(1))
    }

    @Test fun `num aparelho em que a conta nao fecha as legendas param de sair`() {
        watcher.reset(now)
        val hidden = (0 until 6).map { Order.Hide in appear(screen(1), covered(1, 108), covered(1)) }
        assertEquals("dois sustos, e chega", listOf(true, true, false, false, false, false), hidden)
        assertEquals("rolar continua valendo", Order.Hide, frame(screen(2)))
    }

    /** A pagina [seed] com a legenda so em parte na tela: de 0, ainda nao chegou, a 1, inteira. */
    private fun arriving(seed: Int, share: Float): ByteArray {
        val page = screen(seed)
        return ByteArray(page.size) { i -> (page[i].toInt() and 255).let { if (i / 2 / columns in 60..69) it * (1 - .8f * share) + 80 * share else it.toFloat() }.toInt().toByte() }
    }

    /** Le a pagina 1, e as legendas dela chegam aos poucos, um quadro a cada [gap]; [under] e a pagina que esta embaixo. */
    private fun slowly(gap: Long, under: Int): List<Order> {
        watcher.reset(now)
        frame(screen(1))
        assertEquals(listOf(Order.Read), pass(300))
        watcher.shown(listOf(caption), true, now, promised = true)
        val orders = ArrayList<Order>()
        orders += pass(130)
        watcher.drawn(now)
        watcher.expect(arriving(1, 1f), now)
        // Fora da legenda nada muda: so o que passa por ela diz que a pagina e outra.
        for (share in listOf(0f, .3f, .55f, .8f, .93f, .97f, .99f, 1f)) {
            val page = arriving(under, share)
            val first = screen(1)
            orders += frame(ByteArray(page.size) { i -> if (i / 2 / columns in 60..69) page[i] else first[i] })
            orders += pass(gap)
            if (Order.Hide in orders) return orders
        }
        orders += pass(4000)
        return orders.filter { it != Order.Nothing }
    }

    @Test fun `legendas que chegam aos poucos na captura nao sao a pagina mudando`() {
        for (gap in listOf(16L, 45L, 70L, 120L, 250L)) {
            assertEquals("um quadro a cada $gap ms", emptyList<Order>(), slowly(gap, 1))
            assertEquals("rolou", Order.Hide, frame(screen(2)))
            assertTrue("virou a pagina, um quadro a cada $gap ms", Order.Hide in slowly(gap, 4))
        }
    }

    @Test fun `o ultimo passo das legendas, atrasado, tambem nao e a pagina mudando`() {
        // Pareciam inteiras, a nao ser por um quinto dos quadradinhos: visto num Android 8 lento, 35 ms antes do ultimo quadro.
        fun almost(way: Int) = screen(1) { x, y -> if (y !in 60..69) null else if (x % 5 == 0) 100 + way else 100 }
        watcher.reset(now)
        assertEquals(listOf(Order.Read), appear(screen(1), almost(-2), covered(1)))
        assertEquals("ficou como devia", Order.Nothing, frame(covered(1)))
        assertEquals("nao fica pior de novo", Order.Hide, frame(almost(-2)))
        assertEquals("a pagina mudou", listOf(Order.Read), appear(screen(1), almost(-2), covered(1)))
        assertEquals("para o outro lado, e a pagina", Order.Hide, frame(almost(4)))
    }

    /** Uma troca de pagina com um quadro a cada [gap], seguida de uma leitura que dura [reading]. Devolve as leituras que comecaram a toa e a espera depois do ultimo quadro. */
    private fun turn(page: Int, gap: Long, reading: Long): Pair<Int, Long> {
        var wasted = 0
        for (step in 0 until 5) {
            frame(screen(page * 10 + step))
            if (step < 4 && Order.Read in pass(gap)) wasted++
        }
        val still = now
        while (pass(1).isEmpty()) assertTrue(now < still + 1000)
        val waited = now - still
        assertTrue(pass(reading).isEmpty())
        watcher.shown(listOf(caption), true, now)
        watcher.drawn(now)
        pass(3000)
        return wasted to waited
    }

    @Test fun `num aparelho lento aprende a nao ler no meio da passagem de uma pagina`() {
        watcher.reset(now)
        val slow = (1..6).map { turn(it, 130, 1200) }
        assertTrue("so a primeira engana: $slow", slow.first().first > 0 && slow.drop(1).all { it.first == 0 })
        assertTrue("sem demorar demais: $slow", slow.all { it.second <= 250 })
    }

    @Test fun `num aparelho rapido a espera nao cresce`() {
        watcher.reset(now)
        val fast = (1..6).map { turn(it, if (it == 2) 130 else 16, 160) }
        assertTrue("$fast", fast.all { it.second <= 100 })
    }

    @Test fun `o que mudou em volta enquanto as legendas apareciam espera parar antes de ser lido`() {
        watcher.reset(now)
        frame(screen(1))
        assertEquals(listOf(Order.Read), pass(200))
        // Uma leitura demorada: o descanso entre duas ja passou quando ela acaba.
        pass(1500)
        watcher.shown(listOf(caption), true, now)
        frame(covered(1))
        pass(130)
        watcher.drawn(now)
        // Uma pagina comeca a virar: os primeiros quadros mudam pouco.
        fun sliding(step: Int) = screen(1) { x, y -> if (y in 60..69) 100 else if (y in 5..7 && x < 10 + step) 3 + step * 9 else null }
        for (step in 0..9) {
            assertEquals("quadro $step", Order.Nothing, frame(sliding(step)))
            assertTrue("quadro $step", pass(33).isEmpty())
        }
        assertEquals("parou", listOf(Order.Around), pass(200))
    }

    @Test fun `ler em volta nao esquece o que as legendas de antes encobriam`() {
        readAndShow(screen(1), covered(1))
        fun message(value: Int, under: Int = 100) = screen(1) { x, y -> if (y in 60..69) under else if (y in 5..7 && x < 20) value else null }
        frame(message(3))
        assertEquals(listOf(Order.Around), pass(1500))
        watcher.shown(listOf(caption), false, now)
        assertEquals("a pagina virou bem na hora", Order.Hide, frame(message(3, 104)))
    }
}
