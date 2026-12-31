package com.lnstudios.telatradutor.nucleo

import kotlin.math.abs
import kotlin.math.roundToInt

/**
 * O leitor de texto do celular devolve caixas justas na tinta: "come" sai bem mais baixa que "boy", com a mesma letra. Aqui a caixa
 * vira a que a linha teria com qualquer palavra: as linhas de um paragrafo ficam iguais, com espaco igual entre elas, e o tamanho da
 * letra sai certo ([LETTERS_IN_LINE] da altura).
 */
object Ink {
    /**
     * Uma linha como o leitor do celular a viu; null se nao da para trocar por outra no lugar dela. [tall]: a altura medida pelos cantos
     * (0 = nao se sabe): uma linha um pouco inclinada tem a caixa mais alta que a letra.
     */
    fun seen(box: Box, tall: Float, angle: Float, text: String, confidence: Float, group: Int): Line? {
        if (box.w < 4 || box.h < 4 || text.isBlank()) return null
        val turned = abs(angle)
        // De ponta-cabeca ou muito inclinado, a traducao nao caberia no lugar dele.
        if (turned > 20 && turned < 70 || turned > 110) return null
        val vertical = turned >= 70 || text.length > 1 && box.h > box.w * 2.2 && text.any(Script::isCjk)
        val trim = if (vertical || tall <= 0) 0 else ((box.h - tall) / 2).toInt().coerceAtLeast(0)
        val tight = Box(box.x, box.y + trim, box.w, box.h - 2 * trim)
        // Inclinada, a tinta de uma ponta fica fora da faixa da outra: vale a caixa dele.
        val leaning = turned > 1.5f
        return Line(if (leaning && !vertical) fit(tight, text) else tight, text, confidence, vertical, group, tight = !vertical && !leaning, whole = if (leaning && !vertical) box.inflate(box.h / 24, box.h / 24) else null, turn = turned)
    }

    /** As linhas como o leitor as deu, com a caixa conferida nos pontos da imagem: ele corta a perna de um "p" ou esquece o "I" do comeco. */
    fun fit(image: Pixels, lines: List<Line>): List<Line> {
        val raw = lines.filter { it.tight }
        if (raw.isEmpty()) return lines
        val numbers = IntArray(raw.size * EACH)
        for ((i, line) in raw.withIndex()) {
            val (up, down) = reach(line.text)
            val letters = line.text.count(Char::isLetter)
            val small = line.text.count(Char::isLowerCase)
            val at = i * EACH
            numbers[at] = line.box.x
            numbers[at + 1] = line.box.y
            numbers[at + 2] = line.box.w
            numbers[at + 3] = line.box.h
            numbers[at + 4] = (up * 1000).roundToInt()
            numbers[at + 5] = (down * 1000).roundToInt()
            numbers[at + 6] = (if (small >= 4 && small * 2 >= letters) 1 else 0) + (if (line.text.first() in THIN) 2 else 0) + (if (line.text.last() in THIN) 4 else 0)
        }
        Eye.ink(image, numbers)
        var i = 0
        return lines.map { line ->
            if (!line.tight) return@map line
            val at = i++ * EACH
            // O leitor so erra a altura por uma perna de letra. Bem mais que isso e o desenho atras do texto que entrou na conta.
            val lost = reach(line.text).let { (up, down) -> numbers[at + 3] > line.box.h * STRETCH * (up + down) / maxOf(up, .1f) }
            val box = if (lost) line.box else Box(numbers[at], numbers[at + 1], numbers[at + 2], numbers[at + 3])
            val small = if (lost) 0f else numbers[at + 4] / 100f
            // Um "we" no comeco da linha chega como "We": se a tinta so tem a altura das minusculas, a letra nao era maiuscula.
            var text = line.text
            if (small > 0 && text.any { it in TWINS } && text.all { above(it) < .6f || it in TWINS }) {
                val (up, down) = reach(text)
                if (small > box.h * .83f * up / (up + down)) text = text.map { if (it in TWINS) it.lowercaseChar() else it }.joinToString("")
            }
            val (up, down) = reach(text)
            val size = if (up > 0) box.h / (up + down) else 0f
            // A nossa letra parece igual a do original quando as minusculas tem a mesma altura.
            val like = if (small > 0) (small / SMALL).coerceIn(size * .78f, size * 1.08f) else size
            // Em japones e chines nao ha espaco entre as palavras: nao da para saber se faltou uma.
            val more = Box.edges(box.x - numbers[at + 5], box.y, box.right + numbers[at + 6], box.bottom)
                .takeIf { all -> !lost && all.w > box.w && text.none(Script::isCjk) && lines.none { it !== line && it.box.intersects(all) } }
            line.copy(box = fit(box, text), text = text, tight = false, letter = like, more = more)
        }
    }

    /** Lida de novo, [now] e a mesma linha com mais palavras? Uma ou outra palavra pode ter saido diferente. */
    fun fuller(was: String, now: String): Boolean {
        fun words(text: String) = text.lowercase().split(' ').map { word -> word.filter(Char::isLetterOrDigit) }.filter(String::isNotEmpty)
        val (old, new) = words(was) to words(now)
        return new.size > old.size && old.count(new::contains) * 10 >= old.size * 6
    }

    private fun reach(text: String): Pair<Float, Float> {
        var up = 0f
        var down = 0f
        for (c in text) {
            up = maxOf(up, above(c))
            down = maxOf(down, below(c))
        }
        return up to down
    }

    fun fit(box: Box, text: String): Box {
        val (up, down) = reach(text)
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

    /** Letras em que a maiuscula e a minuscula so mudam de tamanho. */
    private const val TWINS = "CKOSUVWXZ"

    private const val EACH = 7
    private const val STRETCH = 1.25f
    private const val THIN = "Il1i|!“”\"'‘’(["

    /** A altura das minusculas da nossa letra, em partes do tamanho dela. */
    private const val SMALL = .546f

    /** O meio da caixa, contado da linha de base. */
    private const val MIDDLE = .36f
}
