package com.lnstudios.telatradutor

import android.app.Activity
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.HardwareRenderer
import android.graphics.Insets
import android.graphics.Paint
import android.graphics.PixelFormat
import android.graphics.RectF
import android.graphics.RenderNode
import android.graphics.Typeface
import android.media.ImageReader
import android.view.View
import android.view.WindowInsets
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.Ink
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.ui.Fonts
import com.lnstudios.telatradutor.ui.dp
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import java.io.File
import java.time.Duration
import kotlin.math.roundToInt

/** O que os testes de tela tem em comum: esperar, fotografar e inventar paginas. */
object Palco {
    private val folder = File(System.getProperty("telas") ?: "build/telas").apply { mkdirs() }
    val app get() = RuntimeEnvironment.getApplication() as App

    /** O par ingles-portugues de verdade, se o teste o recebeu. */
    val hasPack get() = File(System.getProperty("idiomas") ?: "-", "en-pt").isDirectory
    fun install() {
        val from = File(System.getProperty("idiomas") ?: return, "en-pt")
        if (from.isDirectory) from.copyRecursively(File(app.filesDir, "idiomas/en-pt"), overwrite = true)
    }

    fun pass(ms: Long = 1000) = shadowOf(android.os.Looper.getMainLooper()).idleFor(Duration.ofMillis(ms))

    /** Espera o trabalho das outras threads, sem parar o relogio da tela. */
    fun await(what: String, ready: () -> Boolean) {
        val until = System.nanoTime() + 60_000_000_000
        while (!ready()) {
            check(System.nanoTime() < until) { "nao aconteceu: $what" }
            Thread.sleep(10)
            pass(20)
        }
    }

    /** As barras do Android de um aparelho com camera na tela. */
    fun bars(view: View, keyboard: Int = 0) {
        val insets = WindowInsets.Builder().setInsets(WindowInsets.Type.statusBars(), Insets.of(0, view.dp(36), 0, 0)).setInsets(WindowInsets.Type.navigationBars(), Insets.of(0, 0, 0, view.dp(20)))
            .setInsets(WindowInsets.Type.ime(), Insets.of(0, 0, 0, view.dp(keyboard))).build()
        view.dispatchApplyWindowInsets(insets)
        pass(50)
    }

    /** Desenha como o aparelho desenha: com os cantos cortados, as sombras e o vidro, que so existem no caminho da placa de video. */
    fun picture(view: View): Bitmap {
        ImageReader.newInstance(view.width, view.height, PixelFormat.RGBA_8888, 1).use { reader ->
            val node = RenderNode("foto").apply { setPosition(0, 0, view.width, view.height) }
            view.draw(node.beginRecording())
            node.endRecording()
            val renderer = HardwareRenderer()
            renderer.setSurface(reader.surface)
            renderer.setContentRoot(node)
            // De onde vem a luz das sombras, como numa janela de verdade.
            renderer.setLightSourceGeometry(view.width / 2f, 0f, view.dp(500).toFloat(), view.dp(800).toFloat())
            renderer.setLightSourceAlpha(.04f, .12f)
            renderer.createRenderRequest().setWaitForPresent(true).syncAndDraw()
            val image = reader.acquireNextImage()
            val plane = image.planes[0]
            val wide = Bitmap.createBitmap(plane.rowStride / plane.pixelStride, view.height, Bitmap.Config.ARGB_8888).apply { copyPixelsFromBuffer(plane.buffer) }
            image.close()
            renderer.destroy()
            return if (wide.width == view.width) wide else Bitmap.createBitmap(wide, 0, 0, view.width, view.height)
        }
    }
    fun save(name: String, picture: Bitmap) = File(folder, "$name.png").outputStream().use { picture.compress(Bitmap.CompressFormat.PNG, 100, it) }
    fun shot(name: String, window: Activity) = save(name, picture(window.window.decorView))

    /** Toca no que tem este texto. */
    fun press(root: View, text: String): Boolean {
        fun find(view: View): View? = when {
            view is android.widget.TextView && view.isShown && view.text.toString() == text -> view
            view is android.view.ViewGroup -> (view.childCount - 1 downTo 0).firstNotNullOfOrNull { find(view.getChildAt(it)) }
            else -> null
        }
        var view: View? = find(root) ?: return false
        while (view != null && !view.isClickable) view = view.parent as? View
        return view?.performClick() ?: false
    }

    /** Um texto numa pagina, e as linhas que o leitor de texto devolveria. */
    class Paper(val picture: Bitmap, val lines: List<Line>)

    class Text(val text: String, val x: Float, val y: Float, val size: Float, val weight: Int = 400, val color: Int = 0xFF17171B.toInt(), val width: Float = 900f, val center: Boolean = false, val face: Typeface? = null)

    fun paper(width: Int, height: Int, texts: List<Text>, back: (Canvas) -> Unit): Paper {
        val picture = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(picture)
        back(canvas)
        val lines = ArrayList<Line>()
        for ((group, t) in texts.withIndex()) {
            val pen = Paint(Paint.ANTI_ALIAS_FLAG).apply { textSize = t.size; color = t.color; typeface = t.face ?: Fonts.of(app, t.weight) }
            var y = t.y
            val words = t.text.split(' ')
            var at = 0
            while (at < words.size) {
                var line = words[at++]
                while (at < words.size && pen.measureText("$line ${words[at]}") <= t.width) line += " " + words[at++]
                val wide = pen.measureText(line)
                val x = if (t.center) t.x + (t.width - wide) / 2 else t.x
                canvas.drawText(line, x, y, pen)
                // Justa na tinta, como a do leitor de texto de verdade.
                val ink = android.graphics.Rect().also { pen.getTextBounds(line, 0, line.length, it) }
                lines += Line(Box((x + ink.left).roundToInt(), (y + ink.top).roundToInt(), ink.width(), ink.height()), line, .95f, false, group, tight = true)
                y += t.size * 1.45f
            }
        }
        return Paper(picture, lines)
    }

    /** Uma pagina de quadrinho: balao, caixa de narracao e um letreiro colorido. */
    fun comic(): Paper = paper(1080, 1500, listOf(
        Text("Where have you been? I looked for you all night!", 120f, 210f, 40f, 700, width = 420f, center = true),
        Text("The harbour lights went out one by one.", 80f, 700f, 38f, 400, 0xFF3A2A10.toInt(), 560f),
        Text("I was trying to find the old map.", 560f, 1080f, 40f, 700, width = 400f, center = true),
        Text("NO ENTRY", 640f, 520f, 60f, 700, -1, 400f))) { canvas ->
        val p = Paint(Paint.ANTI_ALIAS_FLAG)
        p.shader = android.graphics.LinearGradient(0f, 0f, 0f, 1500f, 0xFF27466F.toInt(), 0xFFD98A4B.toInt(), android.graphics.Shader.TileMode.CLAMP)
        canvas.drawRect(0f, 0f, 1080f, 1500f, p)
        p.shader = null
        p.color = -1
        canvas.drawOval(60f, 60f, 600f, 430f, p)
        canvas.drawOval(500f, 930f, 1020f, 1260f, p)
        p.color = 0xFFFFE9B0.toInt()
        canvas.drawRect(50f, 640f, 680f, 790f, p)
        p.color = 0xFFC62828.toInt()
        canvas.drawRoundRect(RectF(600f, 440f, 1010f, 560f), 20f, 20f, p)
    }

    /** Um artigo num navegador. [turned]: a pagina seguinte dele, com tudo nos mesmos lugares. */
    fun article(dark: Boolean = false, turned: Boolean = false): Paper {
        val ink = if (dark) 0xFFE8E8EA.toInt() else 0xFF1B1B1F.toInt()
        return paper(1080, 2340, listOf(
            Text(if (turned) "What the Old Captain Remembered" else "The Lighthouse Keeper's Daughter", 60f, 330f, 66f, 700, ink, 940f),
            Text("By Eleanor Marsh, 12 minute read", 60f, 520f, 36f, 400, if (dark) 0xFFA0A0A8.toInt() else 0xFF6B6B74.toInt(), 940f),
            Text(if (turned) "The captain opened the wooden box slowly, as if something inside could still wake up. There were three coins, a broken compass and a photograph of a woman standing on the pier." else "Every evening, just before the sun touched the water, Clara climbed the hundred and twelve steps to light the lamp. Her father had done it for thirty years, and his father before him.", 60f, 640f, 44f, 400, ink, 940f, face = Typeface.SERIF),
            Text(if (turned) "He asked her where she had found it. Nobody had seen that ship since the war, and the harbour master had sworn that every map of the bay was burned." else "She never complained. The sea was her library, and the ships that passed were the pages she turned, one after another, dreaming of the places they had seen.", 60f, 1080f, 44f, 400, ink, 940f, face = Typeface.SERIF),
            Text("Subscribe to keep reading", 270f, 1560f, 42f, 600, -1, 540f, center = true),
            Text(if (turned) "Clara looked at the water for a long time before she answered him, and then she smiled." else "One winter night a letter arrived, written in a language nobody on the island could read.", 60f, 1740f, 44f, 400, ink, 940f, face = Typeface.SERIF))) { canvas ->
            canvas.drawColor(if (dark) 0xFF121214.toInt() else Color.WHITE)
            val p = Paint(Paint.ANTI_ALIAS_FLAG)
            p.color = if (dark) 0xFF2A2A2E.toInt() else 0xFFF0F0F3.toInt()
            canvas.drawRoundRect(60f, 110f, 1020f, 200f, 45f, 45f, p)
            p.color = 0xFF1E7A4C.toInt()
            canvas.drawRoundRect(240f, 1490f, 840f, 1600f, 55f, 55f, p)
        }
    }
}

/** Le o que o teste desenhou. */
class PaperReader(private val lines: List<Line>) : Reader {
    override fun read(picture: Bitmap, language: String?) = lines
    override fun close() {}
}
