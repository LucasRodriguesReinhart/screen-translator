package com.lnstudios.telatradutor

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.Eye
import com.lnstudios.telatradutor.nucleo.Ink
import com.lnstudios.telatradutor.nucleo.LayoutOptions
import com.lnstudios.telatradutor.nucleo.Look
import com.lnstudios.telatradutor.nucleo.Stop
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File
import kotlin.math.hypot

/**
 * Paginas como as que se le no celular (tools/paginas), com o que o leitor do Google viu nelas num Android de verdade (LeituraTest):
 * cada balao tem de sair traduzido inteiro, numa legenda so, em cima do original.
 */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "w393dp-h852dp-xxhdpi")
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class PaginasTest {
    private val pages = File(System.getProperty("paginas") ?: "src/androidTest/assets/paginas")

    private class Wanted(val text: String, val box: Box, val kind: String)

    private fun lines(name: String) = File(pages, "leituras.txt").readLines().map { it.split('|', limit = 8) }.filter { it[0] == name && it[2] != "tempo" }.map { p ->
        val b = p[3].split(',').map { it.toInt() }
        val c = p[4].split(',').map { it.toFloat() }
        Ink.seen(Box(b[0], b[1], b[2], b[3]), hypot(c[0] - c[6], c[1] - c[7]), p[5].toFloat(), p[7], p[6].toFloat(), p[2].toInt())
    }.filterNotNull()

    private fun letters(text: String) = text.lowercase().filter { it.isLetterOrDigit() }
    private fun near(a: String, b: String): Double {
        val (x, y) = letters(a) to letters(b)
        fun grams(s: String) = (0..s.length - 3).map { s.substring(it, it + 3) }.toSet()
        if (x == y) return 1.0
        val (p, q) = grams(x) to grams(y)
        return if (p.isEmpty() || q.isEmpty()) .0 else 2.0 * p.intersect(q).size / (p.size + q.size)
    }

    @Before fun start() { assumeTrue(Palco.hasPack); Palco.install() }

    @Test fun `todo balao sai traduzido e no lugar`() {
        val truth = JSONObject(File(pages, "verdade.json").readText())
        val wrong = ArrayList<String>()
        val known = File(pages, "leituras.txt").readLines().map { it.substringBefore(".jpg") }.toSet()
        for (name in truth.keys().asSequence().sorted().filter(known::contains)) {
            val picture = BitmapFactory.decodeFile(File(pages, "$name.jpg").path).copy(Bitmap.Config.ARGB_8888, true)
            val pixels = pixelsOf(picture)
            val placer = Placer(Palco.app, Palco.app.engine)
            Palco.app.engine.forget()
            val area = Box(0, 0, picture.width, picture.height)
            val read = Eye.balloons(pixels, Ink.fit(pixels, lines("$name.jpg")))
            for (line in read) println("LINHA $name ${line.box.x},${line.box.y} ${line.box.w}x${line.box.h} letra ${line.letter} balao ${line.balloon?.let { "${System.identityHashCode(it) % 1000} ${it.fill}" }} ${line.text}")
            val placed = placer.place(pixels, area, placer.blocks(read, "pt-BR"), null, "pt-BR", LayoutOptions(1f, smallest = 31f, largest = 660f, comfortable = 900), Stop())
            for (one in placed) one.caption.block.look?.let { println("OLHAR $name fundo %06x letra %06x contorno %x ${one.caption.weight} ${one.caption.fontPx} ${one.caption.block.text}".format(it.background, it.foreground, it.outline)) }
            val seen = picture.copy(Bitmap.Config.ARGB_8888, true)
            val painter = Painter(Palco.app)
            placed.forEach { painter.draw(Canvas(seen), it, false) }
            Palco.save("pagina-$name", seen)
            val list = truth.getJSONArray(name)
            for (i in 0 until list.length()) {
                val item = list.getJSONObject(i)
                val b = item.getJSONArray("box")
                val box = Box(b.getInt(0), b.getInt(1), b.getInt(2), b.getInt(3))
                val kind = item.getString("kind")
                val text = item.getString("text")
                if (text == "BOOM!") {
                    val shout = placed.single { it.caption.block.text == text }.caption
                    val color = shout.block.look!!.foreground
                    assertTrue("a cor do efeito sonoro: %06x".format(color), color shr 16 > 220 && (color shr 8 and 255) > 180 && (color and 255) < 110)
                    assertEquals("a letra dele", Look.SHOUT, shout.weight)
                }
                if (kind == "som" || kind == "grito") placed.firstOrNull { near(it.caption.block.text, text) > .8 }?.caption?.box?.let { assertTrue("nada do original aparece em volta de \"$text\": $it, $box", it.contains(box)) }
                if (kind == "menu" || kind == "url" || kind == "som") continue
                val here = placed.maxByOrNull { near(it.caption.block.text, text) }?.takeIf { near(it.caption.block.text, text) > .3 }
                val why = when {
                    here == null -> "sem traducao"
                    // Letra pequena e inclinada de comentario: o leitor troca uma letra ou outra, e ainda da para entender.
                    near(here.caption.block.text, text) < (if (kind == "aparte") .7 else .8) -> "partido ou misturado: ${here.caption.block.text}"
                    here.caption.box.intersect(box).area < box.area * .7 -> "fora do lugar: ${here.caption.box} em vez de $box"
                    else -> null
                }
                println("${if (why == null) "ok  " else "FALTA"} $name [$kind] $text -> ${here?.caption?.text} ${why ?: ""}")
                if (why != null) wrong += "$name: $text: $why"
            }
        }
        assertEquals(wrong.joinToString("\n"), 0, wrong.size)
    }
}
