package com.lnstudios.telatradutor.nucleo

import kotlin.math.roundToInt

/**
 * O leitor de texto do celular devolve caixas justas na tinta: "come" sai bem mais baixa que "boy", com a mesma letra. Aqui a caixa
 * vira a que a linha teria com qualquer palavra: as linhas de um paragrafo ficam iguais, com espaco igual entre elas, e o tamanho da
 * letra sai certo ([LETTERS_IN_LINE] da altura).
 */
object Ink {
    fun fit(box: Box, text: String): Box {
        var up = .0f
        var down = .0f
        for (c in text) {
            up = maxOf(up, above(c))
            down = maxOf(down, below(c))
        }
        if (up == 0f) return box
        val size = box.h / (up + down)
        val tall = size / LETTERS_IN_LINE
        val middle = box.bottom - down * size - MIDDLE * size
        return Box(box.x, (middle - tall / 2).roundToInt(), box.w, tall.roundToInt().coerceAtLeast(1))
    }

    /** Quanto a letra sobe da linha de base, em partes do tamanho dela. */
    private fun above(c: Char): Float = when {
        c.isWhitespace() || c in ".,_…" -> 0f
        Script.isCjk(c) || c in '\uAC00'..'\uD7AF' -> .84f
        c in "acegmnopqrsuvwxyzı-–—~:;<>+=·«»" -> .54f
        c == 't' -> .68f
        c.isUpperCase() && !c.isPlainLatin() -> .92f
        else -> .74f
    }

    private fun below(c: Char): Float = when {
        Script.isCjk(c) || c in '\uAC00'..'\uD7AF' -> .11f
        c in "gjpqyçşţųęąÇŞĘĄQ()[]{}|/@$" -> .21f
        c in ",;„" -> .14f
        else -> .01f
    }

    private fun Char.isPlainLatin() = this in 'A'..'Z'

    /** O meio da caixa, contado da linha de base. */
    private const val MIDDLE = .36f
}
