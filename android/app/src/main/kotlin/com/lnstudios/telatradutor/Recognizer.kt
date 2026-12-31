package com.lnstudios.telatradutor

import android.graphics.Bitmap
import android.graphics.Point
import com.google.android.gms.tasks.Tasks
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.Text
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.TextRecognizer
import com.google.mlkit.vision.text.chinese.ChineseTextRecognizerOptions
import com.google.mlkit.vision.text.japanese.JapaneseTextRecognizerOptions
import com.google.mlkit.vision.text.korean.KoreanTextRecognizerOptions
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.Eye
import com.lnstudios.telatradutor.nucleo.Ink
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.nucleo.Pixels
import com.lnstudios.telatradutor.nucleo.Script
import java.io.Closeable
import java.util.concurrent.ExecutionException
import kotlin.math.hypot

/** Le as linhas de texto de uma imagem. Nos testes ha um de mentira. */
interface Reader : Closeable {
    /** [language]: a lingua escolhida, ou null para descobrir. Espera a resposta: fora da thread das telas. */
    fun read(picture: Bitmap, language: String?): List<Line>
}

/**
 * Le, e acerta as caixas nos pontos da mesma imagem. Se sobrou escrita na ponta de uma linha, olha de novo so para ela.
 * [counts]: se a linha interessa. As outras, como as nossas proprias legendas, ficam de fora.
 */
fun Reader.read(picture: Bitmap, pixels: Pixels, language: String?, counts: (Line) -> Boolean = { true }): List<Line> {
    var looks = 0
    return Eye.balloons(pixels, Ink.fit(pixels, read(picture, language)).map { line ->
        val more = line.more
        if (more == null || !counts(line) || looks++ >= AGAIN) line else again(picture, pixels, line, more, language) ?: line
    }).filter(counts)
}

private fun Reader.again(picture: Bitmap, pixels: Pixels, line: Line, more: Box, language: String?): Line? {
    val area = more.inflate(line.box.h / 2, line.box.h / 3).intersect(Box(0, 0, picture.width, picture.height))
    // A escrita dela ja se sabe: um pedaco tao pequeno nao deve mudar a que foi escolhida para a tela toda.
    val tongue = language ?: if (line.text.any { it in '\uAC00'..'\uD7AF' }) "ko" else "en"
    val found = read(Bitmap.createBitmap(picture, area.x, area.y, area.w, area.h), tongue).map { it.copy(box = it.box.offset(area.x, area.y)) }
        .filter { it.tight && it.box.centerY in line.box.y until line.box.bottom }.sortedBy { it.box.x }
    val text = found.joinToString(" ") { it.text }
    if (!Ink.fuller(line.text, text)) return null
    val whole = Line(found.map { it.box }.reduce(Box::union), text, found.minOf { it.confidence }, group = line.group, tight = true)
    return Ink.fit(pixels, listOf(whole)).single()
}

/** Quantas linhas de uma tela podem ser olhadas de novo: cada uma custa um pouco de tempo. */
private const val AGAIN = 4

/**
 * O leitor de texto do ML Kit, dentro do aparelho. Ha um por escrita: o de letras latinas e o mais rapido; os de japones, chines e
 * coreano tambem leem letras latinas, mas pior e mais devagar. Descobrindo a lingua, comeca pelo ultimo que acertou.
 */
class MlKitReader : Reader {
    private enum class Alphabet { Latin, Japanese, Chinese, Korean }

    private val made = HashMap<Alphabet, TextRecognizer>()
    private var last = Alphabet.Latin

    private fun of(alphabet: Alphabet) = made.getOrPut(alphabet) {
        TextRecognition.getClient(when (alphabet) {
            Alphabet.Latin -> TextRecognizerOptions.DEFAULT_OPTIONS
            Alphabet.Japanese -> JapaneseTextRecognizerOptions.Builder().build()
            Alphabet.Chinese -> ChineseTextRecognizerOptions.Builder().build()
            Alphabet.Korean -> KoreanTextRecognizerOptions.Builder().build()
        })
    }

    @Synchronized override fun read(picture: Bitmap, language: String?): List<Line> {
        val image = InputImage.fromBitmap(picture, 0)
        if (language != null) return run(when (LanguagePack.code(language)) { "ja" -> Alphabet.Japanese; "zh-CN", "zh-TW" -> Alphabet.Chinese; "ko" -> Alphabet.Korean; else -> Alphabet.Latin }, image)
        val first = run(last, image)
        if (last != Alphabet.Latin) {
            // Ha tempos so letras latinas: volta ao leitor delas, que e o melhor para isso.
            val letters = first.sumOf { line -> line.text.count { it.isLetter() } }
            val eastern = first.sumOf { line -> line.text.count { Script.isCjk(it) || it in '\uAC00'..'\uD7AF' } }
            if (eastern * 10 >= letters && eastern > 0) return first
            last = Alphabet.Latin
            return run(last, image)
        }
        if (sure(first)) return first
        // Nada legivel em letras latinas: talvez a escrita seja outra. O que devolver mais texto certo fica.
        var best = first
        var most = weight(first)
        for (alphabet in listOf(Alphabet.Japanese, Alphabet.Korean, Alphabet.Chinese)) {
            val lines = run(alphabet, image)
            val eastern = lines.sumOf { line -> line.text.count { Script.isCjk(it) || it in '\uAC00'..'\uD7AF' } }
            if (eastern < 3) continue
            // O leitor de japones tambem le chines, e o de chines le kanji: as letras de cada um decidem.
            val own = when (alphabet) {
                Alphabet.Japanese -> lines.sumOf { line -> line.text.count { it in '\u3041'..'\u30FF' } } * 8 >= eastern
                Alphabet.Korean -> lines.sumOf { line -> line.text.count { it in '\uAC00'..'\uD7AF' } } * 2 >= eastern
                else -> true
            }
            val points = weight(lines) * if (own) 1.6f else 1f
            if (points > most) { best = lines; most = points; last = alphabet }
            if (own && points > 6) break
        }
        return best
    }

    private fun weight(lines: List<Line>) = lines.sumOf { (it.confidence * it.text.count { c -> c.isLetter() }).toDouble() }.toFloat()

    /** Palavras de verdade, lidas sem duvida: nao vale a pena tentar outra escrita. */
    private fun sure(lines: List<Line>): Boolean {
        val good = lines.filter { it.confidence >= .55f && it.text.count { c -> c.isLetter() } >= 3 }
        return good.isNotEmpty() && good.sumOf { it.text.length } * 2 >= lines.sumOf { it.text.length }
    }

    private fun run(alphabet: Alphabet, image: InputImage): List<Line> {
        val text: Text = try { Tasks.await(of(alphabet).process(image)) } catch (e: ExecutionException) { throw java.io.IOException("a leitura falhou", e) }
        val lines = ArrayList<Line>()
        for ((group, block) in text.textBlocks.withIndex()) for (line in block.lines) {
            val corners = line.cornerPoints
            val box = line.boundingBox ?: continue
            val tall = if (corners != null && corners.size == 4) length(corners[0], corners[3]) else 0f
            lines += Ink.seen(Box(box.left, box.top, box.width(), box.height()), tall, line.angle, line.text, line.confidence, group) ?: continue
        }
        return lines
    }

    private fun length(a: Point, b: Point) = hypot((a.x - b.x).toFloat(), (a.y - b.y).toFloat())

    @Synchronized override fun close() {
        made.values.forEach { it.close() }
        made.clear()
    }
}
