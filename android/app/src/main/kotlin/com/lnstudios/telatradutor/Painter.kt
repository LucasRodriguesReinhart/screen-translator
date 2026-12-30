package com.lnstudios.telatradutor

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapShader
import android.graphics.Canvas
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Shader
import com.lnstudios.telatradutor.nucleo.Align
import com.lnstudios.telatradutor.nucleo.Block
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.Caption
import com.lnstudios.telatradutor.nucleo.Engine
import com.lnstudios.telatradutor.nucleo.Eye
import com.lnstudios.telatradutor.nucleo.Grouper
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.Layout
import com.lnstudios.telatradutor.nucleo.LayoutOptions
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.nucleo.Look
import com.lnstudios.telatradutor.nucleo.Mesh
import com.lnstudios.telatradutor.nucleo.Pixels
import com.lnstudios.telatradutor.nucleo.Script
import com.lnstudios.telatradutor.nucleo.Stop
import com.lnstudios.telatradutor.nucleo.TextMeasurer
import com.lnstudios.telatradutor.nucleo.Wrapper
import com.lnstudios.telatradutor.ui.Fonts
import java.nio.ByteBuffer
import kotlin.math.max

/** Uma legenda pronta para desenhar: onde fica, o que diz, e o fundo do original sem as letras. */
class Placed(val caption: Caption, val mesh: Mesh, val language: String) {
    /** O contorno do original ou, sem ele e fora de um balao, o que a letra precisa para se ler neste fundo; -1 = nenhum. */
    val outline = caption.block.look?.let { if (it.outline >= 0 || caption.block.balloon != null) it.outline else mesh.rim(it.foreground) } ?: -1
}

/**
 * O caminho inteiro de uma imagem ate as legendas dela, o mesmo para a tela e para uma foto: linhas viram frases, a aparencia sai dos
 * pontos, a traducao vem do motor e cada uma encontra o seu lugar.
 */
class Placer(private val context: Context, private val engine: Engine) {
    private val measurer = object : TextMeasurer {
        private val paint = Paint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG or Paint.LINEAR_TEXT_FLAG).apply { textSize = 100f }
        override fun width(text: String, weight: Int): Float {
            paint.typeface = Fonts.of(context, weight)
            return paint.measureText(text) / 100
        }
    }

    /** Os idiomas que faltaram a um ou outro texto da ultima imagem. Ele ficou no original; quando chegarem, vale olhar de novo. */
    var lacking: Set<LanguagePack> = emptySet()
        private set

    /** As frases da imagem que tem o que traduzir. */
    fun blocks(lines: List<Line>, target: String, least: Float = .4f): List<Block> =
        Grouper.group(lines) { a, b -> engine.apart(a.text, b.text, target) }.filter { Script.hasWords(it.text) && it.confidence >= least }

    /** [obstacles]: os que estao entre [blocks] so para ninguem passar por cima. */
    fun place(image: Pixels, area: Box, blocks: List<Block>, source: String?, target: String, options: LayoutOptions, stop: Stop, obstacles: Set<Block> = emptySet()): List<Placed> {
        val readable = blocks.filter { it !in obstacles }
        if (readable.isEmpty()) return emptyList()
        val texts = readable.map { Script.clean(it.text) }
        val answers = engine.translate(texts, source, target, stop)
        lacking = answers.filter { it.later }.flatMap { engine.packs.missing(it.language, target).orEmpty() }.toSet()
        val languages = HashMap<Block, String>()
        for ((i, block) in readable.withIndex()) {
            val answer = answers[i]
            // O que ja esta na lingua da pessoa, ou nao muda (um nome, uma marca), fica como esta na tela.
            if (LanguagePack.code(answer.language) == LanguagePack.code(target) || answer.text.equals(texts[i], ignoreCase = true)) continue
            block.translation = answer.text
            languages[block] = answer.language
        }
        for (block in blocks) if (block.translation != null) block.look = Eye.look(image, block)
        Look.agree(blocks)
        Look.book(blocks)
        Look.letter(blocks)
        stop.check()
        val captions = Layout(Wrapper(measurer), area, blocks, options).arrange()
        stop.check()
        return captions.map { Placed(it, Eye.behind(image, it.box, it.block, it.patches), languages.getValue(it.block)) }
    }
}

/** Desenha legendas: o fundo do original refeito sem as letras, e a traducao com a cor, o peso e o contorno delas. */
class Painter(private val context: Context) {
    private val paper = Paint(Paint.ANTI_ALIAS_FLAG or Paint.FILTER_BITMAP_FLAG or Paint.DITHER_FLAG)
    private val pen = Paint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG or Paint.LINEAR_TEXT_FLAG).apply { strokeJoin = Paint.Join.ROUND }
    private val rect = RectF()

    fun draw(canvas: Canvas, placed: Placed, rightToLeft: Boolean) {
        val c = placed.caption
        val box = c.box
        val look = c.block.look
        rect.set(box.x.toFloat(), box.y.toFloat(), box.right.toFloat(), box.bottom.toFloat())
        val corner = minOf(c.fontPx * .28f, box.h * .28f)
        val mesh = placed.mesh
        if (mesh.columns == 1) {
            paper.shader = null
            paper.color = mesh.colors[0] or OPAQUE
        } else {
            // A malha tem um no em cada canto: esticada, o meio de cada ponto cai no lugar do seu no. O desenho inteiro tem um para cada
            // ponto da caixa, e fica como esta.
            val picture = Bitmap.createBitmap(IntArray(mesh.colors.size) { mesh.colors[it] or OPAQUE }, mesh.columns, mesh.rows, Bitmap.Config.ARGB_8888)
            val whole = mesh.columns == box.w && mesh.rows == box.h
            val sx = if (whole) 1f else box.w / max(1f, mesh.columns - 1f)
            val sy = if (whole) 1f else box.h / max(1f, mesh.rows - 1f)
            paper.shader = BitmapShader(picture, Shader.TileMode.CLAMP, Shader.TileMode.CLAMP).apply {
                setLocalMatrix(Matrix().apply { setScale(sx, sy); postTranslate(if (whole) box.x.toFloat() else box.x - sx / 2, if (whole) box.y.toFloat() else box.y - sy / 2) })
            }
            paper.color = OPAQUE
        }
        if (c.patches.isEmpty()) canvas.drawRoundRect(rect, corner, corner, paper)
        else for (patch in c.patches) canvas.drawRect(patch.x.toFloat(), patch.y.toFloat(), patch.right.toFloat(), patch.bottom.toFloat(), paper)

        pen.typeface = Fonts.of(context, c.weight)
        pen.textSize = c.fontPx
        val metrics = pen.fontMetrics
        val thick = c.fontPx * Look.thicker(c.weight, look?.stem ?: 0f)
        // O meio das minusculas altas no meio da linha, como o original.
        val base = (c.leading - (metrics.descent + metrics.ascent)) / 2
        for (pass in if (placed.outline >= 0) 0..1 else 1..1) {
            if (pass == 0) { pen.style = Paint.Style.STROKE; pen.strokeWidth = c.fontPx * .16f; pen.color = placed.outline or OPAQUE }
            else { pen.style = if (thick > 0) Paint.Style.FILL_AND_STROKE else Paint.Style.FILL; pen.strokeWidth = thick; pen.color = (look?.foreground ?: 0) or OPAQUE }
            for ((i, line) in c.lines.withIndex()) {
                val x = when (c.align) {
                    Align.Center -> { pen.textAlign = Paint.Align.CENTER; box.x + box.w / 2f }
                    Align.End -> { pen.textAlign = Paint.Align.RIGHT; box.right - c.pad.toFloat() }
                    Align.Start -> if (rightToLeft) { pen.textAlign = Paint.Align.RIGHT; box.right - c.pad.toFloat() } else { pen.textAlign = Paint.Align.LEFT; box.x + c.pad.toFloat() }
                }
                canvas.drawText(line, x, box.y + c.top + i * c.leading + base, pen)
            }
        }
    }

    private companion object { const val OPAQUE = 0xFF000000.toInt() }
}

/** Os pontos de uma foto, no formato que o motor le. */
fun pixelsOf(picture: Bitmap): Pixels {
    val source = if (picture.config == Bitmap.Config.ARGB_8888) picture else picture.copy(Bitmap.Config.ARGB_8888, false)
    val data = ByteBuffer.allocateDirect(source.rowBytes * source.height)
    source.copyPixelsToBuffer(data)
    if (blueFirst) turn(data)
    return Pixels(data, source.width, source.height, source.rowBytes)
}

/** Num aparelho o vermelho vem sempre primeiro na memoria; no computador que roda os testes de tela, nem sempre. */
val blueFirst: Boolean by lazy {
    val one = ByteBuffer.allocateDirect(4)
    Bitmap.createBitmap(1, 1, Bitmap.Config.ARGB_8888).apply { setPixel(0, 0, 0xFFFF0000.toInt()) }.copyPixelsToBuffer(one)
    one.get(0).toInt() == 0
}

/** Troca o vermelho com o azul. */
fun turn(data: ByteBuffer) {
    for (i in 0 until data.limit() step 4) { val red = data.get(i); data.put(i, data.get(i + 2)); data.put(i + 2, red) }
}
