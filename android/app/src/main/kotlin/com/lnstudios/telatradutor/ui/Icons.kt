package com.lnstudios.telatradutor.ui

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.view.View
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.acos
import kotlin.math.ceil
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.sin
import kotlin.math.sqrt
import kotlin.math.tan

/** Os icones do programa, numa caixa de 24: os mesmos do PC, tracos finos de ponta redonda no espirito dos simbolos do iOS. */
object Icons {
    class Drawing(val stroke: Path?, val fill: Path?)

    private val paths: Map<String, Pair<String, String>> = mapOf(
        "conversa" to ("M5.5 4H18.5A3 3 0 0 1 21.5 7V14A3 3 0 0 1 18.5 17H12L7.6 20.4V17H5.5A3 3 0 0 1 2.5 14V7A3 3 0 0 1 5.5 4ZM7 8.6H17M7 12.4H13" to ""),
        // O sinal do programa: o "a" que e um balao, com o til. Feito por tools/icone/gerar.js.
        "marca" to ("" to "M9.75,8.67 C11.54,8.67 12.97,9.31 14,10.44 C14.15,9.41 14.76,8.8 15.79,8.8 C16.97,8.8 17.66,9.52 17.66,10.69 V16.58 C17.66,18.68 18.55,20.12 20.35,21.14 C20.86,21.45 20.68,22.16 20.06,22.16 C17.84,22.16 15.99,21.5 14.76,19.96 C13.54,21.14 11.8,21.8 9.75,21.8 C6.01,21.8 3.24,18.99 3.24,15.23 C3.24,11.46 6.01,8.67 9.75,8.67 Z M10.44,12.13 C8.62,12.13 7.32,13.41 7.32,15.23 C7.32,17.04 8.62,18.32 10.44,18.32 C12.26,18.32 13.56,17.04 13.56,15.23 C13.56,13.41 12.26,12.13 10.44,12.13 Z"),
        "til" to ("" to "M4.01,6.37 C4.5,3.55 6.16,1.84 8.21,1.84 C9.7,1.84 10.67,2.55 11.64,3.22 C12.46,3.78 13.08,4.12 13.74,4.12 C14.76,4.12 15.38,3.37 15.79,2.25 C15.99,1.68 17.22,1.79 17.22,2.55 C16.97,5.37 15.48,7.26 13.33,7.26 C11.85,7.26 10.87,6.55 9.9,5.88 C9.08,5.32 8.47,4.99 7.8,4.99 C6.73,4.99 6.06,5.78 5.55,6.91 C5.24,7.52 3.91,7.21 4.01,6.37 Z"),
        "livro" to ("M12 6.6C10.2 5.1 7.5 4.5 3 4.5V17.7C7.5 17.7 10.2 18.3 12 19.8C13.8 18.3 16.5 17.7 21 17.7V4.5C16.5 4.5 13.8 5.1 12 6.6ZM12 6.6V19.8" to ""),
        "tempo" to ("M2.8 12A9.2 9.2 0 1 1 21.2 12A9.2 9.2 0 1 1 2.8 12ZM12 6.8V12L15.6 14.2" to ""),
        "ajustes" to ("M9.20 5.23Q9.78 4.99 9.96 4.11L10.10 3.44Q10.28 2.56 11.18 2.56L12.82 2.56Q13.72 2.56 13.90 3.44L14.04 4.11Q14.22 4.99 14.80 5.23L14.80 5.23Q15.39 5.48 16.14 4.98L16.71 4.60Q17.46 4.10 18.09 4.74L19.26 5.91Q19.90 6.54 19.40 7.29L19.02 7.86Q18.52 8.61 18.77 9.20L18.77 9.20Q19.01 9.78 19.89 9.96L20.56 10.10Q21.44 10.28 21.44 11.18L21.44 12.82Q21.44 13.72 20.56 13.90L19.89 14.04Q19.01 14.22 18.77 14.80L18.77 14.80Q18.52 15.39 19.02 16.14L19.40 16.71Q19.90 17.46 19.26 18.09L18.09 19.26Q17.46 19.90 16.71 19.40L16.14 19.02Q15.39 18.52 14.80 18.77L14.80 18.77Q14.22 19.01 14.04 19.89L13.90 20.56Q13.72 21.44 12.82 21.44L11.18 21.44Q10.28 21.44 10.10 20.56L9.96 19.89Q9.78 19.01 9.20 18.77L9.20 18.77Q8.61 18.52 7.86 19.02L7.29 19.40Q6.54 19.90 5.91 19.26L4.74 18.09Q4.10 17.46 4.60 16.71L4.98 16.14Q5.48 15.39 5.23 14.80L5.23 14.80Q4.99 14.22 4.11 14.04L3.44 13.90Q2.56 13.72 2.56 12.82L2.56 11.18Q2.56 10.28 3.44 10.10L4.11 9.96Q4.99 9.78 5.23 9.20L5.23 9.20Q5.48 8.61 4.98 7.86L4.60 7.29Q4.10 6.54 4.74 5.91L5.91 4.74Q6.54 4.10 7.29 4.60L7.86 4.98Q8.61 5.48 9.20 5.23ZM8.9 12A3.1 3.1 0 1 1 15.1 12A3.1 3.1 0 1 1 8.9 12Z" to ""),
        "buscar" to ("M3.7 10.6A6.9 6.9 0 1 1 17.5 10.6A6.9 6.9 0 1 1 3.7 10.6ZM15.7 15.7L21 21" to ""),
        "copiar" to ("M11.2 8.6H18A2.6 2.6 0 0 1 20.6 11.2V18A2.6 2.6 0 0 1 18 20.6H11.2A2.6 2.6 0 0 1 8.6 18V11.2A2.6 2.6 0 0 1 11.2 8.6ZM5.6 15.4H5.4A2 2 0 0 1 3.4 13.4V5.4A2 2 0 0 1 5.4 3.4H13.4A2 2 0 0 1 15.4 5.4V5.6" to ""),
        "colar" to ("M8.4 4.8H7A2.4 2.4 0 0 0 4.6 7.2V18.6A2.4 2.4 0 0 0 7 21H17A2.4 2.4 0 0 0 19.4 18.6V7.2A2.4 2.4 0 0 0 17 4.8H15.6M9.7 2.9H14.3A1.3 1.3 0 0 1 15.6 4.2V5.5A1.3 1.3 0 0 1 14.3 6.8H9.7A1.3 1.3 0 0 1 8.4 5.5V4.2A1.3 1.3 0 0 1 9.7 2.9ZM8.4 11.6H15.6M8.4 15.6H13" to ""),
        "lixeira" to ("M3.8 6.4H20.2M9 6.2V4.6A1.4 1.4 0 0 1 10.4 3.2H13.6A1.4 1.4 0 0 1 15 4.6V6.2M5.8 6.6L6.6 18.8A2.2 2.2 0 0 0 8.8 20.8H15.2A2.2 2.2 0 0 0 17.4 18.8L18.2 6.6M10.1 10.4V16.8M13.9 10.4V16.8" to ""),
        "fechar" to ("M6 6L18 18M18 6L6 18" to ""),
        "ampliar" to ("M13.6 10.4L20 4M14.4 4H20V9.6M10.4 13.6L4 20M9.6 20H4V14.4" to ""),
        "olho" to ("M2.5 12C4.7 8 8.1 5.9 12 5.9S19.3 8 21.5 12C19.3 16 15.9 18.1 12 18.1S4.7 16 2.5 12ZM8.9 12A3.1 3.1 0 1 1 15.1 12A3.1 3.1 0 1 1 8.9 12Z" to ""),
        "olho-cortado" to ("M9.2 6.3C10.1 6 11 5.9 12 5.9C15.9 5.9 19.3 8 21.5 12C20.8 13.3 19.9 14.4 18.9 15.3M15.4 17.5C14.3 17.9 13.2 18.1 12 18.1C8.1 18.1 4.7 16 2.5 12C3.5 10.2 4.7 8.8 6.2 7.8M14.1 14.3A3.1 3.1 0 0 1 9.8 9.8M4 4L20 20" to ""),
        "jogar" to ("" to "M7.4 5.1V18.9A1.3 1.3 0 0 0 9.4 20L20 13.1A1.3 1.3 0 0 0 20 10.9L9.4 4A1.3 1.3 0 0 0 7.4 5.1Z"),
        "pausar" to ("" to "M7.5 4.4H8.9A1.3 1.3 0 0 1 10.2 5.7V18.3A1.3 1.3 0 0 1 8.9 19.6H7.5A1.3 1.3 0 0 1 6.2 18.3V5.7A1.3 1.3 0 0 1 7.5 4.4ZM15.1 4.4H16.5A1.3 1.3 0 0 1 17.8 5.7V18.3A1.3 1.3 0 0 1 16.5 19.6H15.1A1.3 1.3 0 0 1 13.8 18.3V5.7A1.3 1.3 0 0 1 15.1 4.4Z"),
        "parar" to ("" to "M8.2 5.6H15.8A2.6 2.6 0 0 1 18.4 8.2V15.8A2.6 2.6 0 0 1 15.8 18.4H8.2A2.6 2.6 0 0 1 5.6 15.8V8.2A2.6 2.6 0 0 1 8.2 5.6Z"),
        "tela" to ("M5.1 3.8H18.9A2.6 2.6 0 0 1 21.5 6.4V14.2A2.6 2.6 0 0 1 18.9 16.8H5.1A2.6 2.6 0 0 1 2.5 14.2V6.4A2.6 2.6 0 0 1 5.1 3.8ZM8.4 20.4H15.6M12 17V20.4" to ""),
        "regiao" to ("M3.4 8V6A2.6 2.6 0 0 1 6 3.4H8M16 3.4H18A2.6 2.6 0 0 1 20.6 6V8M20.6 16V18A2.6 2.6 0 0 1 18 20.6H16M8 20.6H6A2.6 2.6 0 0 1 3.4 18V16M8 9.8H16M8 14.2H13" to ""),
        "imagem" to ("M5.3 4H18.7A2.8 2.8 0 0 1 21.5 6.8V17.2A2.8 2.8 0 0 1 18.7 20H5.3A2.8 2.8 0 0 1 2.5 17.2V6.8A2.8 2.8 0 0 1 5.3 4ZM3 17.2L8.4 11.8L13 16.4L15.8 13.6L21 18.4M14.1 8.8A1.5 1.5 0 1 1 17.1 8.8A1.5 1.5 0 1 1 14.1 8.8Z" to ""),
        "som" to ("M3.4 9.6V14.4H6.6L11.4 18.4V5.6L6.6 9.6ZM15 9A4.3 4.3 0 0 1 15 15M17.8 6.2A8.2 8.2 0 0 1 17.8 17.8" to ""),
        "letras" to ("M2.6 18.4L6.4 8.8L10.2 18.4M3.9 15.2H8.9M11.6 18.4L16.6 5.4L21.6 18.4M13.3 14.2H19.9" to ""),
        "lista" to ("M9 6.2H20.4M9 12H20.4M9 17.8H20.4" to "M3.4 6.2A1.3 1.3 0 1 1 6 6.2A1.3 1.3 0 1 1 3.4 6.2ZM3.4 12A1.3 1.3 0 1 1 6 12A1.3 1.3 0 1 1 3.4 12ZM3.4 17.8A1.3 1.3 0 1 1 6 17.8A1.3 1.3 0 1 1 3.4 17.8Z"),
        "seta-direita" to ("M4 12H20M13.6 5.6L20 12L13.6 18.4" to ""),
        "v-baixo" to ("M6.2 9.2L12 15L17.8 9.2" to ""),
        "v-esquerda" to ("M14.8 6.2L9 12L14.8 17.8" to ""),
        "v-direita" to ("M9.2 6.2L15 12L9.2 17.8" to ""),
        "v-duplo" to ("M7.6 9.4L12 5L16.4 9.4M7.6 14.6L12 19L16.4 14.6" to ""),
        "adicionar" to ("M12 5V19M5 12H19" to ""),
        "confirmar" to ("M4.8 12.8L9.8 17.8L19.4 6.6" to ""),
        "camera" to ("M7.6 6.2L8.9 4.3A1.6 1.6 0 0 1 10.2 3.6H13.8A1.6 1.6 0 0 1 15.1 4.3L16.4 6.2H18.6A2.9 2.9 0 0 1 21.5 9.1V16.9A2.9 2.9 0 0 1 18.6 19.8H5.4A2.9 2.9 0 0 1 2.5 16.9V9.1A2.9 2.9 0 0 1 5.4 6.2ZM8.1 12.8A3.9 3.9 0 1 1 15.9 12.8A3.9 3.9 0 1 1 8.1 12.8Z" to ""),
        "baixar" to ("M12 3.6V15.2M6.8 10.2L12 15.4L17.2 10.2M4 19.8H20" to ""),
        "nuvem" to ("M12 11.4V19.6M8.8 16.6L12 19.8L15.2 16.6M7 16.4H6.6A4.4 4.4 0 0 1 6 7.7A6.2 6.2 0 0 1 17.8 8.6A4 4 0 0 1 17.6 16.4H17" to ""),
        "trocar" to ("M4 8.2H19M15.2 4.4L19 8.2L15.2 12M20 15.8H5M8.8 12L5 15.8L8.8 19.6" to ""),
        "arquivo" to ("M13.4 3.2H7.4A2.6 2.6 0 0 0 4.8 5.8V18.2A2.6 2.6 0 0 0 7.4 20.8H16.6A2.6 2.6 0 0 0 19.2 18.2V9ZM13.4 3.2V7.6A1.4 1.4 0 0 0 14.8 9H19.2" to ""),
        "globo" to ("M2.8 12A9.2 9.2 0 1 1 21.2 12A9.2 9.2 0 1 1 2.8 12ZM3 12H21M12 2.8C14.6 5.4 15.9 8.6 15.9 12S14.6 18.6 12 21.2C9.4 18.6 8.1 15.4 8.1 12S9.4 5.4 12 2.8Z" to ""),
        "lua" to ("M20.4 14.2A8.8 8.8 0 1 1 9.8 3.6A7 7 0 0 0 20.4 14.2Z" to ""),
        "mao" to ("M8.6 12.4V5.2A1.7 1.7 0 0 1 12 5.2V10.4M12 10.4V8.9A1.7 1.7 0 0 1 15.3 8.9V11M15.3 11V10A1.65 1.65 0 0 1 18.6 10V14.6C18.6 18.4 16.4 20.9 12.9 20.9C10.4 20.9 9 19.9 7.7 18L4.6 13.4A1.7 1.7 0 0 1 7.3 11.3L8.6 12.8" to ""),
        "compartilhar" to ("M12 3.4V14.6M8 7L12 3L16 7M7.4 10.4H6.4A2.2 2.2 0 0 0 4.2 12.6V18.6A2.2 2.2 0 0 0 6.4 20.8H17.6A2.2 2.2 0 0 0 19.8 18.6V12.6A2.2 2.2 0 0 0 17.6 10.4H16.6" to ""),
        "raio" to ("" to "M13.4 2.4L4.9 13.1A.9.9 0 0 0 5.6 14.6H10.9L9.9 21.1A.6.6 0 0 0 11 21.6L19.3 10.9A.9.9 0 0 0 18.6 9.4H13.2L14.5 2.9A.6.6 0 0 0 13.4 2.4Z"),
        "info" to ("M2.8 12A9.2 9.2 0 1 1 21.2 12A9.2 9.2 0 1 1 2.8 12ZM12 11V16.6" to "M10.8 7.6A1.2 1.2 0 1 1 13.2 7.6A1.2 1.2 0 1 1 10.8 7.6Z"),
        "lapis" to ("M4.2 19.8L5.3 15.2L15.9 4.6A2.1 2.1 0 0 1 18.9 4.6L19.4 5.1A2.1 2.1 0 0 1 19.4 8.1L8.8 18.7ZM13.8 6.7L17.3 10.2" to ""),
        "cadeado" to ("M7.4 10.4H16.6A2.4 2.4 0 0 1 19 12.8V18A2.4 2.4 0 0 1 16.6 20.4H7.4A2.4 2.4 0 0 1 5 18V12.8A2.4 2.4 0 0 1 7.4 10.4ZM8 10.4V7.6A4 4 0 0 1 16 7.6V10.4M12 14.4V16.6" to ""),
        "aprender" to ("M2.6 9.2L12 4.8L21.4 9.2L12 13.6ZM6.4 11.2V16C6.4 17.6 9 19 12 19S17.6 17.6 17.6 16V11.2M21.4 9.4V15" to ""),
        "girar" to ("M19.4 12A7.4 7.4 0 1 1 17 6.6L19.4 8.8M19.4 4V8.8H14.6" to ""),
    )

    val names get() = paths.keys
    private val parsed = HashMap<String, Drawing>()

    fun get(name: String): Drawing = parsed.getOrPut(name) {
        val (stroke, fill) = paths.getValue(name)
        Drawing(stroke.ifEmpty { null }?.let(Svg::parse), fill.ifEmpty { null }?.let(Svg::parse))
    }

    private val brush = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeCap = Paint.Cap.ROUND; strokeJoin = Paint.Join.ROUND }

    /** Desenha na caixa de [size] pixels que comeca em (x, y). So na thread das telas. */
    fun draw(canvas: Canvas, name: String, x: Float, y: Float, size: Float, color: Int, weight: Float = 1.8f) {
        val drawing = get(name)
        canvas.save()
        canvas.translate(x, y)
        canvas.scale(size / 24, size / 24)
        brush.color = color
        drawing.stroke?.let { brush.style = Paint.Style.STROKE; brush.strokeWidth = weight; canvas.drawPath(it, brush) }
        drawing.fill?.let { brush.style = Paint.Style.FILL; canvas.drawPath(it, brush) }
        canvas.restore()
    }
}

/** Um icone sozinho. */
class IconView(context: Context, icon: String, size: Float, tint: Int, private val weight: Float = 1.8f) : View(context) {
    private val side = dp(size)
    var icon = icon
        set(value) { if (field != value) { field = value; invalidate() } }
    var tint = tint
        set(value) { if (field != value) { field = value; invalidate() } }

    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }

    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(resolveSize(side + paddingLeft + paddingRight, w), resolveSize(side + paddingTop + paddingBottom, h))

    override fun onDraw(canvas: Canvas) = Icons.draw(canvas, icon, (width + paddingLeft - paddingRight - side) / 2f, (height + paddingTop - paddingBottom - side) / 2f, side.toFloat(), tint, weight)
}

/** O pedaco do formato de caminhos do SVG que os desenhos usam. */
object Svg {
    fun parse(text: String): Path {
        val path = Path()
        var at = 0
        var command = ' '
        var x = 0f
        var y = 0f
        var startX = 0f
        var startY = 0f
        var turnX = 0f
        var turnY = 0f

        fun skip() { while (at < text.length && (text[at] == ' ' || text[at] == ',')) at++ }
        fun number(): Float {
            skip()
            val from = at
            if (text[at] == '-' || text[at] == '+') at++
            var dot = false
            while (at < text.length && (text[at].isDigit() || text[at] == '.' && !dot)) { if (text[at] == '.') dot = true; at++ }
            return text.substring(from, at).toFloat()
        }

        while (true) {
            skip()
            if (at >= text.length) return path
            if (text[at].isLetter()) command = text[at++]
            val before = command.uppercaseChar()
            val dx = if (command.isLowerCase()) x else 0f
            val dy = if (command.isLowerCase()) y else 0f
            when (before) {
                'M' -> {
                    x = number() + dx; y = number() + dy
                    path.moveTo(x, y); startX = x; startY = y
                    command = if (command == 'M') 'L' else 'l'
                }
                'L' -> { x = number() + dx; y = number() + dy; path.lineTo(x, y) }
                'H' -> { x = number() + dx; path.lineTo(x, y) }
                'V' -> { y = number() + dy; path.lineTo(x, y) }
                'C', 'S' -> {
                    val ax = if (before == 'C') number() + dx else 2 * x - turnX
                    val ay = if (before == 'C') number() + dy else 2 * y - turnY
                    turnX = number() + dx; turnY = number() + dy
                    x = number() + dx; y = number() + dy
                    path.cubicTo(ax, ay, turnX, turnY, x, y)
                }
                'Q' -> { turnX = number() + dx; turnY = number() + dy; x = number() + dx; y = number() + dy; path.quadTo(turnX, turnY, x, y) }
                'A' -> {
                    val rx = number(); val ry = number(); number()
                    val large = number() != 0f; val sweep = number() != 0f
                    val toX = number() + dx; val toY = number() + dy
                    arc(path, x, y, toX, toY, rx, ry, large, sweep)
                    x = toX; y = toY
                }
                'Z' -> { path.close(); x = startX; y = startY }
                else -> error("caminho: $command")
            }
            if (before != 'C' && before != 'S') { turnX = x; turnY = y }
        }
    }

    /** Um arco sem inclinacao, em curvas de ate um quarto de volta. */
    private fun arc(path: Path, x0: Float, y0: Float, x1: Float, y1: Float, wide: Float, tall: Float, large: Boolean, sweep: Boolean) {
        if (x0 == x1 && y0 == y1) return
        val hx = (x0 - x1) / 2.0
        val hy = (y0 - y1) / 2.0
        val grow = sqrt(max(1.0, hx * hx / (wide * wide) + hy * hy / (tall * tall)))
        val rx = wide * grow
        val ry = tall * grow
        val under = rx * rx * hy * hy + ry * ry * hx * hx
        val k = sqrt(max(0.0, (rx * rx * ry * ry - under) / under)) * if (large == sweep) -1 else 1
        val cx = k * rx * hy / ry
        val cy = -k * ry * hx / rx
        val centerX = cx + (x0 + x1) / 2
        val centerY = cy + (y0 + y1) / 2
        fun angle(ux: Double, uy: Double, vx: Double, vy: Double): Double {
            val a = acos(((ux * vx + uy * vy) / (sqrt(ux * ux + uy * uy) * sqrt(vx * vx + vy * vy))).coerceIn(-1.0, 1.0))
            return if (ux * vy - uy * vx < 0) -a else a
        }
        val ux = (hx - cx) / rx
        val uy = (hy - cy) / ry
        val start = angle(1.0, 0.0, ux, uy)
        var turn = angle(ux, uy, (-hx - cx) / rx, (-hy - cy) / ry)
        if (!sweep && turn > 0) turn -= 2 * PI
        if (sweep && turn < 0) turn += 2 * PI
        val parts = max(1, ceil(abs(turn) / (PI / 2) - 1e-6).toInt())
        val step = turn / parts
        val pull = 4.0 / 3 * tan(step / 4)
        for (i in 0 until parts) {
            val a = start + i * step
            val b = a + step
            path.cubicTo((centerX + rx * (cos(a) - pull * sin(a))).toFloat(), (centerY + ry * (sin(a) + pull * cos(a))).toFloat(),
                (centerX + rx * (cos(b) + pull * sin(b))).toFloat(), (centerY + ry * (sin(b) - pull * cos(b))).toFloat(),
                (centerX + rx * cos(b)).toFloat(), (centerY + ry * sin(b)).toFloat())
        }
    }

    /** O tamanho de um caminho, para os testes. */
    fun bounds(path: Path) = RectF().also { @Suppress("DEPRECATION") path.computeBounds(it, true) }
}
