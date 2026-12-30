package com.lnstudios.telatradutor.nucleo

import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/** A largura de um pedaco de texto numa letra de 1 pixel. Quem desenha e quem mede usam a mesma letra. */
fun interface TextMeasurer { fun width(text: String, weight: Int): Float }

/** De que lado as linhas do texto se alinham. Start = o lado em que a leitura comeca. */
enum class Align { Start, Center, End }

data class LayoutOptions(
    /** Quanto a letra pedida e maior que a do original (1 = igual). */
    val scale: Float = 1f,
    /** A menor letra que se le sem esforco, em pixels. */
    val smallest: Float = 20f,
    val largest: Float = 400f,
    /** Uma largura confortavel para um texto que nao cabe no lugar do original. */
    val comfortable: Int = 600,
)

/** Onde e como desenhar uma traducao. As linhas ja vem partidas. */
data class Caption(
    val block: Block,
    val box: Box,
    val lines: List<String>,
    val fontPx: Float,
    val weight: Int,
    val align: Align,
    /** Da borda da caixa ate onde o texto pode comecar. */
    val pad: Int,
    /** Altura de cada linha. */
    val leading: Int,
    /** Onde comeca a primeira linha. */
    val top: Int,
) {
    val text get() = block.translation!!
}

/** Texto partido em linhas numa largura. */
class Wrapped(val lines: List<String>, val width: Float)

/** Parte o texto em linhas. As larguras das palavras sao medidas uma vez e servem a qualquer tamanho de letra. */
class Wrapper(private val measurer: TextMeasurer) {
    private class Word(val text: String, val width: Float, val spaced: Boolean, val breaks: Boolean)

    private val measured = HashMap<Pair<String, Int>, List<Word>>()

    private fun words(text: String, weight: Int): List<Word> = measured.getOrPut(text to weight) {
        val words = ArrayList<Word>()
        for ((n, line) in text.split('\n').withIndex()) {
            var first = true
            for (word in line.split(' ')) {
                if (word.isEmpty()) continue
                val pieces = if (word.any(Script::isCjk)) letters(word) else listOf(word)
                for ((i, piece) in pieces.withIndex()) {
                    words += Word(piece, measurer.width(piece, weight), i == 0 && !first, first && n > 0)
                    first = false
                }
            }
        }
        words
    }

    /** Japones e chines quebram em qualquer letra, menos antes de um sinal que fecha ou depois de um que abre. */
    private fun letters(word: String): List<String> {
        val pieces = ArrayList<StringBuilder>()
        for (c in word) {
            val last = pieces.lastOrNull()
            val glued = last != null && (c in "、。，．！？）」』】〉》”’…ー・：；ぁぃぅぇぉっゃゅょァィゥェォッャュョ" || last.last() in "（「『【〈《“‘" || !Script.isCjk(c) && !Script.isCjk(last.last()) || c.isLowSurrogate())
            if (glued) last!!.append(c) else pieces += StringBuilder().append(c)
        }
        return pieces.map { it.toString() }
    }

    fun wrap(text: String, fontPx: Float, maxWidth: Float, weight: Int): Wrapped {
        val space = spaces.getOrPut(weight) { measurer.width("a a", weight) - measurer.width("aa", weight) } * fontPx
        val lines = ArrayList<String>()
        val line = StringBuilder()
        var width = 0f
        var widest = 0f
        for (word in words(text, weight)) {
            val own = word.width * fontPx
            val gap = if (word.spaced && line.isNotEmpty()) space else 0f
            if (line.isNotEmpty() && (word.breaks || width + gap + own > maxWidth)) {
                lines += line.toString()
                widest = max(widest, width)
                line.clear()
                width = 0f
            } else if (gap > 0) {
                line.append(' ')
                width += gap
            }
            line.append(word.text)
            width += own
        }
        if (line.isNotEmpty()) lines += line.toString()
        return Wrapped(lines, max(widest, width))
    }

    private val spaces = HashMap<Int, Float>()
}

/**
 * Poe cada traducao no lugar do seu original, com letra parecida, sem encobrir outra legenda. As mesmas regras do programa de PC
 * (LayoutEngine), so com o modo "no lugar do original".
 */
class Layout(private val wrapper: Wrapper, private val screen: Box, private val blocks: List<Block>, private val options: LayoutOptions) {
    private val placed = ArrayList<Box>()
    private val limits = HashMap<Block, Float>()

    fun arrange(): List<Caption> {
        var captions = place(emptySet())
        // Em telas densas, repete dando prioridade a quem ficou sem lugar.
        val wanted = blocks.filter { it.translation != null && it.box.intersects(screen) }
        if (captions.size < wanted.size) {
            val shown = captions.mapTo(HashSet()) { it.block }
            val retry = place(wanted.filterTo(HashSet()) { it !in shown })
            if (retry.size > captions.size) captions = retry
        }
        // Paragrafos que tinham letras do mesmo tamanho continuam assim: um texto que muda de letra a cada paragrafo cansa mais
        // do que um com a letra um pouco menor.
        if (even(captions)) place(emptySet()).let { if (it.size >= captions.size) captions = it }
        return captions
    }

    private fun even(captions: List<Caption>): Boolean {
        val sorted = captions.sortedWith(compareBy({ it.weight > 400 }, { it.block.letter }))
        var from = 0
        while (from < sorted.size) {
            var to = from + 1
            while (to < sorted.size && sorted[to].weight > 400 == sorted[from].weight > 400 && sorted[to].block.letter <= sorted[from].block.letter * 1.15 + 1) to++
            if (to - from >= 2) {
                val same = sorted.subList(from, to)
                val largest = same.maxOf { it.fontPx }
                val limit = same.map { it.fontPx }.filter { it >= largest * .9f }.min()
                for (caption in same) if (caption.fontPx > limit * 1.005f) limits[caption.block] = limit
            }
            from = to
        }
        return limits.isNotEmpty()
    }

    private fun place(first: Set<Block>): List<Caption> {
        placed.clear()
        return blocks.filter { !it.translation.isNullOrBlank() && it.box.intersects(screen) }
            .sortedWith(compareBy({ it !in first }, { it.box.y }, { it.box.x }))
            .mapNotNull { block -> Place(block).find()?.also { placed += it.box } }
    }

    private fun free(box: Box) = placed.none { it.intersects(box) }

    private inner class Place(private val block: Block) {
        private val text = block.translation!!
        private val look = block.look
        private val weight = look?.weight ?: 600
        private val rows = rows(block)
        private val align = alignOf(block)
        private val src: Box
        private val usual: Float

        /** De uma linha do original ate a seguinte. */
        private val pitch = if (rows.size > 1) (rows.last().centerY - rows.first().centerY) / (rows.size - 1f) else 0f

        /** Ha fundo liso, com fim, dos quatro lados: um botao, um balao, uma placa. */
        private val framed: Boolean

        init {
            // Letra grande tem borda suave maior: a caixa passa um pouco mais do original, se nao encostar em ninguem.
            var around = block.box.inflate(max(3, block.lineHeight * 2 / 25), max(2, block.lineHeight / 20))
            if (blocks.any { it !== block && it.box.intersects(around) } || !free(around)) around = block.box.inflate(2, 1)
            src = around.intersect(screen)
            framed = look?.room?.let { it.x < src.x && it.y < src.y && it.right > src.right && it.bottom > src.bottom } == true
            usual = min((block.letter * options.scale).coerceIn(options.smallest, options.largest), limits[block] ?: Float.MAX_VALUE)
        }

        private fun others(box: Box, slack: Int = 0) = blocks.any { it !== block && it.box.inflate(slack, slack / 2).intersects(box) }
        private fun coversOther(box: Box) = blocks.any { it !== block && it.box.intersect(box).area > min(it.box.area, box.area) * 0.08 }

        fun find(): Caption? {
            val min = options.smallest
            // Num paragrafo, a letra um pouco menor incomoda menos que uma linha mais comprida que as dos vizinhos. Antes de a letra
            // encolher demais, a caixa usa o fundo liso em volta, e por fim cobre o desenho, se nao houver outro texto nele.
            val asked = options.scale > 1.01f
            val level = limits.containsKey(block)
            val little = max(min, usual * .85f)
            if (asked) largest(usual, little) { inside(it) ?: within(it) ?: around(it, true) }?.let { return it }
            val near = max(min, usual * if (level) .995f else .94f)
            if (rows.size > 1 && !block.vertical) {
                // Num paragrafo, a letra e o passo das linhas continuam os mesmos: uma linha a mais usa o espaco que ha ate o seguinte.
                // So sem esse espaco as linhas se juntam um pouco.
                (largest(usual, near) { size -> inside(size)?.takeIf { it.leading >= pitch * .97f } } ?: largest(usual, near) { taller(it, true) })?.let { return it }
            } else if (framed) {
                // Num botao ou numa placa, uma linha so com a letra um pouco menor fica melhor que duas apertadas.
                val one = largest(usual, max(min, usual * .72f)) { within(it, single = true) }
                val more = largest(usual, little) { inside(it) ?: within(it) }
                if (one != null && (more == null || one.fontPx >= more.fontPx * .82f)) return one
            }
            return largest(usual, near, ::inside)
                ?: (if (rows.size > 1) largest(usual, max(min, usual * .92f)) { taller(it, false) } else null)
                ?: (if (rows.size > 2 && !level) largest(usual, max(min, usual * .88f), ::inside) else null)
                ?: largest(usual, little) { inside(it) ?: within(it) }
                // Um botao, um balao, uma placa: passar da borda chama mais atencao que uma letra menor.
                ?: (if (framed) largest(little, max(min, usual * .68f)) { within(it) } else null)
                ?: largest(usual, min) { inside(it) ?: within(it) ?: around(it, true) }
                ?: largest(little, min) { around(it, false) }
                ?: largest(min, min * .7f) { inside(it) ?: around(it, false) ?: anywhere(it) }
        }

        private fun wrap(size: Float, width: Int) = wrapper.wrap(text, size, max(8, width).toFloat(), weight)
        private fun height(wrapped: Wrapped, size: Float) = wrapped.lines.size * lineOf(size)

        /** Dentro da area do original. */
        private fun inside(size: Float): Caption? {
            val limit = if (block.vertical) max(options.smallest, src.w * .55f) else usual
            if (size > limit) return null
            val wrapped = wrap(size, src.w - 2 * PAD)
            val high = height(wrapped, size)
            if (wrapped.width + 2 * PAD > src.w + 2 || high > src.h + 2) return null
            val over = max(0, high - src.h)
            val box = Box(src.x, src.y - over / 2, src.w, src.h + over).inside(screen)
            return if (box.h >= high && free(box) && (over == 0 || !coversOther(box))) make(box, size) else null
        }

        /** O fundo liso em volta, com uma margem ate a borda dele se ele tem uma. */
        private fun room(size: Float): Box? {
            val room = (look?.room ?: return null).intersect(screen)
            val edge = if (framed) (size * .2f).toInt() else 0
            return room.inflate(-edge, -edge).union(src).takeIf { it != src }
        }

        /** Na largura do original, mais alta: com o passo das linhas dele ([same]) ou com o maior que couber. */
        private fun taller(size: Float, same: Boolean): Caption? {
            val room = room(size) ?: return null
            val wrapped = wrap(size, src.w - 2 * PAD)
            if (wrapped.width + 2 * PAD > src.w + 2) return null
            val least = max(src.h, height(wrapped, size) + 2)
            val most = max(least, src.h + ((wrapped.lines.size - rows.size) * pitch).roundToInt())
            for (h in if (same) intArrayOf(most) else intArrayOf((least + most) / 2, least)) {
                if (h > room.h || align != Align.Center && src.y + h > room.bottom) continue
                val box = Box(src.x, if (align == Align.Center) src.centerY - h / 2 else src.y, src.w, h).inside(room)
                // Entre um paragrafo e outro sobra espaco para se ver que sao dois.
                val gap = (size * if (h == least) .35f else .75f).toInt()
                if (box.contains(src) && free(box) && blocks.none { it !== block && it.box.inflate(2, gap).intersects(box) }) return make(box, size)
            }
            return null
        }

        /** Crescendo o minimo dentro do fundo liso em volta: o resto do balao, do botao, da pagina. */
        private fun within(size: Float, single: Boolean = false): Caption? {
            val room = room(size) ?: return null
            // O que era uma linha so continua numa linha so, se couber; o resto alarga o minimo.
            for (step in 0..(if (single) 0 else 4)) {
                val width = when (step) { 0, 4 -> room.w; 1 -> src.w; 2 -> src.w * 6 / 5; else -> src.w * 3 / 2 }
                if (width > room.w || step == 0 && rows.size > 1) continue
                val wrapped = wrap(size, width - 2 * PAD)
                if (step == 0 && wrapped.lines.size > 1) continue
                val w = max(src.w, ceil(wrapped.width).toInt() + 2 * PAD)
                val h = max(src.h, height(wrapped, size) + 2)
                if (w > room.w || h > room.h) continue
                val x = when (align) { Align.Center -> src.centerX - w / 2; Align.End -> src.right - w; else -> src.x }
                val y = if (align == Align.Start && rows.size > 1) src.y else src.centerY - h / 2
                val box = Box(x, y, w, h).inside(room)
                if (box.contains(src) && free(box) && !others(box, 2)) return make(box, size)
            }
            return null
        }

        /** Por cima do que houver em volta, menos outra legenda e, com [apart], menos outro texto. */
        private fun around(size: Float, apart: Boolean): Caption? {
            for (width in intArrayOf(src.w, src.w * 135 / 100, max(src.w, options.comfortable * 2 / 3), max(src.w, options.comfortable))) {
                val wrapped = wrap(size, min(width, screen.w) - 2 * PAD)
                val w = max(src.w, ceil(wrapped.width).toInt() + 2 * PAD)
                val h = max(src.h, height(wrapped, size) + 2)
                if (w > screen.w || h > screen.h) continue
                val middle = Box(src.centerX - w / 2, src.centerY - h / 2, w, h)
                val end = Box(src.right - w, src.y, w, h)
                val start = Box(src.x, src.y, w, h)
                for (candidate in listOf(if (align == Align.Center) middle else if (align == Align.End) end else start, start, Box(src.centerX - w / 2, src.y, w, h), Box(src.x, src.bottom - h, w, h), end, middle)) {
                    val box = candidate.inside(screen)
                    if (free(box) && !(if (apart) others(box, 2) else coversOther(box))) return make(box, size)
                }
            }
            return null
        }

        /** Ultimo recurso para telas densas: onde menos cobre outros textos, nunca outra legenda. */
        private fun anywhere(size: Float): Caption? {
            var best: Box? = null
            var least = Long.MAX_VALUE
            for (width in intArrayOf(src.w, options.comfortable / 3, options.comfortable / 2, options.comfortable * 3 / 4)) {
                val wrapped = wrap(size, min(width, screen.w) - 2 * PAD)
                val w = max(src.w, ceil(wrapped.width).toInt() + 2 * PAD)
                val h = max(src.h, height(wrapped, size) + 2)
                if (w > screen.w || h > screen.h) continue
                for (i in 0..4) for (j in 0..4) {
                    val box = Box(src.x - (w - src.w) * i / 4, src.y - (h - src.h) * j / 4, w, h).inside(screen)
                    if (!box.contains(src) || !free(box)) continue
                    val cost = blocks.sumOf { if (it === block) 0L else it.box.intersect(box).area } * 4 + abs(box.centerX - src.centerX) + abs(box.centerY - src.centerY)
                    if (cost < least) {
                        least = cost
                        best = box
                    }
                }
            }
            return best?.let { make(it, size) }
        }

        private fun make(box: Box, size: Float): Caption {
            val line = lineOf(size)
            var width = box.w - 2 * PAD
            var wrapped = wrap(size, width)
            var pad = PAD
            // Centralizado, as linhas saem parecidas entre si, em vez de uma palavra sozinha na ultima.
            if (align == Align.Center && wrapped.lines.size > 1 && wrapped.width <= width) {
                var narrow = (wrapped.width / 2).toInt()
                var enough = ceil(wrapped.width).toInt()
                while (enough - narrow > 2) {
                    val middle = (narrow + enough) / 2
                    val tried = wrap(size, middle)
                    if (tried.width <= middle && tried.lines.size <= wrapped.lines.size) enough = middle else narrow = middle
                }
                width = enough
                pad = (box.w - enough) / 2
                wrapped = wrap(size, width)
            }
            // O original comeca na tinta, e nao na borda da linha lida; a letra desenhada, um pouco depois de onde e posta.
            if (align == Align.Start) pad = (block.box.x + (look?.let { it.inset - .06f * size } ?: 0f) - box.x).roundToInt().coerceIn(0, max(0, box.w - ceil(wrapped.width).toInt()))
            val count = wrapped.lines.size
            var leading = line
            var top = (box.h - count * line) / 2
            if (rows.size > 1 && !block.vertical) {
                // As linhas da traducao na altura das linhas do original, enquanto couberem.
                if (count > 1) leading = min(pitch.roundToInt(), (box.h - line) / (count - 1)).coerceIn(line, line * 2)
                val spare = (leading - line) / 2
                val last = box.h - count * leading + spare
                top = if (align != Align.Center && last >= -spare) (rows.first().centerY - leading / 2 - box.y).coerceIn(-spare, last) else (box.h - count * leading) / 2
            }
            return Caption(block, box, wrapped.lines, size, weight, align, pad, leading, top)
        }
    }

    /** As linhas do original como aparecem na tela: pedacos lado a lado contam como uma. */
    private fun rows(block: Block): List<Box> {
        val rows = ArrayList<Box>()
        for (line in block.lines.map { it.box }.sortedBy { it.centerY }) {
            val last = rows.lastOrNull()
            if (last != null && abs(last.centerY - line.centerY) < min(last.h, line.h) / 2) rows[rows.lastIndex] = last.union(line) else rows += line
        }
        return rows
    }

    /**
     * Como o original esta alinhado. Varias linhas dizem por si; uma linha so se compara com os textos de cima e de baixo, com o
     * meio da tela e com o fundo em volta dela (um botao, um balao).
     */
    private fun alignOf(block: Block): Align {
        if (block.vertical) return Align.Center
        val h = max(1, block.lineHeight).toDouble()
        val rows = rows(block)
        if (rows.size > 1) {
            fun spread(at: (Box) -> Double): Double {
                val places = rows.map(at).sorted()
                return places.sumOf { abs(it - places[places.size / 2]) } / places.size
            }
            val left = spread { it.x.toDouble() }
            val middle = spread { it.x + it.w / 2.0 }
            val right = spread { it.right.toDouble() }
            if (middle + 0.1 * h < left && middle <= right) return Align.Center
            // Linhas da mesma largura nao dizem nada: vale o balao em volta delas, se nao e um paragrafo na margem dos outros.
            if (left < 0.5 * h && middle < 0.5 * h && block.box.w < 14 * h && framed(block, h) && blocks.none { it !== block && abs(it.box.x - block.box.x) < 0.35 * h }) return Align.Center
            return if (right + 0.25 * h < left) Align.End else Align.Start
        }
        val own = block.box
        var starts = 0
        var centers = 0
        var ends = 0
        for (other in blocks) {
            val b = other.box
            if (other === block || other.vertical || max(b.y - own.bottom, own.y - b.bottom) > 3 * h || b.y < own.bottom && b.bottom > own.y) continue
            if (other.lineHeight > h * 1.6 || other.lineHeight * 1.6 < h) continue
            if (abs(b.x - own.x) < 0.35 * h) starts++
            else if (abs(b.centerX - own.centerX) < 0.35 * h) centers++
            else if (abs(b.right - own.right) < 0.35 * h) ends++
        }
        if (starts > 0) return Align.Start
        if (centers > 0) return Align.Center
        if (ends > 1) return Align.End
        if (own.w < screen.w * 0.8 && abs(own.centerX - screen.centerX) < 0.5 * h) return Align.Center
        return if (framed(block, h)) Align.Center else Align.Start
    }

    /** O mesmo tanto de fundo liso dos dois lados, e com fim: o meio de um botao ou de um balao. */
    private fun framed(block: Block, h: Double): Boolean {
        val room = block.look?.room ?: return false
        val before = block.box.x - room.x
        val after = room.right - block.box.right
        val most = max(block.lineHeight * 3, block.box.w / 2) - 1
        return before > 2 && after > 2 && before < most && after < most && abs(before - after) <= max(3.0, 0.3 * h)
    }

    /** A legenda com a maior letra, de [from] ate [to], em que ha lugar. */
    private fun largest(from: Float, to: Float, place: (Float) -> Caption?): Caption? {
        var tooBig = 0f
        var size = from
        while (true) {
            var best = place(size)
            if (best != null) {
                var fits = size
                while (tooBig - fits > .5f) {
                    val middle = (fits + tooBig) / 2
                    val larger = place(middle)
                    if (larger != null) {
                        best = larger
                        fits = middle
                    } else tooBig = middle
                }
                return best
            }
            tooBig = size
            if (size <= to) return null
            size = max(to, size * .9f)
        }
    }

    companion object {
        const val PAD = 4

        /** Altura de uma linha nesta letra. */
        fun lineOf(fontPx: Float) = ceil(fontPx * 1.2f).toInt()
    }
}
