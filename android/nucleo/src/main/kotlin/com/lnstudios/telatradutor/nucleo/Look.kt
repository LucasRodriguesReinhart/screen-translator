package com.lnstudios.telatradutor.nucleo

import java.nio.ByteBuffer
import kotlin.math.max
import kotlin.math.roundToInt

/**
 * A aparencia do texto original, para a traducao sair igual. As cores sao 0xRRGGBB.
 * [stem]: a largura das hastes em partes do tamanho da letra (0 = nao se sabe). [room]: ate onde o fundo continua igual em volta do
 * texto, como dentro de um balao. [inset]: da borda da linha ate a tinta. [contrast]: os tracos deitados em partes das hastes (0 = nao se
 * sabe), que na letra de livro sao bem mais finos.
 */
class Look(val background: Int, val foreground: Int, val outline: Int, val stem: Float, val room: Box, val inset: Int, prose: Boolean = false, val contrast: Float = 0f) {
    var weight = if (outline >= 0) 700 else heft(stem, prose)
        internal set

    companion object {
        // Medido: letra comum de 0,082 a 0,102 em todas; Inter 600, 0,121; negrito da Roboto e da Arial, 0,134; da Inter, 0,139.
        private const val MEDIUM = .107f
        private const val SURE = .116f
        private const val BOLD = .1275f

        /**
         * O peso das letras. Texto corrido em negrito e raro, e um paragrafo comum desenhado em negrito cansa: ali so com certeza.
         */
        fun heft(stem: Float, prose: Boolean) = when {
            stem <= 0 -> if (prose) 400 else 600
            stem < (if (prose) SURE else MEDIUM) -> 400
            stem < BOLD -> 600
            else -> 700
        }

        /**
         * O peso de um trecho curto se mede mal, e numa pagina quase tudo tem a mesma letra: quem se parece com o texto corrido em
         * volta fica com o peso dele, em vez de um paragrafo sair em negrito e o seguinte nao.
         */
        fun agree(blocks: List<Block>) {
            val prose = blocks.filter { it.prose && (it.look?.stem ?: 0f) > 0 }
            if (prose.isEmpty()) return
            // A letra e a haste do texto comum da pagina: a maior parte das linhas.
            fun usual(of: (Block) -> Float) = prose.flatMap { block -> List(max(1, block.lines.size)) { of(block) } }.sorted().let { it[it.size / 2] }
            val letter = usual { it.letter }
            val stem = usual { it.look!!.stem }
            val common = prose.map { it.look!! }.filter { Math.abs(it.stem - stem) < stem * .1f }
            for (block in blocks) {
                val look = block.look ?: continue
                if (look.stem <= 0) continue
                // Um aviso em seminegrito no meio do texto, como "[Missao secreta]" num romance: a haste muda pouco, mas a cor tambem muda.
                if (look.outline < 0 && block.letter > letter * .85f && look.stem > stem * 1.15f && common.none { apart(it.foreground, look.foreground) < 36 }) {
                    look.weight = max(600, heft(look.stem, false))
                    continue
                }
                // Um titulo de varias linhas, ou um destaque, nao e texto corrido, por mais comprido que seja.
                if (look.outline < 0 && (block.letter > letter * 1.25f || block.letter > letter * .95f && look.stem > stem * 1.3f)) {
                    look.weight = heft(look.stem, false)
                    continue
                }
                val stems = prose.filter { maxOf(it.letter, block.letter) < minOf(it.letter, block.letter) * 1.2f && Math.abs(it.look!!.stem - look.stem) < .026f && near(it.look!!.foreground, look.foreground) }
                    .map { it.look!!.stem }.sorted()
                if (stems.isNotEmpty()) look.weight = heft(stems[stems.size / 2], true)
            }
        }

        /** Somado ao peso: a letra de livro, com serifa. */
        const val SERIF = 1

        // Medido em 24 letras e 9 tamanhos: as de livro ficam abaixo de 0,61, e as outras acima de 0,64.
        private const val BOOK = .62f

        /**
         * Um romance ou uma noticia em letra de livro tem a traducao na mesma letra. Quem manda e o texto corrido: um trecho no
         * meio do caminho, segue o resto da pagina.
         */
        fun book(blocks: List<Block>) {
            val page = blocks.filter { it.prose && (it.look?.contrast ?: 0f) > 0 }.sumOf { (BOOK - it.look!!.contrast).coerceIn(-.05f, .05f).toDouble() * it.lines.size } > 0
            for (block in blocks) {
                val look = block.look ?: continue
                if (look.outline >= 0 || block.vertical) continue
                val doubt = Math.abs(look.contrast - BOOK) < if (block.prose) .03f else .07f
                if (!(if (look.contrast <= 0 || doubt) page else look.contrast < BOOK)) continue
                // Ela so tem dois pesos, e o comum (de .09 a .112) e mais grosso que o das outras; o negrito passa de .13.
                look.weight = (if (look.stem < (if (block.prose) .121f else .1145f)) 400 else 700) + SERIF
            }
        }

        /** Pesos que na verdade sao outra letra: a dos quadrinhos, e a dos gritos deles. */
        const val COMIC = 1000
        const val SHOUT = 2000

        /**
         * Quanto engrossar a letra de quadrinho, em partes do tamanho dela. Ela so tem um peso, o da fala comum (.111 em maiusculas); a fala
         * em negrito do original mede de .13 a .155.
         */
        fun thicker(weight: Int, stem: Float) = if (weight == COMIC && stem > .124f) minOf(stem - .114f, .036f) else 0f

        /** Quanto a letra pedida precisa crescer para parecer do tamanho da comum. A de livro e mais larga: um pouco menor, cabe no mesmo espaco. */
        fun growth(weight: Int) = if (weight == COMIC) 1.08f else if (weight and SERIF != 0) .98f else 1f

        /**
         * Num quadrinho a fala sai com letra de quadrinho, e o grito com a de grito. E um quadrinho a pagina que tem balao redondo; nela
         * valem tambem as caixas de narracao e o que esta escrito em cima do desenho, em maiusculas ou num fundo de cor.
         */
        fun letter(blocks: List<Block>) {
            fun capitals(block: Block) = block.text.count { it.isLetter() }.let { all -> all >= 2 && block.text.count { it.isUpperCase() } >= all * .8 }
            fun colored(rgb: Int) = maxOf(rgb shr 16 and 255, rgb shr 8 and 255, rgb and 255) - minOf(rgb shr 16 and 255, rgb shr 8 and 255, rgb and 255) > 40
            fun spoken(block: Block) = block.balloon != null && block.balloon.fill < .88f && block.text.count { it.isLetter() } >= 2
            val speech = blocks.filter { it.look != null && spoken(it) }
            if (speech.none { it.lines.size > 1 } && speech.count(::capitals) < 2) return
            val drawn = blocks.filter { it.look != null && !it.vertical && (it.balloon != null || capitals(it) || colored(it.look!!.background)) }
            val usual = drawn.map { it.letter }.sorted()[drawn.size / 2]
            for (block in drawn) block.look!!.weight = if (capitals(block) && block.letter > usual * 1.45f && block.look!!.weight >= 600) SHOUT else COMIC
        }

        private fun apart(a: Int, b: Int) = Math.abs((a shr 16 and 255) - (b shr 16 and 255)) + Math.abs((a shr 8 and 255) - (b shr 8 and 255)) + Math.abs((a and 255) - (b and 255))
        private fun near(a: Int, b: Int) = apart(a, b) < 120
    }
}

/** O fundo de um pedaco da tela sem as letras que estao nele: uma malha pequena de cores, que o desenho liga por igual. */
class Mesh(val columns: Int, val rows: Int, val colors: IntArray) {
    /**
     * O contorno de que uma letra da cor [ink] precisa aqui: -1 se ela se le no fundo todo. Em cima de um desenho, parte dele pode ter o
     * tom da letra, e a traducao nao cai nos mesmos pontos do original.
     */
    fun rim(ink: Int): Int {
        if (colors.size == 1) return -1
        fun luma(rgb: Int) = ((rgb shr 16 and 255) * 77 + (rgb shr 8 and 255) * 150 + (rgb and 255) * 29) shr 8
        val own = luma(ink)
        val step = max(1, colors.size / 2000) or 1
        var all = 0
        var lost = 0
        for (i in colors.indices step step) { all++; if (Math.abs(luma(colors[i]) - own) < 56) lost++ }
        return if (lost * 25 < all) -1 else if (own > 128) 0x101214 else 0xFFFFFF
    }
}

/** Uma imagem RGBA na memoria do sistema (a da captura, sem copia, ou a de uma foto). */
class Pixels(val data: ByteBuffer, val width: Int, val height: Int, val stride: Int) {
    init { require(data.isDirect && data.capacity() >= stride.toLong() * (height - 1) + width * 4L) }

    /**
     * Apaga o circulo que cabe em [box]: cada pedaco dele continua o que ha do lado de fora naquela direcao. Um balao que passa por
     * baixo segue balao, e o desenho segue desenho.
     */
    fun erase(box: Box) {
        val r = minOf(box.w, box.h) / 2
        if (r < 2) return
        val around = IntArray(RING)
        val there = BooleanArray(RING)
        for (i in 0 until RING) {
            val angle = i * 2 * Math.PI / RING
            val x = box.centerX + ((r + 2) * Math.cos(angle)).roundToInt()
            val y = box.centerY + ((r + 2) * Math.sin(angle)).roundToInt()
            if (x !in 0 until width || y !in 0 until height) continue
            around[i] = data.getInt(y * stride + x * 4)
            there[i] = true
        }
        if (there.none { it }) return
        // A do meio entre as vizinhas, por claridade: e uma cor que existe na pagina, e as letras que chegam ate o botao nao viram riscos.
        val ring = IntArray(RING) { i ->
            var reach = NEAR
            var some = emptyList<Int>()
            while (some.isEmpty()) { some = (-reach..reach).map { (i + it).mod(RING) }.filter { there[it] }.map { around[it] }; reach *= 2 }
            some.sortedBy { (it ushr 24 and 255) * 2 + (it ushr 16 and 255) * 5 + (it ushr 8 and 255) }[some.size / 2]
        }
        for (y in maxOf(0, box.centerY - r)..minOf(height - 1, box.centerY + r)) {
            val dy = y - box.centerY
            val half = Math.sqrt((r * r - dy * dy).toDouble()).toInt()
            for (x in maxOf(0, box.centerX - half)..minOf(width - 1, box.centerX + half)) {
                val at = (Math.atan2(dy.toDouble(), (x - box.centerX).toDouble()) * RING / (2 * Math.PI)).roundToInt().mod(RING)
                data.putInt(y * stride + x * 4, ring[at])
            }
        }
    }

    private companion object {
        const val RING = 96

        /** Vizinhas de cada lado que decidem a cor: uns 30 graus, mais do que ocupa uma linha de texto. */
        const val NEAR = 8
    }
}

/** A parte do motor em C++ que olha os pontos da imagem: cores, fundo e o que mudou de um quadro para o outro. */
object Eye {
    init { System.loadLibrary("motor") }

    /** Cada caixa em quatro numeros seguidos, como o motor le. */
    private fun flat(boxes: List<Box>) = IntArray(boxes.size * 4) { boxes[it / 4].run { when (it % 4) { 0 -> x; 1 -> y; 2 -> w; else -> h } } }

    fun look(image: Pixels, block: Block): Look {
        val out = IntArray(10)
        look(image.data, image.width, image.height, image.stride, flat(block.lines.map { it.box }), block.lineHeight, block.em, out)
        return Look(out[0], out[1], out[2], out[3] / 10000f, Box(out[4], out[5], out[6], out[7]), out[8], block.prose, out[9] / 1000f)
    }

    /** As linhas com o balao em que cada uma esta. */
    fun balloons(image: Pixels, lines: List<Line>): List<Line> {
        if (lines.isEmpty()) return lines
        val out = balloons(image.data, image.width, image.height, image.stride, flat(lines.map { it.box })) ?: return lines
        val found = ArrayList<Balloon>()
        var at = 1 + lines.size
        while (at < out.size) {
            val rows = out[at + 2]
            found += Balloon(out[at], out[0], out[at + 1] / 1000f, out.copyOfRange(at + 3, at + 3 + rows * 2))
            at += 3 + rows * 2
        }
        return lines.mapIndexed { i, line -> if (out[1 + i] < 0 || line.vertical) line else line.copy(balloon = found[out[1 + i]]) }
    }

    /** Ver Ink.fit: sete numeros por linha, que voltam acertados. */
    internal fun ink(image: Pixels, lines: IntArray) = ink(image.data, image.width, image.height, image.stride, lines)

    /** O fundo de [box] sem as letras. [paper]: num balao, os pedacos dele que a legenda pinta; vazio = a caixa toda. */
    fun behind(image: Pixels, box: Box, block: Block, paper: List<Box> = emptyList()): Mesh {
        // O leitor as vezes deixa uma letra de fora; mais longe que isso do original, a tela fica como esta.
        val text = block.whole.inflate(block.lineHeight * 3 / 5, block.lineHeight / 6)
        val out = behind(image.data, image.width, image.height, image.stride, flat(listOf(box, text) + paper), block.lineHeight, block.look?.foreground ?: -1, block.look?.outline ?: -1)
        return Mesh(out[0], out[1], out.copyOfRange(2, out.size))
    }

    /** Um resumo da imagem em quadradinhos de [cell] pontos: brilho e textura de cada um. */
    fun sign(image: Pixels, cell: Int, into: ByteArray) = sign(image.data, image.width, image.height, image.stride, cell, into)
    fun signatureSize(width: Int, height: Int, cell: Int) = ((width + cell - 1) / cell) * ((height + cell - 1) / cell) * 2

    /**
     * Acerta uma legenda ja desenhada para uma janela com [opacity] menor que 1, que deixa passar o que ha embaixo: o resultado na tela
     * fica o mais perto possivel do desenho. [paint] tem [width] x [height] pontos RGBA; [box] e o lugar dela em [image]. [was] e o
     * tom que a janela dava a tela quando [image] foi copiada, e [now] o que vai dar com a legenda.
     */
    fun veil(image: Pixels, box: Box, paint: ByteBuffer, width: Int, height: Int, opacity: Float, was: Shade = Shade.None, now: Shade = Shade.None) {
        require(paint.isDirect && paint.capacity() >= width.toLong() * height * 4)
        veil(image.data, image.width, image.height, image.stride, box.x, box.y, box.w, box.h, paint, width, height, opacity, was.times(opacity), was.plus(opacity), now.times(opacity), now.plus(opacity))
    }

    /**
     * Poe em [image] a legenda [paint], de [wide] x [tall] pontos RGBA, como a janela de [opacity] a mostra: o que estiver em (x, y) do
     * aparelho, onde cada ponto da imagem vale [factor]. A imagem ja esta com o tom [now] (ver [tone]).
     */
    fun lay(image: Pixels, paint: ByteBuffer, x: Int, y: Int, wide: Int, tall: Int, factor: Float, opacity: Float, now: Shade) {
        require(paint.isDirect && paint.capacity() >= wide.toLong() * tall * 4)
        lay(image.data, image.width, image.height, image.stride, paint, x, y, wide, tall, factor, opacity, now.times(opacity), now.plus(opacity))
    }

    /** Passa a imagem de um tom da janela para o outro. */
    fun tone(image: Pixels, opacity: Float, was: Shade, now: Shade) = tone(image.data, image.width, image.height, image.stride, was.times(opacity), was.plus(opacity), now.times(opacity), now.plus(opacity))

    @JvmStatic private external fun lay(data: ByteBuffer, width: Int, height: Int, stride: Int, paint: ByteBuffer, x: Int, y: Int, wide: Int, tall: Int, factor: Float, opacity: Float, isTimes: Float, isPlus: Float)
    @JvmStatic private external fun tone(data: ByteBuffer, width: Int, height: Int, stride: Int, wasTimes: Float, wasPlus: Float, isTimes: Float, isPlus: Float)
    @JvmStatic private external fun veil(data: ByteBuffer, width: Int, height: Int, stride: Int, x: Int, y: Int, w: Int, h: Int, paint: ByteBuffer, wide: Int, tall: Int, opacity: Float, wasTimes: Float, wasPlus: Float, isTimes: Float, isPlus: Float)
    @JvmStatic private external fun look(data: ByteBuffer, width: Int, height: Int, stride: Int, lines: IntArray, lineHeight: Int, letter: Float, out: IntArray)
    @JvmStatic private external fun balloons(data: ByteBuffer, width: Int, height: Int, stride: Int, lines: IntArray): IntArray?
    @JvmStatic private external fun ink(data: ByteBuffer, width: Int, height: Int, stride: Int, lines: IntArray)
    @JvmStatic private external fun behind(data: ByteBuffer, width: Int, height: Int, stride: Int, places: IntArray, lineHeight: Int, ink: Int, edge: Int): IntArray
    @JvmStatic private external fun sign(data: ByteBuffer, width: Int, height: Int, stride: Int, cell: Int, into: ByteArray)
}
