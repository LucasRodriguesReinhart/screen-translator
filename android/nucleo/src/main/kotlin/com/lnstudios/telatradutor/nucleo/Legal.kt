package com.lnstudios.telatradutor.nucleo

/** Os termos de uso e a politica de privacidade. O texto e um so para o celular, o PC e o GitHub: `dados/termos.md` e `dados/privacidade.md`. */
object Legal {
    /** Sobe quando algo importante muda nos textos: o aplicativo mostra de novo e pergunta outra vez. */
    const val VERSION = 1
    const val TERMS = "termos"
    const val PRIVACY = "privacidade"
    const val CONTACT = "https://github.com/LucasRodriguesReinhart/screen-translator/issues"

    enum class Kind { Title, Heading, Text, Item }

    /** Um pedaco do texto, com os trechos em negrito. */
    class Part(val kind: Kind, val text: String, val bold: List<IntRange>)

    fun read(which: String): List<Part> = parse(Legal::class.java.getResourceAsStream("/$which.md")!!.bufferedReader().use { it.readText() })

    fun parse(text: String): List<Part> = text.lines().mapNotNull { raw ->
        val line = raw.trim()
        when {
            line.isEmpty() -> null
            line.startsWith("## ") -> part(Kind.Heading, line.substring(3))
            line.startsWith("# ") -> part(Kind.Title, line.substring(2))
            line.startsWith("- ") -> part(Kind.Item, line.substring(2))
            else -> part(Kind.Text, line)
        }
    }

    private fun part(kind: Kind, line: String): Part {
        val clean = StringBuilder(line.length)
        val bold = ArrayList<IntRange>()
        for ((i, piece) in line.split("**").withIndex()) {
            if (i % 2 == 1 && piece.isNotEmpty()) bold += clean.length until clean.length + piece.length
            clean.append(piece)
        }
        return Part(kind, clean.toString(), bold)
    }
}
