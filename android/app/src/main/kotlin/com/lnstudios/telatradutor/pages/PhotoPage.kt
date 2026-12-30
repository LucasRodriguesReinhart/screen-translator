package com.lnstudios.telatradutor.pages

import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Rect
import android.net.Uri
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Entry
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.MlKitReader
import com.lnstudios.telatradutor.Painter
import com.lnstudios.telatradutor.Photos
import com.lnstudios.telatradutor.Placed
import com.lnstudios.telatradutor.Placer
import com.lnstudios.telatradutor.read
import com.lnstudios.telatradutor.Reader
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.LayoutOptions
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.nucleo.PackMissing
import com.lnstudios.telatradutor.nucleo.PageText
import com.lnstudios.telatradutor.nucleo.ReadingException
import com.lnstudios.telatradutor.nucleo.Script
import com.lnstudios.telatradutor.nucleo.Stop
import com.lnstudios.telatradutor.nucleo.Stopped
import com.lnstudios.telatradutor.nucleo.TranslationException
import com.lnstudios.telatradutor.pixelsOf
import com.lnstudios.telatradutor.ui.*
import com.lnstudios.telatradutor.window0
import java.io.IOException

/** Uma foto com a traducao no lugar do texto dela. Quem veio do Leitor segue direto para o texto corrido. */
class PhotoPage(stage: Stage, private val file: Uri, private val reading: Boolean) : Page(stage) {
    private val app = context.app
    private val prefs = app.prefs
    private val viewer = Viewer(context)
    private val host = TitledHost(context, viewer, "Foto", stage::pop)
    private val status = context.row(10) {
        background = rounded(palette.glassSolid, context.dpf(24f))
        setPadding(context.dp(16), context.dp(12), context.dp(18), context.dp(12))
        elevation = context.dpf(10f)
    }
    private val words = context.label("", 15f, 600, lines = 4)
    private val spinner = Spinner(context, 20f)
    private val views = Segmented(context, listOf("Tradução", "Original"), 0) { show(it == 0) }
    private val tools = GlassBar(context, context.dpf(28f))
    private val painter = Painter(context)
    private val stop = Stop()
    private var picture: Bitmap? = null
    private var lines: List<Line> = emptyList()
    private var placed: List<Placed> = emptyList()
    private val right = Script.isRightToLeft(prefs.target)
    override val root = FrameLayout(context).apply {
        setBackgroundColor(context.palette.base)
        addView(host, frame(MATCH, MATCH))
        addView(tools, frame(WRAP, WRAP, Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL))
        addView(status, frame(WRAP, WRAP, Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL))
    }

    init {
        host.bar.strength = 1f
        host.small.alpha = 1f
        status.addView(spinner)
        status.addView(words)
        viewer.above = { canvas -> placed.forEach { painter.draw(canvas, it, right) } }
        tools.addView(context.row(4) {
            setPadding(context.dp(8), context.dp(6), context.dp(6), context.dp(6))
            addView(views, size(context.dp(190), WRAP))
            addView(context.roundButton("livro", "Ler como texto", 40f, back = 0, picture = 23f, action = ::read))
            addView(context.roundButton("copiar", "Copiar a tradução", 40f, back = 0, picture = 21f, action = ::copy))
            addView(context.roundButton("compartilhar", "Compartilhar a foto traduzida", 40f, back = 0, picture = 21f, action = ::share))
        }, frame(WRAP, WRAP))
        tools.visibility = View.GONE
        say("Abrindo a foto…", true)
        app.work.execute(::work)
    }

    private fun say(text: String?, busy: Boolean) {
        status.visibility = if (text == null) View.GONE else View.VISIBLE
        words.text = text
        spinner.visibility = if (busy) View.VISIBLE else View.GONE
    }

    private fun post(action: () -> Unit) = App.handler.post { if (!stop.stopped) action() }

    private fun work() {
        try {
            val picture = this.picture ?: try { Photos.load(context, file) } catch (_: IOException) { return failed("Esta imagem não pôde ser aberta.") } catch (_: SecurityException) { return failed("Esta imagem não está mais disponível.") } catch (_: OutOfMemoryError) { return failed("Esta imagem é grande demais para este aparelho.") }
            this.picture = picture
            post { viewer.picture = picture; viewer.enter(0f, 260); say("Lendo o texto…", true) }
            val pixels = pixelsOf(picture)
            if (lines.isEmpty()) lines = reader.use { it.read(picture, pixels, prefs.sourceOrNull) }
            stop.check()
            if (reading && !gone) {
                gone = true
                post { read(); say(null, false) }
            }
            val placer = Placer(context, app.engine)
            val blocks = placer.blocks(lines, prefs.target)
            if (blocks.isEmpty()) return failed("Não encontrei texto nesta foto. Aproxime a câmera e evite reflexos.")
            post { say("Traduzindo…", true) }
            val ratio = maxOf(picture.width, picture.height) / 900f
            val made = placer.place(pixels, Box(0, 0, picture.width, picture.height), blocks, prefs.sourceOrNull, prefs.target,
                LayoutOptions(prefs.scale, smallest = 8f * ratio, comfortable = (picture.width * .6f).toInt()), stop)
            post {
                giveUp()
                if (placer.lacking.isNotEmpty()) giveUp = app.packs.await(placer.lacking) { post { app.work.execute(::work) } }
                placed = made
                say(null, false)
                if (made.isEmpty()) return@post failed("O texto desta foto já está em ${Languages.short(prefs.target)}.")
                viewer.contentDescription = made.joinToString("\n") { it.caption.text }
                Motion.run(420, Motion.out) { viewer.share = it }
                tools.visibility = View.VISIBLE
                tools.enter(context.dpf(24f), 420)
                if (prefs.keepHistory) app.disk.execute { app.history.add(made.map { Entry(System.currentTimeMillis(), it.caption.block.text, it.caption.text, it.language, prefs.target) }) }
            }
        } catch (_: Stopped) {
        } catch (e: PackMissing) { post { missing(e) }
        } catch (e: TranslationException) { failed(e.message!!)
        } catch (_: IOException) { failed("A leitura da foto falhou. Tente de novo.") }
    }
    private var gone = false
    /** Deixa de esperar o idioma que faltou a parte da foto. */
    private var giveUp: () -> Unit = {}

    private fun failed(message: String) { post { say(message, false) } }

    private fun missing(e: PackMissing) {
        say("Falta baixar ${Languages.short(e.packs[0].foreign)}.", false)
        stage.sheet("Baixar ${Languages.short(e.packs[0].foreign)}?") {
            add(context.note("São ${Languages.megabytes(e.packs.sumOf { it.downloadBytes })}, uma vez só. Você está na internet do celular."))
            add(PillButton(context, "Baixar agora", "baixar", Tone.Filled) { close(); app.allowedNow = true; say("Baixando…", true); app.work.execute(::work) })
        }
    }

    internal val done get() = placed.isNotEmpty()

    private fun show(translation: Boolean) { Motion.run(260, Motion.out, viewer.share, if (translation) 1f else 0f) { viewer.share = it } }

    private fun read() {
        try { Opener.show(context.window0!!, PageText.read(lines, "Foto")) } catch (e: ReadingException) { stage.notice(e.message!!) }
    }

    private fun copy() {
        context.copy(placed.joinToString("\n\n") { it.caption.text })
        stage.notice("Tradução copiada.", "confirmar")
    }

    private fun share() {
        val picture = picture ?: return
        app.work.execute {
            try {
                val whole = picture.copy(Bitmap.Config.ARGB_8888, true)
                val canvas = Canvas(whole)
                val own = Painter(context)
                placed.forEach { own.draw(canvas, it, right) }
                Photos.translated(context).outputStream().use { whole.compress(Bitmap.CompressFormat.JPEG, 92, it) }
                whole.recycle()
                post {
                    val send = Intent(Intent.ACTION_SEND).setType("image/jpeg").putExtra(Intent.EXTRA_STREAM, Photos.translatedUri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    send.clipData = android.content.ClipData.newRawUri(null, Photos.translatedUri)
                    context.startActivity(Intent.createChooser(send, null))
                }
            } catch (_: IOException) { post { stage.notice("Não há espaço para preparar a foto.") } } catch (_: OutOfMemoryError) { post { stage.notice("Esta imagem é grande demais para compartilhar.") } }
        }
    }

    override fun closed() { giveUp(); stop.stop() }

    override fun insets(edges: Rect, keyboard: Int) {
        host.insets(edges)
        viewer.edges.set(edges.left.toFloat(), edges.top + context.dpf(48f), edges.right.toFloat(), edges.bottom + context.dpf(84f))
        viewer.refit()
        for (view in listOf(tools, status)) (view.layoutParams as FrameLayout.LayoutParams).let { it.setMargins(context.dp(16), 0, context.dp(16), edges.bottom + context.dp(16)); view.requestLayout() }
    }

    companion object {
        /** Trocado nos testes, onde nao ha ML Kit. */
        var make: () -> Reader = ::MlKitReader
        private val reader get() = make()
    }
}
