package com.lnstudios.telatradutor.nucleo

import java.io.ByteArrayInputStream
import java.io.IOException
import java.net.URLDecoder
import java.util.zip.ZipInputStream

/** Um livro EPUB: um zip com paginas da web dentro e a ordem delas num indice. */
internal object Epub {
    fun read(file: ByteArray, name: String): Book {
        val texts = HashMap<String, ByteArray>()
        val names = HashSet<String>()
        var room = Book.LARGEST_TEXT
        ZipInputStream(ByteArrayInputStream(file)).use { zip ->
            while (true) {
                val entry = zip.nextEntry ?: break
                val path = entry.name.replace('\\', '/').lowercase()
                names += path
                // Capa, fontes e desenhos ficam no zip: so o texto interessa.
                if (entry.isDirectory || IMAGES.any { path.endsWith(it) }) continue
                val bytes = Book.readAll(zip, room)
                room -= bytes.size
                texts[path] = bytes
            }
        }
        fun text(path: String) = texts[path.lowercase()]?.let(TextEncoding::decode)

        var index: String? = null
        text("META-INF/container.xml")?.let { xml -> Markup.tags(xml) { tag, _ -> if (tag.name == "rootfile" && index == null) index = tag.attribute("full-path") } }
        val packagePath = index ?: names.firstOrNull { it.endsWith(".opf") } ?: throw IOException("sem indice")
        val contents = text(packagePath) ?: throw IOException("sem indice")

        var title: String? = null
        val pages = HashMap<String, String>()
        val order = ArrayList<String>()
        Markup.tags(contents) { tag, after ->
            if (tag.closing) return@tags
            when (tag.name) {
                "title" -> if (title == null) title = after.trim().ifEmpty { null }
                "item" -> {
                    val id = tag.attribute("id") ?: return@tags
                    val href = tag.attribute("href") ?: return@tags
                    if (tag.attribute("media-type").let { it == null || it in PAGES }) pages[id] = href
                }
                "itemref" -> if (tag.attribute("linear") != "no") tag.attribute("idref")?.let { pages[it] }?.let { order += it }
            }
        }
        val root = if ('/' in packagePath) packagePath.substringBeforeLast('/') + "/" else ""
        val paths = order.map { resolve(root, it) }
        val locks = text("META-INF/encryption.xml")
        if (locks != null && paths.any { locks.contains(it, ignoreCase = true) } || "meta-inf/rights.xml" in names)
            throw ReadingException("Este livro tem proteção contra cópia e só abre no app de quem vendeu. Abra-o lá e use a tradução da tela.")

        return Book.of(title ?: name, paths.flatMap { path -> text(path)?.let { Markup.read(it).pieces } ?: emptyList() })
    }

    private val PAGES = setOf("application/xhtml+xml", "text/html", "text/x-oeb1-document")
    private val IMAGES = listOf(".jpg", ".jpeg", ".png", ".gif", ".webp", ".svg", ".ttf", ".otf", ".woff", ".woff2", ".mp3", ".m4a", ".mp4", ".css", ".js")

    /** O caminho dentro do zip de um endereco relativo ao indice: "../Text/cap%201.xhtml#inicio". */
    private fun resolve(root: String, href: String): String {
        val parts = ArrayList<String>()
        val plain = try { URLDecoder.decode(href.substringBefore('#').replace("+", "%2B"), "UTF-8") } catch (_: IllegalArgumentException) { href.substringBefore('#') }
        for (part in (root + plain).split('/')) when (part) {
            "", "." -> Unit
            ".." -> if (parts.isNotEmpty()) parts.removeAt(parts.lastIndex)
            else -> parts += part
        }
        return parts.joinToString("/")
    }
}
