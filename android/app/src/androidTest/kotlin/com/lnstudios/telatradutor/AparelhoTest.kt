package com.lnstudios.telatradutor

import android.accessibilityservice.AccessibilityServiceInfo
import android.app.Instrumentation
import android.content.ComponentName
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Rect
import android.os.Build
import android.os.Debug
import android.os.ParcelFileDescriptor
import android.os.SystemClock
import android.util.Log
import androidx.test.platform.app.InstrumentationRegistry
import com.lnstudios.telatradutor.nucleo.LETTERS_IN_LINE
import com.lnstudios.telatradutor.nucleo.Script
import com.lnstudios.telatradutor.screen.AskActivity
import com.lnstudios.telatradutor.screen.Follower
import com.lnstudios.telatradutor.screen.Live
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import java.io.File
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/**
 * Num aparelho de verdade ou virtual: o leitor de texto do Google, a captura da tela, a janela das legendas e o motor em C++, com outro
 * aplicativo por baixo. As fotos ficam na pasta "provas" do aplicativo e as medidas no registro, com o nome "prova".
 */
class AparelhoTest {
    private val tools: Instrumentation = InstrumentationRegistry.getInstrumentation()
    private val context = tools.targetContext
    private val app get() = context.app
    private val folder = File(context.getExternalFilesDir(null), "provas").apply { mkdirs() }

    private fun shell(command: String): String = ParcelFileDescriptor.AutoCloseInputStream(tools.uiAutomation.executeShellCommand(command)).use { it.readBytes().decodeToString() }
    private fun say(text: String) { Log.i("prova", text) }
    private fun shot(name: String): Bitmap {
        val picture = tools.uiAutomation.takeScreenshot()
        File(folder, "$name-${Build.VERSION.SDK_INT}.png").outputStream().use { picture.compress(Bitmap.CompressFormat.PNG, 100, it) }
        return picture
    }
    private fun until(what: String, seconds: Int = 60, ready: () -> Boolean) {
        val end = SystemClock.uptimeMillis() + seconds * 1000
        while (!ready()) { assertTrue("nao aconteceu: $what", SystemClock.uptimeMillis() < end); SystemClock.sleep(40) }
    }

    @Before fun prepare() {
        app.allowedNow = true
        tools.runOnMainSync { app.prefs.source = ""; app.prefs.target = "pt-BR"; app.prefs.automatic = true; app.prefs.introSeen = true }
    }

    @After fun leave() {
        Follower.timed = null
        tools.runOnMainSync { Live.stop(context) }
        until("desligar", 10) { !Live.on }
        shell("input keyevent KEYCODE_HOME")
    }

    /** Textos de tamanhos conhecidos: o leitor acha as palavras, e a altura da linha dele diz o tamanho da letra. */
    @Test fun leitor_acha_o_texto_e_o_tamanho_da_letra() {
        val ratios = ArrayList<Float>()
        MlKitReader().use { reader ->
            for (size in listOf(24f, 32f, 44f, 64f)) for (font in listOf("sans-serif", "serif")) {
                val pen = Paint(Paint.ANTI_ALIAS_FLAG).apply { textSize = size; color = Color.BLACK; typeface = android.graphics.Typeface.create(font, android.graphics.Typeface.NORMAL) }
                val picture = Bitmap.createBitmap(1080, 600, Bitmap.Config.ARGB_8888)
                val canvas = Canvas(picture)
                canvas.drawColor(Color.WHITE)
                val texts = listOf("The keeper climbed the stairs", "every night with a lamp", "and looked at the old map")
                texts.forEachIndexed { i, text -> canvas.drawText(text, 60f, 120 + i * size * 1.6f, pen) }
                val began = SystemClock.uptimeMillis()
                val lines = reader.read(picture, "en")
                say("leitor $font $size: ${SystemClock.uptimeMillis() - began} ms, " + lines.joinToString { "${it.text} ${it.box.h}" })
                assertEquals(texts.joinToString(" "), lines.sortedBy { it.box.y }.joinToString(" ") { it.text })
                ratios += lines.map { size / it.box.h }
            }
            val japanese = Bitmap.createBitmap(900, 300, Bitmap.Config.ARGB_8888)
            Canvas(japanese).apply { drawColor(Color.WHITE); drawText("昔々、あるところに灯台がありました。", 40f, 160f, Paint(Paint.ANTI_ALIAS_FLAG).apply { textSize = 44f; textLocale = java.util.Locale.JAPANESE }) }
            val read = reader.read(japanese, null)
            say("leitor japones: " + read.joinToString { "${it.text} ${it.box.h}" })
            assertTrue("devia reconhecer japones: ${read.map { it.text }}", read.any { line -> line.text.count(Script::isCjk) > 5 })
        }
        ratios.sort()
        val middle = ratios[ratios.size / 2]
        say("letra dividida pela altura da linha: de ${ratios.first()} a ${ratios.last()}, no meio $middle; no aplicativo $LETTERS_IN_LINE")
        assertEquals("tamanho da letra", LETTERS_IN_LINE, middle, .06f)
    }

    private val seen = LinkedBlockingQueue<Follower.Times>()

    private fun open(vararg extras: Pair<String, Any>) {
        shell("logcat -c")
        val page = Intent().setComponent(ComponentName(tools.context.packageName, "com.lnstudios.telatradutor.prova.PaginaActivity")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        for ((name, value) in extras) if (value is Boolean) page.putExtra(name, value) else page.putExtra(name, value as Int)
        context.startActivity(page)
    }
    private fun drawnAt(): Long {
        var at = 0L
        until("a pagina aparecer") { Regex("pronta (\\d+)").findAll(shell("logcat -d -s pagina:I")).lastOrNull()?.let { at = it.groupValues[1].toLong() } != null }
        return at
    }

    /** Liga a traducao como a pessoa liga, ja com as permissoes dadas. */
    private fun turnOn() {
        for (operation in listOf("SYSTEM_ALERT_WINDOW", "PROJECT_MEDIA")) shell("appops set ${context.packageName} $operation allow")
        if (Build.VERSION.SDK_INT >= 33) shell("pm grant ${context.packageName} android.permission.POST_NOTIFICATIONS")
        until("a permissao de aparecer por cima", 10) { Live.mayDraw(context) }
        context.startActivity(Intent(context, AskActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        until("ligar", 20) { Live.on }
        Follower.timed = { seen += it }
    }

    private fun next(what: String, seconds: Long = 60) = checkNotNull(seen.poll(seconds, TimeUnit.SECONDS)) { "nenhuma traducao: $what" }.also { t ->
        say("$what: ler ${t.read} ms, traduzir e encaixar ${t.place} ms, desenhar ${t.draw} ms, ${t.texts.size} textos")
        t.texts.forEach { say("   ${it.first} => ${it.second}") }
    }

    @Test fun traduz_sozinho_por_cima_de_outro_aplicativo() {
        open()
        drawnAt()
        turnOn()
        // A primeira vez inclui baixar o idioma e ligar os motores.
        var first = next("artigo, primeira vez", 180)
        while (first.texts.none { "farol" in it.second.lowercase() }) first = next("artigo, de novo")
        SystemClock.sleep(900)
        val before = shot("artigo")
        assertTrue("a pagina devia estar em portugues: ${first.texts}", first.texts.any { "noite" in it.second })

        // Outra pagina no mesmo aplicativo: quanto tempo ate a traducao.
        val waits = ArrayList<Long>()
        for (round in 0 until 4) {
            seen.clear()
            open("artigo" to (round + 1) % 2)
            val at = drawnAt()
            val shown = next("pagina trocada $round")
            waits += shown.at - at
            say("da pagina nova ate a traducao: ${shown.at - at} ms")
        }
        SystemClock.sleep(900)
        shot("artigo-trocado")

        // Rolar: as legendas saem, e voltam no lugar novo.
        seen.clear()
        shell("input swipe ${before.width / 2} ${before.height * 3 / 4} ${before.width / 2} ${before.height / 3} 250")
        shot("rolando")
        next("depois de rolar")
        SystemClock.sleep(900)
        shot("rolado")

        // No escuro.
        seen.clear()
        open("escuro" to true)
        next("artigo no escuro")
        SystemClock.sleep(900)
        shot("artigo-escuro")

        seen.clear()
        open("quadrinho" to true)
        next("quadrinho")
        SystemClock.sleep(900)
        shot("quadrinho")
        val memory = Debug.MemoryInfo().also { Debug.getMemoryInfo(it) }
        say("memoria com tudo ligado: ${memory.totalPss / 1024} MB")
        waits.sort()
        say("mediana da pagina nova ate a traducao: ${waits[waits.size / 2]} ms")
        assertTrue("a traducao demorou: $waits", waits[waits.size / 2] < 2500)
    }

    /** Onde esta o nosso botao, visto como um leitor de tela o ve. */
    private fun bubble(): Rect {
        val eyes = tools.uiAutomation
        eyes.serviceInfo = eyes.serviceInfo.apply { flags = flags or AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS }
        val at = Rect()
        until("o botao aparecer", 10) {
            val mine = eyes.windows.mapNotNull { it.root }.filter { it.packageName == context.packageName }.flatMap { root -> listOf(root) + (0 until root.childCount).mapNotNull(root::getChild) }
            mine.firstOrNull { it.className == "android.widget.Button" && it.contentDescription != null }?.also { it.getBoundsInScreen(at) } != null
        }
        return at
    }

    @Test fun no_toque_a_legenda_e_opaca_e_o_dedo_a_dispensa() {
        tools.runOnMainSync { app.prefs.automatic = false }
        open("quadrinho" to true)
        drawnAt()
        turnOn()
        SystemClock.sleep(2500)
        val clean = shot("toque-antes")
        seen.clear()
        val button = bubble()
        shell("input tap ${button.centerX()} ${button.centerY()}")
        val answer = next("quadrinho no toque", 120)
        assertEquals("os tres baloes", 3, answer.texts.size)
        SystemClock.sleep(700)
        val translated = shot("toque-depois")
        assertTrue("a tela devia mudar", !clean.sameAs(translated))
        shell("input tap ${clean.width / 2} ${clean.height * 2 / 3}")
        SystemClock.sleep(900)
        shot("toque-dispensado")
    }
}
