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
import android.graphics.Typeface
import android.os.Build
import android.os.Debug
import android.os.ParcelFileDescriptor
import android.os.SystemClock
import android.util.Log
import android.view.InputDevice
import android.view.MotionEvent
import androidx.test.platform.app.InstrumentationRegistry
import com.google.android.gms.tasks.Tasks
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.Text
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import com.lnstudios.telatradutor.nucleo.Block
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

    /** Quanto processador cada thread do aplicativo ja gastou, em milesimos de segundo, por nome. */
    private fun spent(): Map<String, Long> = File("/proc/self/task").listFiles().orEmpty().mapNotNull { task ->
        try {
            val line = File(task, "stat").readText()
            val rest = line.substringAfterLast(") ").split(' ')
            line.substringAfter('(').substringBeforeLast(')') to (rest[11].toLong() + rest[12].toLong()) * 10
        } catch (_: java.io.IOException) { null }
    }.groupBy({ it.first }, { it.second }).mapValues { it.value.sum() }

    private fun <T> costing(what: String, action: () -> T): T {
        val before = spent()
        val began = SystemClock.uptimeMillis()
        val result = action()
        val time = SystemClock.uptimeMillis() - began
        val used = spent().mapValues { (name, ms) -> ms - (before[name] ?: 0) }.filterValues { it > 0 }
        say("processador, $what: ${used.values.sum()} ms em $time ms; " + used.entries.sortedByDescending { it.value }.take(9).joinToString { "${it.key} ${it.value}" })
        return result
    }

    @Before fun prepare() {
        app.allowedNow = true
        tools.runOnMainSync { app.prefs.source = ""; app.prefs.target = "pt-BR"; app.prefs.automatic = true; app.prefs.introSeen = true; app.prefs.agreed = com.lnstudios.telatradutor.nucleo.Legal.VERSION }
    }

    @After fun leave() {
        Follower.timed = null
        Follower.trace = null
        tools.runOnMainSync { Live.stop(context) }
        until("desligar", 10) { !Live.on }
        shell("input keyevent KEYCODE_HOME")
        // Num aparelho lento o Inicio chega depois, por cima da pagina que o proximo teste ja abriu.
        until("a tela de inicio do aparelho", 20) { shell("dumpsys activity activities").lines().any { "ResumedActivity" in it && "auncher" in it } }
        SystemClock.sleep(500)
    }

    /** As linhas como o ML Kit as devolve, antes de [com.lnstudios.telatradutor.nucleo.Ink.fit]. */
    private fun raw(picture: Bitmap): List<Text.Line> = TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS).use { client ->
        Tasks.await(client.process(InputImage.fromBitmap(picture.copy(Bitmap.Config.ARGB_8888, false), 0))).textBlocks.flatMap { it.lines }
    }
    private fun rawPage(name: String, picture: Bitmap) = raw(picture).forEach { line -> line.boundingBox?.let { say("cru $name: ${it.left},${it.top},${it.width()},${it.height()} ${line.text}") } }

    /** Textos de tamanhos conhecidos: o leitor acha as palavras, e a caixa dele diz o tamanho da letra, com qualquer palavra. */
    @Test fun leitor_acha_o_texto_e_o_tamanho_da_letra() {
        val ratios = ArrayList<Float>()
        val texts = listOf("The keeper climbed the stairs", "we saw no one near us", "a young man sang songs", "the old boat is lost at sea", "CHAPTER ONE", "come back.")
        MlKitReader().use { reader ->
            for (size in listOf(28f, 44f, 64f)) for ((font, style) in listOf("sans-serif" to Typeface.NORMAL, "sans-serif" to Typeface.BOLD, "serif" to Typeface.NORMAL)) {
                val pen = Paint(Paint.ANTI_ALIAS_FLAG).apply { textSize = size; color = Color.BLACK; typeface = Typeface.create(font, style) }
                val picture = Bitmap.createBitmap(1080, 760, Bitmap.Config.ARGB_8888)
                val canvas = Canvas(picture)
                canvas.drawColor(Color.WHITE)
                val base = texts.indices.map { 100 + it * size * 1.6f }
                texts.forEachIndexed { i, text -> canvas.drawText(text, 60f, base[i], pen) }
                // Quanto a caixa crua sobe e desce da linha de base, em partes do tamanho da letra.
                say("tinta $font $style $size: " + raw(picture).sortedBy { it.boundingBox!!.top }.mapIndexed { i, line -> line.boundingBox!!.let { "%.2f/%.2f".format(java.util.Locale.ROOT, (base[i] - it.top) / size, (it.bottom - base[i]) / size) } }.joinToString(" "))
                val began = SystemClock.uptimeMillis()
                val lines = reader.read(picture, pixelsOf(picture), "en").sortedBy { it.box.y }
                say("leitor $font $style $size: ${SystemClock.uptimeMillis() - began} ms, letra " + lines.joinToString(" ") { line -> Block(listOf(line), false).let { "%.2f/%.2f".format(java.util.Locale.ROOT, it.em / size, it.letter / size) } })
                // Um "w" sozinho no comeco da linha e igual a um "W": disso o leitor nao tem como saber.
                assertEquals(texts.joinToString(" ").lowercase(), lines.joinToString(" ") { it.text }.lowercase())
                ratios += lines.map { Block(listOf(it), false).em / size }
            }
            val japanese = Bitmap.createBitmap(900, 300, Bitmap.Config.ARGB_8888)
            Canvas(japanese).apply { drawColor(Color.WHITE); drawText("昔々、あるところに灯台がありました。", 40f, 160f, Paint(Paint.ANTI_ALIAS_FLAG).apply { textSize = 44f; textLocale = java.util.Locale.JAPANESE }) }
            val read = reader.read(japanese, null)
            say("leitor japones: " + read.joinToString { "${it.text} ${Block(listOf(it), false).letter}" })
            assertTrue("devia reconhecer japones: ${read.map { it.text }}", read.any { line -> line.text.count(Script::isCjk) > 5 })
        }
        ratios.sort()
        say("letra medida sobre a de verdade: de ${ratios.first()} a ${ratios.last()}, no meio ${ratios[ratios.size / 2]}")
        assertEquals("tamanho da letra", 1f, ratios[ratios.size / 2], .06f)
        assertTrue("alguma linha enganou: $ratios", ratios.first() > .82f && ratios.last() < 1.2f)
    }

    private val seen = LinkedBlockingQueue<Follower.Times>()

    private fun open(vararg extras: Pair<String, Any>) {
        asked = SystemClock.uptimeMillis()
        val page = Intent().setComponent(ComponentName(tools.context.packageName, "com.lnstudios.telatradutor.prova.PaginaActivity")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        for ((name, value) in extras) if (value is Boolean) page.putExtra(name, value) else page.putExtra(name, value as Int)
        context.startActivity(page)
    }
    private var asked = 0L
    private fun drawnAt(): Long {
        var at = 0L
        until("a pagina aparecer") { at = Regex("pronta (\\d+)").findAll(shell("logcat -d -s pagina:I")).lastOrNull()?.groupValues?.get(1)?.toLong() ?: 0; at >= asked }
        return at
    }

    /** Um dedo que sobe a tela, com os movimentos no ritmo de um painel de verdade. O "input swipe" espera a resposta de cada um, e num aparelho ocupado o gesto fica sem nenhum. */
    private fun finger(x: Int, from: Int, to: Int, time: Long = 250) {
        val down = SystemClock.uptimeMillis()
        fun send(action: Int, y: Float) = MotionEvent.obtain(down, SystemClock.uptimeMillis(), action, x.toFloat(), y, 0).let { e ->
            e.source = InputDevice.SOURCE_TOUCHSCREEN
            tools.uiAutomation.injectInputEvent(e, false)
            e.recycle()
        }
        send(MotionEvent.ACTION_DOWN, from.toFloat())
        while (true) {
            SystemClock.sleep(16)
            val part = (SystemClock.uptimeMillis() - down) / time.toFloat()
            if (part >= 1f) break
            send(MotionEvent.ACTION_MOVE, from + (to - from) * part)
        }
        send(MotionEvent.ACTION_MOVE, to.toFloat())
        send(MotionEvent.ACTION_UP, to.toFloat())
    }

    /** O quanto a pagina rolou desde [since], ou nada. */
    private fun rolled(since: Long) = Regex("rolada (\\d+) em (\\d+)").findAll(shell("logcat -d -s pagina:I")).lastOrNull { it.groupValues[2].toLong() >= since }?.groupValues?.get(1)?.toInt()

    /** Liga a traducao como a pessoa liga, ja com as permissoes dadas. */
    private fun turnOn() {
        for (operation in listOf("SYSTEM_ALERT_WINDOW", "PROJECT_MEDIA")) shell("appops set ${context.packageName} $operation allow")
        if (Build.VERSION.SDK_INT >= 33) shell("pm grant ${context.packageName} android.permission.POST_NOTIFICATIONS")
        until("a permissao de aparecer por cima", 10) { Live.mayDraw(context) }
        context.startActivity(Intent(context, AskActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        until("ligar", 20) { Live.on }
        Follower.timed = { seen += it }
        Follower.trace = { if (it.startsWith("Hide")) gone += SystemClock.uptimeMillis() to it; say("vigia ${SystemClock.uptimeMillis()}: $it") }
    }

    /** As vezes em que a traducao saiu da tela, e por que; e quando a ultima que se viu apareceu. */
    private val gone = LinkedBlockingQueue<Pair<Long, String>>()
    private var shownAt = 0L

    /**
     * A traducao acabou de aparecer e a pagina esta parada: ela tem de ficar. Depois de rolar ou de abrir outra pagina, um resto do
     * movimento ainda pode tira-la uma vez ([allowed]); mais do que isso e ela piscando.
     */
    private fun stays(what: String, allowed: Int = 0) {
        var times = 0
        while (true) {
            SystemClock.sleep(1300)
            val why = gone.filter { it.first > shownAt }.map { it.second }
            if (why.isEmpty()) break
            times++
            assertTrue("a traducao piscou, $what: $why", times <= allowed)
            next("$what, de novo")
        }
        say("a traducao ficou na tela, $what, depois de sair $times vezes")
    }

    private fun next(what: String, seconds: Long = 60) = checkNotNull(seen.poll(seconds, TimeUnit.SECONDS)) { "nenhuma traducao: $what" }.also { t ->
        shownAt = t.at
        say("$what: ler ${t.read} ms, traduzir e encaixar ${t.place} ms, desenhar ${t.draw} ms, ${t.texts.size} textos")
        t.texts.forEach { say("   ${it.first} => ${it.second}") }
    }

    @Test fun traduz_sozinho_por_cima_de_outro_aplicativo() {
        open()
        drawnAt()
        SystemClock.sleep(1500)
        rawPage("artigo", shot("artigo-original"))
        turnOn()
        // A primeira vez inclui tirar o idioma do aplicativo e ligar os motores.
        var first = next("artigo, primeira vez", 180)
        while (first.texts.none { "farol" in it.second.lowercase() }) first = next("artigo, de novo")
        stays("artigo")
        val before = shot("artigo")
        assertTrue("a pagina devia estar em portugues: ${first.texts}", first.texts.any { "noite" in it.second })
        costing("parado com as legendas") { SystemClock.sleep(5000) }

        // Outra pagina no mesmo aplicativo: quanto tempo ate a traducao.
        val waits = ArrayList<Long>()
        val ours = ArrayList<Long>()
        for (round in 0 until 4) {
            seen.clear()
            val article = (round + 1) % 2
            // A pagina vira logo depois de a traducao da outra aparecer: a velha nao pode ficar em cima da nova.
            val (at, shown) = costing("pagina trocada $round") {
                open("artigo" to article)
                val at = drawnAt()
                var shown = next("pagina trocada $round")
                while (shown.texts.none { (if (article == 1) "chá" else "farol") in it.second.lowercase() }) shown = next("pagina trocada $round, de novo")
                at to shown
            }
            waits += shown.at - at
            ours += shown.place + shown.draw
            say("da pagina nova ate a traducao: ${shown.at - at} ms")
        }
        stays("artigo trocado", 1)
        shot("artigo-trocado")

        // Rolar: as legendas saem, e voltam no lugar novo.
        seen.clear()
        val touched = SystemClock.uptimeMillis()
        finger(before.width / 2, before.height * 3 / 4, before.height / 3)
        shot("rolando")
        // As legendas ficam por cima do texto, e o dedo tem de chegar na pagina embaixo delas.
        val end = SystemClock.uptimeMillis() + 10_000
        while (rolled(touched) == null && SystemClock.uptimeMillis() < end) SystemClock.sleep(100)
        if (rolled(touched) == null) shell("logcat -d -t 4000").lines().filter { "InputDispatcher" in it || "ntrusted" in it }.takeLast(12).forEach { say("toque: $it") }
        assertTrue("o dedo devia rolar a pagina embaixo das legendas", rolled(touched) != null)
        // O que estava sendo lido em volta quando o dedo chegou nao conta.
        var moved = next("depois de rolar")
        while (moved.texts.isEmpty()) moved = next("depois de rolar, de novo")
        assertTrue("a pagina rolou ate ${rolled(touched)}, e a traducao devia ser a do lugar novo: ${moved.texts}", moved.texts.none { "Every evening" in it.first })
        stays("rolado", 1)
        shot("rolado")

        // No escuro.
        seen.clear()
        open("escuro" to true)
        next("artigo no escuro")
        stays("artigo no escuro", 1)
        shot("artigo-escuro")

        seen.clear()
        open("quadrinho" to true)
        next("quadrinho")
        stays("quadrinho", 1)
        shot("quadrinho")
        val memory = Debug.MemoryInfo().also { Debug.getMemoryInfo(it) }
        say("memoria com tudo ligado: ${memory.totalPss / 1024} MB")
        waits.sort()
        ours.sort()
        say("mediana da pagina nova ate a traducao: ${waits[waits.size / 2]} ms; traduzir, encaixar e desenhar: ${ours[ours.size / 2]} ms")
        // O ML Kit leva de 0,1 a 0,3 s num celular, e de 2 a 27 s num aparelho virtual sem placa: aqui so se cobra o que e do aplicativo.
        assertTrue("a traducao demorou, fora a leitura: $ours", ours[ours.size / 2] < 800)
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
        rawPage("quadrinho", clean)
        say("janelas, de cima para baixo: " + Regex("""Window #\d+ Window\{\S+ \S+ (\S+)\}""").findAll(shell("dumpsys window windows")).map { it.groupValues[1].substringAfterLast('.') }.take(12).joinToString())
        seen.clear()
        val button = bubble()
        shell("input tap ${button.centerX()} ${button.centerY()}")
        val answer = costing("quadrinho no toque") { next("quadrinho no toque", 120) }
        assertEquals("os tres baloes", 3, answer.texts.size)
        SystemClock.sleep(700)
        val translated = shot("toque-depois")
        assertTrue("a tela devia mudar", !clean.sameAs(translated))
        shell("input tap ${clean.width / 2} ${clean.height * 2 / 3}")
        SystemClock.sleep(900)
        shot("toque-dispensado")
    }
}
