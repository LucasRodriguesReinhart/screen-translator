package com.lnstudios.telatradutor

import android.app.Activity
import android.content.Intent
import com.lnstudios.telatradutor.nucleo.Legal
import com.lnstudios.telatradutor.pages.AgreePage
import com.lnstudios.telatradutor.pages.HomePage
import com.lnstudios.telatradutor.pages.LearningPage
import com.lnstudios.telatradutor.pages.LegalPage
import com.lnstudios.telatradutor.pages.LessonsPage
import com.lnstudios.telatradutor.pages.Opener
import com.lnstudios.telatradutor.pages.ReadingPage
import com.lnstudios.telatradutor.pages.correct
import com.lnstudios.telatradutor.ui.Stage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.Robolectric
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import org.json.JSONObject
import java.io.File
import java.util.concurrent.CountDownLatch

/** Os termos, a permissao de treino, as correcoes e o caderno. */
@RunWith(ParameterizedRobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "w393dp-h852dp-xhdpi")
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class AprenderTest(private val tone: String) {
    companion object { @JvmStatic @ParameterizedRobolectricTestRunner.Parameters(name = "{0}") fun tones() = listOf(arrayOf<Any>("claro"), arrayOf<Any>("escuro")) }

    private val app get() = Palco.app
    private var opening = Intent(Intent.ACTION_MAIN)
    private val window by lazy {
        val control = Robolectric.buildActivity(MainActivity::class.java, opening).setup()
        Palco.bars(control.get().stage)
        control.get().also { Palco.pass() }
    }
    private fun shot(name: String) = Palco.shot("$name-$tone", window)
    private fun disk() { val done = CountDownLatch(1); app.disk.execute { done.countDown() }; done.await(); Palco.pass() }
    private fun entry(original: String, translation: String, from: String = "en") = Entry(1, original, translation, from, "pt-BR")

    @Before fun start() {
        app.prefs.theme = if (tone == "claro") 1 else 2
        app.prefs.intro = false
    }

    @Test fun `sem concordar o aplicativo nao comeca, e o treino vem desligado`() {
        val stage = window.stage
        assertTrue(stage.home is AgreePage)
        assertFalse("voltar sai do aplicativo, e nao pula os termos", stage.canGoBack)
        shot("15-termos")
        assertTrue(Palco.press(stage, "Termos de uso"))
        Palco.pass()
        assertTrue(stage.top is LegalPage)
        shot("16-termos-de-uso")
        stage.pop()
        Palco.pass()
        assertTrue(Palco.press(stage, "Concordar e começar"))
        Palco.pass()
        assertTrue("agora sim", window.stage.home is HomePage)
        assertEquals(Legal.VERSION, app.prefs.agreed)
        assertFalse("quem so concorda com os termos nao permitiu o treino", app.prefs.training)
    }

    @Test fun `a permissao so vale se a chave for ligada, e o que chegou antes nao se perde`() {
        opening = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, "The sea was her library, and the ships that passed were the pages she turned.\n\nShe never complained.")
        assertTrue(window.stage.home is AgreePage)
        assertTrue("nada abriu por cima dos termos", window.stage.top is AgreePage)
        assertTrue(Palco.press(window.stage, "Ajudar a treinar a IA"))
        Palco.pass()
        assertFalse("ainda nao concordou", app.prefs.training)
        Palco.press(window.stage, "Concordar e começar")
        Palco.pass(1500)
        assertTrue(app.prefs.training)
        assertTrue("o texto compartilhado abre depois", window.stage.top is ReadingPage)
    }

    @Test fun `traduzir de outro aplicativo tambem passa pelos termos`() {
        val sheet = Robolectric.buildActivity(SelectionActivity::class.java, Intent(Intent.ACTION_PROCESS_TEXT).setType("text/plain").putExtra(Intent.EXTRA_PROCESS_TEXT, "She never complained.")).setup().get()
        assertTrue(sheet.isFinishing)
        val next = shadowOf(sheet as Activity).nextStartedActivity
        assertEquals(MainActivity::class.java.name, next.component!!.className)
        assertEquals("She never complained.", next.getStringExtra(Intent.EXTRA_TEXT))
    }

    @Test fun `corrigir no historico ensina o aplicativo, e desfazer volta atras`() {
        app.prefs.agreed = Legal.VERSION
        val text = "THE KING IS DEAD."
        fun now() = app.engine.translate(listOf(text), "en", "pt-BR")[0].text
        val before = now()
        app.history.add(listOf(entry("Subscribe to keep reading", "Assine para continuar lendo"), entry(text, before)))
        val home = window.stage.home as HomePage
        home.go(2)
        disk()
        assertTrue(Palco.press(window.stage, before))
        Palco.pass()
        shot("17-historico-aberto")
        window.stage.back()
        Palco.pass()
        correct(window.stage, app.history.all().first { it.original == text }) { }
        Palco.pass()
        shot("18-corrigir")
        write(window.stage, "O rei morreu.")
        assertTrue(Palco.press(window.stage, "Guardar a correção"))
        disk(); disk()
        assertEquals("O REI MORREU.", now())
        assertEquals("a linha do historico muda junto", "O rei morreu.", app.history.all().first { it.original == text }.translation)
        assertTrue("sem a permissao, nada vai para o caderno", app.lessons.noted().isEmpty() && !app.lessons.notebook.exists())
        assertEquals("o que o aplicativo disse continua guardado", before, app.lessons.corrected().single().translation)

        val again = Lessons(app.filesDir)
        assertEquals("continua valendo depois de fechar", "O rei morreu.", again.known("The king is dead", "pt-BR"))
        app.lessons.undo(app.lessons.corrected().single())
        app.engine.learned()
        assertEquals(before, now())
        assertNull(Lessons(app.filesDir).known(text, "pt-BR"))
    }

    @Test fun `corrigir um paragrafo do livro muda a pagina na hora, e continua ao abrir de novo`() {
        app.prefs.agreed = Legal.VERSION
        val story = "The Lamp\n\nShe never complained.\n\nThe sea was her library."
        fun open(): ReadingPage {
            Opener.text(window, story, "The Lamp")
            val page = window.stage.top as ReadingPage
            Palco.await("a traducao") { page.translated(3) }
            Palco.pass()
            return page
        }
        val page = open()
        page.menu(1)
        Palco.pass()
        shot("23-paragrafo")
        assertTrue(Palco.press(window.stage, "Corrigir a tradução"))
        Palco.pass()
        write(window.stage, "Ela nunca reclamava de nada.")
        assertTrue(Palco.press(window.stage, "Guardar a correção"))
        disk(); disk()
        assertTrue("na pagina", Palco.shows(page.root, "Ela nunca reclamava de nada."))
        assertEquals("Ela nunca reclamava de nada.", app.engine.translate(listOf("She never complained."), "en", "pt-BR")[0].text)
        window.stage.pop()
        disk()
        assertTrue("na proxima leitura", Palco.shows(open().root, "Ela nunca reclamava de nada."))
    }

    @Test fun `o caderno so guarda o que serve, e desligar apaga`() {
        app.prefs.agreed = Legal.VERSION
        app.keep(listOf(entry("I NEVER SAID THAT!", "EU NUNCA DISSE ISSO!")))
        disk()
        assertTrue("sem permissao nao ha caderno", app.lessons.noted().isEmpty())
        app.prefs.training = true
        app.prefs.keepHistory = false
        app.history.clear()
        app.keep(listOf(entry("I NEVER SAID THAT!", "EU NUNCA DISSE ISSO!"), entry("I never said that.", "Eu nunca disse isso."), entry("Write to ana@mail.com", "Escreva para ana@mail.com"),
            entry("Já está em português.", "Já está em português.", "pt"), entry("...", "..."), entry("The \"guild\"\nis closed today.", "A \"guilda\"\nestá fechada hoje.")))
        disk()
        assertTrue("o caderno nao liga o historico", app.history.all().isEmpty())
        assertEquals(listOf("The \"guild\"\nis closed today.", "I NEVER SAID THAT!"), app.lessons.noted().map { it.original })
        app.lessons.correct(entry("I NEVER SAID THAT!", "EU NUNCA DISSE ISSO!"), "EU NÃO DISSE NADA DISSO!", training = true)
        app.lessons.correct(entry("My card is 4111 1111 1111 1111", "Meu cartão é 4111 1111 1111 1111"), "O número do meu cartão é 4111 1111 1111 1111", training = true)

        // O arquivo e o que a pessoa ve: um trecho por linha, e nada alem do que os termos dizem.
        val lines = app.lessons.notebook.readLines().map(::JSONObject)
        assertEquals(2, lines.size)
        assertEquals(setOf("o", "t", "c", "de", "para"), lines.flatMap { it.keys().asSequence().toList() }.toSet())
        assertEquals("EU NÃO DISSE NADA DISSO!", lines.single { it.has("c") }.getString("c"))
        assertEquals("o arquivo aberto de novo diz o mesmo", app.lessons.noted(), Lessons(app.filesDir).noted())

        val page = LearningPage(window.stage)
        window.stage.push(page)
        disk()
        shot("19-aprender")
        window.stage.push(LessonsPage(window.stage, notebook = true))
        disk()
        shot("20-caderno")
        assertTrue(Palco.press(window.stage, "Enviar o caderno"))
        Palco.pass()
        shot("21-enviar")
        window.contentResolver.openInputStream(Photos.notebookUri)!!.use { assertEquals("quem recebe le o mesmo arquivo", app.lessons.notebook.readText(), it.reader().readText()) }
        window.stage.back()
        Palco.pass()
        window.stage.pop()
        Palco.pass()
        assertTrue(Palco.press(window.stage, "Ajudar a treinar a IA"))
        disk()
        assertFalse(app.prefs.training)
        assertFalse("desligar apaga na hora", app.lessons.notebook.exists())
        assertEquals("e as correcoes da pessoa ficam", 2, app.lessons.corrected().size)
        shot("22-aprender-desligado")
        window.stage.pop()
        Palco.pass()
        (window.stage.home as HomePage).go(3)
        Palco.pass()
    }

    @Test fun `o caderno tem limite, e o mais antigo sai`() {
        val lessons = Lessons(File(app.cacheDir, "limite").apply { mkdirs() })
        fun page(from: Int) = List(400) { entry("The hunter number ${from + it} came home", "O caçador número ${from + it} voltou para casa") }
        for (i in 0 until 28) lessons.note(page(i * 400))
        assertEquals(Lessons.PAGES, lessons.noted().size)
        assertEquals("The hunter number ${28 * 400 - 1} came home", lessons.noted().first().original)
        assertTrue("o arquivo nao cresce para sempre", lessons.notebook.readLines().size <= Lessons.PAGES * 2)
        assertNotEquals(0, Lessons(lessons.notebook.parentFile!!).noted().size)
    }

    /** Escreve no campo da folha aberta. */
    private fun write(stage: Stage, text: String) {
        fun find(view: android.view.View): android.widget.EditText? = when {
            view is android.widget.EditText && view.isShown -> view
            view is android.view.ViewGroup -> (view.childCount - 1 downTo 0).firstNotNullOfOrNull { find(view.getChildAt(it)) }
            else -> null
        }
        find(stage)!!.setText(text)
        Palco.pass(100)
    }
}
