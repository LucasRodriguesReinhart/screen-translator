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
import com.lnstudios.telatradutor.nucleo.Ink
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.Line
import com.lnstudios.telatradutor.nucleo.Pixels
import com.lnstudios.telatradutor.nucleo.Script
import java.io.Closeable
import java.util.concurrent.ExecutionException
import kotlin.math.abs
import kotlin.math.hypot

/** Le as linhas de texto de uma imagem. Nos testes ha um de mentira. */
interface Reader : Closeable {
    /** [language]: a lingua escolhida, ou null para descobrir. Espera a resposta: fora da thread das telas. */
    fun read(picture: Bitmap, language: String?): List<Line>
}

/** Le, e acerta as caixas nos pontos da mesma imagem. */
fun Reader.read(picture: Bitmap, pixels: Pixels, language: String?): List<Line> = Ink.fit(pixels, read(picture, language))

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
            if (box.width() < 4 || box.height() < 4 || line.text.isBlank()) continue
            val angle = abs(line.angle)
            // De ponta-cabeca ou muito inclinado, a traducao nao caberia no lugar dele.
            if (angle > 20 && angle < 70 || angle > 110) continue
            val vertical = angle >= 70 || line.text.length > 1 && box.height() > box.width() * 2.2 && line.text.any(Script::isCjk)
            // Uma linha um pouco inclinada tem a caixa mais alta que a letra: a altura certa sai dos cantos.
            val tall = if (corners != null && corners.size == 4 && !vertical) length(corners[0], corners[3]).coerceAtMost(box.height().toFloat()) else box.height().toFloat()
            val trim = ((box.height() - tall) / 2).toInt().coerceAtLeast(0)
            val tight = Box(box.left, box.top + trim, box.width(), box.height() - 2 * trim)
            // Inclinada, a tinta de uma ponta fica fora da faixa da outra: vale a caixa dele.
            val leaning = angle > 1.5f
            lines += Line(if (leaning && !vertical) Ink.fit(tight, line.text) else tight, line.text, line.confidence, vertical, group, tight = !vertical && !leaning)
        }
        return lines
    }

    private fun length(a: Point, b: Point) = hypot((a.x - b.x).toFloat(), (a.y - b.y).toFloat())

    @Synchronized override fun close() {
        made.values.forEach { it.close() }
        made.clear()
    }
}
