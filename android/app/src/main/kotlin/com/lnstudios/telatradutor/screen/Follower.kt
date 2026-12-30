package com.lnstudios.telatradutor.screen

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.os.Handler
import android.os.SystemClock
import com.lnstudios.telatradutor.Painter
import com.lnstudios.telatradutor.Placed
import com.lnstudios.telatradutor.Placer
import com.lnstudios.telatradutor.read
import com.lnstudios.telatradutor.Reader
import com.lnstudios.telatradutor.blueFirst
import com.lnstudios.telatradutor.nucleo.Block
import com.lnstudios.telatradutor.nucleo.Book
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.Engine
import com.lnstudios.telatradutor.nucleo.Eye
import com.lnstudios.telatradutor.nucleo.LayoutOptions
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.nucleo.PageText
import com.lnstudios.telatradutor.nucleo.Pixels
import com.lnstudios.telatradutor.nucleo.ReadingException
import com.lnstudios.telatradutor.nucleo.Script
import com.lnstudios.telatradutor.nucleo.Shade
import com.lnstudios.telatradutor.nucleo.Shift
import com.lnstudios.telatradutor.nucleo.Stop
import com.lnstudios.telatradutor.nucleo.Stopped
import com.lnstudios.telatradutor.nucleo.TranslationException
import com.lnstudios.telatradutor.nucleo.Watcher
import com.lnstudios.telatradutor.turn
import java.io.IOException
import java.nio.Buffer
import java.nio.ByteBuffer
import java.util.concurrent.Executor
import kotlin.math.ceil
import kotlin.math.floor
import kotlin.math.roundToInt

/** Uma legenda desenhada, e o lugar dela na tela do aparelho. */
class Picture(val placed: Placed, val x: Int, val y: Int, val image: Bitmap)

/** O que a pessoa escolheu, copiado para a thread que olha a tela. */
data class Wanted(val source: String?, val target: String, val automatic: Boolean, val scale: Float)

/** O que fazer com o que foi lido. Tudo chega na thread das telas. */
interface Hands {
    /** [drawn], na thread das telas: elas acabaram de aparecer. */
    fun show(captions: List<Picture>, shade: Shade, touchable: Boolean, drawn: () -> Unit)
    /** Tira as legendas, e com [all] tambem o tom da tela; [done] quando elas ja nao saem mais na captura. */
    fun hide(all: Boolean, done: () -> Unit)
    fun busy(on: Boolean)
    /** A pessoa pediu, e nao havia o que traduzir. */
    fun empty()
    fun failed(problem: TranslationException)
    fun read(book: Book)
}

/**
 * Acompanha a tela: recebe os quadros da captura, decide quando ler (Watcher), le, traduz e entrega as legendas desenhadas. O que
 * demora corre em [work], um de cada vez; o resto, sempre na thread de [eyes].
 */
class Follower(private val context: Context, private val reader: Reader, private val engine: Engine, private val eyes: Handler, private val main: Handler, private val work: Executor, private val hands: Hands) {
    enum class Wish { Translate, Text }

    /** Uma copia da tela, para ler com calma enquanto ela segue mudando. */
    private class Page(val width: Int, val height: Int) {
        val pixels = Pixels(ByteBuffer.allocateDirect(width * height * 4), width, height, width * 4)
        val picture: Bitmap by lazy { Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888) }
        fun take(from: Pixels, button: Box) {
            // Como Buffer: no Android 8 os metodos de ByteBuffer com estes nomes ainda nao existem.
            val source = from.data.duplicate()
            val into = pixels.data
            (into as Buffer).clear()
            for (y in 0 until height) {
                (source as Buffer).limit(from.stride * y + width * 4)
                (source as Buffer).position(from.stride * y)
                into.put(source)
            }
            (into as Buffer).clear()
            // O nosso botao nao faz parte da pagina: sem apagar, o desenho dele seria lido como letra.
            pixels.erase(button)
            picture.copyPixelsFromBuffer(into.duplicate())
        }
    }

    private var width = 0
    private var height = 0

    /** Quantos pontos do aparelho valem um da captura. */
    private var factor = 1f
    private var density = 1f
    private var watcher = Watcher(1, 1)
    private var bars = emptyList<Box>()
    private var button = Box(0, 0, 0, 0)
    private val free = ArrayList<Page>()
    private var stop = Stop()
    private var captions = emptyList<Picture>()
    private var shade = Shade.None
    private var hiding = false

    /** Deixa de esperar o idioma que faltou a parte desta tela. */
    private var giveUp: () -> Unit = {}
    private var owed = false
    private var wish: Wish? = null
    private var latest: Pixels? = null
    private var signedAt = 0L

    /** Quanto a janela das legendas pode encobrir o que ha embaixo. */
    var opacity = 1f
    var wanted = Wanted(null, "pt-BR", true, 1f)

    /** A tela mudou de tamanho, ou e a primeira vez. */
    fun resize(width: Int, height: Int, factor: Float, density: Float) {
        this.width = width
        this.height = height
        this.factor = factor
        this.density = density
        latest = null
        free.clear()
        watcher = Watcher(width, height).apply { measured = { trace?.invoke("Shown: $it") } }
        ignore(bars, button)
        restart()
    }

    /** O que na tela nao e do aplicativo de baixo: as barras do Android e o nosso botao. Em pontos da captura. */
    fun ignore(bars: List<Box>, button: Box) {
        this.bars = bars
        this.button = button
        watcher.ignore(bars + button)
    }

    /** Larga tudo, ate o que a pessoa pediu, e comeca de novo com a tela de agora. */
    fun restart() {
        wish = null
        eyes.removeCallbacks(asked)
        clear(true)
        watcher.reset(now())
        plan()
    }

    /** A pessoa pediu agora. [settle]: um menu nosso esta saindo da tela, espera ele sumir. */
    fun ask(what: Wish, settle: Boolean) {
        wish = what
        clear()
        watcher.reset(now())
        eyes.removeCallbacks(asked)
        busy(true)
        if (settle || latest == null) eyes.postDelayed(asked, if (settle) 260 else 120) else read(false)
    }
    private val asked = object : Runnable {
        private var tries = 0
        override fun run() {
            if (latest == null && tries++ < 20) { eyes.postDelayed(this, 60); return }
            tries = 0
            if (latest != null) return read(false)
            // O Android nao mandou a tela: melhor dizer que nada foi lido do que deixar o botao girando.
            wish = null
            busy(false)
            main.post { hands.empty() }
        }
    }

    private fun clear(all: Boolean = false) {
        giveUp()
        stop.stop()
        stop = Stop()
        owed = false
        busy(false)
        if (captions.isEmpty() && !(all && shade != Shade.None)) return
        captions = emptyList()
        if (all) shade = Shade.None
        hiding = true
        main.post { hands.hide(all) { eyes.post { hiding = false; if (owed) { owed = false; read(false) } } } }
    }

    /** O quadro mais novo. Vale ate o proximo: quem chama so o solta depois. */
    fun frame(pixels: Pixels) {
        if (pixels.width != width || pixels.height != height) return
        latest = pixels
        if (!wanted.automatic) return
        val now = now()
        eyes.removeCallbacks(sign)
        // Um video a 60 quadros por segundo nao precisa de 60 olhadas.
        if (now - signedAt >= PACE) sign.run() else eyes.postAtTime(sign, signedAt + PACE)
    }

    /** O Android disse que algo rolou: as legendas saem sem esperar o proximo quadro. */
    fun moved() { if (wanted.automatic && (captions.isNotEmpty() || !stop.stopped)) act(watcher.moved(now())) }

    /** A captura parou: o ultimo quadro ja nao vale. */
    fun blind() { latest = null; eyes.removeCallbacks(sign); eyes.removeCallbacks(tick) }

    private val sign = Runnable {
        val pixels = latest ?: return@Runnable
        signedAt = now()
        val signature = ByteArray(Eye.signatureSize(width, height, Watcher.CELL))
        Eye.sign(pixels, Watcher.CELL, signature)
        act(watcher.frame(signature, signedAt))
    }
    private val tick = Runnable { if (wanted.automatic) act(watcher.tick(now())) }

    private fun plan() {
        eyes.removeCallbacks(tick)
        if (watcher.wakeAt != Long.MAX_VALUE) eyes.postAtTime(tick, watcher.wakeAt)
    }

    private fun act(order: Watcher.Order) {
        if (order != Watcher.Order.Nothing) trace?.invoke("$order: ${watcher.why}")
        when (order) {
            Watcher.Order.Nothing -> {}
            Watcher.Order.Hide -> clear()
            Watcher.Order.Read -> if (hiding) owed = true else read(false)
            Watcher.Order.Around -> read(true)
        }
        plan()
    }

    private fun read(around: Boolean) {
        val from = latest ?: return
        giveUp()
        stop.stop()
        val mine = Stop()
        stop = mine
        val page = free.removeLastOrNull() ?: Page(width, height)
        page.take(from, button)
        val what = wish ?: Wish.Translate
        val asked = wish != null
        wish = null
        val kept = if (around) captions else emptyList()
        val choice = wanted
        val job = Job(page, mine, what, asked, kept, choice, bars, button, factor, density, opacity, shade)
        if (asked) busy(true)
        work.execute {
            try { if (!mine.stopped) job.run() } catch (_: Stopped) {
            } catch (e: TranslationException) { finish(mine) { main.post { hands.failed(e) } }
            } catch (_: IOException) { finish(mine) { if (asked) main.post { hands.empty() } }
            } finally { eyes.post { if (page.width == width && page.height == height && free.size < 2) free += page } }
        }
    }

    private fun finish(mine: Stop, action: () -> Unit) = eyes.post {
        if (mine.stopped || stop !== mine) return@post
        busy(false)
        // Sem legendas novas, o que estava na tela continua valendo.
        watcher.shown(captions.map { it.placed.caption.box }, false, now())
        watcher.drawn(now())
        plan()
        action()
    }

    private var working = false
    private fun busy(on: Boolean) { if (working != on) { working = on; main.post { hands.busy(on) } } }

    /** So da thread do trabalho. */
    private var points = ByteBuffer.allocateDirect(0)

    private inner class Job(val page: Page, val stop: Stop, val what: Wish, val asked: Boolean, val kept: List<Picture>, val choice: Wanted, val bars: List<Box>, val button: Box, val factor: Float, val density: Float, val opacity: Float, val was: Shade) {
        private val area = Box(0, 0, page.width, page.height)
        private val began = now()

        fun run() {
            if (dark()) refuse()
            // So aparece se demorar: na maioria das telas a resposta chega antes.
            val slow = Runnable { if (!stop.stopped) busy(true) }
            eyes.postDelayed(slow, 450)
            try { read() } finally { eyes.removeCallbacks(slow) }
        }

        /**
         * Um aplicativo que proibe a captura chega preto, com as barras do Android por cima. Preto de verdade, sem um ponto aceso: ate a
         * pagina mais escura tem uma letra.
         */
        private fun dark(): Boolean {
            val data = page.pixels.data
            val hidden = bars + button
            var seen = 0
            var lit = 0
            for (y in DARK_STEP / 2 until page.height step DARK_STEP) for (x in DARK_STEP / 2 until page.width step DARK_STEP) {
                if (hidden.any { x >= it.x && x < it.right && y >= it.y && y < it.bottom }) continue
                seen++
                val at = y * page.pixels.stride + x * 4
                if (data.get(at).toInt() or data.get(at + 1).toInt() or data.get(at + 2).toInt() != 0) lit++
            }
            return lit * 500 < seen
        }

        private fun refuse(): Nothing {
            // Um aplicativo que esta abrindo tambem fica preto um instante. Se a tela mudar, esta leitura para aqui.
            if (!asked) repeat(30) { Thread.sleep(50); stop.check() }
            throw TranslationException("Este aplicativo não deixa a tela dele ser lida. Abra a mesma página no navegador e eu traduzo por lá.")
        }

        private fun read() {
            val lines = reader.read(page.picture, page.pixels, choice.source).filter(::counts)
            val read = now()
            stop.check()
            if (what == Wish.Text) {
                val book = try { PageText.read(lines, "Texto da tela") } catch (_: ReadingException) { null }
                finish(stop) { main.post { if (book != null) hands.read(book) else hands.empty() } }
                return
            }
            val placer = Placer(context, engine)
            val blocks = placer.blocks(lines, choice.target)
            // O que ja esta traduzido na tela ocupa lugar, e nada mais.
            val taken = kept.map { Block(listOf(Line(it.placed.caption.box, "x")), false) }
            val placed = placer.place(page.pixels, area, blocks + taken, choice.source, choice.target, options(), stop, obstacles = taken.toSet())
            val right = Script.isRightToLeft(choice.target)
            val placedAt = now()
            // Pedida com um toque, a tela fica parada embaixo ate outro toque: a legenda pode ser opaca. Sozinha, ela deixa o dedo passar.
            val through = if (choice.automatic) opacity else 1f
            // No meio de uma pagina ja traduzida o tom nao muda.
            val shade = if (through >= 1f) Shade.None else if (kept.isNotEmpty()) was else was.next(placed.mapNotNull { p -> p.caption.block.look?.let { it to p.caption.box.area } }, through)
            val painter = Painter(context)
            val new = placed.map { stop.check(); draw(painter, it, right, through, shade) }
            val drawn = now()
            stop.check()
            eyes.post {
                if (stop.stopped || this@Follower.stop !== stop) return@post
                busy(false)
                captions = kept + new
                val shift = if (shade != was) Shift(was, shade, through) else null
                this@Follower.shade = shade
                watcher.shown(captions.map { it.placed.caption.box }, new.isNotEmpty(), now(), shift, promised = new.isNotEmpty() && through < 1f)
                // Chegou o idioma, e a tela ainda e esta: le so o que ficou faltando.
                if (placer.lacking.isNotEmpty()) giveUp = engine.packs.await(placer.lacking) { eyes.post { if (this@Follower.stop === stop && !stop.stopped) read(true) } }
                if (new.isEmpty()) watcher.drawn(now())
                plan()
                val all = captions
                main.post {
                    if (stop.stopped) return@post
                    if (new.isNotEmpty()) hands.show(all, shade, !choice.automatic) { eyes.post { if (this@Follower.stop === stop) { watcher.drawn(now()); plan() } } } else if (asked) hands.empty()
                    timed?.invoke(Times(read - began, placedAt - read, drawn - placedAt, now(), new.map { it.placed.caption.block.text to it.placed.caption.text }))
                }
            }
            if (new.isEmpty() || through >= 1f) return
            // Com elas ja a caminho da tela: como ela deve ficar, para notar se a pagina virar antes de elas acabarem de aparecer.
            stop.check()
            val signature = expected(new, through, shade)
            eyes.post { if (this@Follower.stop === stop && !stop.stopped) { watcher.expect(signature, now()); plan() } }
        }

        private fun expected(new: List<Picture>, through: Float, shade: Shade): ByteArray {
            Eye.tone(page.pixels, through, was, shade)
            for (picture in new) Eye.lay(page.pixels, pointsOf(picture.image), picture.x, picture.y, picture.image.width, picture.image.height, factor, through, shade)
            return ByteArray(Eye.signatureSize(page.width, page.height, Watcher.CELL)).also { Eye.sign(page.pixels, Watcher.CELL, it) }
        }

        /** Os pontos de uma legenda, em RGBA. Valem ate a proxima chamada: a memoria e sempre a mesma. */
        private fun pointsOf(image: Bitmap): ByteBuffer {
            val need = image.width * image.height * 4
            if (points.capacity() < need) points = ByteBuffer.allocateDirect(need)
            (points as Buffer).clear()
            image.copyPixelsToBuffer(points)
            (points as Buffer).flip()
            if (blueFirst) turn(points)
            return points
        }

        private fun counts(line: Line): Boolean {
            val box = line.box
            if (box.h < 9 && box.w < 9) return false
            if (bars.any { it.contains(box.centerX, box.centerY) } || button.contains(box.centerX, box.centerY)) return false
            return kept.none { it.placed.caption.box.intersects(box) }
        }

        private fun options() = (density / factor).let { LayoutOptions(choice.scale, smallest = 10.5f * it, largest = 220 * it, comfortable = (300 * it).roundToInt()) }

        /** Desenha na medida do aparelho, mesmo que a captura seja menor: a letra fica nitida. */
        private fun draw(painter: Painter, placed: Placed, right: Boolean, through: Float, shade: Shade): Picture {
            val box = placed.caption.box
            val x = floor(box.x * factor).toInt()
            val y = floor(box.y * factor).toInt()
            val w = (ceil(box.right * factor).toInt() - x).coerceAtLeast(1)
            val h = (ceil(box.bottom * factor).toInt() - y).coerceAtLeast(1)
            val image = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
            val canvas = Canvas(image)
            canvas.translate(-x.toFloat(), -y.toFloat())
            canvas.scale(factor, factor)
            painter.draw(canvas, placed, right)
            if (through < 1f) {
                val points = pointsOf(image)
                Eye.veil(page.pixels, box, points, w, h, through, was, shade)
                if (blueFirst) turn(points)
                (points as Buffer).rewind()
                image.copyPixelsFromBuffer(points)
            }
            return Picture(placed, x, y, image)
        }
    }

    private fun now() = SystemClock.uptimeMillis()

    /** Quanto durou uma leitura, em milesimos: ler, traduzir e encaixar, desenhar; e a hora em que ficou pronta. */
    class Times(val read: Long, val place: Long, val draw: Long, val at: Long, val texts: List<Pair<String, String>>)

    companion object {
        private const val PACE = 30L
        private const val DARK_STEP = 9

        /** Para medir. Fora das provas ninguem ouve. */
        @Volatile var timed: ((Times) -> Unit)? = null
        @Volatile var trace: ((String) -> Unit)? = null
    }
}
