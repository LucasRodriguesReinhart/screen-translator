package com.lnstudios.telatradutor.nucleo

import java.io.IOException
import java.io.InputStream

enum class PieceKind { Body, Title, Break }

/** Um paragrafo, um titulo ou a pausa entre duas cenas. */
data class Piece(val text: String, val kind: PieceKind = PieceKind.Body)

/** O arquivo nao abriu, e a mensagem ja esta pronta para a pessoa. */
class ReadingException(message: String, cause: Throwable? = null) : Exception(message, cause)

/** O que o Leitor mostra: um livro, um texto colado ou uma pagina fotografada, em paragrafos. */
class Book private constructor(val title: String, val pieces: List<Piece>) {
    companion object {
        /** Um paragrafo maior que isto e partido entre frases: a lista e a voz andam em pedacos que cabem na tela. */
        private const val LONGEST = 1500
        private const val COMFORTABLE = 700

        /** Um livro grande tem uns 3 MB de texto; acima disto o arquivo nao e um livro. */
        internal const val LARGEST_TEXT = 40_000_000L
        private const val LARGEST_FILE = 200_000_000L

        /** Abre um arquivo. Imagens nao passam por aqui: precisam do leitor de texto da camera. */
        fun open(name: String, input: InputStream): Book {
            val plain = name.substringBeforeLast('.', name)
            val extension = name.substringAfterLast('.', "").lowercase()
            try {
                when (extension) {
                    "pdf" -> throw ReadingException("O Leitor ainda não abre PDF. Abra o arquivo no seu leitor de PDF e use a tradução da tela: ela fica no lugar do original.")
                    "mobi", "azw", "azw3", "kfx" -> throw ReadingException("Este é um livro do Kindle, que o Leitor não abre. Abra-o no Kindle e use a tradução da tela.")
                }
                val bytes = readAll(input, LARGEST_FILE)
                if (extension == "epub" || bytes.size > 4 && bytes[0] == 'P'.code.toByte() && bytes[1] == 'K'.code.toByte()) return Epub.read(bytes, plain)
                if (bytes.size > 4 && String(bytes, 0, 5, Charsets.ISO_8859_1) == "%PDF-") throw ReadingException("O Leitor ainda não abre PDF. Abra o arquivo no seu leitor de PDF e use a tradução da tela: ela fica no lugar do original.")
                val text = TextEncoding.decode(bytes)
                    ?: throw ReadingException("Este tipo de arquivo não é um texto que o Leitor conheça. Ele abre livros EPUB, textos, páginas da web salvas e imagens.")
                if (extension in setOf("html", "htm", "xhtml") || Markup.looks(text)) {
                    val page = Markup.read(text)
                    return of(page.title ?: plain, page.pieces)
                }
                return fromText(text, plain)
            } catch (e: OutOfMemoryError) {
                throw ReadingException("Este arquivo é grande demais para o aparelho.", e)
            } catch (e: IOException) {
                throw ReadingException("O arquivo está danificado ou incompleto.", e)
            }
        }

        internal fun readAll(input: InputStream, most: Long): ByteArray {
            val out = java.io.ByteArrayOutputStream(1 shl 16)
            val buffer = ByteArray(1 shl 16)
            var total = 0L
            while (true) {
                val n = input.read(buffer)
                if (n < 0) return out.toByteArray()
                total += n
                if (total > most) throw ReadingException("Este arquivo é grande demais para ser um texto.")
                out.write(buffer, 0, n)
            }
        }

        fun fromText(text: String, title: String? = null): Book {
            val pieces = PlainText.read(text)
            return of(title ?: nameOf(pieces), pieces)
        }

        /** De volta do disco: ja passou pelo acabamento. */
        internal fun stored(title: String, pieces: List<Piece>) = Book(title, pieces)

        /** O nome de um texto colado: o titulo dele ou as primeiras palavras. */
        private fun nameOf(pieces: List<Piece>): String {
            val first = pieces.firstOrNull { it.kind != PieceKind.Break }?.text?.replace('\n', ' ') ?: ""
            if (first.length <= 60) return first
            val cut = first.lastIndexOf(' ', 56)
            return first.substring(0, if (cut < 20) 56 else cut).trimEnd(',', ';', ':', '.', ' ') + "…"
        }

        private val gutenbergStart = Regex("^\\*{3}\\s*START OF (THE|THIS) PROJECT GUTENBERG", RegexOption.IGNORE_CASE)
        private val gutenbergEnd = Regex("^\\*{3}\\s*END OF (THE|THIS) PROJECT GUTENBERG", RegexOption.IGNORE_CASE)

        /** O acabamento comum a todas as origens: sem a capa do Gutenberg, sem sobras, com os paragrafos em tamanho de leitura. */
        internal fun of(name: String, raw: List<Piece>): Book {
            var from = 0
            var to = raw.size
            for (i in raw.indices) {
                if (i >= to) break
                if (!raw[i].text.startsWith("***")) continue
                if (i < raw.size / 3 && gutenbergStart.containsMatchIn(raw[i].text)) from = i + 1
                else if (i > from && gutenbergEnd.containsMatchIn(raw[i].text)) to = i
            }
            val pieces = ArrayList<Piece>(to - from)
            for (i in from until to) {
                var piece = named(raw[i].copy(text = raw[i].text.trim()))
                if (piece.text.isEmpty() && piece.kind != PieceKind.Break) continue
                val last = pieces.lastOrNull()
                // Duas pausas seguidas, ou uma no comeco, nao separam nada.
                if (piece.kind == PieceKind.Break && last?.kind != PieceKind.Body) continue
                // "CHAPTER I." e, na linha seguinte, o nome dele: os dois sao titulo.
                if (piece.kind == PieceKind.Body && last?.kind == PieceKind.Title && last.text.length < 16 && piece.text.length < 64 && '\n' !in piece.text && !ended(piece.text))
                    piece = piece.copy(kind = PieceKind.Title)
                if (piece.kind == PieceKind.Title && last?.kind == PieceKind.Break) pieces.removeAt(pieces.lastIndex)
                if (piece.kind == PieceKind.Body && piece.text.length > LONGEST) cut(piece.text).mapTo(pieces) { Piece(it) }
                else pieces += piece
            }
            while (pieces.lastOrNull()?.kind == PieceKind.Break) pieces.removeAt(pieces.lastIndex)
            if (pieces.none { p -> p.text.any { it.isLetter() } }) throw ReadingException("Não há texto para ler aqui.")
            return Book(name.trim().ifEmpty { nameOf(pieces) }, pieces)
        }

        /** "* * *" vira pausa; "CHAPTER IV", "第三章" e um numero sozinho viram titulo, venham de onde vierem. */
        private fun named(piece: Piece): Piece {
            val text = piece.text
            return when {
                piece.kind == PieceKind.Break -> piece
                text.length in 1..39 && text.none { it.isLetterOrDigit() } -> Piece("", PieceKind.Break)
                piece.kind == PieceKind.Title -> if (text.length > 200) Piece(text) else piece
                looksLikeTitle(text) -> Piece(text, PieceKind.Title)
                else -> piece
            }
        }

        private val numeral = Regex("^(\\d{1,3}|[IVXLC]{1,7})[.)]?$")
        private val chapter = Regex(
            "^(?:(?:chapter|cap[ií]tulo|chapitre|kapitel|capitolo|hoofdstuk|rozdział|bölüm|глава|chương)\\s+\\S.*|" +
                "(?:part|parte|partie|teil|book|livro|libro|livre|volume|act|ato|acto|acte)\\s+(?:\\d+|[IVXLC]+|one|two|three|four|five|six|seven|eight|nine|ten)(?![\\p{L}\\d_])[^.!?]*|" +
                "(?:prologue|prólogo|epilogue|epílogo|prolog|epilog|foreword|preface|prefácio|introduction|introdução|contents)\\.?|" +
                "第[0-9０-９一二三四五六七八九十百]+[章話话回部節节巻卷].*|[序終终]章.*|제?\\s?\\d+\\s?[장화부].*)$",
            setOf(RegexOption.IGNORE_CASE))

        fun looksLikeTitle(text: String): Boolean {
            if (text.isEmpty() || text.length > 70 || '\n' in text) return false
            if (numeral.matches(text) || chapter.matches(text)) return true
            if (ended(text)) return false
            return text.none { it.isLowerCase() } && text.count { it.isUpperCase() } >= 4
        }

        private fun ended(text: String) = text.last() in ".,;:!?…”\"'’。！？」』"

        private fun cut(text: String): List<String> {
            val pieces = ArrayList<String>()
            val piece = StringBuilder()
            fun close() {
                piece.toString().trim().let { if (it.isNotEmpty()) pieces += it }
                piece.clear()
            }
            for ((sentence, gap) in Sentences.split(text)) {
                if (piece.isNotEmpty() && piece.length + sentence.length > COMFORTABLE * 1.5) close()
                piece.append(sentence).append(gap)
                if (piece.length >= COMFORTABLE) close()
            }
            close()
            return pieces
        }
    }
}
