package com.lnstudios.telatradutor.pages

import android.graphics.Rect
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import com.lnstudios.telatradutor.ui.GlassHost
import com.lnstudios.telatradutor.ui.MATCH
import com.lnstudios.telatradutor.ui.Motion
import com.lnstudios.telatradutor.ui.Page
import com.lnstudios.telatradutor.ui.Stage
import com.lnstudios.telatradutor.ui.TabBar
import com.lnstudios.telatradutor.ui.Tabs
import com.lnstudios.telatradutor.ui.dp
import com.lnstudios.telatradutor.ui.dpf
import com.lnstudios.telatradutor.ui.frame

/** Uma das quatro partes do aplicativo. */
abstract class TabPage(stage: Stage) : Page(stage) {
    /** Quanto a lista andou: trocar de tema nao perde o lugar. */
    open var scroll = 0
}

/** A primeira tela: as quatro partes e a barra de vidro que troca entre elas. */
class HomePage(stage: Stage, start: Int) : Page(stage), Tabs {
    private val content = FrameLayout(context)
    private val made = arrayOfNulls<TabPage>(4)
    private val edges = Rect()
    private var keyboard = 0
    private var visible = false
    private val bar = TabBar(context, listOf("Traduzir" to "conversa", "Leitor" to "livro", "Histórico" to "tempo", "Ajustes" to "ajustes"), start, ::go)

    override val root = GlassHost(context).apply { addView(content, frame(MATCH, MATCH)); addView(bar, frame(MATCH, context.dp(66), Gravity.BOTTOM)) }

    var chosen = start
        private set
    private val current get() = tab(chosen)
    var scroll get() = current.scroll; set(value) { current.scroll = value }

    init { content.addView(current.root, frame(MATCH, MATCH)) }

    private fun tab(index: Int): TabPage = made[index] ?: when (index) {
        0 -> TranslatePage(stage)
        1 -> ReaderPage(stage)
        2 -> HistoryPage(stage)
        else -> SettingsPage(stage)
    }.also { made[index] = it }

    fun go(index: Int) {
        if (index == chosen) return current.toTop()
        val old = current
        val forward = index > chosen
        chosen = index
        bar.set(index)
        val new = current
        stage.hideKeyboard()
        old.root.animate().cancel()
        content.removeView(old.root)
        old.hidden()
        content.addView(new.root, frame(MATCH, MATCH))
        new.insets(edges, keyboard)
        if (visible) new.shown()
        new.root.alpha = 0f
        new.root.translationX = context.dpf(if (forward) 18f else -18f)
        new.root.animate().alpha(1f).translationX(0f).setDuration(320).setInterpolator(Motion.glide).start()
        stage.changed()
    }

    override fun shown() { visible = true; current.shown() }
    override fun hidden() { visible = false; current.hidden() }
    override fun closed() = made.forEach { it?.closed() }

    /** Voltar em outra aba vai para a primeira, como em todo aplicativo do Android. */
    override val canGoBack get() = chosen != 0
    override fun back(): Boolean { if (chosen == 0) return false; go(0); return true }

    override fun insets(edges: Rect, keyboard: Int) {
        this.edges.set(edges)
        this.keyboard = keyboard
        val side = maxOf(context.dp(18), (context.resources.displayMetrics.widthPixels - context.dp(440)) / 2)
        (bar.layoutParams as FrameLayout.LayoutParams).setMargins(side + edges.left, 0, side + edges.right, maxOf(edges.bottom, context.dp(12)) + context.dp(4))
        bar.requestLayout()
        // Com o teclado aberto a barra so ocuparia lugar.
        bar.visibility = if (keyboard > 0) View.GONE else View.VISIBLE
        made.forEach { it?.insets(Rect(edges.left, edges.top, edges.right, edges.bottom + context.dp(66 + 12)), keyboard) }
    }
}
