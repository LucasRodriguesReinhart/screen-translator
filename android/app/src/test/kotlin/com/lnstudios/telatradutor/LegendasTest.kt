package com.lnstudios.telatradutor

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.os.Handler
import android.os.Looper
import com.lnstudios.telatradutor.nucleo.Book
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.nucleo.Pixels
import com.lnstudios.telatradutor.nucleo.Shade
import com.lnstudios.telatradutor.nucleo.TranslationException
import com.lnstudios.telatradutor.screen.Bubble
import com.lnstudios.telatradutor.screen.Follower
import com.lnstudios.telatradutor.screen.Hands
import com.lnstudios.telatradutor.screen.Menu
import com.lnstudios.telatradutor.screen.Picture
import com.lnstudios.telatradutor.screen.ScreenMenu
import com.lnstudios.telatradutor.screen.Wanted
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.nio.ByteBuffer
import java.util.concurrent.Executors
import kotlin.math.abs

/** A traducao da tela de ponta a ponta, sem o Android em volta: quadros entram, legendas saem no lugar certo. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "w393dp-h852dp-xxhdpi")
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class LegendasTest {
    private val app get() = Palco.app
    private val main = Handler(Looper.getMainLooper())
    private val work = Executors.newSingleThreadExecutor()

    /** O que esta por cima da tela. */
    private inner class Screen(var paper: Palco.Paper, val opacity: Float) : Hands, Reader {
        var captions = emptyList<Picture>()
        var shade = Shade.None
        var hidden = 0
        var reads = 0

        /** Num aparelho lento, as legendas chegam na captura aos poucos: quanto delas ja chegou. */
        var share = 1f
        var slow = false
        private var before = Shade.None
        private var old = emptySet<Picture>()
        var nothing = 0
        var book: Book? = null
        // Aqui a thread das telas faz tambem o papel da que olha: o relogio do teste e um so.
        val follower = Follower(app, this, app.engine, main, main, work, this)

        init {
            follower.opacity = opacity
            follower.wanted = Wanted(null, "pt-BR", true, 1f)
            follower.resize(paper.picture.width, paper.picture.height, 1f, 3f)
        }

        override fun show(captions: List<Picture>, shade: Shade, touchable: Boolean, drawn: () -> Unit) {
            before = this.shade
            old = this.captions.toSet()
            this.captions = captions
            this.shade = shade
            if (slow) share = 0f
            frame()
            drawn()
        }
        override fun hide(all: Boolean, done: () -> Unit) { captions = emptyList(); if (all) shade = Shade.None; hidden++; frame(); done() }
        override fun busy(on: Boolean) {}
        override fun empty() { nothing++ }
        var failure: TranslationException? = null
        override fun failed(problem: TranslationException) { failure = problem }
        override fun read(book: Book) { this.book = book }
        override fun read(picture: Bitmap, language: String?): List<Line> { reads++; return paper.lines }
        override fun close() {}

        /** O que se ve: a tela com as legendas, somadas como o Android soma. */
        fun seen(): Bitmap {
            val whole = paper.picture.copy(Bitmap.Config.ARGB_8888, true)
            val window = Bitmap.createBitmap(whole.width, whole.height, Bitmap.Config.ARGB_8888)
            Canvas(window).apply {
                drawColor(Color.argb(Math.round((before.alpha + (shade.alpha - before.alpha) * share) * 255), shade.color, shade.color, shade.color))
                captions.forEach { drawBitmap(it.image, it.x.toFloat(), it.y.toFloat(), android.graphics.Paint().apply { alpha = if (it in old) 255 else (share * 255).toInt() }) }
            }
            Canvas(whole).drawBitmap(window, 0f, 0f, android.graphics.Paint().apply { alpha = Math.round(opacity * 255) })
            return whole
        }

        fun frame() = follower.frame(pixelsOf(seen()))
    }

    @Before fun start() {
    }

    private fun follow(name: String, paper: Palco.Paper, opacity: Float): Screen {
        val screen = Screen(paper, opacity)
        screen.frame()
        Palco.await("as legendas") { screen.captions.isNotEmpty() }
        Palco.pass(500)
        screen.failure?.let { throw it }
        Palco.save(name, screen.seen())
        return screen
    }

    @Test fun `a pagina de um artigo, no claro e no escuro, com e sem o limite do Android`() {
        for (dark in listOf(false, true)) for (opacity in listOf(.8f, .92f, 1f)) {
            val screen = follow("artigo-${if (dark) "escuro" else "claro"}-${(opacity * 100).toInt()}", Palco.article(dark), opacity)
            assertEquals(6, screen.captions.size)
            assertEquals(1, screen.reads)
            // As legendas na propria captura nao contam como novidade.
            repeat(5) { Palco.pass(400); screen.frame() }
            assertEquals(1, screen.reads)
            assertEquals(0, screen.hidden)
        }
    }

    @Test fun `aplicativo que nao deixa ler a tela - diz isso, em vez de ficar calado`() {
        val black = Bitmap.createBitmap(1080, 2340, Bitmap.Config.ARGB_8888).also { Canvas(it).drawColor(Color.BLACK) }
        // As barras do Android continuam aparecendo por cima do preto.
        Canvas(black).drawRect(30f, 20f, 300f, 60f, android.graphics.Paint().apply { color = Color.WHITE })
        val screen = Screen(Palco.Paper(black, emptyList()), .8f)
        screen.follower.ignore(listOf(Box(0, 0, 1080, 80)), Box(0, 0, 0, 0))
        screen.frame()
        Palco.await("o aviso") { screen.failure != null }
        assertTrue(screen.failure!!.message!!, "navegador" in screen.failure!!.message!!)
        assertEquals("nem tenta ler", 0, screen.reads)
        // Um aplicativo que so estava abrindo nao leva o aviso.
        val opening = Screen(Palco.Paper(black, emptyList()), .8f)
        opening.frame()
        Palco.pass(700)
        opening.paper = Palco.article(dark = true)
        opening.frame()
        Palco.await("as legendas") { opening.captions.isNotEmpty() }
        assertEquals(null, opening.failure)
    }

    @Test fun `um quadrinho`() { follow("quadrinho-80", Palco.comic(), .8f) }

    @Test fun `rolar esconde na hora, e parar traduz de novo`() {
        val screen = follow("rolar-antes", Palco.article(), .8f)
        screen.paper = Palco.comic().let { page ->
            // Outra pagina do mesmo tamanho.
            val tall = Bitmap.createBitmap(1080, 2340, Bitmap.Config.ARGB_8888).also { Canvas(it).apply { drawColor(Color.WHITE); drawBitmap(page.picture, 0f, 0f, null) } }
            Palco.Paper(tall, page.lines)
        }
        screen.frame()
        // Some antes de a pagina nova ser lida: 30 ms num computador livre, mais com outras provas rodando junto.
        Palco.await("as legendas somem") { screen.hidden == 1 }
        assertTrue(screen.captions.isEmpty())
        assertEquals(1, screen.reads)
        Palco.await("a pagina nova") { screen.captions.isNotEmpty() }
        assertEquals(2, screen.reads)
        assertTrue(screen.captions.any { "porto" in it.placed.caption.text })
    }

    @Test fun `virar a pagina enquanto as legendas ainda aparecem nao deixa a traducao velha`() {
        for (opacity in listOf(.8f, .92f, .96f)) for (dark in listOf(false, true)) {
            val screen = Screen(Palco.article(dark), opacity)
            screen.frame()
            Palco.await("as legendas") { screen.captions.isNotEmpty() }
            // Tudo nos mesmos lugares: quase nada muda fora das legendas.
            screen.paper = Palco.article(dark, turned = true)
            screen.frame()
            Palco.await("a pagina nova, $opacity $dark") { screen.captions.any { "capitão" in it.placed.caption.text.lowercase() } }
            Palco.pass(500)
            assertEquals(6, screen.captions.size)
            repeat(5) { Palco.pass(400); screen.frame() }
            assertEquals("uma leitura para cada pagina", 2, screen.reads)
            assertEquals(1, screen.hidden)
        }
    }

    @Test fun `num aparelho lento as legendas chegam aos poucos e nao piscam`() {
        for (opacity in listOf(.8f, .92f, .96f)) for (dark in listOf(false, true)) for (gap in listOf(50L, 90L)) {
            val screen = Screen(Palco.article(dark), opacity)
            screen.slow = true
            fun arrive() = listOf(.25f, .5f, .7f, .85f, .94f, .98f, 1f).forEach { Palco.pass(gap); screen.share = it; screen.frame() }
            screen.frame()
            Palco.await("as legendas") { screen.captions.isNotEmpty() }
            arrive()
            repeat(5) { Palco.pass(400); screen.frame() }
            assertEquals("$opacity $dark, um quadro a cada $gap ms", 0, screen.hidden)
            assertEquals(1, screen.reads)
            // Outra pagina, com o tom ja na tela.
            screen.paper = Palco.article(dark, turned = true)
            screen.frame()
            Palco.await("a pagina nova") { screen.captions.any { "capitão" in it.placed.caption.text.lowercase() } }
            arrive()
            repeat(5) { Palco.pass(400); screen.frame() }
            assertEquals("a pagina nova, $opacity $dark, um quadro a cada $gap ms", 1, screen.hidden)
            assertEquals(2, screen.reads)
        }
    }

    @Test fun `num aparelho lento a traducao de um quadrinho tambem nao pisca`() {
        for (opacity in listOf(.8f, .92f)) for (gap in listOf(40L, 130L)) {
            val screen = Screen(Palco.comic(), opacity)
            screen.slow = true
            screen.frame()
            Palco.await("as legendas") { screen.captions.isNotEmpty() }
            // O primeiro quadro delas pode chegar bem depois do desenho.
            Palco.pass(400)
            listOf(.1f, .3f, .45f, .65f, .8f, .9f, .96f, .99f, 1f).forEach { screen.share = it; screen.frame(); Palco.pass(gap) }
            repeat(5) { Palco.pass(400); screen.frame() }
            assertEquals("$opacity, um quadro a cada $gap ms", 0, screen.hidden)
            assertEquals(1, screen.reads)
        }
    }

    @Test fun `um trecho numa lingua que falta fica como esta, e e lido quando ela chega`() {
        val french = "Une nuit d'hiver, une lettre est arrivée, et personne dans l'île ne savait la lire."
        val page = Palco.article().let { p -> Palco.Paper(p.picture, p.lines.dropLast(2) + p.lines.last().copy(text = french)) }
        app.engine.mayDownload = { false }
        val screen = follow("frances-falta", page, .8f)
        assertNull("nada para reclamar", screen.failure)
        assertEquals(5, screen.captions.size)
        assertFalse(screen.captions.any { it.placed.caption.block.text == french })
        val pack = app.packs.missing("fr", "pt-BR")!!.single()
        try {
            // Um idioma de mentira, so do tamanho certo: o que importa aqui e a tela perguntar por ele.
            pack.files.forEach { file -> java.io.File(app.packs.folderOf(pack).apply { mkdirs() }, file.fileName).let { java.io.RandomAccessFile(it, "rw").use { f -> f.setLength(file.bytes) } } }
            app.packs.remove(app.packs.missing("de", "pt-BR")!!.first())
            Palco.await("ler de novo") { screen.reads == 2 && screen.failure != null }
            assertEquals("as que ja estavam continuam", 5, screen.captions.size)
        } finally { app.packs.remove(pack) }
    }

    @Test fun `a palavra que o leitor pulou no fim da linha e lida na segunda olhada`() {
        val paper = Palco.article(dark = true)
        val whole = paper.lines.first { it.text.count { c -> c == ' ' } > 4 }
        val last = whole.text.substringAfterLast(' ')
        val pen = android.graphics.Paint().apply { textSize = 44f; typeface = android.graphics.Typeface.SERIF }
        val short = whole.copy(text = whole.text.substringBeforeLast(' '), box = whole.box.copy(w = whole.box.w - pen.measureText(" $last").toInt()))
        val asked = ArrayList<Pair<Int, Int>>()
        // De perto o leitor ve a linha toda, contada do canto do pedaco.
        val reader = object : Reader {
            override fun read(picture: Bitmap, language: String?): List<Line> {
                asked += picture.width to picture.height
                if (picture.width == paper.picture.width) return paper.lines.map { if (it === whole) short else it }
                return listOf(whole.copy(box = Box(whole.box.h / 2, whole.box.h / 3, whole.box.w, whole.box.h)))
            }
            override fun close() {}
        }
        val lines = reader.read(paper.picture, pixelsOf(paper.picture), "en")
        assertEquals("so um pedaco foi olhado de novo: $asked", 2, asked.size)
        assertTrue("$asked", asked[1].second < whole.box.h * 3)
        val found = lines.single { it.text == whole.text }
        assertTrue("${found.box} em vez de ${whole.box}", kotlin.math.abs(found.box.right - whole.box.right) <= 2 && kotlin.math.abs(found.box.x - whole.box.x) <= 2)
        // Se de perto ele tambem nao le mais nada, a linha fica como estava.
        val blind = object : Reader {
            override fun read(picture: Bitmap, language: String?) = if (picture.width == paper.picture.width) paper.lines.map { if (it === whole) short else it } else emptyList()
            override fun close() {}
        }
        assertEquals(1, blind.read(paper.picture, pixelsOf(paper.picture), "en").count { it.text == short.text })
    }

    @Test fun `ler como texto junta a tela num livro`() {
        val screen = follow("texto", Palco.article(), .8f)
        screen.follower.ask(Follower.Wish.Text, false)
        Palco.await("o livro") { screen.book != null }
        assertTrue(screen.book!!.pieces.any { it.text.startsWith("Every evening") })
        assertFalse(screen.book!!.pieces.any { it.text.startsWith("Todas") })
    }

    @Test fun `no modo do toque so le quando a pessoa pede`() {
        val screen = Screen(Palco.comic(), .8f)
        screen.follower.wanted = Wanted(null, "pt-BR", false, 1f)
        repeat(4) { screen.frame(); Palco.pass(500) }
        assertEquals(0, screen.reads)
        screen.follower.ask(Follower.Wish.Translate, false)
        Palco.await("as legendas") { screen.captions.isNotEmpty() }
        assertEquals(1, screen.reads)
    }

    @Test fun `o menu do botao, claro e escuro`() {
        for (theme in listOf(1, 2)) {
            app.prefs.theme = theme
            val look = themed(app)
            val screen = Box(0, 108, 1179, 2388)
            val menu = Menu(look, Box(1000, 1100, 174, 174), screen) { }
            val pages = ScreenMenu(menu, app.prefs, object : ScreenMenu.Does { override fun translate() {}; override fun text() {}; override fun open() {}; override fun stop() {} })
            pages.main()
            menu.open(1179, 2556)
            Palco.pass(1500)
            val picture = Palco.picture(menu)
            val whole = Bitmap.createBitmap(1179, 2556, Bitmap.Config.ARGB_8888).also { Canvas(it).apply { drawBitmap(Palco.article(theme == 2).picture, null, android.graphics.Rect(0, 0, 1179, 2556), null); drawBitmap(picture, 0f, 0f, null) } }
            Palco.save("menu-$theme", whole)
            menu.remove()
        }
    }

    @Test fun `o botao, parado e lendo, desenha pouco`() {
        var draws = 0
        val whole = Bitmap.createBitmap(3 * 174, 174, Bitmap.Config.ARGB_8888).also { it.eraseColor(0xFFE6E6EA.toInt()) }
        val bubble = object : Bubble(themed(app), true, .5f, {}, {}, { _, _ -> }) { override fun onDraw(canvas: Canvas) { draws++; super.onDraw(canvas) } }
        bubble.place(Box(0, 108, 1179, 2388))
        bubble.live = true
        Palco.pass(1000)
        Canvas(whole).drawBitmap(Palco.picture(bubble), 0f, 0f, null)
        bubble.busy = true
        Palco.pass(200)
        Canvas(whole).drawBitmap(Palco.picture(bubble), 174f, 0f, null)
        draws = 0
        Palco.pass(2000)
        assertTrue("$draws desenhos em 2 segundos", draws <= 30)
        Canvas(whole).drawBitmap(Palco.picture(bubble), 348f, 0f, null)
        Palco.save("botao", whole)
        bubble.busy = false
        bubble.remove()
    }

    /** Comparar com a legenda opaca: quanto o limite do Android tira do desenho. */
    @Test fun `com o limite do Android a legenda fica perto da opaca`() {
        val paper = Palco.article()
        val free = follow("x", paper, 1f)
        val held = follow("x", paper, .8f)
        val a = free.seen()
        val b = held.seen()
        val box = free.captions[2].placed.caption.box
        var most = 0
        for (y in box.y + 8 until box.bottom - 8 step 3) for (x in box.x + 8 until box.right - 8 step 3) most = maxOf(most, abs(Color.green(a.getPixel(x, y)) - Color.green(b.getPixel(x, y))))
        assertTrue("$most", most <= 64)
    }
}
