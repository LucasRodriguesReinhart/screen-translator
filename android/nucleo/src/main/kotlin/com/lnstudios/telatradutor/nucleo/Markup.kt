package com.lnstudios.telatradutor.nucleo

/**
 * O texto de uma pagina da web ou de um capitulo de livro. Le as marcas sem exigir que estejam certas: muito livro tem marca
 * aberta, e um leitor de XML pararia nela.
 */
internal object Markup {
    private val BLOCKS = set("address article aside blockquote body caption center dd details dialog div dl dt fieldset figcaption figure footer form h1 h2 h3 h4 h5 h6 header html legend li main menu ol p pre section summary table tbody td tfoot th thead title tr ul")

    /** O que nao e texto de ler. rt e rp sao a leitura em cima dos ideogramas: dentro da frase ela repetiria a palavra. */
    private val HIDDEN = set("script style svg math rt rp rtc noscript template nav iframe object select button textarea audio video canvas")

    /** Marcas que nao tem fim. */
    private val SINGLE = set("area base br col embed hr img input link meta source track wbr")

    private fun set(names: String) = names.split(' ').toHashSet()

    class Page(val pieces: List<Piece>, val title: String?)

    /** Uma marca: o nome sem prefixo, em minusculas ("" = nao era marca). */
    class Tag(val name: String, val closing: Boolean, val empty: Boolean, private val inside: String) {
        fun attribute(wanted: String): String? {
            val found = Regex("(?:^|\\s)(?:[\\w-]+:)?" + Regex.escape(wanted) + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s\"'>]+))", RegexOption.IGNORE_CASE).find(inside) ?: return null
            return unescape(found.groupValues.drop(1).first { it.isNotEmpty() || found.groupValues[0].isNotEmpty() })
        }
    }

    fun looks(text: String): Boolean {
        val start = text.take(512).trimStart()
        return start.startsWith("<!doctype html", ignoreCase = true) || start.startsWith("<html", ignoreCase = true)
    }

    /** Chama [seen] para cada marca, com o texto que vem logo depois dela. Serve aos indices do EPUB. */
    fun tags(xml: String, seen: (Tag, String) -> Unit) {
        var at = 0
        while (true) {
            val open = xml.indexOf('<', at)
            if (open < 0) return
            val after = skip(xml, open)
            if (after > 0) {
                at = after
                continue
            }
            val end = close(xml, open)
            val tag = tag(xml, open + 1, end)
            at = minOf(end + 1, xml.length)
            if (tag.name.isEmpty()) continue
            val next = xml.indexOf('<', at).let { if (it < 0) xml.length else it }
            seen(tag, unescape(xml.substring(at, next)))
        }
    }

    fun read(html: String): Page {
        val pieces = ArrayList<Piece>()
        val text = StringBuilder()
        var title: String? = null
        var hidden: String? = null
        var depth = 0
        var heading = false
        var naming = false

        fun append(raw: String) { for (c in unescape(raw)) text.append(if (c == '\n' || c == '\r' || c == '\t') ' ' else c) }
        fun flush() {
            val found = tidy(text)
            text.clear()
            // Duas quebras seguidas sao um paragrafo para quem escreveu.
            for (part in found.split("\n\n")) part.trim().let { if (it.isNotEmpty()) pieces += Piece(it, if (heading) PieceKind.Title else PieceKind.Body) }
        }

        var at = 0
        while (at < html.length) {
            val open = html.indexOf('<', at).let { if (it < 0) html.length else it }
            if (hidden == null && open > at) append(html.substring(at, open))
            if (open >= html.length) break
            val after = skip(html, open)
            if (after > 0) {
                at = after
                continue
            }
            val end = close(html, open)
            val tag = tag(html, open + 1, end)
            at = minOf(end + 1, html.length)
            // Um "<" solto no texto nao abre marca nenhuma.
            if (tag.name.isEmpty()) {
                if (hidden == null) text.append('<')
                at = open + 1
                continue
            }
            if (hidden != null) {
                if (tag.name == hidden && !tag.empty) depth += if (tag.closing) -1 else 1
                if (depth == 0) hidden = null
                continue
            }
            if (tag.name in HIDDEN) {
                if (tag.closing || tag.empty) continue
                hidden = tag.name
                depth = 1
                // Dentro deles um "<" e codigo, e nao marca.
                if (tag.name == "script" || tag.name == "style") at = html.indexOf("</" + tag.name, at, ignoreCase = true).let { if (it < 0) html.length else it }
                continue
            }
            when (tag.name) {
                "br" -> text.append('\n')
                "hr" -> {
                    flush()
                    pieces += Piece("", PieceKind.Break)
                }
                "head" -> flush()
                "title" -> {
                    if (tag.closing && title == null) title = tidy(text).ifEmpty { null }
                    text.clear()
                    naming = !tag.closing
                }
                in BLOCKS -> if (!naming) {
                    flush()
                    if (tag.name.length == 2 && tag.name[0] == 'h' && tag.name[1] in '1'..'6') heading = !tag.closing
                }
            }
        }
        flush()
        return Page(pieces, title)
    }

    /** Espacos repetidos viram um, e nenhum fica encostado numa quebra de linha. */
    private fun tidy(raw: CharSequence): String {
        val tidy = StringBuilder(raw.length)
        for (c in raw) {
            if (c == '\u00AD' || c == '\u200B' || c == '\uFEFF') continue
            val space = c == ' ' || c == '\u00A0' || c == '\u2009' || c == '\u202F'
            if (space && (tidy.isEmpty() || tidy.last() == ' ' || tidy.last() == '\n')) continue
            if (c == '\n' && tidy.isNotEmpty() && tidy.last() == ' ') tidy.setLength(tidy.length - 1)
            tidy.append(if (space) ' ' else c)
        }
        return tidy.toString().trim()
    }

    /** Comentario, CDATA ou declaracao: onde acaba; 0 = nao e nada disso. */
    private fun skip(html: String, open: Int): Int {
        fun after(end: String) = html.indexOf(end, open + 2).let { if (it < 0) html.length else it + end.length }
        return when {
            html.startsWith("<!--", open) -> after("-->")
            html.startsWith("<![CDATA[", open) -> after("]]>")
            open + 1 < html.length && (html[open + 1] == '!' || html[open + 1] == '?') -> after(">")
            else -> 0
        }
    }

    /** Onde a marca acaba: um "&gt;" entre aspas, dentro de um atributo, nao conta. */
    private fun close(html: String, open: Int): Int {
        var quote = '\u0000'
        for (i in open + 1 until html.length) {
            val c = html[i]
            if (quote != '\u0000') { if (c == quote) quote = '\u0000' }
            else if (c == '"' || c == '\'') quote = c
            else if (c == '>') return i
        }
        // Aspas sem par: vale o primeiro ">".
        return html.indexOf('>', open).let { if (it < 0) html.length else it }
    }

    private fun letter(c: Char) = c in 'a'..'z' || c in 'A'..'Z'

    private fun tag(html: String, from: Int, to: Int): Tag {
        val closing = from < to && html[from] == '/'
        val start = if (closing) from + 1 else from
        var end = start
        while (end < to && (letter(html[end]) || html[end] in '0'..'9' || end > start && html[end] in ":-_")) end++
        if (end == start || !letter(html[start])) return Tag("", false, false, "")
        // "xhtml:p" e "p".
        val name = html.substring(start, end).substringAfterLast(':').lowercase()
        return Tag(name, closing, html[to - 1] == '/' || name in SINGLE, html.substring(end, to))
    }

    private val entity = Regex("&(#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6}|[a-zA-Z][a-zA-Z0-9]{1,31});")

    fun unescape(raw: String): String = if ('&' !in raw) raw else entity.replace(raw) { found ->
        val name = found.groupValues[1]
        val code = when {
            name.startsWith("#x") || name.startsWith("#X") -> name.drop(2).toInt(16)
            name[0] == '#' -> name.drop(1).toInt()
            else -> return@replace NAMED[name] ?: found.value
        }
        if (Character.isValidCodePoint(code) && code > 0 && code !in 0xD800..0xDFFF) String(Character.toChars(WINDOWS[code] ?: code)) else ""
    }

    /** Numeros da pagina 1252 que muito programa antigo escreveu como se fossem do Unicode. */
    private val WINDOWS = mapOf(133 to 0x2026, 145 to 0x2018, 146 to 0x2019, 147 to 0x201C, 148 to 0x201D, 149 to 0x2022, 150 to 0x2013, 151 to 0x2014, 153 to 0x2122)

    /** As do HTML que aparecem em texto corrido: as de acento seguem a ordem do Latin-1. */
    private val NAMED: Map<String, String> = HashMap<String, String>().apply {
        ("nbsp iexcl cent pound curren yen brvbar sect uml copy ordf laquo not shy reg macr deg plusmn sup2 sup3 acute micro para middot cedil sup1 ordm raquo frac14 frac12 frac34 iquest " +
            "Agrave Aacute Acirc Atilde Auml Aring AElig Ccedil Egrave Eacute Ecirc Euml Igrave Iacute Icirc Iuml ETH Ntilde Ograve Oacute Ocirc Otilde Ouml times Oslash Ugrave Uacute Ucirc Uuml Yacute THORN szlig " +
            "agrave aacute acirc atilde auml aring aelig ccedil egrave eacute ecirc euml igrave iacute icirc iuml eth ntilde ograve oacute ocirc otilde ouml divide oslash ugrave uacute ucirc uuml yacute thorn yuml")
            .split(' ').forEachIndexed { i, name -> put(name, (160 + i).toChar().toString()) }
        for (pair in ("amp=& lt=< gt=> quot=\" apos=' hellip=… mdash=— ndash=– lsquo=‘ rsquo=’ ldquo=“ rdquo=” sbquo=‚ bdquo=„ lsaquo=‹ rsaquo=› bull=• trade=™ euro=€ dagger=† Dagger=‡ " +
            "OElig=Œ oelig=œ Scaron=Š scaron=š Yuml=Ÿ minus=− larr=← rarr=→ uarr=↑ darr=↓ hearts=♥ infin=∞ ne=≠ le=≤ ge=≥ permil=‰ prime=′ Prime=″ sum=∑ radic=√ alpha=α beta=β gamma=γ delta=δ pi=π mu=μ omega=ω").split(' '))
            put(pair.substringBefore('='), pair.substringAfter('='))
        put("ensp", "\u2002"); put("emsp", "\u2003"); put("thinsp", "\u2009"); put("zwnj", "\u200C"); put("zwj", "\u200D")
    }
}
