package com.lnstudios.telatradutor.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Outline
import android.graphics.Paint
import android.graphics.drawable.ColorDrawable
import android.graphics.drawable.StateListDrawable
import android.view.Gravity
import android.view.View
import android.view.ViewOutlineProvider
import android.widget.LinearLayout
import android.widget.TextView

/** Arredonda o que esta dentro, no desenho e no toque. */
fun View.roundCorners(radius: Float) {
    outlineProvider = object : ViewOutlineProvider() { override fun getOutline(view: View, outline: Outline) = outline.setRoundRect(0, 0, view.width, view.height, radius) }
    clipToOutline = true
}

/** Um cartao com linhas, como as listas dos Ajustes do iOS: a risca entre duas linhas comeca no texto delas. */
@SuppressLint("ViewConstructor")
class Group(context: Context, inSheet: Boolean = false) : LinearLayout(context) {
    private val line = Paint().apply { color = palette.line; strokeWidth = maxOf(1f, dpf(.5f)) }

    init {
        orientation = VERTICAL
        setBackgroundColor(if (inSheet) palette.inSheet else palette.card)
        roundCorners(dpf(22f))
    }

    override fun dispatchDraw(canvas: Canvas) {
        super.dispatchDraw(canvas)
        var above: View? = null
        for (i in 0 until childCount) {
            val child = getChildAt(i)
            if (child.visibility != VISIBLE) continue
            if (above != null) {
                val inset = (child as? Row)?.textStart ?: dp(18)
                val y = child.top + child.translationY
                canvas.drawLine(inset.toFloat(), y, width.toFloat(), y, line)
            }
            above = child
        }
    }
}

/** Uma linha de lista: icone, nome, o que ele e agora, e uma seta ou um controle no fim. */
@SuppressLint("ViewConstructor")
class Row(context: Context, title: String, detail: String? = null, icon: View? = null, end: View? = null, arrow: Boolean = false, action: (() -> Unit)? = null) : LinearLayout(context) {
    val title: TextView = context.label(title, 17f, lines = 2)
    val detail: TextView = context.label(detail ?: "", 14f, color = palette.dim, lines = 4).apply { visibility = if (detail == null) GONE else VISIBLE }
    val value: TextView = context.label("", 17f, color = palette.dim, lines = 1).apply { visibility = GONE; gravity = Gravity.END }

    /** Onde o texto comeca: a risca de cima vem ate aqui. */
    var textStart = dp(18)
        private set

    init {
        orientation = HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
        minimumHeight = dp(52)
        setPadding(dp(18), dp(10), dp(16), dp(10))
        if (icon != null) {
            addView(icon, size(WRAP, WRAP) { marginEnd = dp(14) })
            icon.measure(0, 0)
            textStart += icon.measuredWidth + dp(14)
        }
        addView(context.column(3) { addView(this@Row.title); addView(this@Row.detail) }, size(0, WRAP, 1f))
        addView(value, size(WRAP, WRAP) { marginStart = dp(12) })
        value.maxWidth = dp(190)
        if (end != null) addView(end, size(WRAP, WRAP) { marginStart = dp(12) })
        if (arrow) addView(IconView(context, "v-direita", 17f, palette.faint, 2.4f), size(WRAP, WRAP) { marginStart = dp(6) })
        if (action != null) {
            isFocusable = true
            isClickable = true
            background = StateListDrawable().apply {
                setExitFadeDuration(260)
                addState(intArrayOf(android.R.attr.state_pressed), ColorDrawable(palette.pressed))
                addState(intArrayOf(android.R.attr.state_focused), ColorDrawable(palette.choice))
                addState(intArrayOf(), ColorDrawable(0))
            }
            setOnClickListener { action() }
        } else if (end is Toggle) {
            // A linha inteira liga e desliga; quem ouve a tela ouve uma coisa so.
            isClickable = true
            setOnClickListener { end.performClick() }
            end.contentDescription = title
        }
    }

    fun say(text: String?) { value.text = text; value.visibility = if (text.isNullOrEmpty()) GONE else VISIBLE }
    fun explain(text: String?) { detail.text = text; detail.visibility = if (text.isNullOrEmpty()) GONE else VISIBLE }
}

/** O nome em cima de um grupo, e a explicacao embaixo dele. */
fun Context.heading(text: String) = label(text, 20f, 700) { setPadding(dp(18), dp(6), dp(18), dp(2)) }.also { if (android.os.Build.VERSION.SDK_INT >= 28) it.isAccessibilityHeading = true }
fun Context.note(text: String) = label(text, 13.5f, color = palette.dim) { setPadding(dp(18), 0, dp(18), 0) }
