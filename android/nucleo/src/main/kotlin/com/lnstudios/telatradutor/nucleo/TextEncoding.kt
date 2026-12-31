package com.lnstudios.telatradutor.nucleo

import java.nio.ByteBuffer
import java.nio.charset.CharacterCodingException
import java.nio.charset.Charset
import java.nio.charset.CodingErrorAction

/** Descobre como um arquivo de texto foi gravado: os antigos nao dizem, e o erro vira letras trocadas. */
internal object TextEncoding {
    /** O texto, ou null se os bytes nao sao texto. */
    fun decode(bytes: ByteArray): String? {
        fun starts(vararg mark: Int) = bytes.size >= mark.size && mark.indices.all { bytes[it] == mark[it].toByte() }
        if (starts(0xEF, 0xBB, 0xBF)) return String(bytes, 3, bytes.size - 3, Charsets.UTF_8)
        if (starts(0xFF, 0xFE)) return String(bytes, 2, bytes.size - 2, Charsets.UTF_16LE)
        if (starts(0xFE, 0xFF)) return String(bytes, 2, bytes.size - 2, Charsets.UTF_16BE)
        // Bytes nulos so existem em arquivos que nao sao texto.
        for (i in 0 until minOf(bytes.size, 4096)) if (bytes[i].toInt() == 0) return null
        strict("UTF-8", bytes)?.let { return it }
        // Kana e hangul aparecem em toda frase da lingua deles e quase nunca por acaso na leitura errada.
        strict("windows-31j", bytes)?.let { t -> if (share(t) { it in '\u3041'..'\u30FE' } > .15) return t }
        strict("EUC-KR", bytes)?.let { t -> if (share(t) { it in '\uAC00'..'\uD7A3' } > .5) return t }
        val chinese = { c: Char -> c in '\u4E00'..'\u9FFF' || c in '\u3000'..'\u303F' || c in '\uFF00'..'\uFFEF' }
        strict("GBK", bytes)?.let { t -> if (share(t, chinese) > .9) return t }
        strict("Big5", bytes)?.let { t -> if (share(t, chinese) > .9) return t }
        val cyrillic = String(bytes, Charset.forName("windows-1251"))
        if (share(cyrillic) { it in 'а'..'я' || it in 'А'..'Я' || it in "ёії" } > .9 && cyrillic.count { it in 'а'..'я' } > bytes.size / 3) return cyrillic
        return String(bytes, Charset.forName("windows-1252"))
    }

    private fun strict(name: String, bytes: ByteArray): String? = try {
        Charset.forName(name).newDecoder().onMalformedInput(CodingErrorAction.REPORT).onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(bytes)).toString()
    } catch (_: CharacterCodingException) { null } catch (_: IllegalArgumentException) { null }

    /** Quanto das letras fora do ASCII e do grupo. */
    private inline fun share(text: String, group: (Char) -> Boolean): Double {
        var all = 0
        var own = 0
        for (c in text) if (c.code >= 128) {
            all++
            if (group(c)) own++
        }
        return if (all == 0) 0.0 else own.toDouble() / all
    }
}
