package com.lnstudios.telatradutor.ui

import android.animation.ValueAnimator
import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.os.Bundle
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.accessibility.AccessibilityNodeInfo
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/** A chave do iOS: o polegar estica com o dedo em cima e corre com a mola. */
@SuppressLint("ViewConstructor", "ClickableViewAccessibility")
class Toggle(context: Context, on: Boolean, private val changed: (Boolean) -> Unit) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private var place = if (on) 1f else 0f
    private var stretch = 0f
    private var run: ValueAnimator? = null
    private var press: ValueAnimator? = null
    private val drag = Drag(this, false)
    private var from = 0f
    private var dragging = false

    var on = on
        private set

    init { isClickable = true; isFocusable = true }

    fun set(value: Boolean, tell: Boolean = false) {
        val new = value != on
        on = value
        slide()
        if (new && tell) { tick(); changed(value) }
    }

    private fun slide() {
        run?.cancel()
        run = Motion.run(340, Motion.spring, place, if (on) 1f else 0f) { place = it; invalidate() }
    }

    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(dp(51), dp(31))
    override fun performClick(): Boolean { super.performClick(); set(!on, true); return true }

    override fun onTouchEvent(e: MotionEvent): Boolean {
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> { drag.down(e); from = place; dragging = false; stretch(1f) }
            MotionEvent.ACTION_MOVE -> {
                if (!dragging && drag.caught(e, false)) { dragging = true; parent.requestDisallowInterceptTouchEvent(true); drag.catchHere(e) }
                if (dragging) { drag.move(e); run?.cancel(); place = (from + drag.moved / dpf(20f)).coerceIn(0f, 1f); invalidate() }
            }
            MotionEvent.ACTION_UP -> { stretch(0f); if (dragging) set(place > .5f, true) else performClick() }
            MotionEvent.ACTION_CANCEL -> { stretch(0f); slide() }
        }
        return true
    }

    private fun stretch(to: Float) {
        press?.cancel()
        press = Motion.run(180, Motion.out, stretch, to) { stretch = it; invalidate() }
    }

    override fun onDraw(canvas: Canvas) {
        val w = width.toFloat()
        val h = height.toFloat()
        val p = place.coerceIn(0f, 1f)
        paint.color = mix(palette.off, palette.blue, p)
        canvas.drawRoundRect(0f, 0f, w, h, h / 2, h / 2, paint)
        val gap = dpf(2f)
        val thumb = h - 2 * gap
        val wide = thumb + dpf(6f) * stretch
        val x = gap + (w - 2 * gap - wide) * place
        paint.color = 0xFFFFFFFF.toInt()
        paint.setShadowLayer(dpf(3f), 0f, dpf(1.5f), 0x33000000)
        canvas.drawRoundRect(x, gap, x + wide, gap + thumb, thumb / 2, thumb / 2, paint)
        paint.clearShadowLayer()
    }

    override fun onInitializeAccessibilityNodeInfo(info: AccessibilityNodeInfo) {
        super.onInitializeAccessibilityNodeInfo(info)
        info.className = "android.widget.Switch"
        info.isCheckable = true
        @Suppress("DEPRECATION")
        info.isChecked = on
    }
}

/** O controle de partes do iOS: a escolha corre embaixo das palavras. */
@SuppressLint("ViewConstructor", "ClickableViewAccessibility")
class Segmented(context: Context, private val names: List<String>, chosen: Int, private val changed: (Int) -> Unit) : FrameLayout(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private var place = chosen.toFloat()
    private var run: ValueAnimator? = null
    private val texts: List<TextView>

    var chosen = chosen
        private set

    init {
        setWillNotDraw(false)
        val line = LinearLayout(context)
        texts = names.mapIndexed { i, name ->
            context.label(name, 14f, if (i == chosen) 600 else 400, lines = 1) {
                gravity = Gravity.CENTER
                setPadding(dp(6), dp(9), dp(6), dp(9))
                isClickable = true
                isFocusable = true
                setOnClickListener { choose(i) }
            }.also { line.addView(it, LinearLayout.LayoutParams(0, WRAP, 1f)) }
        }
        addView(line, frame())
        setPadding(dp(2), dp(2), dp(2), dp(2))
        mark()
    }

    private fun mark() = texts.forEachIndexed { i, text -> text.isSelected = i == chosen; text.typeface = Fonts.of(context, if (i == chosen) 600 else 400) }

    private fun choose(index: Int) {
        if (index == chosen) return
        set(index)
        tick()
        changed(index)
    }

    fun set(index: Int) {
        chosen = index
        mark()
        run?.cancel()
        run = Motion.run(380, Motion.spring, place, index.toFloat()) { place = it; invalidate() }
    }

    override fun onDraw(canvas: Canvas) {
        val r = dpf(10f)
        paint.color = palette.field
        canvas.drawRoundRect(0f, 0f, width.toFloat(), height.toFloat(), r, r, paint)
        val gap = dpf(2f)
        val part = (width - 2 * gap) / names.size
        val x = gap + part * place.coerceIn(0f, names.size - 1f)
        paint.color = palette.thumb
        paint.setShadowLayer(dpf(4f), 0f, dpf(1.5f), 0x24000000)
        canvas.drawRoundRect(x, gap, x + part, height - gap, r - gap, r - gap, paint)
        paint.clearShadowLayer()
    }
}

/** O deslizante: de [from] a [to], de [step] em [step]. */
@SuppressLint("ViewConstructor", "ClickableViewAccessibility")
class Slider(context: Context, private val name: String, private val from: Float, private val to: Float, private val step: Float, value: Float, private val say: (Float) -> String, private val changed: (Float, Boolean) -> Unit) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private var grow = 0f
    private var press: ValueAnimator? = null

    var value = value
        private set

    init { isFocusable = true; describe() }

    private fun describe() { contentDescription = "$name, ${say(value)}" }
    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(MeasureSpec.getSize(w), dp(44))
    private val radius get() = dpf(13f)

    private fun set(new: Float, final: Boolean) {
        val round = (((new - from) / step).roundToInt() * step + from).coerceIn(from, to)
        if (round != value) { value = round; tick(); describe(); invalidate(); changed(round, false) }
        if (final) changed(value, true)
    }

    override fun onTouchEvent(e: MotionEvent): Boolean {
        fun at() = from + (to - from) * ((e.x - radius) / (width - 2 * radius)).coerceIn(0f, 1f)
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> { parent.requestDisallowInterceptTouchEvent(true); grow(1f); set(at(), false) }
            MotionEvent.ACTION_MOVE -> set(at(), false)
            MotionEvent.ACTION_UP -> { grow(0f); set(at(), true) }
            MotionEvent.ACTION_CANCEL -> { grow(0f); set(value, true) }
        }
        return true
    }

    private fun grow(to: Float) {
        press?.cancel()
        press = Motion.run(260, Motion.spring, grow, to) { grow = it; invalidate() }
    }

    override fun onDraw(canvas: Canvas) {
        val y = height / 2f
        val r = radius
        val x = r + (width - 2 * r) * (value - from) / (to - from)
        val thick = dpf(2f)
        paint.color = palette.field
        canvas.drawRoundRect(0f, y - thick, width.toFloat(), y + thick, thick, thick, paint)
        paint.color = palette.blue
        canvas.drawRoundRect(0f, y - thick, x, y + thick, thick, thick, paint)
        paint.color = 0xFFFFFFFF.toInt()
        paint.setShadowLayer(dpf(5f), 0f, dpf(2f), 0x40000000)
        canvas.drawCircle(x, y, r * (1 + .12f * grow), paint)
        paint.clearShadowLayer()
    }

    override fun onInitializeAccessibilityNodeInfo(info: AccessibilityNodeInfo) {
        super.onInitializeAccessibilityNodeInfo(info)
        info.className = "android.widget.SeekBar"
        info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_FORWARD)
        info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_BACKWARD)
    }

    override fun performAccessibilityAction(action: Int, arguments: Bundle?): Boolean {
        when (action) {
            AccessibilityNodeInfo.ACTION_SCROLL_FORWARD -> set(value + step, true)
            AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD -> set(value - step, true)
            else -> return super.performAccessibilityAction(action, arguments)
        }
        return true
    }
}

/** Um botao de texto, com icone se houver. */
enum class Tone { Filled, Tinted, Plain, White, Danger }

@SuppressLint("ViewConstructor")
class PillButton(context: Context, text: String, icon: String?, private val tone: Tone, private val action: () -> Unit) : LinearLayout(context) {
    private val picture: IconView?
    private val words: TextView
    private val ink get() = when (tone) { Tone.Filled -> 0xFFFFFFFF.toInt(); Tone.White -> palette.blue; Tone.Danger -> palette.red; else -> palette.blueText }

    init {
        gravity = Gravity.CENTER
        orientation = HORIZONTAL
        minimumHeight = dp(50)
        setPadding(dp(18), dp(8), dp(18), dp(8))
        background = rounded(when (tone) { Tone.Filled -> palette.blue; Tone.Tinted -> palette.choice; Tone.White -> 0xFFFFFFFF.toInt(); Tone.Danger -> fade(palette.red, .12f); Tone.Plain -> 0 }, dpf(25f))
        picture = icon?.let { IconView(context, it, 20f, ink, 2f) }?.also { addView(it, size(WRAP, WRAP) { marginEnd = dp(8) }) }
        words = context.label(text, 17f, 600, ink, lines = 1)
        addView(words, size(WRAP, WRAP))
        contentDescription = text
        pressable(.97f) { action() }
    }

    fun set(text: String, icon: String? = null) {
        if (words.text != text) { words.text = text; contentDescription = text }
        if (icon != null) picture?.icon = icon
    }

    override fun setEnabled(enabled: Boolean) { super.setEnabled(enabled); alpha = if (enabled) 1f else .45f; isClickable = enabled }
}

/** Um botao redondo so com o icone. */
fun Context.roundButton(icon: String, says: String, side: Float = 36f, tint: Int = palette.blueText, back: Int = palette.field, picture: Float = side * .56f, action: () -> Unit) =
    object : FrameLayout(this) {
        // O alvo do dedo tem pelo menos 44, mesmo quando o desenho e menor.
        override fun onMeasure(w: Int, h: Int) { val s = max(dp(44), dp(side)); super.onMeasure(MeasureSpec.makeMeasureSpec(s, MeasureSpec.EXACTLY), MeasureSpec.makeMeasureSpec(s, MeasureSpec.EXACTLY)) }
    }.apply {
        addView(View(context).apply { background = rounded(back, dpf(side)) }, frame(dp(side), dp(side), Gravity.CENTER))
        addView(IconView(context, icon, picture, tint, 2f), frame(WRAP, WRAP, Gravity.CENTER))
        contentDescription = says
        pressable(.88f, action)
    }

/** A roda de quem espera: doze tracos, como a do iOS. Parada quando nao se ve. */
class Spinner(context: Context, private val size: Float = 20f, private val tint: Int? = null) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(dp(size), dp(size))
    override fun onDraw(canvas: Canvas) {
        spokes(canvas, paint, width / 2f, height / 2f, width.toFloat(), tint ?: palette.dim, drawingTime)
        if (isShown) postInvalidateDelayed(SPOKE)
    }

    companion object {
        /** Quanto cada raio fica aceso: doze passos por segundo, como no iOS, e nao um desenho novo a cada quadro da tela. */
        const val SPOKE = 83L

        fun spokes(canvas: Canvas, paint: Paint, x: Float, y: Float, size: Float, color: Int, time: Long) {
            val step = (time / SPOKE % 12).toInt()
            paint.strokeCap = Paint.Cap.ROUND
            paint.strokeWidth = size * .085f
            for (i in 0 until 12) {
                paint.color = fade(color, 1f - ((step - i + 12) % 12) / 12f * .85f)
                canvas.save()
                canvas.rotate(i * 30f, x, y)
                canvas.drawLine(x, y - size * .44f, x, y - size * .24f, paint)
                canvas.restore()
            }
        }
    }
}

/** O anel de um download: enche de azul; tocar nele para. */
@SuppressLint("ViewConstructor")
class Ring(context: Context) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND }
    var share = 0f
        set(value) { if (abs(value - field) > .002f) { field = value; invalidate() } }
    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(dp(28), dp(28))
    override fun onDraw(canvas: Canvas) {
        val w = dpf(3f)
        val side = min(width, height).toFloat()
        paint.style = Paint.Style.STROKE
        paint.strokeWidth = w
        paint.color = palette.field
        canvas.drawCircle(side / 2, side / 2, side / 2 - w, paint)
        paint.color = palette.blue
        canvas.drawArc(w, w, side - w, side - w, -90f, 360 * share.coerceIn(.02f, 1f), false, paint)
        paint.style = Paint.Style.FILL
        val s = side * .12f
        canvas.drawRoundRect(side / 2 - s, side / 2 - s, side / 2 + s, side / 2 + s, s * .4f, s * .4f, paint)
    }
}
