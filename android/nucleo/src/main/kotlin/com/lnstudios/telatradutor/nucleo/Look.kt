package com.lnstudios.telatradutor.nucleo

import java.nio.ByteBuffer

/**
 * A aparencia do texto original, para a traducao sair igual. As cores sao 0xRRGGBB.
 * [room]: ate onde o fundo continua igual em volta do texto, como dentro de um balao. [inset]: da borda da linha ate a tinta.
 */
class Look(val background: Int, val foreground: Int, val outline: Int, val weight: Int, val room: Box, val inset: Int)

/** O fundo de um pedaco da tela sem as letras que estao nele: uma malha pequena de cores, que o desenho liga por igual. */
class Mesh(val columns: Int, val rows: Int, val colors: IntArray)

/** Uma imagem RGBA na memoria do sistema (a da captura, sem copia, ou a de uma foto). */
class Pixels(val data: ByteBuffer, val width: Int, val height: Int, val stride: Int) {
    init { require(data.isDirect && data.capacity() >= stride.toLong() * (height - 1) + width * 4L) }

    /** Pinta o circulo que cabe em [box] com a cor mais comum em volta dele. */
    fun erase(box: Box) {
        val r = minOf(box.w, box.h) / 2
        if (r < 2) return
        val around = ArrayList<Int>(RING)
        for (i in 0 until RING) {
            val angle = i * 2 * Math.PI / RING
            val x = box.centerX + ((r + 2) * Math.cos(angle)).toInt()
            val y = box.centerY + ((r + 2) * Math.sin(angle)).toInt()
            if (x in 0 until width && y in 0 until height) around += data.getInt(y * stride + x * 4)
        }
        if (around.isEmpty()) return
        // A do meio, por claridade: e uma cor que existe na pagina, e uma letra ou uma borda por perto nao a mudam.
        val color = around.sortedBy { ((it ushr 24 and 255) * 2 + (it ushr 16 and 255) * 5 + (it ushr 8 and 255)) }[around.size / 2]
        for (y in maxOf(0, box.centerY - r)..minOf(height - 1, box.centerY + r)) {
            val dy = y - box.centerY
            val half = Math.sqrt((r * r - dy * dy).toDouble()).toInt()
            for (x in maxOf(0, box.centerX - half)..minOf(width - 1, box.centerX + half)) data.putInt(y * stride + x * 4, color)
        }
    }

    private companion object { const val RING = 64 }
}

/** A parte do motor em C++ que olha os pontos da imagem: cores, fundo e o que mudou de um quadro para o outro. */
object Eye {
    init { System.loadLibrary("motor") }

    fun look(image: Pixels, block: Block): Look {
        val lines = IntArray(block.lines.size * 4)
        for ((i, line) in block.lines.withIndex()) {
            lines[i * 4] = line.box.x
            lines[i * 4 + 1] = line.box.y
            lines[i * 4 + 2] = line.box.w
            lines[i * 4 + 3] = line.box.h
        }
        val out = IntArray(9)
        look(image.data, image.width, image.height, image.stride, lines, block.lineHeight, block.letter, out)
        return Look(out[0], out[1], out[2], out[3], Box(out[4], out[5], out[6], out[7]), out[8])
    }

    fun behind(image: Pixels, box: Box, block: Block): Mesh {
        val out = behind(image.data, image.width, image.height, image.stride, box.x, box.y, box.w, box.h, block.lineHeight, block.look?.foreground ?: -1, block.look?.outline ?: -1)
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

    @JvmStatic private external fun veil(data: ByteBuffer, width: Int, height: Int, stride: Int, x: Int, y: Int, w: Int, h: Int, paint: ByteBuffer, wide: Int, tall: Int, opacity: Float, wasTimes: Float, wasPlus: Float, isTimes: Float, isPlus: Float)
    @JvmStatic private external fun look(data: ByteBuffer, width: Int, height: Int, stride: Int, lines: IntArray, lineHeight: Int, letter: Float, out: IntArray)
    @JvmStatic private external fun behind(data: ByteBuffer, width: Int, height: Int, stride: Int, x: Int, y: Int, w: Int, h: Int, lineHeight: Int, ink: Int, edge: Int): IntArray
    @JvmStatic private external fun sign(data: ByteBuffer, width: Int, height: Int, stride: Int, cell: Int, into: ByteArray)
}
