package com.lnstudios.telatradutor.screen

import android.animation.ValueAnimator
import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.RadialGradient
import android.graphics.Shader
import android.os.Build
import android.view.Gravity
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.WindowManager
import android.view.accessibility.AccessibilityNodeInfo
import android.widget.FrameLayout
import android.widget.TextView
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.ui.*
import kotlin.math.abs
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/** O botao que fica por cima dos outros aplicativos: toque traduz, segurar abre o menu, arrastar o leva para outro canto. */
@SuppressLint("ViewConstructor")
open class Bubble(context: Context, private var right: Boolean, private var level: Float, private val tap: () -> Unit, private val hold: () -> Unit, private val moved: (Boolean, Float) -> Unit) : View(context) {
    private var layer = Layer(context)
    private val side = dp(SIDE)
    private val params = layer.of(floating(side, side, WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE))
    private var screen = Box(0, 0, 1, 1)
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val shine = Paint(Paint.ANTI_ALIAS_FLAG)
    private val dusk = Paint(Paint.ANTI_ALIAS_FLAG)
    private var run: ValueAnimator? = null
    private var calm: ValueAnimator? = null
    private var shown = 1f
    private var added = false

    /** Esta lendo ou traduzindo. */
    var busy = false
        set(value) { if (field != value) { field = value; wake(); invalidate(); if (!value) idle() } }

    /** Traduz sozinho: o ponto laranja. */
    var live = false
        set(value) { field = value; contentDescription = if (value) "Tradutor, traduzindo sozinho. Toque para pausar, segure para abrir o menu" else "Traduzir a tela. Segure para abrir o menu"; invalidate() }

    /** Onde ele esta agora, em pontos da tela: o que ha embaixo dele nao se le. */
    val box get() = Box(params.x, params.y, side, side)

    init { live = false }

    /** [area]: a tela sem as barras do sistema. */
    fun place(area: Box) {
        screen = area
        run?.cancel()
        params.x = edge()
        params.y = (area.y + (area.h - side) * level.coerceIn(0f, 1f)).roundToInt()
        if (!added) {
            added = true
            layer.windows.addView(this, params)
            scaleX = .2f
            scaleY = .2f
            shown = 0f
            Motion.run(520, Motion.spring) { shown = it.coerceIn(0f, 1f); scaleX = .2f + .8f * it; scaleY = scaleX; invalidate() }
            idle()
        } else update()
    }

    private fun edge() = if (right) screen.right - side + dp(3) else screen.x - dp(3)
    private fun update() { if (added) layer.windows.updateViewLayout(this, params) }

    /** Volta para cima das outras janelas nossas. */
    fun raise() {
        if (!added) return
        try { layer.windows.removeViewImmediate(this) } catch (_: IllegalArgumentException) { }
        layer = Layer(context)
        layer.windows.addView(this, layer.of(params))
    }

    // ---- toque ----

    private val slop = ViewConfiguration.get(context).scaledTouchSlop
    private var downX = 0f
    private var downY = 0f
    private var fromX = 0
    private var fromY = 0
    private var dragging = false
    private var held = false
    private var lastX = 0f
    private var lastT = 0L
    private var speed = 0f
    private val long = Runnable { held = true; performHapticFeedback(HapticFeedbackConstants.LONG_PRESS); shrink(1f); hold() }

    private fun shrink(to: Float) = animate().scaleX(to).scaleY(to).setDuration(if (to < 1) 120 else 420).setInterpolator(if (to < 1) Motion.out else Motion.spring).start()

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                run?.cancel()
                downX = e.rawX; downY = e.rawY; fromX = params.x; fromY = params.y
                lastX = e.rawX; lastT = e.eventTime; speed = 0f
                dragging = false; held = false
                wake()
                shrink(.9f)
                postDelayed(long, ViewConfiguration.getLongPressTimeout().toLong())
            }
            MotionEvent.ACTION_MOVE -> {
                if (!dragging && !held && hypot(e.rawX - downX, e.rawY - downY) > slop) { dragging = true; removeCallbacks(long) }
                if (dragging) {
                    val time = e.eventTime - lastT
                    if (time > 0) speed = speed * .4f + (e.rawX - lastX) / time * 600
                    lastX = e.rawX; lastT = e.eventTime
                    params.x = (fromX + e.rawX - downX).roundToInt()
                    params.y = (fromY + e.rawY - downY).roundToInt().coerceIn(screen.y, screen.bottom - side)
                    update()
                }
            }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                removeCallbacks(long)
                shrink(1f)
                if (dragging) settle() else if (!held && e.actionMasked == MotionEvent.ACTION_UP) performClick()
                idle()
            }
        }
        return true
    }

    override fun performClick(): Boolean { super.performClick(); performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); tap(); return true }
    override fun performLongClick(): Boolean { hold(); return true }
    override fun onInitializeAccessibilityNodeInfo(info: AccessibilityNodeInfo) {
        super.onInitializeAccessibilityNodeInfo(info)
        info.className = "android.widget.Button"
        info.isLongClickable = true
        info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_LONG_CLICK)
    }

    /** Solto, vai para a borda mais perto, ou para onde foi jogado. */
    private fun settle() {
        val middle = params.x + side / 2f + speed * .12f
        right = middle > screen.x + screen.w / 2f
        level = ((params.y - screen.y).toFloat() / max(1, screen.h - side)).coerceIn(0f, 1f)
        val from = params.x
        val to = edge()
        run = Motion.run(480, Motion.spring, done = { moved(right, level) }) { params.x = (from + (to - from) * it).roundToInt(); update() }
    }

    // ---- parado, some um pouco ----

    private val fall = Runnable { calm = Motion.run(500, Motion.ease, shown, .45f) { shown = it; invalidate() } }
    private fun idle() { removeCallbacks(fall); if (!busy) postDelayed(fall, 2600) }
    private fun wake() { removeCallbacks(fall); calm?.cancel(); if (added) { shown = 1f; invalidate() } }

    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(side, side)

    override fun onDraw(canvas: Canvas) {
        val c = side / 2f
        val r = dpf(23f)
        val a = (shown * 255).toInt()
        if (shine.shader == null) {
            // Sem elevation: a sombra desenhada custa menos que uma janela maior com sombra de verdade.
            val far = r + dpf(5.5f)
            val near = r / far
            dusk.shader = RadialGradient(c, c + dpf(1f), far, intArrayOf(0x46000000, 0x46000000, 0x1E000000, 0x08000000, 0), floatArrayOf(0f, near * .97f, near + (1 - near) * .35f, near + (1 - near) * .7f, 1f), Shader.TileMode.CLAMP)
            shine.shader = LinearGradient(0f, c - r, 0f, c + r, 0xFF4B95FF.toInt(), 0xFF0A5FE8.toInt(), Shader.TileMode.CLAMP)
        }
        dusk.alpha = a
        canvas.drawCircle(c, c + dpf(1f), r + dpf(5.5f), dusk)
        shine.alpha = a
        canvas.drawCircle(c, c, r, shine)
        val icon = dpf(28f)
        // Passo a passo, e nao a cada quadro: cada desenho nosso faz o Android compor e copiar a tela inteira de novo, bem na hora de ler.
        if (busy) {
            Spinner.spokes(canvas, paint, c, c, dpf(28f), -1, drawingTime)
            if (isShown) postInvalidateDelayed(Spinner.SPOKE)
        } else {
            Icons.draw(canvas, "marca", c - icon / 2, c - icon / 2, icon, fade(-1, shown))
            Icons.draw(canvas, "til", c - icon / 2, c - icon / 2, icon, fade(0xFFFFA33A.toInt(), shown))
        }
        if (live) {
            val x = c + r * .7f * if (right) -1 else 1
            val y = c - r * .7f
            paint.color = fade(-1, shown)
            canvas.drawCircle(x, y, dpf(7f), paint)
            paint.color = fade(0xFFFF7A1A.toInt(), shown)
            canvas.drawCircle(x, y, dpf(5f), paint)
        }
    }

    fun remove() {
        run?.cancel()
        calm?.cancel()
        removeCallbacks(fall)
        removeCallbacks(long)
        if (added) try { layer.windows.removeViewImmediate(this) } catch (_: IllegalArgumentException) { }
        added = false
    }

    companion object { const val SIDE = 58 }
}

/** Uma frase curta ao lado do botao: o que falta, o que deu errado. Tocar nela faz o que ela oferece. */
@SuppressLint("ViewConstructor")
class Whisper(context: Context) : FrameLayout(context) {
    private var layer = Layer(context)
    private val words: TextView = context.label("", 14.5f, 600, 0xFFFFFFFF.toInt(), 4)
    private var added = false
    private var leaving = false
    private var action: (() -> Unit)? = null
    private val away = Runnable(::hide)

    /** Onde esta na tela: nao se le o que ela diz. */
    var box = Box(0, 0, 0, 0)
        private set

    /** Saiu da tela: o que estava embaixo dela ja pode ser lido. */
    var gone: () -> Unit = {}

    init {
        addView(words, frame(WRAP, WRAP) { setMargins(dp(4), dp(4), dp(4), dp(4)) })
        words.background = rounded(0xF01C1C1E.toInt(), dpf(20f))
        words.pad(16, 11)
        words.maxWidth = dp(250)
        isClickable = true
        setOnClickListener { val act = action; hide(); act?.invoke() }
        accessibilityLiveRegion = ACCESSIBILITY_LIVE_REGION_POLITE
    }

    /** [near]: o botao. [ms] zero = fica ate outra ordem. */
    fun say(text: String, near: Box, screen: Box, ms: Long = max(2800L, text.length * 70L), action: (() -> Unit)? = null) {
        this.action = action
        val same = added && !leaving && words.text.toString() == text
        leaving = false
        words.text = text
        measure(MeasureSpec.makeMeasureSpec(screen.w - dp(80), MeasureSpec.AT_MOST), 0)
        val right = near.centerX > screen.centerX
        val x = if (right) near.x - measuredWidth - dp(2) else near.right + dp(2)
        val y = (near.centerY - measuredHeight / 2).coerceIn(screen.y, max(screen.y, screen.bottom - measuredHeight))
        if (!added) layer = Layer(context)
        val params = layer.of(floating(measuredWidth, measuredHeight, WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE))
        params.x = x
        params.y = y
        box = Box(x, y, measuredWidth, measuredHeight)
        if (added) layer.windows.updateViewLayout(this, params) else { layer.windows.addView(this, params); added = true }
        if (!same) {
            words.pivotX = if (right) measuredWidth.toFloat() else 0f
            words.pivotY = measuredHeight / 2f
            words.alpha = 0f; words.scaleX = .8f; words.scaleY = .8f
            words.animate().alpha(1f).scaleX(1f).scaleY(1f).setDuration(420).setInterpolator(Motion.spring).start()
        }
        removeCallbacks(away)
        if (ms > 0) postDelayed(away, ms)
    }

    fun hide() {
        removeCallbacks(away)
        action = null
        if (!added) return
        leaving = true
        words.animate().alpha(0f).setDuration(160).setInterpolator(Motion.out).withEndAction(::remove).start()
    }

    fun remove() {
        removeCallbacks(away)
        words.animate().cancel()
        if (!added) return
        try { layer.windows.removeViewImmediate(this) } catch (_: IllegalArgumentException) { }
        added = false
        box = Box(0, 0, 0, 0)
        gone()
    }
}

/** O cartao que abre ao lado do botao, com o que se faz sem sair do aplicativo em que se esta lendo. */
@SuppressLint("ViewConstructor")
class Menu(context: Context, private val near: Box, private val area: Box, private val closed: () -> Unit) : FrameLayout(context) {
    private val layer = Layer(context)
    private val veil = View(context).apply { setBackgroundColor(0x40000000); alpha = 0f; contentDescription = "Fechar o menu"; setOnClickListener { close() } }
    private val card = object : FrameLayout(context) {
        override fun onMeasure(w: Int, h: Int) = super.onMeasure(w, MeasureSpec.makeMeasureSpec(area.h - dp(24), MeasureSpec.AT_MOST))
    }
    private val right = near.centerX > area.centerX
    private var leaving = false

    init {
        addView(veil, frame(MATCH, MATCH))
        card.background = rounded(palette.sheet, dpf(26f))
        card.elevation = dpf(18f)
        card.roundCorners(dpf(26f))
        card.isClickable = true
        addView(card, frame(dp(292), WRAP))
        card.addOnLayoutChangeListener { _, _, _, _, _, _, _, _, _ -> put() }
        isFocusableInTouchMode = true
    }

    /** O que esta no cartao. Trocar anima de um para o outro. */
    fun fill(content: View) {
        val old = card.getChildAt(0)
        card.addView(content, frame(MATCH, WRAP))
        if (old != null) {
            card.removeView(old)
            content.enter(0f, 220)
        }
    }

    /** Ao lado do botao, sem sair da tela. */
    private fun put() {
        val place = IntArray(2).also(::getLocationOnScreen)
        val x = if (right) near.x - card.width - dp(4) else near.right + dp(4)
        val y = (near.centerY - card.height / 2).coerceIn(area.y + dp(12), max(area.y + dp(12), area.bottom - card.height - dp(12)))
        card.translationX = (x - place[0]).toFloat().coerceIn(dpf(8f), max(dpf(8f), width - card.width - dpf(8f)))
        card.translationY = (y - place[1]).toFloat()
        card.pivotX = if (right) card.width.toFloat() else 0f
        card.pivotY = (near.centerY - y).toFloat().coerceIn(0f, card.height.toFloat())
    }

    fun open(width: Int, height: Int) {
        layer.windows.addView(this, layer.of(floating(width, height, 0)))
        requestFocus()
        if (Build.VERSION.SDK_INT >= 33) findOnBackInvokedDispatcher()?.registerOnBackInvokedCallback(android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, ::close)
        card.alpha = 0f
        card.scaleX = .4f
        card.scaleY = .4f
        card.animate().alpha(1f).scaleX(1f).scaleY(1f).setDuration(460).setInterpolator(Motion.spring).start()
        veil.animate().alpha(1f).setDuration(220).start()
    }

    override fun dispatchKeyEvent(e: android.view.KeyEvent): Boolean {
        if (e.keyCode == android.view.KeyEvent.KEYCODE_BACK) { if (e.action == android.view.KeyEvent.ACTION_UP) close(); return true }
        return super.dispatchKeyEvent(e)
    }

    fun close(after: () -> Unit = {}) {
        if (leaving) return
        leaving = true
        veil.animate().alpha(0f).setDuration(150).start()
        card.animate().alpha(0f).scaleX(.7f).scaleY(.7f).setDuration(150).setInterpolator(Motion.out).withEndAction { remove(); closed(); after() }.start()
    }
    private fun close() = close {}

    fun remove() {
        card.animate().cancel()
        if (parent != null) try { layer.windows.removeViewImmediate(this) } catch (_: IllegalArgumentException) { }
    }
}
