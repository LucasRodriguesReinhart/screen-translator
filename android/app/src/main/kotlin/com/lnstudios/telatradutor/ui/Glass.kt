package com.lnstudios.telatradutor.ui

import android.annotation.SuppressLint
import android.annotation.TargetApi
import android.content.Context
import android.graphics.Canvas
import android.graphics.Outline
import android.graphics.Paint
import android.graphics.RenderEffect
import android.graphics.RenderNode
import android.graphics.Shader
import android.os.Build
import android.view.Gravity
import android.view.View
import android.view.ViewOutlineProvider
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.math.max

/** Uma barra de vidro: o que passa embaixo dela aparece borrado. Ate o Android 11 ela e quase opaca. */
open class GlassBar(context: Context, val corner: Float = 0f) : FrameLayout(context) {
    private val edge = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeWidth = max(1f, dpf(.5f)) }
    private val fill = Paint(Paint.ANTI_ALIAS_FLAG)

    /** Quanto do vidro ja apareceu: a barra do alto so existe depois que a lista passa embaixo dela. */
    var strength = 1f
        set(value) { if (field != value) { field = value; invalidate(); (parent as? View)?.invalidate() } }

    /** Com o borrao, o vidro pode ser mais transparente. */
    internal var blurred = false

    init {
        setWillNotDraw(false)
        if (corner > 0) {
            outlineProvider = object : ViewOutlineProvider() { override fun getOutline(view: View, outline: Outline) { outline.setRoundRect(0, 0, view.width, view.height, corner); outline.alpha = .5f } }
            elevation = dpf(10f)
        }
    }

    override fun onDraw(canvas: Canvas) {
        if (strength <= 0f) return
        val w = width.toFloat()
        val h = height.toFloat()
        fill.color = fade(if (blurred) palette.glass else palette.glassSolid, strength)
        edge.color = fade(palette.glassEdge, strength)
        if (corner > 0) {
            canvas.drawRoundRect(0f, 0f, w, h, corner, corner, fill)
            val half = edge.strokeWidth / 2
            canvas.drawRoundRect(half, half, w - half, h - half, corner, corner, edge)
        } else {
            canvas.drawRect(0f, 0f, w, h, fill)
            canvas.drawLine(0f, h - edge.strokeWidth / 2, w, h - edge.strokeWidth / 2, edge)
        }
    }
}

/** Uma tela com barras de vidro por cima: o primeiro filho e o conteudo. */
open class GlassHost(context: Context) : FrameLayout(context) {
    private val nodes = HashMap<View, RenderNode>()

    override fun drawChild(canvas: Canvas, child: View, time: Long): Boolean {
        if (child is GlassBar && Build.VERSION.SDK_INT >= 31 && canvas.isHardwareAccelerated) {
            child.blurred = true
            if (child.strength > 0f && child.visibility == VISIBLE && child.width > 0) behind(canvas, child, time)
        }
        return super.drawChild(canvas, child, time)
    }

    @TargetApi(31)
    private fun behind(canvas: Canvas, bar: GlassBar, time: Long) {
        val content = getChildAt(0)
        val node = nodes.getOrPut(bar) {
            RenderNode("vidro").apply { setRenderEffect(RenderEffect.createBlurEffect(dpf(22f), dpf(22f), Shader.TileMode.CLAMP)); clipToOutline = true }
        }
        node.setPosition(0, 0, bar.width, bar.height)
        node.setOutline(Outline().apply { setRoundRect(0, 0, bar.width, bar.height, bar.corner) })
        node.alpha = bar.strength * bar.alpha
        val recording = node.beginRecording()
        recording.drawColor(palette.base)
        recording.translate(-bar.x, -bar.y)
        super.drawChild(recording, content, time)
        node.endRecording()
        canvas.save()
        canvas.translate(bar.x, bar.y)
        canvas.drawRenderNode(node)
        canvas.restore()
    }
}

/** As partes do aplicativo, numa capsula de vidro que flutua embaixo. */
@SuppressLint("ViewConstructor")
class TabBar(context: Context, private val tabs: List<Pair<String, String>>, chosen: Int, private val go: (Int) -> Unit) : GlassBar(context, context.dpf(32f)) {
    private val mark = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = palette.choice }
    private val icons = ArrayList<IconView>()
    private val names = ArrayList<TextView>()
    private var place = chosen.toFloat()
    private var run: android.animation.ValueAnimator? = null

    var chosen = chosen
        private set

    init {
        val line = LinearLayout(context)
        for ((i, tab) in tabs.withIndex()) {
            val (name, icon) = tab
            val picture = IconView(context, icon, 24f, palette.dim, 1.9f)
            val words = context.label(name, 11f, 600, lines = 1)
            icons += picture
            names += words
            line.addView(context.column(3) {
                gravity = Gravity.CENTER
                addView(picture, size(WRAP, WRAP))
                addView(words, size(WRAP, WRAP))
                contentDescription = name
                pressable(.92f) { if (i != this@TabBar.chosen) tick(); go(i) }
            }, LinearLayout.LayoutParams(0, MATCH, 1f))
        }
        addView(line, frame(MATCH, MATCH))
        setPadding(dp(5), dp(5), dp(5), dp(5))
        paint()
    }

    private fun paint() = icons.indices.forEach { i ->
        val color = if (i == chosen) palette.blueText else palette.dim
        icons[i].tint = color
        names[i].setTextColor(color)
        (names[i].parent as View).isSelected = i == chosen
    }

    fun set(index: Int) {
        chosen = index
        paint()
        run?.cancel()
        run = Motion.run(460, Motion.spring, place, index.toFloat()) { place = it; invalidate() }
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val gap = dpf(5f)
        val part = (width - 2 * gap) / tabs.size
        val x = gap + part * place
        val r = (height - 2 * gap) / 2
        canvas.drawRoundRect(x, gap, x + part, height - gap, r, r, mark)
    }
}
