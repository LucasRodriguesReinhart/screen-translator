package com.lnstudios.telatradutor.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Rect
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/**
 * O alto de uma tela: o titulo grande no comeco da lista e, quando ela rola, um pequeno na barra de vidro. O conteudo que rola e o
 * primeiro filho, e a barra fica por cima dele.
 */
@SuppressLint("ViewConstructor")
class TitledHost(context: Context, private val content: View, title: String, back: (() -> Unit)?, backTo: String? = null) : GlassHost(context) {
    val bar = GlassBar(context).apply { strength = 0f }
    private val line = FrameLayout(context)
    val small: TextView = context.label(title, 17f, 600, lines = 1) { gravity = Gravity.CENTER; alpha = 0f }
    val actions = context.row(2)
    private val tall = dp(48)

    init {
        addView(content, frame(MATCH, MATCH))
        bar.addView(line, frame(MATCH, tall, Gravity.BOTTOM))
        line.addView(small, frame(MATCH, MATCH) { setMargins(dp(96), 0, dp(96), 0) })
        if (back != null) line.addView(context.row(1) {
            setPadding(dp(6), 0, dp(14), 0)
            addView(IconView(context, "v-esquerda", 26f, palette.blueText, 2.3f))
            if (backTo != null) addView(context.label(backTo, 17f, color = palette.blueText, lines = 1))
            contentDescription = "Voltar"
            pressable(.94f, back)
        }, frame(WRAP, MATCH, Gravity.START))
        line.addView(actions, frame(WRAP, MATCH, Gravity.END) { marginEnd = dp(6) })
        addView(bar, frame(MATCH, tall))
    }

    fun insets(edges: Rect) {
        bar.layoutParams = bar.layoutParams.apply { height = edges.top + tall }
        bar.setPadding(edges.left, 0, edges.right, 0)
    }

    /** [scrolled]: quanto a lista andou; [large]: onde o titulo grande termina. */
    fun scrolled(scrolled: Int, large: Int) {
        val t = ((scrolled - large + dp(26)) / dpf(18f)).coerceIn(0f, 1f)
        bar.strength = t
        small.alpha = t
        small.translationY = (1 - t) * dpf(6f)
    }
}

/** Uma tela comum: titulo grande e blocos embaixo dele. */
@SuppressLint("ViewConstructor")
class ScrollScreen(context: Context, title: String, back: (() -> Unit)? = null, backTo: String? = null) {
    val content = context.column(18)
    val large: TextView = context.label(title, 34f, 700) {
        typeface = Fonts.display(context)
        setPadding(dp(4), 0, dp(4), 0)
        if (android.os.Build.VERSION.SDK_INT >= 28) isAccessibilityHeading = true
    }
    val scroll = object : ScrollView(context) {
        override fun onScrollChanged(l: Int, t: Int, oldl: Int, oldt: Int) { super.onScrollChanged(l, t, oldl, oldt); host.scrolled(t, large.top + content.top) }
    }
    val host: TitledHost by lazy { TitledHost(context, scroll, title, back, backTo) }
    private val hasBack = back != null

    init {
        scroll.isVerticalScrollBarEnabled = false
        scroll.clipToPadding = false
        scroll.addView(content, FrameLayout.LayoutParams(MATCH, WRAP))
        content.addView(large, LinearLayout.LayoutParams(MATCH, WRAP))
        scroll.isFillViewport = true
        host
    }

    /** [below]: o que flutua embaixo, alem da barra do sistema. */
    fun insets(edges: Rect, keyboard: Int, below: Int = 0) {
        host.insets(edges)
        val side = context.dp(16) + maxOf(0, (scroll.resources.displayMetrics.widthPixels - context.dp(680)) / 2)
        content.setPadding(edges.left + side, edges.top + context.dp(if (hasBack) 52 else 18), edges.right + side, context.dp(28) + maxOf(edges.bottom + below, keyboard))
    }

    private val context: Context get() = scroll.context
    fun add(view: View, params: LinearLayout.LayoutParams = size()) = content.addView(view, params)
    fun toTop() = scroll.smoothScrollTo(0, 0)
}
