package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import kotlin.math.abs
import kotlin.math.roundToInt

/** A janela que o Android nao deixa ser opaca: o tom da tela, a legenda acertada para ele, e o vigia que sabe que o tom mudou. */
class ShadeTest {
    private val limit = .8f
    private fun look(back: Int, ink: Int) = Look(back, ink, -1, .088f, Box(0, 0, 10, 10), 0) to 1000L
    private fun gray(value: Int) = value * 0x010101

    @Test fun `pagina clara escurece ate o cinza que a janela alcanca, e pagina escura clareia um nada`() {
        val light = Shade.None.next(listOf(look(gray(255), gray(0))), limit)
        assertEquals(0, light.color)
        // Em cima de uma letra preta, o mais claro que a janela mostra e 255 x 0,8: a pagina desce ate perto disso.
        assertTrue("$light", 255 * light.times(limit) in 204f..213f)
        val dark = Shade.None.next(listOf(look(gray(20), gray(230))), limit)
        assertEquals(255, dark.color)
        assertTrue("$dark", 20 * dark.times(limit) + dark.plus(limit) in 38f..46f)
        assertEquals("opaca nao precisa de tom", Shade.None, light.next(listOf(look(gray(255), gray(0))), 1f))
        assertEquals("no meio-termo a legenda sozinha alcanca", Shade.None, Shade.None.next(listOf(look(gray(120), gray(255))), limit))
    }

    @Test fun `o tom nao fica trocando a cada leitura`() {
        val first = Shade.None.next(listOf(look(gray(255), gray(0))), limit)
        fun seen(value: Int) = (value * first.times(limit)).roundToInt()
        assertEquals("a mesma pagina, vista ja com o tom", first, first.next(listOf(look(gray(seen(255)), gray(seen(0)))), limit))
        assertEquals("letra um pouco mais clara", first, first.next(listOf(look(gray(seen(255)), gray(seen(25)))), limit))
        assertEquals("sem texto, fica como esta", first, first.next(emptyList(), limit))
    }

    /** A conta que o Android faz: a janela por cima, com o que ha embaixo passando. */
    private fun onScreen(under: Int, window: Int, opacity: Float) = under * (1 - opacity) + window * opacity

    @Test fun `a legenda com o tom sai da cor da pagina, sem sombra da letra de baixo`() {
        val size = 40
        val image = ByteBuffer.allocateDirect(size * size * 4)
        // Pagina branca com uma letra preta no meio.
        fun page(i: Int) = if (i % size in 15..24 && i / size in 10..29) 0 else 255
        for (i in 0 until size * size) { repeat(3) { image.put(page(i).toByte()) }; image.put(-1) }
        val shade = Shade.None.next(listOf(look(gray(255), gray(0))), limit)
        val paint = ByteBuffer.allocateDirect(size * size * 4)
        // A legenda: branca como a pagina, com um traco preto novo.
        for (i in 0 until size * size) { repeat(3) { paint.put((if (i / size == 5) 0 else 255).toByte()) }; paint.put(-1) }
        Eye.veil(Pixels(image, size, size, size * 4), Box(0, 0, size, size), paint, size, size, limit, Shade.None, shade)
        val page = 255 * shade.times(limit)
        for (i in 0 until size * size) {
            val shown = onScreen(page(i), paint.get(i * 4).toInt() and 255, limit)
            if (i / size == 5) assertTrue("o traco novo e escuro: $shown", shown < 75)
            else assertTrue("ponto $i: $shown em vez de $page", abs(shown - page) <= 6)
        }
    }

    @Test fun `o vigia espera o tom mudar, e ainda ve a pessoa rolar`() {
        val columns = 45
        val rows = 80
        fun screen(seed: Int, shade: Shade = Shade.None) = ByteArray(columns * rows * 2) { i ->
            val value = (i / 2 * 31 + seed * 97) % 200
            (if (i % 2 == 0) value * shade.times(limit) + shade.plus(limit) else value / 4 * shade.times(limit)).roundToInt().toByte()
        }
        for (rolled in listOf(false, true)) {
            var now = 1000L
            val watcher = Watcher(columns * 24, rows * 24)
            watcher.reset(now)
            watcher.frame(screen(1), now)
            now = watcher.wakeAt
            assertEquals(Watcher.Order.Read, watcher.tick(now))
            val tone = Shade(0, .16f)
            watcher.shown(listOf(Box(0, 24 * 60, columns * 24, 240)), true, now, Shift(Shade.None, tone, limit))
            now += 60
            // O tom chega aos poucos: nada disso e a pagina se mexendo.
            assertEquals(Watcher.Order.Nothing, watcher.frame(screen(1, Shade(0, .08f)), now))
            now += 60
            watcher.drawn(now + 10)
            val orders = arrayListOf(watcher.frame(screen(if (rolled) 2 else 1, tone), now))
            while (watcher.wakeAt < now + 1500) { now = watcher.wakeAt; orders += watcher.tick(now) }
            assertEquals("rolou no meio: $rolled", rolled, Watcher.Order.Hide in orders)
            if (!rolled) assertEquals(Watcher.Order.Hide, watcher.frame(screen(3, tone), now + 100))
        }
    }

    @Test fun `o aviso de que algo rolou esconde na hora, menos o resto do movimento que trouxe a legenda`() {
        val watcher = Watcher(45 * 24, 80 * 24)
        val screen = ByteArray(45 * 80 * 2) { (it * 31 % 200).toByte() }
        watcher.reset(1000)
        watcher.frame(screen, 1000)
        val at = watcher.wakeAt
        assertEquals(Watcher.Order.Read, watcher.tick(at))
        watcher.shown(listOf(Box(0, 1440, 1080, 240)), true, at + 20)
        assertEquals(Watcher.Order.Nothing, watcher.moved(at + 30))
        assertEquals(Watcher.Order.Hide, watcher.moved(at + 2000))
        assertEquals("ja escondida", Watcher.Order.Nothing, watcher.moved(at + 2010))
    }
}
