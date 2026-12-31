package com.lnstudios.telatradutor.nucleo

import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.io.IOException
import java.io.OutputStream
import java.util.zip.GZIPInputStream
import java.util.zip.GZIPOutputStream

/** Um livro da estante e o ponto em que a leitura parou. */
data class Reading(val id: String, val title: String, val place: Int, val count: Int, val language: String?) {
    /** Quanto ja foi lido, de 0 a 100. */
    val percent get() = if (count <= 1) 0 else Math.round(100f * place / (count - 1))
}

/**
 * "Continuar lendo": o texto dos ultimos livros, onde cada um parou e o que ja foi traduzido deles, guardados so neste aparelho.
 * E o texto, e nao o arquivo: abre na hora, ocupa pouco e continua ali quando o arquivo original some do aparelho.
 */
class Library(private val folder: File) {
    private val index = File(folder, "estante")
    private var shelf: List<Reading> = load()

    val items get() = shelf

    private fun load(): List<Reading> = try {
        DataInputStream(FileInputStream(index).buffered()).use { input ->
            List(input.readInt().coerceIn(0, LIMIT)) {
                Reading(input.readUTF(), input.readUTF(), input.readInt(), input.readInt(), input.readUTF().ifEmpty { null })
            }.filter { file(it.id).exists() }
        }
        // Uma lista estragada nao impede de ler: ela recomeca vazia.
    } catch (_: IOException) { emptyList() }

    private fun file(id: String) = File(folder, "$id.texto")
    private fun answers(id: String, target: String) = File(folder, "$id.$target")

    /** Guarda o texto do livro e o poe no comeco da estante. O mesmo livro, aberto de novo, volta ao ponto em que estava. */
    fun add(book: Book): Reading {
        val id = Integer.toHexString(31 * book.title.hashCode() + book.pieces.hashCode()) + "-" + book.pieces.size
        shelf.firstOrNull { it.id == id }?.let { return it.also { keep(it) } }
        write(file(id)) { raw ->
            DataOutputStream(GZIPOutputStream(raw).buffered(1 shl 14)).use { out ->
                text(out, book.title)
                out.writeInt(book.pieces.size)
                for (piece in book.pieces) {
                    out.writeByte(piece.kind.ordinal)
                    text(out, piece.text)
                }
            }
        }
        return Reading(id, book.title.take(200), 0, book.pieces.size, null).also { keep(it) }
    }

    fun open(reading: Reading): Book = try {
        DataInputStream(GZIPInputStream(FileInputStream(file(reading.id))).buffered(1 shl 14)).use { input ->
            val title = text(input)
            Book.stored(title, List(input.readInt()) {
                val kind = PieceKind.entries[input.readByte().toInt()]
                Piece(text(input), kind)
            })
        }
    } catch (e: Exception) { throw ReadingException("Este livro não está mais guardado no aparelho. Abra o arquivo de novo.", e) }

    /** Poe o livro no comeco da estante, com o ponto em que esta. */
    fun keep(reading: Reading) {
        if (shelf.firstOrNull() == reading) return
        val next = listOf(reading) + shelf.filter { it.id != reading.id }
        next.drop(LIMIT).forEach { erase(it.id) }
        shelf = next.take(LIMIT)
        save()
    }

    fun remove(reading: Reading) {
        erase(reading.id)
        shelf = shelf.filter { it.id != reading.id }
        save()
    }

    private fun erase(id: String) { folder.listFiles { f -> f.name.startsWith("$id.") }?.forEach { it.delete() } }

    private fun save() = write(index) { raw ->
        DataOutputStream(raw.buffered()).use { out ->
            out.writeInt(shelf.size)
            for (r in shelf) {
                out.writeUTF(r.id)
                out.writeUTF(r.title)
                out.writeInt(r.place)
                out.writeInt(r.count)
                out.writeUTF(r.language ?: "")
            }
        }
    }

    /** Traducoes ja feitas: abrir de novo um livro nao gasta bateria com o que ja foi lido. */
    fun translations(reading: Reading, target: String): Map<Int, String> {
        val found = HashMap<Int, String>()
        try {
            DataInputStream(FileInputStream(answers(reading.id, key(reading, target))).buffered(1 shl 14)).use { input ->
                // O fim do arquivo encerra a leitura; um pedaco cortado por falta de bateria tambem.
                while (true) found[input.readInt()] = text(input)
            }
        } catch (_: IOException) { } catch (_: IllegalArgumentException) { }
        return found
    }

    fun remember(reading: Reading, target: String, answers: Map<Int, String>) {
        try {
            DataOutputStream(FileOutputStream(answers(reading.id, key(reading, target)), true).buffered(1 shl 14)).use { out ->
                for ((i, answer) in answers) {
                    out.writeInt(i)
                    text(out, answer)
                }
            }
        } catch (_: IOException) { }
    }

    private fun key(reading: Reading, target: String) = "${reading.language ?: "auto"}-$target"

    /** Sem disco, a estante vale ate fechar o app. */
    private fun write(file: File, content: (OutputStream) -> Unit) {
        try {
            folder.mkdirs()
            val partial = File(file.path + ".tmp")
            FileOutputStream(partial).use(content)
            partial.renameTo(file)
        } catch (_: IOException) { }
    }

    private fun text(out: DataOutputStream, text: String) {
        val bytes = text.toByteArray()
        out.writeInt(bytes.size)
        out.write(bytes)
    }

    private fun text(input: DataInputStream): String {
        val size = input.readInt()
        require(size in 0..50_000_000)
        return String(ByteArray(size).also { input.readFully(it) })
    }

    companion object { const val LIMIT = 20 }
}
