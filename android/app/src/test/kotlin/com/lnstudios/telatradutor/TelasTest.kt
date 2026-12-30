package com.lnstudios.telatradutor

import android.content.Intent
import android.net.Uri
import android.os.SystemClock
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import com.lnstudios.telatradutor.nucleo.Book
import com.lnstudios.telatradutor.ui.Intro
import com.lnstudios.telatradutor.pages.HomePage
import com.lnstudios.telatradutor.pages.LanguageSheet
import com.lnstudios.telatradutor.pages.Opener
import com.lnstudios.telatradutor.pages.PhotoPage
import com.lnstudios.telatradutor.pages.ReadingPage
import com.lnstudios.telatradutor.pages.Starter
import com.lnstudios.telatradutor.pages.TextPage
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.Robolectric
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/** Abre cada tela de verdade, no claro e no escuro, e guarda uma foto dela: serve de prova de que abre e de como ficou. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "w393dp-h852dp-xhdpi")
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class TelasTest(private val tone: String) {
    companion object {
        @JvmStatic @ParameterizedRobolectricTestRunner.Parameters(name = "{0}") fun tones() = listOf(arrayOf<Any>("claro"), arrayOf<Any>("escuro"))
        const val STORY = "Chapter One\n\nEvery evening, just before the sun touched the water, Clara climbed the hundred and twelve steps to light the lamp. Her father had done it for thirty years, and his father before him.\n\nShe never complained. The sea was her library, and the ships that passed were the pages she turned.\n\n“Do you ever want to leave?” asked the postman, who came on Tuesdays.\n\n“Only when the fog hides the horizon,” she said, and closed the door.\n\nChapter Two\n\nOne winter night a letter arrived, written in a language nobody on the island could read. Clara kept it under her pillow for a week.\n\nOn the eighth day she packed a small bag, wound the clock, and wrote a note for the lamp."
    }

    private val app get() = Palco.app
    private val window by lazy {
        val control = Robolectric.buildActivity(MainActivity::class.java, Intent(Intent.ACTION_MAIN)).setup()
        Palco.bars(control.get().stage)
        control.get().also { Palco.pass() }
    }
    private fun shot(name: String) = Palco.shot("$name-$tone", window)

    @Before fun start() {
        app.prefs.theme = if (tone == "claro") 1 else 2
        app.prefs.intro = false
        app.prefs.agreed = com.lnstudios.telatradutor.nucleo.Legal.VERSION
        Palco.install()
    }
    @After fun end() { PhotoPage.make = ::MlKitReader }

    @Test fun `as quatro abas`() {
        app.library.add(Book.fromText("The first sentence of the book is here.\n\n".repeat(30), "The Lighthouse Keeper's Daughter"))
        app.library.keep(app.library.add(Book.fromText("Uma linha.\n\n".repeat(9), "Moby-Dick; or, The Whale")).copy(place = 4, language = "en"))
        app.history.add(listOf(
            Entry(System.currentTimeMillis() - 90_000_000, "The tide waits for no one.", "A maré não espera por ninguém.", "en", "pt-BR"),
            Entry(System.currentTimeMillis() - 60_000, "Where have you been? I looked for you all night!", "Onde você esteve? Eu te procurei a noite toda!", "en", "pt-BR"),
            Entry(System.currentTimeMillis(), "Subscribe to keep reading", "Assine para continuar lendo", "en", "pt-BR")))
        val home = window.stage.home as HomePage
        shot("1-traduzir")
        for ((i, name) in listOf("2-leitor", "3-historico", "4-ajustes").withIndex()) { home.go(i + 1); Palco.pass(1500); shot(name) }
    }

    @Test fun `atras da abertura a tela inicial so e desenhada quando a marca esta inteira`() {
        app.prefs.introSeen = false
        app.prefs.intro = true
        val holder = window.stage.parent as ViewGroup
        assertEquals("a abertura por cima", 2, holder.childCount)
        assertEquals("nada para desenhar atras", View.INVISIBLE, window.stage.visibility)
        assertTrue("mas ja com o tamanho certo", window.stage.width > 0 && window.stage.height > 0)
        Palco.pass(9000)
        assertEquals("a abertura acabou", 1, holder.childCount)
        assertEquals(View.VISIBLE, window.stage.visibility)
        assertTrue(app.prefs.introSeen)
    }

    @Test fun `um toque pula a abertura`() {
        app.prefs.intro = true
        val holder = window.stage.parent as ViewGroup
        val now = SystemClock.uptimeMillis()
        holder.getChildAt(1).dispatchTouchEvent(MotionEvent.obtain(now, now, MotionEvent.ACTION_DOWN, 300f, 900f, 0))
        assertEquals(1, holder.childCount)
        assertEquals(View.VISIBLE, window.stage.visibility)
        Palco.pass(9000)
        assertEquals("nada volta depois", 1, holder.childCount)
    }

    @Test fun `a abertura da empresa, e as cores exatas explicadas`() {
        val intro = Intro(window, first = true) {}
        window.stage.addView(intro)
        Palco.pass(20)
        for ((i, at) in listOf(.25, .8, 1.4, 2.0).withIndex()) { intro.seek(at); Palco.shot("13-abertura-$i-$tone", window) }
        window.stage.removeView(intro)
        (window.stage.home as HomePage).go(3)
        Palco.pass()
        assertTrue(Palco.press(window.stage, "Cores exatas"))
        Palco.pass()
        shot("14-cores-exatas")
    }

    @Test fun `escrever, idiomas e o aviso antes de ligar`() {
        assumeTrue(Palco.hasPack)
        val page = TextPage(window.stage)
        window.stage.push(page)
        Palco.pass()
        page.write("The sea was her library, and the ships that passed were the pages she turned.")
        Palco.await("a traducao") { page.answer.isNotEmpty() }
        Palco.pass()
        shot("5-escrever")
        window.stage.pop()
        Palco.pass()
        LanguageSheet.open(window.stage, "Traduzir de", "en", true, "pt-BR") { }
        Palco.pass()
        shot("6-idiomas")
        window.stage.back()
        Palco.pass()
        Starter.start(window)
        Palco.pass()
        shot("7-antes-de-ligar")
    }

    @Test fun `o Leitor com um livro aberto`() {
        assumeTrue(Palco.hasPack)
        Opener.text(window, STORY, "The Lighthouse Keeper's Daughter")
        val page = window.stage.top as ReadingPage
        Palco.await("a traducao do livro") { page.translated(8) }
        Palco.pass()
        assertTrue("o comeco do livro aparece inteiro, embaixo da barra", page.atStart)
        shot("8-lendo")
        page.looks()
        Palco.pass()
        shot("9-letra-e-folha")
        window.stage.back()
        Palco.pass()
        page.contents()
        Palco.pass()
        shot("10-capitulos")
    }

    @Test fun `uma foto traduzida no lugar`() {
        assumeTrue(Palco.hasPack)
        val paper = Palco.comic()
        val file = File(app.cacheDir, "quadrinho.png")
        file.outputStream().use { paper.picture.compress(android.graphics.Bitmap.CompressFormat.PNG, 100, it) }
        PhotoPage.make = { PaperReader(paper.lines) }
        Palco.save("quadrinho-original", paper.picture)
        Opener.open(window, Uri.fromFile(file), "image/png")
        val page = window.stage.top as PhotoPage
        Palco.await("a foto traduzida") { page.done }
        Palco.pass()
        shot("11-foto")
    }

    @Test fun `a folha de um texto selecionado`() {
        assumeTrue(Palco.hasPack)
        val sheet = Robolectric.buildActivity(SelectionActivity::class.java, Intent(Intent.ACTION_PROCESS_TEXT).setType("text/plain").putExtra(Intent.EXTRA_PROCESS_TEXT, "She never complained. The sea was her library.")).setup().get()
        val content = sheet.findViewById<android.view.ViewGroup>(android.R.id.content).getChildAt(0)
        Palco.bars(content)
        Palco.await("a traducao") { sheet.answer.isNotEmpty() }
        Palco.pass()
        Palco.shot("12-selecao-$tone", sheet)
    }
}
