package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.awt.BasicStroke
import java.awt.Color
import java.awt.GradientPaint
import java.awt.Graphics2D
import java.awt.Paint
import java.awt.RenderingHints
import java.awt.image.BufferedImage
import java.nio.ByteBuffer
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.roundToInt

/** A leitura da aparencia do original: fundo sem as letras, cor, contorno, peso e espaco livre. Os casos do programa de PC. */
class EyeTest {
    private val phrase = "The harbour lights went out one by one"

    private class Page(val image: Pixels, val block: Block)

    private fun pixels(image: BufferedImage): Pixels {
        // Uma folga no fim de cada linha, como a captura do Android costuma ter.
        val stride = image.width * 4 + 64
        val data = ByteBuffer.allocateDirect(stride * image.height)
        for (y in 0 until image.height) for (x in 0 until image.width) {
            val c = image.getRGB(x, y)
            data.position(y * stride + x * 4)
            data.put((c shr 16).toByte()).put((c shr 8).toByte()).put(c.toByte()).put(-1)
        }
        return Pixels(data, image.width, image.height, stride)
    }

    private fun page(paper: Paint, ink: Color, size: Float, weight: Int, text: String = phrase, edge: Color? = null, extra: (Graphics2D) -> Unit = {}): Page {
        val image = BufferedImage(1200, 300, BufferedImage.TYPE_INT_RGB)
        val g = image.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
        g.setRenderingHint(RenderingHints.KEY_FRACTIONALMETRICS, RenderingHints.VALUE_FRACTIONALMETRICS_ON)
        g.paint = paper
        g.fillRect(0, 0, 1200, 300)
        extra(g)
        val line = (size / LETTERS_IN_LINE).roundToInt()
        val words = Inter.of(weight, size).createGlyphVector(g.fontRenderContext, text)
        val shape = words.getOutline(100f, 100 + line / 2f + size * .36f)
        if (edge != null) {
            g.color = edge
            g.stroke = BasicStroke(5f, BasicStroke.CAP_ROUND, BasicStroke.JOIN_ROUND)
            g.draw(shape)
        }
        g.color = ink
        g.fill(shape)
        val pad = line / 8
        val width = ceil(words.logicalBounds.width).toInt()
        return Page(pixels(image), Block(listOf(Line(Box(100 - pad, 100, width + 2 * pad, line), text.ifBlank { "x" })), false))
    }

    private fun apart(a: Int, b: Int) = max(max(abs((a shr 16 and 255) - (b shr 16 and 255)), abs((a shr 8 and 255) - (b shr 8 and 255))), abs((a and 255) - (b and 255)))

    @Test fun `cor e peso das letras, claras ou escuras, de 18 a 60 pontos`() {
        for ((paper, ink) in listOf(0xFFFFFF to 0x101010, 0xF6EFDF to 0x5A2D0C, 0x101418 to 0xE8E8E8, 0x2060C0 to 0xFFE14D))
            for (size in listOf(18f, 24f, 34f, 48f, 60f)) for (weight in listOf(400, 600, 700)) {
                val page = page(Color(paper), Color(ink), size, weight)
                val look = Eye.look(page.image, page.block)
                val where = "%06X %06X $size $weight: %06X %06X peso ${look.weight}".format(paper, ink, look.background, look.foreground)
                assertEquals(where, paper, look.background)
                assertTrue(where, apart(ink, look.foreground) <= 16)
                assertEquals(where, weight, look.weight)
                assertEquals(where, -1, look.outline)
            }
    }

    @Test fun `letra com contorno, sobre cor lisa e sobre degrade`() {
        for (paper in listOf(Color(0x708090), GradientPaint(0f, 0f, Color(0x507090), 1200f, 0f, Color(0x908070))))
            for ((ink, edge) in listOf(0xFFFFFF to 0x000000, 0x000000 to 0xFFFFFF, 0xFFE040 to 0x201000)) {
                val page = page(paper, Color(ink), 30f, 700, edge = Color(edge))
                val look = Eye.look(page.image, page.block)
                assertTrue("%06X com %06X: %06X com %06X".format(ink, edge, look.foreground, look.outline), look.outline >= 0 && apart(look.outline, edge) < 40 && apart(look.foreground, ink) < 40)
            }
    }

    @Test fun `o fundo sai liso, sem sombra das letras, e segue o degrade`() {
        val plain = page(Color(0xF6EFDF), Color.BLACK, 24f, 400)
        plain.block.look = Eye.look(plain.image, plain.block)
        val flat = Eye.behind(plain.image, plain.block.box.inflate(2, 1), plain.block)
        assertTrue(flat.columns == 1 && flat.rows == 1 && flat.colors[0] == 0xF6EFDF)
        for ((toX, toY) in listOf(1200f to 0f, 0f to 300f, 900f to 300f)) for (size in listOf(18f, 30f, 60f)) for (ink in listOf(Color.WHITE, Color.BLACK)) {
            val sky = GradientPaint(0f, 0f, Color(0x2F7BF2), toX, toY, Color(0xC99260))
            val page = page(sky, ink, size, 700, if (size > 40) "The harbour lights" else phrase)
            page.block.look = Eye.look(page.image, page.block)
            val empty = page(sky, ink, size, 700, " ").image
            val box = page.block.box.inflate(2, 1)
            val mesh = Eye.behind(page.image, box, page.block)
            var worst = 0
            for (r in 0 until mesh.rows) for (c in 0 until mesh.columns) {
                val x = (box.x + c * box.w / maxOf(1, mesh.columns - 1)).coerceAtMost(1199)
                val y = (box.y + r * box.h / maxOf(1, mesh.rows - 1)).coerceAtMost(299)
                val at = y * empty.stride + x * 4
                worst = max(worst, apart(mesh.colors[r * mesh.columns + c], (empty.data[at].toInt() and 255 shl 16) or (empty.data[at + 1].toInt() and 255 shl 8) or (empty.data[at + 2].toInt() and 255)))
            }
            assertTrue("para $toX,$toY letra $size: ate $worst niveis do fundo de verdade", worst <= 8)
        }
    }

    @Test fun `o espaco livre vai ate a borda do balao, e na beira da tela nada estoura`() {
        val page = page(Color(0x3070D0), Color.BLACK, 24f, 400) { g ->
            g.color = Color.WHITE
            g.fillRoundRect(60, 70, 640, 120, 80, 80)
            g.color = Color.BLACK
            g.stroke = BasicStroke(2f)
            g.drawRoundRect(60, 70, 640, 120, 80, 80)
        }
        val text = page.block.box
        val room = Eye.look(page.image, page.block).room
        assertTrue("dentro do balao: $room", room.contains(text) && room.x >= 60 && room.y >= 70 && room.right <= 701 && room.bottom <= 191)
        assertTrue("usa o espaco: $room, texto $text", room.w > text.w + 40 && room.h > text.h + 20)
        for (edge in listOf(Box(0, 0, 60, 20), Box(1150, 290, 200, 60), Box(-20, 10, 50, 1), Box(2000, 2000, 10, 10), Box(-50, -50, 20, 20))) {
            val block = Block(listOf(Line(edge, "x")), false)
            block.look = Eye.look(page.image, block)
            Eye.behind(page.image, edge, block)
        }
    }

    /** Um texto e a caixa dele justa na tinta, como o leitor de texto a daria se nao errasse. */
    private fun written(text: String, font: java.awt.Font, baseline: Float = 160f, extra: (Graphics2D) -> Unit = {}): Pair<Pixels, Box> {
        val image = BufferedImage(1200, 300, BufferedImage.TYPE_INT_RGB)
        val g = image.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
        g.color = Color(0xFBF8F1)
        g.fillRect(0, 0, 1200, 300)
        g.color = Color(0x222222)
        val shape = font.createGlyphVector(g.fontRenderContext, text).getOutline(100f, baseline)
        g.fill(shape)
        extra(g)
        val ink = shape.bounds2D
        return pixels(image) to Box.edges(ink.minX.toInt(), ink.minY.toInt(), ceil(ink.maxX).toInt(), ceil(ink.maxY).toInt())
    }

    private fun fit(image: Pixels, box: Box, text: String) = Ink.fit(image, listOf(Line(box, text, tight = true))).single()

    @Test fun `a caixa do leitor de texto e conferida na tinta`() {
        for (size in listOf(24f, 40f, 64f)) {
            val text = "I was trying to keep my page"
            val (image, box) = written(text, Inter.of(400, size))
            val right = fit(image, box, text)
            assertTrue("$size: ${right.letter}", abs(right.letter / size - 1) < .05f)
            // Sem o "I" do comeco, sem as pernas do "p" e do "y", ou com papel de sobra em volta.
            val word = Inter.of(400, size).createGlyphVector(java.awt.font.FontRenderContext(null, true, true), "I ").logicalBounds.width.toInt()
            for ((what, wrong) in listOf("sem o I" to Box.edges(box.x + word, box.y, box.right, box.bottom), "sem as pernas" to Box.edges(box.x, box.y, box.right, box.bottom - (size * .2f).toInt()), "com folga" to box.inflate(4, (size * .1f).toInt()))) {
                val found = fit(image, wrong, text)
                assertTrue("$size $what: ${found.box} em vez de ${right.box}", abs(found.box.x - right.box.x) <= 1 && abs(found.box.right - right.box.right) <= 1 && abs(found.box.y - right.box.y) <= 1 && abs(found.box.bottom - right.box.bottom) <= 1)
                assertTrue("$size $what: ${found.letter}", abs(found.letter / size - 1) < .05f)
            }
        }
    }

    @Test fun `o que nao e da linha fica de fora da caixa`() {
        val text = "Save the page"
        val font = Inter.of(400, 40f)
        val (plain, box) = written(text, font)
        val right = fit(plain, box, text).box
        for ((what, draw) in listOf<Pair<String, (Graphics2D) -> Unit>>(
            "uma borda" to { g -> g.fillRect(box.x - 12, 60, 3, 160) }, "um icone" to { g -> g.fillOval(box.x - 44, box.y, 32, 32) }, "um marcador" to { g -> g.fillOval(box.x - 22, box.centerY - 5, 10, 10) },
            "um sublinhado" to { g -> g.fillRect(box.x, box.bottom + 3, box.w, 3) }, "a linha de baixo" to { g -> g.fill(font.createGlyphVector(g.fontRenderContext, "Hold the line").getOutline(100f, 206f)) })) {
            val found = fit(written(text, font, extra = draw).first, box, text).box
            assertTrue("$what: $found em vez de $right", abs(found.x - right.x) <= 1 && abs(found.right - right.right) <= 1 && abs(found.y - right.y) <= 1 && abs(found.bottom - right.bottom) <= 1)
        }
    }

    @Test fun `noutra letra, o tamanho e o que deixa as minusculas da mesma altura`() {
        val serif = java.awt.Font("Liberation Serif", java.awt.Font.PLAIN, 1)
        if (serif.family != "Liberation Serif") return
        for (size in listOf(28f, 44f, 60f)) for (text in listOf("The keeper climbed the stairs", "a young man sang songs", "the old boat is lost at sea")) {
            val (image, box) = written(text, serif.deriveFont(size))
            val letter = fit(image, box, text).letter / size
            assertTrue("$text $size: $letter", letter in .78f.. .92f)
        }
    }

    @Test fun `o resumo da tela muda so onde a tela mudou`() {
        val a = page(Color.WHITE, Color.BLACK, 24f, 400)
        val b = page(Color.WHITE, Color.BLACK, 24f, 400) { it.color = Color(0x3070D0); it.fillRect(900, 200, 40, 40) }
        val size = Eye.signatureSize(1200, 300, 24)
        val one = ByteArray(size).also { Eye.sign(a.image, 24, it) }
        val same = ByteArray(size).also { Eye.sign(a.image, 24, it) }
        val other = ByteArray(size).also { Eye.sign(b.image, 24, it) }
        assertTrue(one.contentEquals(same))
        val changed = (0 until size / 2).filter { one[it * 2] != other[it * 2] || one[it * 2 + 1] != other[it * 2 + 1] }
        assertTrue("$changed", changed.isNotEmpty() && changed.all { it % 50 in 37..39 && it / 50 in 8..10 })
    }

    @Test fun `ler uma pagina cheia custa pouco`() {
        val page = page(Color(0xF6EFDF), Color.BLACK, 34f, 400)
        fun all() = repeat(40) { page.block.look = Eye.look(page.image, page.block); Eye.behind(page.image, page.block.box, page.block) }
        all()
        val began = System.nanoTime()
        all()
        val took = (System.nanoTime() - began) / 1e6
        println("       aparencia de 40 trechos: %.1f ms".format(took))
        assertTrue("$took ms", took < 80)
    }

    @Test fun `o botao do aplicativo some da copia da pagina`() {
        val image = BufferedImage(300, 300, BufferedImage.TYPE_INT_RGB)
        val g = image.createGraphics()
        g.color = Color(0xFBF8F1)
        g.fillRect(0, 0, 300, 300)
        g.color = Color(0x0A5FE8)
        g.fillOval(103, 103, 94, 94)
        g.color = Color.BLACK
        g.fillRect(40, 140, 70, 8)
        val page = pixels(image)
        page.erase(Box(100, 100, 100, 100))
        fun at(x: Int, y: Int) = page.data.let { d -> (y * page.stride + x * 4).let { i -> (d.get(i).toInt() and 255 shl 16) or (d.get(i + 1).toInt() and 255 shl 8) or (d.get(i + 2).toInt() and 255) } }
        for ((x, y) in listOf(150 to 150, 106 to 150, 150 to 104, 194 to 150)) assertEquals("$x $y", 0xFBF8F1, at(x, y))
        assertEquals("a letra ao lado fica", 0, at(60, 144))
        // Encostado na borda da tela, como ele costuma ficar.
        page.erase(Box(250, 260, 100, 100))
    }
}
