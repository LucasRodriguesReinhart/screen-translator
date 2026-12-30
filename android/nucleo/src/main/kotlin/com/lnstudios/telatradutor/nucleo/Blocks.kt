package com.lnstudios.telatradutor.nucleo

import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min

/** Retangulo em pixels. */
data class Box(val x: Int, val y: Int, val w: Int, val h: Int) {
    val right get() = x + w
    val bottom get() = y + h
    val centerX get() = x + w / 2
    val centerY get() = y + h / 2
    val isEmpty get() = w <= 0 || h <= 0
    val area get() = if (isEmpty) 0L else w.toLong() * h

    fun intersects(o: Box) = x < o.right && right > o.x && y < o.bottom && bottom > o.y
    fun contains(o: Box) = o.x >= x && o.y >= y && o.right <= right && o.bottom <= bottom
    fun contains(px: Int, py: Int) = px in x until right && py in y until bottom
    fun intersect(o: Box) = edges(max(x, o.x), max(y, o.y), min(right, o.right), min(bottom, o.bottom))
    fun union(o: Box) = if (isEmpty) o else if (o.isEmpty) this else edges(min(x, o.x), min(y, o.y), max(right, o.right), max(bottom, o.bottom))
    fun inflate(dx: Int, dy: Int) = Box(x - dx, y - dy, w + 2 * dx, h + 2 * dy)
    fun inside(screen: Box): Box {
        val width = min(w, screen.w)
        val height = min(h, screen.h)
        return Box(x.coerceIn(screen.x, screen.right - width), y.coerceIn(screen.y, screen.bottom - height), width, height)
    }

    companion object { fun edges(left: Int, top: Int, right: Int, bottom: Int) = Box(left, top, max(0, right - left), max(0, bottom - top)) }
}

/**
 * Uma linha lida na imagem. [group]: o paragrafo em que o leitor de texto a pos (-1 = nao disse). [tight]: a caixa ainda e a do leitor,
 * justa na tinta, e falta passar por [Ink.fit]. [letter]: o tamanho da nossa letra que parece igual a dela (0 = nao se mediu).
 */
data class Line(val box: Box, val text: String, val confidence: Float = 1f, val vertical: Boolean = false, val group: Int = -1, val tight: Boolean = false, val letter: Float = 0f)

/** Frase ou paragrafo na tela. */
class Block(val lines: List<Line>, val vertical: Boolean) {
    val box = lines.fold(Box(0, 0, 0, 0)) { all, line -> all.union(line.box) }
    val text = Script.mend(lines.map { it.text }.reduce(Script::join))
    val lineHeight = lines.sumOf { if (vertical) it.box.w else it.box.h } / lines.size

    /** O tamanho da letra do original. O leitor de texto recorta as linhas com uma folga; em pe, a coluna e quase da largura da letra. */
    val em get() = lineHeight * if (vertical) .87f else LETTERS_IN_LINE

    /** O tamanho da nossa letra que parece igual. Quanto mais comprida a linha, mais certa a medida. */
    val letter = lines.filter { it.letter > 0 && !vertical }.let { known ->
        if (known.isEmpty()) em else (known.sumOf { it.letter.toDouble() * min(it.text.length, 30) } / known.sumOf { min(it.text.length, 30) }).toFloat()
    }

    /** Texto corrido: umas 45 letras ou mais. */
    val prose get() = !vertical && box.w * lines.size > lineHeight * 16
    val confidence = (lines.sumOf { it.confidence.toDouble() * it.text.length } / lines.sumOf { it.text.length }).toFloat()

    var translation: String? = null

    /** A aparencia do original; ver Look. */
    var look: Look? = null
}

/** Quanto da altura de uma linha e o tamanho da letra. As caixas do leitor de texto passam antes por [Ink.fit], medido em AparelhoTest. */
const val LETTERS_IN_LINE = .8f

/** Junta linhas da mesma frase ou paragrafo sem fundir itens independentes. As mesmas regras do programa de PC (TextGrouper). */
object Grouper {
    fun group(all: List<Line>): List<Block> {
        val lines = withoutReadings(all.filter { it.text.isNotBlank() })
        val blocks = ArrayList<MutableList<Line>>()
        for (line in merged(lines.filter { !it.vertical }).sortedWith(compareBy({ it.box.y }, { it.box.x }))) {
            val target = blocks.lastOrNull { continues(it, line) }
            if (target != null) target += line else blocks += mutableListOf(line)
        }
        joinSentences(blocks)
        return (blocks.map { Block(it, false) } + columns(lines.filter { it.vertical })).sortedWith(compareBy({ it.box.y }, { it.box.x }))
    }

    private fun kana(c: Char) = c in '\u3041'..'\u30FF'

    /** Tira a leitura em cima do kanji (furigana): linha pequena so de kana, encostada em cima de uma linha mais alta com kanji. */
    private fun withoutReadings(lines: List<Line>): List<Line> {
        fun reading(small: Line): Boolean {
            if (small.text.any { !kana(it) && it != ' ' }) return false
            val s = small.box
            return lines.any { main ->
                val m = main.box
                main !== small && main.vertical == small.vertical && main.text.any { it in '\u4E00'..'\u9FFF' || it == '々' } &&
                    if (small.vertical) s.w <= m.w * 0.6 && s.x - m.right <= m.w * 0.4 && s.x - m.right >= -m.w * 0.35 && min(s.bottom, m.bottom) - max(s.y, m.y) >= s.h * 0.7
                    else s.h <= m.h * 0.6 && m.y - s.bottom <= m.h * 0.4 && m.y - s.bottom >= -m.h * 0.35 && min(s.right, m.right) - max(s.x, m.x) >= s.w * 0.7
            }
        }
        return if (lines.any(::reading)) lines.filterNot(::reading) else lines
    }

    /** Pedacos da mesma linha separados por um vao pequeno. */
    private fun merged(lines: List<Line>): List<Line> {
        val merged = ArrayList<Line>()
        for (line in lines.sortedBy { it.box.x }) {
            val b = line.box
            val index = merged.indexOfFirst {
                val a = it.box
                val h = min(a.h, b.h)
                val gap = b.x - a.right
                gap < h * 0.45 && gap > -h && abs(a.centerY - b.centerY) < h * 0.35 && max(a.h, b.h) < h * 1.35
            }
            if (index < 0) merged += line
            else merged[index] = merged[index].let { Line(it.box.union(b), Script.join(it.text, line.text), min(it.confidence, line.confidence), false, it.group, letter = if (it.text.length >= line.text.length) it.letter else line.letter) }
        }
        return merged
    }

    private fun aligned(a: Box, b: Box, h: Int) = abs(a.x - b.x) <= h * 1.2 || abs(a.centerX - b.centerX) <= h * 1.2

    private fun continues(block: List<Line>, line: Line): Boolean {
        val last = block.last().box
        val b = line.box
        val h = min(last.h, b.h)
        if (max(last.h, b.h) > h * 1.3) return false
        val gap = b.y - last.bottom
        if (gap > h * 0.65 || gap < -h * 0.5) return false
        val same = block.last().group >= 0 && block.last().group == line.group
        // Num balao as linhas ficam uma no meio da outra e tem larguras diferentes; numa lista elas comecam juntas.
        if (same && !Script.endsSentence(block.last().text) && abs(last.centerX - b.centerX) <= h * 0.5 && abs(last.x - b.x) > h * 0.3) return true
        // Itens de menu e botoes empilhados sao curtos: nao se juntam. Em japones cada letra ocupa uma altura inteira.
        val widest = block.maxOf { it.box.w }
        val cjk = block.last().text.any(Script::isCjk) || line.text.any(Script::isCjk)
        if (widest < h * if (cjk) 12 else 7) return false
        // Frase encerrada antes do fim da linha: o paragrafo acabou. Na margem, ele pode seguir.
        if (Script.endsSentence(block.last().text) && !(same && last.w > widest * 0.9 && gap < h * 0.5)) return false
        // Linha curta seguida de maiuscula: quebra intencional, nao continuacao.
        if (line.text[0].isUpperCase() && last.w < widest * 0.9) return false
        if (last.w < widest * 0.6) return false
        return aligned(last, b, h)
    }

    /**
     * Une linhas curtas empilhadas que formam uma unica frase. So quando a de cima nao termina a frase e a de baixo termina, ou
     * continua em minuscula: itens de menu, sem pontuacao, continuam separados.
     */
    private fun joinSentences(blocks: MutableList<MutableList<Line>>) {
        var changed = true
        while (changed) {
            changed = false
            blocks.sortBy { it[0].box.y }
            search@ for (i in blocks.indices) for (j in blocks.indices) {
                if (i == j || !stacked(blocks[i], blocks[j])) continue
                val upper = blocks[i].joinToString("") { it.text }.trimEnd()
                val lower = blocks[j].joinToString("") { it.text }.trimStart()
                if (Script.endsSentence(upper)) continue
                val flows = lower[0].isLowerCase() && (upper.last().isLetter() || upper.last() == ',')
                if (!flows && !Script.endsSentence(lower)) continue
                blocks[i] += blocks[j]
                blocks.removeAt(j)
                changed = true
                break@search
            }
        }
    }

    private fun stacked(a: List<Line>, b: List<Line>): Boolean {
        val last = a.last().box
        val first = b[0].box
        val h = min(last.h, first.h)
        val gap = first.y - last.bottom
        return max(last.h, first.h) <= h * 1.3 && gap <= h * 0.7 && gap >= -h * 0.3 && aligned(last, first, h)
    }

    /** Escrita vertical se le da direita para a esquerda. */
    private fun columns(columns: List<Line>): List<Block> {
        val groups = ArrayList<MutableList<Line>>()
        for (column in columns.sortedByDescending { it.box.centerX }) {
            val c = column.box
            val group = groups.lastOrNull {
                val last = it.last().box
                val w = min(last.w, c.w)
                max(last.w, c.w) <= w * 1.35 && last.x - c.right <= w * 0.9 && last.x - c.right > -w * 0.5 && abs(last.y - c.y) <= w * 1.6
            }
            if (group != null) group += column else groups += mutableListOf(column)
        }
        return groups.map { Block(it, true) }
    }
}

/** O texto de uma pagina fotografada, em paragrafos e na ordem de ler: colunas da esquerda para a direita, japones em pe da direita para a esquerda. */
object PageText {
    fun read(lines: List<Line>, title: String): Book {
        val blocks = Grouper.group(lines).filter { Script.hasWords(it.text) && it.confidence >= .5f }
        if (blocks.isEmpty()) throw ReadingException("Não encontrei texto nesta imagem.")
        val usual = middle(blocks.flatMap { block -> List(block.lines.size) { block.lineHeight.toDouble() } })
        val pitch = middle(blocks.filter { !it.vertical }.flatMap { it.lines }.map(::pitch))
        val ordered = ArrayList<Block>()
        order(blocks, ordered, blocks.count { it.vertical } * 2 > blocks.size)
        val pieces = ArrayList<Piece>()
        for (block in ordered) {
            val text = Script.clean(block.text)
            // Letra bem maior e titulo; um pouco maior tambem, se nao parece frase de paragrafo. A altura da linha engana quando
            // o titulo nao tem letra que desce (p, g): ali vale tambem a largura das letras.
            val phrase = Script.endsSentence(text) || ',' in text
            val big = !block.vertical && block.lines.size <= 3 && text.length < 90 &&
                (block.lineHeight > usual * (if (phrase) 1.45 else 1.18) || !phrase && text.length > 5 && block.lineHeight >= usual * .95 && middle(block.lines.map(::pitch)) > pitch * 1.2)
            val above = pieces.lastOrNull()
            // O paragrafo partido, por uma linha curta ou de uma coluna para a outra: o de cima nao acabou e o de baixo comeca no meio da frase.
            if (!big && above?.kind == PieceKind.Body && text[0].isLowerCase() && (above.text.endsWith(';') || !Script.endsSentence(above.text))) pieces[pieces.lastIndex] = Piece(Script.join(above.text, text))
            else pieces += Piece(text, if (big) PieceKind.Title else PieceKind.Body)
        }
        return Book.of(title, pieces)
    }

    /** Quanto cada letra da linha ocupa na largura. */
    private fun pitch(line: Line) = line.box.w.toDouble() / line.text.length.coerceAtLeast(1)

    private fun middle(values: List<Double>) = if (values.isEmpty()) .0 else values.sorted()[values.size / 2]

    /** Corta a pagina onde ha um vao: primeiro de cima a baixo (colunas) e, sem ele, tira a primeira faixa de cima. */
    private fun order(all: List<Block>, into: MutableList<Block>, fromRight: Boolean) {
        var blocks = all
        while (blocks.size > 1) {
            val sides = split(blocks, { it.box.x }, { it.box.right }, blocks.maxOf { it.lineHeight } / 2)?.takeIf { beside(it.first, it.second) }
            if (sides != null) {
                order(if (fromRight) sides.second else sides.first, into, fromRight)
                blocks = if (fromRight) sides.first else sides.second
                continue
            }
            val bands = split(blocks, { it.box.y }, { it.box.bottom }, 0) ?: break
            order(bands.first, into, fromRight)
            blocks = bands.second
        }
        into += if (fromRight) blocks.sortedByDescending { it.box.right } else blocks.sortedWith(compareBy({ it.box.y }, { it.box.x }))
    }

    /** Duas colunas de verdade ficam lado a lado; dois textos na diagonal sao um depois do outro. */
    private fun beside(a: List<Block>, b: List<Block>): Boolean {
        val (topA, endA) = a.minOf { it.box.y } to a.maxOf { it.box.bottom }
        val (topB, endB) = b.minOf { it.box.y } to b.maxOf { it.box.bottom }
        return min(endA, endB) - max(topA, topB) > min(endA - topA, endB - topB) * .4
    }

    private fun split(blocks: List<Block>, from: (Block) -> Int, to: (Block) -> Int, gap: Int): Pair<List<Block>, List<Block>>? {
        val sorted = blocks.sortedBy(from)
        var reach = to(sorted[0])
        for (i in 1 until sorted.size) {
            if (from(sorted[i]) - reach >= max(gap, 1)) return sorted.subList(0, i) to sorted.subList(i, sorted.size)
            reach = max(reach, to(sorted[i]))
        }
        return null
    }
}
