package com.lnstudios.telatradutor.nucleo

import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min

/**
 * O tom que a janela das legendas da a tela inteira. O Android nao deixa ser opaca uma janela que o dedo atravessa: em cima de uma
 * letra preta, o mais claro que ela mostra ainda e cinza, e numa pagina branca a legenda pareceria uma mancha. Escurecendo a pagina
 * toda so ate esse cinza, a legenda fica da cor da pagina, como se o texto sempre tivesse sido aquele. Numa pagina escura, o
 * contrario: ela clareia um nada. [color] e 0 ou 255, e [alpha] quanto dele cobre a tela, antes da opacidade da janela.
 */
data class Shade(val color: Int, val alpha: Float) {
    fun times(opacity: Float) = 1 - opacity * alpha
    fun plus(opacity: Float) = opacity * alpha * color

    /** A cor que vira [seen] com este tom. */
    private fun real(seen: Int, opacity: Float) = ((seen - plus(opacity)) / times(opacity)).coerceIn(0f, 255f)

    /** O tom para estes textos, medidos numa tela que ja estava com este. Quase igual ao de agora = fica o de agora: trocar se nota. */
    fun next(looks: List<Pair<Look, Long>>, opacity: Float): Shade {
        if (opacity >= 1f) return None
        var light = 0L
        var dark = 0L
        var dim = 0f
        var lift = 0f
        val through = 1 - opacity
        for ((look, area) in looks) {
            val back = channels(look.background).map { real(it, opacity) }
            val ink = channels(look.foreground).map { real(it, opacity) } + if (look.outline >= 0) channels(look.outline).map { real(it, opacity) } else emptyList()
            val top = back.max()
            val bottom = back.min()
            if (bottom > 150) {
                light += area
                dim = max(dim, (1 - (255 * opacity + through * ink.min() + GHOST) / top) / opacity)
            } else if (top < 90) {
                dark += area
                lift = max(lift, (through * ink.max() - GHOST - bottom) / (opacity * (255 - bottom)))
            }
        }
        if (light == 0L && dark == 0L) return this
        val wanted = if (light >= dark) Shade(0, dim.coerceIn(0f, MOST)) else Shade(255, lift.coerceIn(0f, MOST))
        // Um tom que mal se notaria nao vale o trabalho.
        if (wanted.alpha < .025f) return if (alpha < .03f) this else None
        if (wanted.color == color && alpha >= wanted.alpha - .004f && alpha - wanted.alpha < .05f) return this
        return wanted
    }

    private fun channels(rgb: Int) = listOf(rgb shr 16 and 255, rgb shr 8 and 255, rgb and 255)

    companion object {
        val None = Shade(0, 0f)
        private const val GHOST = 5f
        private const val MOST = .24f
    }
}

/** Como fica o resumo da tela quando o tom passa de um para o outro. */
class Shift(was: Shade, now: Shade, opacity: Float) {
    private val times = now.times(opacity) / was.times(opacity)
    private val plus = now.plus(opacity) - was.plus(opacity) * times
    fun light(value: Int) = value * times + plus
    fun rough(value: Int) = if (value >= 255) 255f else value * times
    fun far(old: Int, new: Int, rough: Boolean) = abs(min(255f, if (rough) rough(old) else light(old)) - new)
}
