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
    fun offset(dx: Int, dy: Int) = Box(x + dx, y + dy, w, h)
    fun inside(screen: Box): Box {
        val width = min(w, screen.w)
        val height = min(h, screen.h)
        return Box(x.coerceIn(screen.x, screen.right - width), y.coerceIn(screen.y, screen.bottom - height), width, height)
    }

    companion object { fun edges(left: Int, top: Int, right: Int, bottom: Int) = Box(left, top, max(0, right - left), max(0, bottom - top)) }
}

/**
 * Um balao, um quadro de texto, uma placa: papel liso com um fim. [spans]: a cada [step] pontos desde [top], de onde a onde ele vai em
 * volta do texto. [fill]: quanto do retangulo em volta ele ocupa (1 = e um retangulo).
 */
class Balloon(val top: Int, val step: Int, val fill: Float, private val spans: IntArray) {
    val rows get() = spans.size / 2
    val bottom get() = top + rows * step
    fun left(row: Int) = spans[row * 2]
    fun right(row: Int) = spans[row * 2 + 1]

    /** De onde a onde da para escrever entre estas duas alturas; null fora dele. */
    fun span(from: Int, to: Int): IntRange? {
        if (from < top || to > bottom || to <= from) return null
        var left = Int.MIN_VALUE
        var right = Int.MAX_VALUE
        for (row in (from - top) / step..(to - 1 - top) / step) { left = max(left, left(row)); right = min(right, right(row)) }
        return if (left < right) left until right else null
    }
}

/**
 * Uma linha lida na imagem. [group]: o paragrafo em que o leitor de texto a pos (-1 = nao disse). [tight]: a caixa ainda e a do leitor,
 * justa na tinta, e falta passar por [Ink.fit]. [letter]: o tamanho da nossa letra que parece igual a dela (0 = nao se mediu).
 * [balloon]: o balao em que ela esta. [whole]: de uma linha inclinada, tudo o que ela ocupa na tela, com as duas
 * pontas. [turn]: quantos graus ela se inclina. [more]: ela com a ponta que o leitor pulou, se parece haver mais palavras ali.
 */
data class Line(val box: Box, val text: String, val confidence: Float = 1f, val vertical: Boolean = false, val group: Int = -1, val tight: Boolean = false, val letter: Float = 0f, val balloon: Balloon? = null, val whole: Box? = null, val turn: Float = 0f, val more: Box? = null)

/** Frase ou paragrafo na tela. */
class Block(val lines: List<Line>, val vertical: Boolean) {
    val box = lines.fold(Box(0, 0, 0, 0)) { all, line -> all.union(line.box) }

    /** O que a traducao precisa cobrir para nada do original aparecer em volta dela. */
    val whole = lines.fold(box) { all, line -> line.whole?.let(all::union) ?: all }

    /** Escrito inclinado, como um grito de quadrinho. Um ou dois graus sao so a medida do leitor. */
    val leans get() = !vertical && lines.all { it.whole != null && it.turn > 3 }
    val text = Script.mend(lines.map { it.text }.reduce(Script::join))
    val lineHeight = lines.sumOf { if (vertical) it.box.w else it.box.h } / lines.size

    /** O tamanho da letra do original. O leitor de texto recorta as linhas com uma folga; em pe, a coluna e quase da largura da letra. */
    val em get() = lineHeight * if (vertical) .87f else LETTERS_IN_LINE

    /** O tamanho da nossa letra que parece igual. Quanto mais comprida a linha, mais certa a medida. */
    val letter get() = if ((look?.outline ?: -1) >= 0) outlined else measured

    private val measured = lines.filter { it.letter > 0 && !vertical }.let { known ->
        if (known.isEmpty()) return@let em
        // Uma linha torta mede errado: longe da do meio, nao conta.
        val middle = known.map { it.letter }.sorted()[known.size / 2]
        val sound = known.filter { it.letter in middle * .8f..middle * 1.25f }
        (sound.sumOf { it.letter.toDouble() * min(it.text.length, 30) } / sound.sumOf { min(it.text.length, 30) }).toFloat()
    }

    /** Com contorno, a altura que se mede e a da letra mais ele, dos dois lados, e o desenho atras engana mais: vale a linha mais baixa. */
    private val outlined get() = .88f * (lines.filter { it.letter > 0 && !vertical }.minOfOrNull { it.letter }?.coerceIn(measured * .75f, measured) ?: measured)

    /** Texto corrido: umas 45 letras ou mais. */
    val prose get() = !vertical && box.w * lines.size > lineHeight * 16
    val confidence = (lines.sumOf { it.confidence.toDouble() * it.text.length } / lines.sumOf { it.text.length }).toFloat()

    /** O balao em que o texto esta. */
    val balloon = lines.firstNotNullOfOrNull { it.balloon }.takeIf { !vertical }

    var translation: String? = null

    /** A aparencia do original; ver Look. */
    var look: Look? = null
}

/** Quanto da altura de uma linha e o tamanho da letra. As caixas do leitor de texto passam antes por [Ink.fit], medido em AparelhoTest. */
const val LETTERS_IN_LINE = .8f

/** Junta linhas da mesma frase ou paragrafo sem fundir itens independentes. As mesmas regras do programa de PC (TextGrouper). */
object Grouper {
    /** [apart]: duas linhas em linguas diferentes, que nao sao do mesmo texto por mais perto que estejam. */
    fun group(all: List<Line>, apart: (Line, Line) -> Boolean = { _, _ -> false }): List<Block> {
        val lines = withoutReadings(all.filter { it.text.isNotBlank() })
        val blocks = ArrayList<MutableList<Line>>()
        for (line in merged(lines.filter { !it.vertical }).sortedWith(compareBy({ it.box.y }, { it.box.x }))) {
            val target = blocks.lastOrNull { continues(it, line) && !(it.last().balloon == null && apart(it.last(), line)) }
            if (target != null) target += line else blocks += mutableListOf(line)
        }
        joinSentences(blocks, apart)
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
                it.balloon === line.balloon && gap < h * 0.45 && gap > -h && abs(a.centerY - b.centerY) < h * 0.35 && max(a.h, b.h) < h * 1.35
            }
            if (index < 0) merged += line
            else merged[index] = merged[index].let { Line(it.box.union(b), Script.join(it.text, line.text), min(it.confidence, line.confidence), false, it.group, letter = if (it.text.length >= line.text.length) it.letter else line.letter, balloon = it.balloon, whole = it.whole?.union(line.whole ?: b), turn = it.turn) }
        }
        return merged
    }

    private fun aligned(a: Box, b: Box, h: Int) = abs(a.x - b.x) <= h * 1.2 || abs(a.centerX - b.centerX) <= h * 1.2

    /** Quanto a letra de uma linha e maior que a da outra. */
    private fun ratio(a: Line, b: Line): Float {
        val (one, two) = if (a.letter > 0 && b.letter > 0) a.letter to b.letter else a.box.h.toFloat() to b.box.h.toFloat()
        return max(one, two) / max(1f, min(one, two))
    }

    /** Cada uma num balao: sao duas falas, por mais perto que estejam. */
    private fun parted(a: Line, b: Line) = a.balloon != null && b.balloon != null && a.balloon !== b.balloon

    private fun continues(block: List<Line>, line: Line): Boolean {
        val above = block.last()
        val last = above.box
        val b = line.box
        if (parted(above, line) || Script.isByline(above.text) || Script.isByline(line.text)) return false
        val h = min(last.h, b.h)
        val gap = b.y - last.bottom
        val tall = max(last.h, b.h)
        val sizes = ratio(above, line)
        val starts = abs(last.x - b.x) <= h * 0.3
        val capital = line.text.first { !it.isWhitespace() }.isUpperCase() && !Script.leans(above.text)
        // No mesmo balao, uma linha no meio da outra: e uma fala so, com quantas frases tiver.
        if (above.balloon != null && above.balloon === line.balloon && tall <= h * 1.8 && sizes <= 1.6 && gap <= h && gap >= -h * 0.5 &&
            abs(last.centerX - b.centerX) <= h * 0.9 && !(starts && capital && sizes > 1.12 && line.balloon.fill > .9f)) return true
        if (tall > h * 1.3) return false
        if (gap > h * 0.65 || gap < -h * 0.5) return false
        // O titulo e o texto embaixo dele: a letra muda, e a frase comeca.
        if (capital && starts && sizes > 1.15) return false
        val same = above.group >= 0 && above.group == line.group
        // Num balao as linhas ficam uma no meio da outra e tem larguras diferentes; numa lista elas comecam juntas.
        if (same && abs(last.centerX - b.centerX) <= h * 0.5 && !starts) return true
        // Itens de menu e botoes empilhados sao curtos: nao se juntam. Em japones cada letra ocupa uma altura inteira.
        val widest = block.maxOf { it.box.w }
        val cjk = above.text.any(Script::isCjk) || line.text.any(Script::isCjk)
        if (widest < h * if (cjk) 12 else 7) return false
        // Frase encerrada antes do fim da linha: o paragrafo acabou. Na margem, ele pode seguir.
        if (Script.endsSentence(above.text) && !(same && last.w > widest * 0.9 && gap < h * 0.5)) return false
        // Linha curta seguida de maiuscula: quebra intencional, nao continuacao.
        if (capital && last.w < widest * 0.9) return false
        if (last.w < widest * 0.6) return false
        return aligned(last, b, h)
    }

    /**
     * Une linhas curtas empilhadas que formam uma unica frase. So quando a de cima nao termina a frase e a de baixo termina, ou
     * continua em minuscula: itens de menu, sem pontuacao, continuam separados.
     */
    private fun joinSentences(blocks: MutableList<MutableList<Line>>, apart: (Line, Line) -> Boolean) {
        var changed = true
        while (changed) {
            changed = false
            blocks.sortBy { it[0].box.y }
            search@ for (i in blocks.indices) for (j in blocks.indices) {
                if (i == j || !stacked(blocks[i], blocks[j])) continue
                val upper = blocks[i].joinToString("") { it.text }.trimEnd()
                val lower = blocks[j].joinToString("") { it.text }.trimStart()
                if (Script.endsSentence(upper) || Script.isByline(upper) || Script.isByline(lower)) continue
                val flows = lower[0].isLowerCase() && (upper.last().isLetter() || upper.last() == ',')
                if (!flows && !Script.endsSentence(lower)) continue
                if (apart(blocks[i].last(), blocks[j][0])) continue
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
        return !parted(a.last(), b[0]) && ratio(a.last(), b[0]) <= (if (abs(last.x - first.x) <= h * 0.3 && !Script.leans(a.last().text)) 1.15f else 1.3f) && max(last.h, first.h) <= h * 1.3 && gap <= h * 0.7 && gap >= -h * 0.3 && aligned(last, first, h)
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
