package com.lnstudios.telatradutor.ui

import android.annotation.SuppressLint
import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.view.MotionEvent
import android.view.View
import android.view.animation.LinearInterpolator
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sqrt

/**
 * Um instante da abertura da LN STUDIOS, com a conta do video da marca (a mesma do PC). As medidas sao as da caixa de 120 do
 * simbolo: ate onde subiu a haste do L, ate onde foi o pe, quanto acendeu de cada trecho do N e quanto do nome ja entrou.
 */
internal class IntroFrame(t: Double) {
    private val top: Double
    private val foot: Double
    private val left: Double
    private val diagonal: Double
    private val right: Double
    val name: Double

    init {
        val out = 120 * goes((t - .15) / .24)
        // O N acende como um caminho so: sobe a haste, desce a diagonal e sobe a outra haste.
        val slant = sqrt((87 - NOTCH) * (87 - NOTCH) + TALL * TALL)
        val way = goes((t - .36) / .36) * (TALL + slant + TALL)
        top = 120 - 120 * goes(t / .24)
        foot = if (top < TALL && out > 33) out else 33.0
        left = limit(way / TALL)
        diagonal = limit((way - TALL) / slant)
        right = limit((way - TALL - slant) / TALL)
        name = 1 - (1 - limit((t - .66) / .28)).pow(3)
    }

    fun l() = Path().apply {
        if (foot > 33) shape(0.0, top, 33.0, top, 33.0, TALL, foot, TALL, foot, 120.0, 0.0, 120.0)
        else shape(0.0, top, 33.0, top, 33.0, 120.0, 0.0, 120.0)
    }

    fun n() = Path().apply {
        if (left > 0) shape(32.0, TALL - TALL * left, 49.5, TALL - TALL * left, 49.5, TALL + 1, 32.0, TALL + 1)
        if (left == 1.0) shape(32.0, 0.0, 33 + NOTCH, 0.0, 49.5, 16.5 / LEAN, 32.0, 16.5 / LEAN)
        if (diagonal > 0) {
            val x = (87 - NOTCH) * diagonal
            val y = TALL * diagonal
            val end = if (diagonal == 1.0) TALL + 1 else y
            shape(33.0, 0.0, 33 + NOTCH, 0.0, 33 + NOTCH + x, y, 33 + NOTCH + x, end, 33 + x, end, 33 + x, y)
        }
        if (right > 0) shape(103.5, TALL - TALL * right, 120.0, TALL - TALL * right, 120.0, TALL + 1, 103.5, TALL + 1)
    }

    companion object {
        private const val TALL = 89.0
        private const val NOTCH = 20.96
        private const val LEAN = .742
        fun limit(x: Double) = x.coerceIn(0.0, 1.0)
        fun goes(x: Double): Double = limit(x).let { if (it < .5) 4 * it * it * it else 1 - (-2 * it + 2).pow(3) / 2 }

        fun Path.shape(vararg p: Double) {
            moveTo(p[0].toFloat(), p[1].toFloat())
            for (i in 2 until p.size step 2) lineTo(p[i].toFloat(), p[i + 1].toFloat())
            close()
        }
    }
}

/**
 * A abertura da empresa: cobre a tela, faz o movimento da marca (o canto, a luz, o nome) e sai com o corte do N, que revela o
 * aplicativo pronto embaixo. Um toque pula. No fim ela se tira da tela.
 *
 * [behind]: a marca esta inteira e parada, e o que ela vai revelar precisa ficar pronto; o corte espera o aviso. Desenhar a tela
 * inicial e o mais pesado da abertura, e aqui ninguem percebe a espera.
 */
@SuppressLint("ViewConstructor")
class Intro(context: Context, first: Boolean, private val behind: (ready: () -> Unit) -> Unit = { it() }, private val finished: () -> Unit) : View(context) {
    private val motion = if (first) FIRST else AGAIN
    private var run: ValueAnimator? = null
    private var seconds = 0.0
    private var over = false
    private val ground = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = if (palette.dark) NIGHT else -1 }
    private val ink = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = if (palette.dark) -1 else NIGHT }
    private val light = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = LIGHT }

    init { contentDescription = "LN STUDIOS"; isClickable = true }

    fun play() = move(0.0, motion) { behind { move(motion, motion + REVEAL, ::finish) } }

    private fun move(from: Double, to: Double, then: () -> Unit) {
        if (!over) run = Motion.run(((to - from) * 1000).toLong(), LinearInterpolator(), from.toFloat(), to.toFloat(), then) { seek(it.toDouble()) }
    }

    /** Um instante parado, em segundos desde o comeco. */
    fun seek(at: Double) { seconds = at; invalidate() }

    fun finish() {
        if (over) return
        over = true
        run?.cancel()
        finished()
    }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        if (e.actionMasked == MotionEvent.ACTION_DOWN) finish()
        return true
    }

    override fun onDraw(canvas: Canvas) {
        val w = width.toDouble()
        val h = height.toDouble()
        // Em pe, a marca ocupa metade da largura; deitado, a proporcao do video.
        val side = Math.round(min(w * .5, h * 576 / 1080)).toDouble()
        val scale = side / BLOCK_WIDTH
        val left = Math.round((w - side) / 2).toFloat()
        val top = Math.round((h - BLOCK_HEIGHT * scale) / 2).toFloat()
        val lean = SLOPE * h
        fun rightOf(x: Double) = Path().apply { with(IntroFrame) { shape(x, 0.0, w + lean, 0.0, w + lean, h, x + lean, h) } }

        canvas.save()
        if (seconds > motion) {
            val edge = (w + lean) * Motion.ease.getInterpolation(min(1.0, (seconds - motion) / REVEAL).toFloat()) - lean
            canvas.drawPath(rightOf(edge), ground)
            canvas.clipPath(rightOf(edge + side * 33 / 120))
        } else canvas.drawRect(0f, 0f, w.toFloat(), h.toFloat(), ground)

        val now = IntroFrame(seconds / motion)
        canvas.translate(left, top)
        canvas.save()
        canvas.scale((side / 120).toFloat(), (side / 120).toFloat())
        canvas.drawPath(now.n(), light)
        canvas.drawPath(now.l(), ink)
        canvas.restore()
        if (now.name > 0) {
            canvas.scale(scale.toFloat(), scale.toFloat())
            if (now.name < 1) {
                // O nome entra da esquerda para a direita, por tras da diagonal do N.
                val l = 60 * SLOPE
                val x = -l + (BLOCK_WIDTH + l) * now.name
                canvas.clipPath(Path().apply { with(IntroFrame) { shape(-l, NAME_TOP - 3, x, NAME_TOP - 3, x + l, NAME_TOP + 63, -l, NAME_TOP + 63) } })
            }
            canvas.drawPath(studios, ink)
        }
        canvas.restore()
    }

    companion object {
        const val FIRST = 1.8
        const val AGAIN = 1.0
        const val REVEAL = .5
        private const val SLOPE = .768
        private const val BLOCK_WIDTH = 441.27
        private const val BLOCK_HEIGHT = 556.43
        private const val NAME_TOP = 496.43
        private const val LIGHT = 0xFF2A4DFF.toInt()
        private const val NIGHT = 0xFF05081A.toInt()
        private val studios by lazy { Svg.parse(STUDIOS) }
        val name by lazy { Svg.parse(NAME) }
        const val NAME_WIDTH = 590.44f
        const val NAME_HEIGHT = 60f
        private const val STUDIOS = "M57.5 514.63C57.5 502.43 46.5 495.53 30.5 495.53C13 495.53 1.8 502.43 1.8 513.63C1.8 524.63 11.5 528.83 28 531.83C39.5 533.93 44.8 535.23 44.8 539.03C44.8 542.83 39.5 544.63 30.5 544.63C20 544.63 14.4 542.03 14.4 537.43L0 537.43C0 550.03 11.5 557.33 30.3 557.33C48.5 557.33 59.4 550.43 59.4 538.43C59.4 527.03 49.5 522.63 32.5 519.63C21.3 517.63 16.6 516.43 16.6 513.03C16.6 509.63 21.8 508.23 30 508.23C38.2 508.23 43 510.43 43 514.63ZM64.9 496.43L118.9 496.43L128.81 509.33L104.1 509.33L104.1 556.43L89.6 556.43L89.6 509.33L74.81 509.33L64.9 496.43ZM135.29 496.43L149.79 496.43L149.79 530.33C149.79 538.79 156.19 544.43 165.79 544.43C175.39 544.43 181.79 538.79 181.79 530.33L181.79 496.43L196.29 496.43L196.29 530.33C196.29 546.53 184.09 557.33 165.79 557.33C147.49 557.33 135.29 546.53 135.29 530.33ZM207.83 496.43L236.83 496.43C256.63 496.43 269.83 508.79 269.83 526.43C269.83 544.07 256.63 556.43 236.83 556.43L207.83 556.43ZM222.33 509.33L222.33 543.53L235.83 543.53C247.53 543.53 255.33 536.69 255.33 526.43C255.33 516.17 247.53 509.33 235.83 509.33ZM280.48 496.43L294.98 496.43L294.98 556.43L280.48 556.43L280.48 496.43ZM340.67 495.53C361.67 495.53 375.67 507.89 375.67 526.43C375.67 544.97 361.67 557.33 340.67 557.33C319.67 557.33 305.67 544.97 305.67 526.43C305.67 507.89 319.67 495.53 340.67 495.53ZM340.67 508.43C328.37 508.43 320.17 515.63 320.17 526.43C320.17 537.23 328.37 544.43 340.67 544.43C352.97 544.43 361.17 537.23 361.17 526.43C361.17 515.63 352.97 508.43 340.67 508.43ZM439.37 514.63C439.37 502.43 428.37 495.53 412.37 495.53C394.87 495.53 383.67 502.43 383.67 513.63C383.67 524.63 393.37 528.83 409.87 531.83C421.37 533.93 426.67 535.23 426.67 539.03C426.67 542.83 421.37 544.63 412.37 544.63C401.87 544.63 396.27 542.03 396.27 537.43L381.87 537.43C381.87 550.03 393.37 557.33 412.17 557.33C430.37 557.33 441.27 550.43 441.27 538.43C441.27 527.03 431.37 522.63 414.37 519.63C403.17 517.63 398.47 516.43 398.47 513.03C398.47 509.63 403.67 508.23 411.87 508.23C420.07 508.23 424.87 510.43 424.87 514.63Z"
        private const val NAME = "M0 0L14.5 0L14.5 47.1L43 47.1L52.91 60L0 60L0 0ZM60.94 0L79.59 0L111.17 41.12L111.17 0L125.67 0L125.67 60L107.02 60L75.44 18.88L75.44 60L60.94 60L60.94 0ZM206.67 18.2C206.67 6 195.67 -0.9 179.67 -0.9C162.17 -0.9 150.97 6 150.97 17.2C150.97 28.2 160.67 32.4 177.17 35.4C188.67 37.5 193.97 38.8 193.97 42.6C193.97 46.4 188.67 48.2 179.67 48.2C169.17 48.2 163.57 45.6 163.57 41L149.17 41C149.17 53.6 160.67 60.9 179.47 60.9C197.67 60.9 208.57 54 208.57 42C208.57 30.6 198.67 26.2 181.67 23.2C170.47 21.2 165.77 20 165.77 16.6C165.77 13.2 170.97 11.8 179.17 11.8C187.37 11.8 192.17 14 192.17 18.2ZM214.07 0L268.07 0L277.98 12.9L253.27 12.9L253.27 60L238.77 60L238.77 12.9L223.98 12.9L214.07 0ZM284.46 0L298.96 0L298.96 33.9C298.96 42.36 305.36 48 314.96 48C324.56 48 330.96 42.36 330.96 33.9L330.96 0L345.46 0L345.46 33.9C345.46 50.1 333.26 60.9 314.96 60.9C296.66 60.9 284.46 50.1 284.46 33.9ZM357 0L386 0C405.8 0 419 12.36 419 30C419 47.64 405.8 60 386 60L357 60ZM371.5 12.9L371.5 47.1L385 47.1C396.7 47.1 404.5 40.26 404.5 30C404.5 19.74 396.7 12.9 385 12.9ZM429.65 0L444.15 0L444.15 60L429.65 60L429.65 0ZM489.84 -0.9C510.84 -0.9 524.84 11.46 524.84 30C524.84 48.54 510.84 60.9 489.84 60.9C468.84 60.9 454.84 48.54 454.84 30C454.84 11.46 468.84 -0.9 489.84 -0.9ZM489.84 12C477.54 12 469.34 19.2 469.34 30C469.34 40.8 477.54 48 489.84 48C502.14 48 510.34 40.8 510.34 30C510.34 19.2 502.14 12 489.84 12ZM588.54 18.2C588.54 6 577.54 -0.9 561.54 -0.9C544.04 -0.9 532.84 6 532.84 17.2C532.84 28.2 542.54 32.4 559.04 35.4C570.54 37.5 575.84 38.8 575.84 42.6C575.84 46.4 570.54 48.2 561.54 48.2C551.04 48.2 545.44 45.6 545.44 41L531.04 41C531.04 53.6 542.54 60.9 561.34 60.9C579.54 60.9 590.44 54 590.44 42C590.44 30.6 580.54 26.2 563.54 23.2C552.34 21.2 547.64 20 547.64 16.6C547.64 13.2 552.84 11.8 561.04 11.8C569.24 11.8 574.04 14 574.04 18.2Z"
    }
}

/** O nome da empresa, no fim dos Ajustes. */
class CompanyName(context: Context) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = palette.faint }
    init { contentDescription = "LN STUDIOS" }
    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(dp(118), dp(12.5f))
    override fun onDraw(canvas: Canvas) {
        val s = width / Intro.NAME_WIDTH
        canvas.scale(s, s)
        canvas.drawPath(Intro.name, paint)
    }
}
