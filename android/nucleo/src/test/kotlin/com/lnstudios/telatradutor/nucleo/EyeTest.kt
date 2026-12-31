package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.awt.BasicStroke
import java.awt.Color
import java.awt.Font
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

    @Test fun `a letra de livro se conhece pelos tracos finos, e a pagina toda decide`() {
        for ((paper, ink) in listOf(0xFFFFFF to 0x101010, 0x101418 to 0xE8E8E8)) for (size in listOf(20f, 26f, 34f, 48f)) for (weight in listOf(400, 700)) for (book in listOf(false, true)) {
            val page = page(Color(paper), Color(ink), size, if (book) weight + Look.SERIF else weight)
            val look = Eye.look(page.image, page.block)
            assertTrue("$size $weight $book: ${look.contrast}", look.contrast > 0 && look.contrast < .62f == book)
        }

        fun text(w: Int, contrast: Float, stem: Float = .1f) = Block(listOf(Line(Box(40, 100, w, 40), "words")), false).also { it.look = Look(0xFFFFFF, 0, -1, stem, it.box, 0, it.prose, contrast) }
        fun weights(vararg blocks: Block) = blocks.toList().also(Look::book).map { it.look!!.weight }
        // O titulo em negrito, dois paragrafos, um deles na duvida, uma palavra pequena demais para dizer e o botao em outra letra.
        assertEquals(listOf(701, 401, 401, 401, 400), weights(text(200, .5f, .14f), text(900, .5f), text(900, .64f), text(90, 0f), text(150, .8f)))
        assertEquals("pagina comum com titulo de livro", listOf(701, 400, 400, 400), weights(text(200, .5f, .14f), text(900, .8f), text(900, .6f), text(90, 0f)))
    }

    @Test fun `a letra miuda e suave na tela nao vira contorno de outra`() {
        val wrong = ArrayList<String>()
        for ((paper, ink) in listOf(0xFFFFFF to 0x101010, 0xF6EFDF to 0x5A2D0C, 0x101418 to 0xE8E8E8, 0x2060C0 to 0xFFE14D))
            for (size in listOf(9f, 10f, 11f, 12f, 13f, 14f, 16f)) for (weight in listOf(400, 600, 700)) for (soft in 0..2) {
                val page = page(Color(paper), Color(ink), size, weight)
                // Como sai em telas de outras densidades: cada ponto um pouco misturado com os dos lados.
                val data = page.image.data
                val sharp = ByteArray(data.capacity()) { data.get(it) }
                if (soft > 0) for (i in 4 until sharp.size - 4) data.put(i, ((soft * ((sharp[i - 4].toInt() and 255) + (sharp[i + 4].toInt() and 255)) + (8 - 2 * soft) * (sharp[i].toInt() and 255)) / 8).toByte())
                val look = Eye.look(page.image, page.block)
                if (look.outline >= 0) wrong += "%06X %06X $size $weight, $soft: %06X com %06X".format(paper, ink, look.foreground, look.outline)
            }
        assertEquals("", wrong.joinToString("; "))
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

    @Test fun `por cima de um desenho, so as letras somem`() {
        fun scene(g: Graphics2D) {
            g.paint = GradientPaint(0f, 0f, Color(0x5F9AE8), 0f, 300f, Color(0xD8A888))
            g.fillRect(0, 0, 1200, 300)
            g.color = Color(0xF2C870)
            g.fillOval(240, 100, 180, 140)
            g.color = Color(0x1E4078)
            g.fillPolygon(intArrayOf(430, 560, 700), intArrayOf(300, 110, 300), 3)
            g.color = Color(0x7A3B30)
            g.fillPolygon(intArrayOf(640, 760, 930), intArrayOf(300, 90, 300), 3)
        }
        val times = ArrayList<Long>()
        for (size in listOf(28f, 44f)) for ((ink, edge, shadow) in listOf(Triple(0xFFFFFF, 0x101820, 0), Triple(0xFFFFFF, -1, 0), Triple(0xFFF0A0, -1, 3), Triple(0x101010, -1, 0))) {
            val page = page(Color.WHITE, Color(ink), size, 700, edge = if (edge < 0) null else Color(edge)) { g ->
                scene(g)
                val line = (size / LETTERS_IN_LINE).roundToInt()
                g.color = Color(0, 0, 0, 60)
                for (i in 1..shadow) g.fill(Inter.of(700, size).createGlyphVector(g.fontRenderContext, phrase).getOutline(100f + i, 100 + line / 2f + size * .36f + i))
            }
            // A cor e a da letra, e nao a do sol atras dela.
            val look = Eye.look(page.image, page.block)
            assertTrue("letra $size %06X, contorno $edge: %06X com %06X".format(ink, look.foreground, look.outline), apart(look.foreground, ink) < 40 && (if (edge >= 0) apart(look.outline, edge) < 40 else look.outline < 0 || shadow > 0))
            page.block.look = look
            val empty = page(Color.WHITE, Color(ink), size, 700, " ", extra = ::scene).image
            val box = page.block.box.inflate(6, 4)
            var mesh = Eye.behind(page.image, box, page.block)
            repeat(5) { val from = System.nanoTime(); mesh = Eye.behind(page.image, box, page.block); times += System.nanoTime() - from }
            assertEquals("um no para cada ponto", box.w to box.h, mesh.columns to mesh.rows)
            var off = 0
            var same = 0
            for (y in 0 until box.h) for (x in 0 until box.w) {
                val at = (box.y + y) * empty.stride + (box.x + x) * 4
                val away = apart(mesh.colors[y * box.w + x], (empty.data[at].toInt() and 255 shl 16) or (empty.data[at + 1].toInt() and 255 shl 8) or (empty.data[at + 2].toInt() and 255))
                if (away > 40) off++
                if (away == 0) same++
            }
            val where = "letra $size, %06X, contorno $edge, sombra $shadow: ${off * 100 / (box.w * box.h)}%% longe do fundo, ${same * 100 / (box.w * box.h)}%% igual".format(ink)
            assertTrue(where, off * 14 < box.w * box.h && same * 5 > box.w * box.h * 2)
        }
        println("um titulo: ${times.sorted()[times.size / 2] / 1000} us")

        // Uma palavra de outra cor no meio da frase sai inteira, tambem nas hastes muito juntas de um "h".
        for (size in listOf(18f, 18.5f, 20.5f, 21.5f, 28f, 44f)) for ((ink, other) in listOf(0xFFFFFF to 0x7CE040, 0xFFF0A0 to 0xE04040)) {
            val block = page(Color.WHITE, Color(ink), size, 700, extra = ::scene).block
            val page = page(Color.WHITE, Color(ink), size, 700, " ") { g ->
                scene(g)
                val line = (size / LETTERS_IN_LINE).roundToInt()
                val glyphs = Inter.of(700, size).createGlyphVector(g.fontRenderContext, phrase)
                for (i in phrase.indices) {
                    g.color = Color(if (i in 12..17) other else ink)
                    g.fill(glyphs.getGlyphOutline(i, 100f, 100 + line / 2f + size * .36f))
                }
            }
            val empty = page(Color.WHITE, Color(ink), size, 700, " ", extra = ::scene).image
            block.look = Eye.look(page.image, block)
            val box = block.box.inflate(6, 4)
            val mesh = Eye.behind(page.image, box, block)
            assertEquals("um no para cada ponto", box.w to box.h, mesh.columns to mesh.rows)
            // Resto dela: um ponto que esta como na tela, e nao como a cena sem o texto.
            var left = 0
            for (y in 0 until box.h) for (x in 0 until box.w) {
                fun of(image: Pixels) = ((box.y + y) * image.stride + (box.x + x) * 4).let { at -> (image.data[at].toInt() and 255 shl 16) or (image.data[at + 1].toInt() and 255 shl 8) or (image.data[at + 2].toInt() and 255) }
                val now = mesh.colors[y * box.w + x] and 0xFFFFFF
                if (now == of(page.image) && apart(now, of(empty)) > 20) left++
            }
            assertTrue("letra $size, %06X com uma palavra %06X: $left pontos dela".format(ink, other), left * 300 < box.w * box.h)
        }
    }

    @Test fun `com o desenho quase da cor do contorno, tambem so as letras somem`() {
        fun night(g: Graphics2D) {
            g.paint = GradientPaint(0f, 0f, Color(0x240402), 0f, 300f, Color(0x361208))
            g.fillRect(0, 0, 1200, 300)
            g.color = Color(0x4C2210)
            for (x in 60 until 1200 step 120) g.fillPolygon(intArrayOf(x, x + 40, x + 90, x + 30), intArrayOf(0, 0, 300, 300), 4)
            g.color = Color(0x9A5030)
            g.fillPolygon(intArrayOf(640, 700, 760), intArrayOf(300, 130, 300), 3)
        }
        val bad = ArrayList<String>()
        for (size in listOf(28f, 44f, 70f)) {
            val page = page(Color.WHITE, Color(0xFCE046), size, 700, if (size > 60) "NO REGRETS" else phrase, Color(0x3B1304), ::night)
            page.block.look = Eye.look(page.image, page.block).let { Look(it.background, 0xFCE046, 0x3B1304, it.stem, it.room, it.inset) }
            val empty = page(Color.WHITE, Color.WHITE, size, 700, " ", extra = ::night).image
            val box = page.block.box.inflate(6, 4)
            val mesh = Eye.behind(page.image, box, page.block)
            // Entre letras miudas sobra pouco desenho: ali basta a malha seguir o tom dele.
            if (mesh.columns != box.w) { if (size > 40) bad += "$size: o desenho nao volta"; continue }
            var same = 0
            var off = 0
            for (y in 0 until box.h) for (x in 0 until box.w) {
                val at = (box.y + y) * empty.stride + (box.x + x) * 4
                val away = apart(mesh.colors[y * box.w + x], (empty.data[at].toInt() and 255 shl 16) or (empty.data[at + 1].toInt() and 255 shl 8) or (empty.data[at + 2].toInt() and 255))
                if (away == 0) same++
                if (away > 20) off++
            }
            if (same * 3 < box.w * box.h || off * 25 > box.w * box.h) bad += "$size: ${same * 100 / (box.w * box.h)}% igual, ${off * 100 / (box.w * box.h)}% longe do desenho"
        }
        assertEquals("", bad.joinToString("; "))
    }

    @Test fun `a ponta de um texto la de baixo nao tira o lugar de um titulo ao lado`() {
        val page = page(Color.WHITE, Color.BLACK, 24f, 700, "Season 2 release date confirmed") { g -> g.color = Color.BLACK; g.fillRect(560, 148, 12, 60) }
        val room = Eye.look(page.image, page.block).room
        assertTrue("$room", room.right > page.block.box.right + 180 && room.bottom in page.block.box.bottom..148)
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
            Ink.fit(page.image, listOf(Line(edge, "Ilha!", tight = true)))
        }
        val random = java.util.Random(5)
        repeat(4000) {
            val box = Box(random.nextInt(1300) - 50, random.nextInt(400) - 50, random.nextInt(300), random.nextInt(90))
            val found = Ink.fit(page.image, listOf(Line(box, "Ilha grande!", tight = true))).single()
            assertTrue("$box: $found", !found.tight && found.box.h >= 1 && found.letter >= 0)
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

    @Test fun `uma linha com palavras que o leitor pulou pede outra olhada`() {
        for (size in listOf(24f, 40f, 64f)) {
            val font = Inter.of(400, size)
            fun wide(text: String) = font.createGlyphVector(java.awt.font.FontRenderContext(null, true, true), text).logicalBounds.width.toInt()
            val (image, box) = written("the wind broke the window, and", font)
            assertEquals("lida inteira", null, fit(image, box, "the wind broke the window, and").more)
            val end = fit(image, Box.edges(box.x, box.y, box.right - wide(" and"), box.bottom), "the wind broke the window,").more
            assertTrue("$size: $end em vez de $box", end != null && abs(end.right - box.right) <= 1 && abs(end.x - box.x) <= 1)
            val start = fit(image, Box.edges(box.x + wide("the wind "), box.y, box.right, box.bottom), "broke the window, and").more
            assertTrue("$size: $start em vez de $box", start != null && abs(start.x - box.x) <= 1 && abs(start.right - box.right) <= 1)
        }
        // O que esta longe, ou e mais alto que a letra, nao e palavra da linha; e a que outra linha ja leu, tambem nao.
        val font = Inter.of(400, 40f)
        val (plain, box) = written("Save the page", font)
        for (draw in listOf<(Graphics2D) -> Unit>({ g -> g.fillRect(box.right + 60, box.y, 30, 30) }, { g -> g.fillRect(box.right + 14, 100, 3, 100) }, { g -> g.fillOval(box.right + 14, box.centerY - 5, 10, 10) }))
            assertEquals(null, fit(written("Save the page", font, extra = draw).first, box, "Save the page").more)
        val half = Box.edges(box.x, box.y, box.x + box.w / 2, box.bottom)
        assertTrue(Ink.fit(plain, listOf(Line(half, "Save t", tight = true), Line(Box.edges(half.right + 4, box.y, box.right, box.bottom), "he page", tight = true))).all { it.more == null })
        assertTrue(Ink.fuller("One night the wind broke the window,", "One night the wind broke the windovv, and"))
        assertTrue(!Ink.fuller("Save the page", "Save the page") && !Ink.fuller("Save the page", "Other words are here now"))
    }

    @Test fun `uma letra lida como maiuscula por engano nao encolhe a linha`() {
        for (size in listOf(24f, 40f, 64f)) for (weight in listOf(400, 700)) {
            val (small, box) = written("we saw no one near us", Inter.of(weight, size))
            val found = fit(small, box, "We saw no one near us")
            assertTrue("$size: ${found.letter} ${found.text}", abs(found.letter / size - 1) < .06f && found.text == "we saw no one near us")
            val (capital, tall) = written("We saw no one near us", Inter.of(weight, size))
            val right = fit(capital, tall, "We saw no one near us")
            assertTrue("$size: ${right.letter} ${right.text}", abs(right.letter / size - 1) < .06f && right.text == "We saw no one near us")
            assertTrue("as duas linhas do mesmo tamanho: ${found.box} ${right.box}", abs(found.box.h - right.box.h) <= 2)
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

    @Test fun `num balao so as letras saem, e as pontas e o desenho ficam`() {
        // Um balao de grito: as pontas do desenho entram no papel, bem perto do texto.
        val scream = page(Color(0x24, 0x12, 0x38), Color.BLACK, 28f, 700) { g ->
            g.color = Color.WHITE
            g.fillRect(40, 60, 660, 130)
            g.stroke = BasicStroke(3f)
            for (x in 70..640 step 60) for ((base, tip) in listOf(60 to 88, 190 to 154)) {
                val (xs, ys) = intArrayOf(x, x + 20, x + 40) to intArrayOf(base, tip, base)
                g.color = Color(0x24, 0x12, 0x38)
                g.fillPolygon(xs, ys, 3)
                g.color = Color.BLACK
                g.drawPolyline(xs, ys, 3)
            }
        }
        val block = scream.block
        block.look = Eye.look(scream.image, block)
        val box = block.box.inflate(24, 26)
        val mesh = Eye.behind(scream.image, box, block, listOf(box))
        assertEquals("o desenho volta inteiro", box.w to box.h, mesh.columns to mesh.rows)
        val text = block.box.inflate(block.lineHeight * 3 / 5, block.lineHeight / 6)
        for (y in box.y until box.bottom) for (x in box.x until box.right) {
            val at = y * scream.image.stride + x * 4
            val (now, was) = mesh.colors[(y - box.y) * box.w + x - box.x] to ((scream.image.data[at].toInt() and 255 shl 16) or (scream.image.data[at + 1].toInt() and 255 shl 8) or (scream.image.data[at + 2].toInt() and 255))
            if (x in text.x until text.right && y in text.y until text.bottom) assertTrue("letra em $x $y: %06x".format(now), apart(now, 0xFFFFFF) < 60)
            else assertTrue("ponta em $x $y: %06x era %06x".format(now, was), apart(now, was) < 6)
        }

        // Um balao redondo: os cantos da caixa sao o desenho em volta, e nada dele entra no papel.
        val round = page(Color(0x24, 0x12, 0x38), Color.BLACK, 28f, 700, "Wait here") { g ->
            g.color = Color.WHITE
            g.fillOval(50, 70, 240, 100)
            g.color = Color.BLACK
            g.stroke = BasicStroke(4f)
            g.drawOval(50, 70, 240, 100)
        }
        round.block.look = Eye.look(round.image, round.block)
        val whole = Box(54, 76, 232, 88)
        val bands = (whole.y until whole.bottom step 4).map { y ->
            val far = maxOf(Math.abs(y - 120), Math.abs(y + 4 - 120)) / 47.0
            val half = (116 * Math.sqrt(1 - far * far)).toInt() - 3
            Box(170 - half, y, 2 * half, 4)
        }
        val paper = Eye.behind(round.image, whole, round.block, bands)
        assertEquals("papel liso", listOf(1, 0xFFFFFF), listOf(paper.columns, paper.colors[0] and 0xFFFFFF))
    }

    @Test fun `por cima de uma faixa da cor da letra, a faixa continua ali`() {
        fun cup(g: Graphics2D) {
            g.color = Color(0x5A1408)
            g.fillRect(0, 0, 1200, 300)
            g.color = Color(0xF4EEE4)
            g.fillPolygon(intArrayOf(0, 1200, 1200, 0), intArrayOf(84, 60, 124, 148), 4)
        }
        for (size in listOf(28f, 40f)) {
            val page = page(Color.WHITE, Color.WHITE, size, 700, edge = Color(0x101214), extra = ::cup)
            page.block.look = Eye.look(page.image, page.block).let { Look(it.background, 0xFFFFFF, 0x101214, it.stem, it.room, it.inset) }
            val empty = page(Color.WHITE, Color.WHITE, size, 700, " ", extra = ::cup).image
            val box = page.block.box.inflate(20, 20)
            val mesh = Eye.behind(page.image, box, page.block)
            assertEquals("o desenho volta inteiro", box.w, mesh.columns)
            var off = 0
            for (y in 0 until box.h) for (x in 0 until box.w) {
                val at = (box.y + y) * empty.stride + (box.x + x) * 4
                if (apart(mesh.colors[y * box.w + x], (empty.data[at].toInt() and 255 shl 16) or (empty.data[at + 1].toInt() and 255 shl 8) or (empty.data[at + 2].toInt() and 255)) > 60) off++
            }
            assertTrue("${off * 100 / (box.w * box.h)}% longe do desenho, letra $size", off * 10 < box.w * box.h)
        }
    }

    @Test fun `embaixo do botao cada lado continua como era`() {
        // O canto de um balao embaixo do botao, com uma linha de letras que vai ate ele: o balao nao pode ganhar uma mordida da cor do
        // desenho, nem um risco da cor da letra. Era o que sobrava do lado do botao depois da traducao.
        val image = BufferedImage(600, 400, BufferedImage.TYPE_INT_RGB)
        val g = image.createGraphics()
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING, RenderingHints.VALUE_ANTIALIAS_ON)
        g.color = Color(0x6A5A50)
        g.fillRect(0, 0, 600, 400)
        g.color = Color(0xFFF4C9)
        g.fillRoundRect(60, 120, 440, 200, 90, 90)
        g.color = Color(0x3A2C12)
        g.font = Font(Font.SANS_SERIF, Font.BOLD, 38)
        val text = "trying to find the"
        val wide = g.fontMetrics.stringWidth(text)
        g.drawString(text, 446 - wide, 200)
        g.color = Color(0x0A5FE8)
        g.fillOval(445, 95, 110, 110)
        val page = pixels(image)
        val button = Box(440, 90, 120, 120)
        page.erase(button)
        fun at(x: Int, y: Int) = page.data.let { d -> (y * page.stride + x * 4).let { i -> intArrayOf(d.get(i).toInt() and 255, d.get(i + 1).toInt() and 255, d.get(i + 2).toInt() and 255) } }
        fun near(x: Int, y: Int, color: Int) = at(x, y).let { (r, g, b) -> maxOf(Math.abs(r - (color shr 16 and 255)), Math.abs(g - (color shr 8 and 255)), Math.abs(b - (color and 255))) < 12 }
        for (y in 150..196 step 2) for (x in 450..470 step 2) assertTrue("balao em $x $y", near(x, y, 0xFFF4C9))
        for (y in 100..200 step 4) for (x in 530..550 step 4) assertTrue("desenho em $x $y", near(x, y, 0x6A5A50))
        val line = Line(Box(446 - wide, 166, wide, 44), text)
        val block = Block(listOf(line), false).also { it.look = Eye.look(page, Block(listOf(line), false)) }
        val mesh = Eye.behind(page, Box(446 - wide, 160, wide + 16, 56), block)
        for (c in mesh.colors) assertTrue("fundo %06x".format(c and 0xFFFFFF), Math.abs((c shr 16 and 255) - 0xFF) < 16 && Math.abs((c and 255) - 0xC9) < 16)
    }
}
