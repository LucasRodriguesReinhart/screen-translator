package com.lnstudios.telatradutor.nucleo

/**
 * Paragrafos de um texto sem formatacao. O dificil e a quebra de linha: num arquivo antigo ou copiado de um PDF ela esta no fim de
 * cada linha e nao quer dizer nada; num texto da web cada linha ja e um paragrafo; num poema ela e o verso.
 */
internal object PlainText {
    fun read(text: String): List<Piece> {
        val lines = text.replace("\r\n", "\n").replace('\r', '\n').replace('\u000C', '\n').replace('\u00A0', ' ').replace("\u200B", "").split('\n')
        val width = width(lines)
        val pieces = ArrayList<Piece>()
        val current = StringBuilder()
        fun close() {
            if (current.isNotEmpty()) pieces += Piece(current.toString())
            current.clear()
        }
        val lastText = lines.indexOfLast { it.isNotBlank() }
        val spaced = (1 until lastText).any { lines[it].isBlank() && lines[it - 1].isNotBlank() }
        var last = ""
        for (raw in lines) {
            val line = raw.trim()
            if (line.isEmpty()) {
                close()
                continue
            }
            val indent = raw.length - raw.trimStart().length
            when {
                current.isEmpty() -> current.append(line)
                // Recuo no comeco: paragrafo novo, mesmo sem linha em branco.
                width > 0 && !(indent in 2..11 || raw[0] == '\t' || raw[0] == '\u3000') && continues(last, width) -> {
                    // So a emenda importa: juntar o paragrafo inteiro a cada linha custaria o quadrado dele.
                    val tail = current.takeLast(2).toString()
                    val joined = Script.join(tail, line)
                    current.setLength(current.length - tail.length)
                    current.append(joined)
                }
                // Linhas curtas dentro de um bloco separado por linhas em branco: versos, um endereco, uma lista.
                spaced && line.length < 60 && last.length < 60 && width != 0 -> current.append('\n').append(line)
                else -> {
                    close()
                    current.append(line)
                }
            }
            last = line
        }
        close()
        return pieces
    }

    /** A linha foi ate a margem, e portanto quem quebrou foi o arquivo. Uma que acaba em ponto bem antes dela fecha o paragrafo. */
    private fun continues(line: String, width: Int) = size(line) >= width * if (Script.endsSentence(line)) .82 else .62

    /** Letras japonesas e chinesas ocupam o dobro: a margem delas chega com metade dos caracteres. */
    private fun size(line: String) = line.length + line.count(Script::isCjk)

    /** A margem em que as linhas foram quebradas; 0 = cada linha ja e um paragrafo; -1 = versos. */
    private fun width(lines: List<String>): Int {
        val inside = (0 until lines.size - 1).filter { lines[it].isNotBlank() && lines[it + 1].isNotBlank() }.map { lines[it].trim() }
        if (inside.isEmpty()) return 0
        val sizes = inside.map(::size).sorted()
        val width = sizes[((sizes.size - 1) * .95).toInt()]
        if (width < 32) return -1
        if (width > 140) return 0
        // Linhas quebradas pela margem quase nunca acabam em ponto, e quase todas chegam perto dela.
        val ended = inside.count(Script::endsSentence).toDouble() / inside.size
        val near = sizes.count { it >= width * .8 }.toDouble() / sizes.size
        return if (ended < .6 && near >= .3) width else if (ended >= .6) 0 else -1
    }
}
