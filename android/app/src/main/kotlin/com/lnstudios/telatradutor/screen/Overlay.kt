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
import com.lnstudios.telatradutor.nucleo.Shade
import com.lnstudios.telatradutor.ui.Motion
import com.lnstudios.telatradutor.ui.mix

/** As medidas comuns das janelas por cima dos outros aplicativos. */
@Suppress("DEPRECATION")
fun floating(width: Int, height: Int, flags: Int) = WindowManager.LayoutParams(width, height, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
    flags or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED, PixelFormat.TRANSLUCENT).apply {
    gravity = Gravity.TOP or Gravity.LEFT
    windowAnimations = 0
    if (Build.VERSION.SDK_INT >= 30) { fitInsetsTypes = 0; layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS }
    else if (Build.VERSION.SDK_INT >= 28) layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
}

/** Por onde as nossas janelas entram na tela. As do servico de cores exatas ficam acima das comuns: com ele, todas vao por ele. */
class Layer(context: Context, private val exact: ExactService? = ExactService.current) {
    val windows = (exact ?: context).getSystemService(Context.WINDOW_SERVICE) as WindowManager
    fun of(params: WindowManager.LayoutParams) = params.apply { type = if (exact != null) WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY else WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY }
}

/**
 * A janela das legendas, do tamanho da tela. No modo sozinho o dedo passa por ela, e o Android exige que ela nao seja toda opaca
 * (as legendas ja vem acertadas para isso: Eye.veil). No modo do toque ela e opaca, e um toque em qualquer lugar a fecha.
 */
@SuppressLint("ViewConstructor")
class Overlay(context: Context, exact: ExactService? = null) : View(context) {
    private val layer = Layer(context, exact)
    private val windows get() = layer.windows

    /** O quanto a janela encobre no modo em que o dedo passa por ela. */
    val opacity = if (exact != null) EXACT else limit(context)
    private var params: WindowManager.LayoutParams? = null
    private var pictures = emptyList<Picture>()
    private var fresh = emptySet<Picture>()
    private var share = 1f
    private var shade = 0
    private var shadeWas = 0
    private val empty get() = pictures.isEmpty() && shade == 0
    private var run: ValueAnimator? = null
    private var gone: (() -> Unit)? = null
    private val paint = Paint(Paint.FILTER_BITMAP_FLAG)
    private val place = IntArray(2)

    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_YES }

    /** Entra na tela ainda vazia, para o que vier depois ficar por cima dela. */
    fun prepare(width: Int, height: Int) {
        if (params != null) return
        visibility = GONE
        attach(false, width, height)
    }

    /** [drawn]: quando elas acabarem de aparecer. */
    fun show(new: List<Picture>, tone: Shade, touchable: Boolean, width: Int, height: Int, drawn: () -> Unit = {}) {
        val before = pictures.toSet()
        pictures = new
        fresh = new.filterNotTo(HashSet()) { it in before }
        tint(tone)
        contentDescription = new.joinToString("\n") { it.placed.caption.text }
        gone?.let { gone = null; it() }
        removeCallbacks(rest)
        attach(touchable, width, height)
        visibility = VISIBLE
        run?.cancel()
        share = 0f
        run = Motion.run(FADE, Motion.out, done = { postOnAnimation(drawn) }) { share = it; invalidate() }
    }

    private fun attach(touchable: Boolean, width: Int, height: Int) {
        val flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or if (touchable) 0 else WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
        val old = params
        val new = layer.of(floating(width, height, flags)).apply { alpha = if (touchable) 1f else opacity }
        params = new
        if (old == null) windows.addView(this, new)
        else if (old.flags != new.flags || old.alpha != new.alpha || old.width != width || old.height != height) windows.updateViewLayout(this, new)
    }

    private fun tint(new: Shade) {
        val c = if (new.color == 0) 0 else 0xFFFFFF
        shadeWas = shadeNow()
        shade = (new.alpha * 255).toInt().coerceIn(0, 255) shl 24 or c
        if (new.alpha == 0f) shade = 0
    }

    /** No meio da passagem de um tom para o outro. */
    private fun shadeNow() = if (shadeWas == shade || share >= 1f) shade else mix(if (shadeWas == 0) shade and 0xFFFFFF else shadeWas, if (shade == 0) shadeWas and 0xFFFFFF else shade, share)

    /** Tira as legendas ja, e com [all] o tom tambem. [done] vem depois do desenho sem elas. */
    fun clear(all: Boolean, done: () -> Unit) {
        run?.cancel()
        if (empty || !isAttachedToWindow) { pictures = emptyList(); shade = 0; shadeWas = 0; return done() }
        shadeWas = shadeNow()
        if (all) { shade = 0; shadeWas = 0 } else if (shadeWas != shade) { share = 0f; run = Motion.run(FADE, Motion.out) { share = it; invalidate() } }
        pictures = emptyList()
        contentDescription = null
        gone = done
        invalidate()
        postDelayed({ gone?.let { gone = null; it() } }, 120)
        removeCallbacks(rest)
        postDelayed(rest, 1200)
    }

    /** Uma janela vazia do tamanho da tela ainda custa bateria. */
    private val rest = Runnable { if (empty) visibility = GONE }

    override fun onDraw(canvas: Canvas) {
        val tone = shadeNow()
        if (tone ushr 24 != 0) canvas.drawColor(tone)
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
            run = Motion.run(140, Motion.out, was, 0f, { pictures = emptyList(); visibility = GONE }) { share = it; invalidate() }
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

        /** Um fio de transparencia: e por ele que se nota que o texto embaixo mudou. */
        private const val EXACT = .96f

        /**
         * O quanto a janela pode encobrir e ainda deixar o dedo passar. Do Android 12 em diante ha um limite; antes nao, mas um pouco
         * de transparencia e o que permite notar que o texto embaixo mudou.
         */
        private fun limit(context: Context): Float = if (Build.VERSION.SDK_INT >= 31) (context.getSystemService(Context.INPUT_SERVICE) as InputManager).maximumObscuringOpacityForTouch.coerceIn(.5f, .92f) else .92f
    }
}
