package com.lnstudios.telatradutor.ui

import android.animation.Animator
import android.animation.AnimatorListenerAdapter
import android.animation.ValueAnimator
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.animation.Interpolator
import android.view.animation.PathInterpolator
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.exp
import kotlin.math.sin
import kotlin.math.sqrt

/**
 * O movimento do aplicativo: molas curtas, que respondem na hora e assentam sem tremer. As mesmas contas do PC. Com as animacoes
 * desligadas no aparelho, tudo vai direto ao estado final (o Android faz isso sozinho com a escala de duracao em zero).
 */
object Motion {
    /** Passa 2% do lugar e volta. */
    val spring = Interpolator { t -> settle(t, .78, 9.2) }

    /** Sem passar do lugar: telas e folhas. */
    val glide = Interpolator { t -> if (t >= 1f) 1f else (1 - exp(-9.0 * t) * (1 + 9.0 * t)).toFloat() }
    val ease = PathInterpolator(.7f, 0f, .2f, 1f)
    val out = PathInterpolator(.2f, .7f, .3f, 1f)

    private fun settle(t: Float, damping: Double, speed: Double): Float {
        if (t >= 1f) return 1f
        val swing = speed * sqrt(1 - damping * damping)
        return (1 - exp(-damping * speed * t) * (cos(swing * t) + damping * speed / swing * sin(swing * t))).toFloat()
    }

    fun run(ms: Long, curve: Interpolator = glide, from: Float = 0f, to: Float = 1f, done: () -> Unit = {}, step: (Float) -> Unit): ValueAnimator =
        ValueAnimator.ofFloat(from, to).apply {
            duration = ms
            interpolator = curve
            addUpdateListener { step(it.animatedValue as Float) }
            addListener(object : AnimatorListenerAdapter() {
                private var cancelled = false
                override fun onAnimationCancel(animation: Animator) { cancelled = true }
                override fun onAnimationEnd(animation: Animator) { if (!cancelled) done() }
            })
            start()
        }
}

/** Aparece vindo de perto. */
fun View.enter(dy: Float = 0f, ms: Long = 420, delay: Long = 0) {
    alpha = 0f
    translationY = dy
    animate().alpha(1f).translationY(0f).setStartDelay(delay).setDuration(ms).setInterpolator(Motion.glide).withLayer().start()
}

/** Um toque leve, como o do iPhone, quando algo muda de estado. */
fun View.tick() { performHapticFeedback(HapticFeedbackConstants.CLOCK_TICK) }

/** Encolhe um pouco enquanto o dedo esta em cima, e volta com a mola. */
fun View.pressable(scale: Float = .96f, action: () -> Unit) {
    isClickable = true
    isFocusable = true
    setOnClickListener { action() }
    pressScale(scale)
}

@android.annotation.SuppressLint("ClickableViewAccessibility")
fun View.pressScale(scale: Float, dim: Float = .85f) = setOnTouchListener { v, e ->
    when (e.actionMasked) {
        MotionEvent.ACTION_DOWN -> v.animate().scaleX(scale).scaleY(scale).alpha(dim).setStartDelay(0).setDuration(120).setInterpolator(Motion.out).start()
        MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> v.animate().scaleX(1f).scaleY(1f).alpha(1f).setStartDelay(0).setDuration(420).setInterpolator(Motion.spring).start()
    }
    false
}

/** Reconhece um arrasto numa direcao. O dono decide o que fazer com ele. */
class Drag(view: View, private val vertical: Boolean) {
    private val slop = ViewConfiguration.get(view.context).scaledTouchSlop
    private var downX = 0f
    private var downY = 0f
    private var lastTime = 0L
    private var last = 0f

    /** Pixels por segundo, na direcao do arrasto. */
    var speed = 0f
        private set
    var moved = 0f
        private set

    fun down(e: MotionEvent) {
        downX = e.rawX
        downY = e.rawY
        moved = 0f
        speed = 0f
        last = if (vertical) downY else downX
        lastTime = e.eventTime
    }

    /** O dedo ja andou o bastante, e mais nesta direcao que na outra. */
    fun caught(e: MotionEvent, forward: Boolean): Boolean {
        val along = if (vertical) e.rawY - downY else e.rawX - downX
        val across = if (vertical) e.rawX - downX else e.rawY - downY
        return (if (forward) along else abs(along)) > slop && abs(along) > abs(across) * 1.2f
    }

    fun move(e: MotionEvent) {
        val at = if (vertical) e.rawY else e.rawX
        val time = e.eventTime - lastTime
        if (time > 0) speed = speed * .4f + (at - last) / time * 1000 * .6f
        last = at
        lastTime = e.eventTime
        moved = at - if (vertical) downY else downX
    }

    /** Recomeca a contar daqui, para o arrasto nao pular a folga do comeco. */
    fun catchHere(e: MotionEvent) { val s = speed; down(e); speed = s }
}
