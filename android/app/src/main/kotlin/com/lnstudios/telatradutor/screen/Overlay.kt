package com.lnstudios.telatradutor.screen

import android.animation.ValueAnimator
import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.PixelFormat
import android.hardware.input.InputManager
import android.os.Build
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import com.lnstudios.telatradutor.ui.Motion

/** As medidas comuns das janelas por cima dos outros aplicativos. */
@Suppress("DEPRECATION")
fun floating(width: Int, height: Int, flags: Int) = WindowManager.LayoutParams(width, height, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
    flags or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED, PixelFormat.TRANSLUCENT).apply {
    gravity = Gravity.TOP or Gravity.LEFT
    windowAnimations = 0
    if (Build.VERSION.SDK_INT >= 30) { fitInsetsTypes = 0; layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS }
    else if (Build.VERSION.SDK_INT >= 28) layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
}

/**
 * A janela das legendas, do tamanho da tela. No modo sozinho o dedo passa por ela, e o Android exige que ela nao seja toda opaca
 * (as legendas ja vem acertadas para isso: Eye.veil). No modo do toque ela e opaca, e um toque em qualquer lugar a fecha.
 */
@SuppressLint("ViewConstructor")
class Overlay(context: Context, private val closed: () -> Unit) : View(context) {
    private val windows = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private var params: WindowManager.LayoutParams? = null
    private var pictures = emptyList<Picture>()
    private var fresh = emptySet<Picture>()
    private var share = 1f
    private var run: ValueAnimator? = null
    private var gone: (() -> Unit)? = null
    private val paint = Paint(Paint.FILTER_BITMAP_FLAG)
    private val place = IntArray(2)

    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_YES }

    fun show(new: List<Picture>, touchable: Boolean, width: Int, height: Int) {
        val before = pictures.toSet()
        pictures = new
        fresh = new.filterNotTo(HashSet()) { it in before }
        contentDescription = new.joinToString("\n") { it.placed.caption.text }
        gone?.let { gone = null; it() }
        removeCallbacks(rest)
        attach(touchable, width, height)
        visibility = VISIBLE
        run?.cancel()
        share = 0f
        run = Motion.run(FADE, Motion.out) { share = it; invalidate() }
    }

    private fun attach(touchable: Boolean, width: Int, height: Int) {
        val flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or if (touchable) 0 else WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
        val old = params
        val new = floating(width, height, flags).apply { alpha = if (touchable) 1f else opacity(context) }
        params = new
        if (old == null) windows.addView(this, new)
        else if (old.flags != new.flags || old.alpha != new.alpha || old.width != width || old.height != height) windows.updateViewLayout(this, new)
    }

    /** Tira as legendas ja. [done] vem depois do desenho sem elas. */
    fun clear(done: () -> Unit) {
        run?.cancel()
        if (pictures.isEmpty() || !isAttachedToWindow) { pictures = emptyList(); return done() }
        pictures = emptyList()
        contentDescription = null
        gone = done
        invalidate()
        postDelayed({ gone?.let { gone = null; it() } }, 120)
        removeCallbacks(rest)
        postDelayed(rest, 1200)
    }

    /** Uma janela vazia do tamanho da tela ainda custa bateria. */
    private val rest = Runnable { if (pictures.isEmpty()) visibility = GONE }

    override fun onDraw(canvas: Canvas) {
        if (pictures.isEmpty()) {
            gone?.let { gone = null; postOnAnimation(it) }
            return
        }
        // Se o Android a puser fora do canto da tela, desenha no lugar certo assim mesmo.
        getLocationOnScreen(place)
        for (picture in pictures) {
            paint.alpha = if (picture in fresh) (share * 255).toInt() else 255
            canvas.drawBitmap(picture.image, (picture.x - place[0]).toFloat(), (picture.y - place[1]).toFloat(), paint)
        }
    }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        if (e.actionMasked == MotionEvent.ACTION_DOWN && pictures.isNotEmpty()) {
            run?.cancel()
            val was = share
            fresh = pictures.toSet()
            run = Motion.run(140, Motion.out, was, 0f, { pictures = emptyList(); visibility = GONE; closed() }) { share = it; invalidate() }
        }
        return true
    }

    fun remove() {
        run?.cancel()
        removeCallbacks(rest)
        gone = null
        if (params != null) try { windows.removeViewImmediate(this) } catch (_: IllegalArgumentException) { }
        params = null
    }

    companion object {
        const val FADE = 130L

        /**
         * O quanto a janela pode encobrir e ainda deixar o dedo passar. Do Android 12 em diante ha um limite; antes nao, mas um pouco
         * de transparencia e o que permite notar que o texto embaixo mudou.
         */
        fun opacity(context: Context): Float = if (Build.VERSION.SDK_INT >= 31) (context.getSystemService(Context.INPUT_SERVICE) as InputManager).maximumObscuringOpacityForTouch.coerceIn(.5f, .92f) else .92f
    }
}
