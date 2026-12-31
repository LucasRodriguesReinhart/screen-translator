package com.lnstudios.telatradutor.pages

import android.annotation.SuppressLint
import android.view.View
import android.widget.FrameLayout
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.TranslationException
import com.lnstudios.telatradutor.ui.Group
import com.lnstudios.telatradutor.ui.Ring
import com.lnstudios.telatradutor.ui.Row
import com.lnstudios.telatradutor.ui.Stage
import com.lnstudios.telatradutor.ui.Tile
import com.lnstudios.telatradutor.ui.frame
import com.lnstudios.telatradutor.ui.palette
import com.lnstudios.telatradutor.ui.pressable

/** A linha que aparece enquanto falta baixar o par de idiomas escolhido: comeca sozinha no Wi-Fi e pergunta na internet do chip. */
@SuppressLint("ViewConstructor")
class PackBar(private val stage: Stage) : FrameLayout(stage.context) {
    private val packs = context.app.packs
    private val ring = Ring(context).apply { visibility = GONE; contentDescription = "Parar o download" }
    private val row = Row(context, "", " ", Tile(context, "baixar", palette.tileOrange), ring, action = ::press)
    private var route: List<LanguagePack> = emptyList()
    private var unwatch: (() -> Unit)? = null
    private var failed: String? = null
    private var stopped = false

    /** O que falta acabou de chegar. */
    var ready: () -> Unit = {}

    init {
        addView(Group(context).apply { addView(row) }, frame())
        ring.pressable(.9f) { stopped = true; route.forEach(packs::cancel) }
        visibility = GONE
    }

    /** [source] null = descobrir: vale o ingles, de onde vem a maior parte do que se le. */
    fun set(source: String?, target: String) {
        val from = source ?: if (LanguagePack.code(target) == "en") "pt" else "en"
        val new = LanguagePack.route(from, target) ?: emptyList()
        if (new != route) { route = new; failed = null; stopped = false }
        row.title.text = "Baixando ${Languages.short(from)}"
        update()
        if (absent().isNotEmpty() && !stopped && failed == null && context.app.online(freeOnly = context.app.prefs.freeNetworkOnly && !context.app.allowedNow)) download()
    }

    private fun absent() = route.filterNot { packs.has(it) }

    private fun press() {
        if (absent().any { packs.progressOf(it) != null }) return
        stopped = false
        failed = null
        if (!context.app.online()) return stage.notice("Sem internet. Conecte-se para baixar o idioma, uma vez só.")
        context.app.allowedNow = true
        download()
    }

    private fun download() {
        val wanted = absent()
        context.app.work.execute {
            try {
                wanted.forEach(packs::start)
                wanted.forEach { packs.ensure(it) }
                App.handler.post { if (absent().isEmpty()) ready() }
            } catch (e: TranslationException) { App.handler.post { failed = e.message; if (!stopped) stage.notice(e.message!!); update() } }
        }
        update()
    }

    private fun update() {
        val absent = absent()
        if (absent.isEmpty()) {
            if (visibility == VISIBLE) animate().alpha(0f).setDuration(260).withEndAction { visibility = GONE; alpha = 1f }.start()
            return
        }
        visibility = VISIBLE
        val running = absent.mapNotNull { packs.progressOf(it) }
        val size = absent.sumOf { it.downloadBytes }
        val language = Languages.short(route.first().let { if (it.source == "en") route.last().foreign else it.source }.let { if (LanguagePack.code(context.app.prefs.target) == it) route.first().source else it })
        ring.visibility = if (running.isEmpty()) GONE else VISIBLE
        if (running.isEmpty()) {
            row.title.text = "Baixar $language"
            row.explain(failed ?: "${Languages.megabytes(size)}, uma vez só. Depois traduz sem internet.")
        } else {
            val done = running.sumOf { it.done }
            ring.share = done.toFloat() / size
            row.title.text = "Baixando $language"
            row.explain("${Languages.megabytes(done)} de ${Languages.megabytes(size)}")
        }
    }

    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        unwatch = packs.watch { App.handler.post(::update) }
    }
    override fun onDetachedFromWindow() { super.onDetachedFromWindow(); unwatch?.invoke() }
    override fun getAccessibilityClassName(): CharSequence = View::class.java.name
}
