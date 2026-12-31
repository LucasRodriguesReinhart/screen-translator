package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.ByteArrayOutputStream
import java.io.File
import java.nio.charset.Charset
import java.util.concurrent.Executor
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

/** O que vem antes da tela do Leitor: abrir livros, textos e fotos em paragrafos, e a ordem de traduzir. Os casos do programa de PC. */
class ReadingTest {
    @get:Rule val folder = TemporaryFolder()

    private fun shape(book: Book) = book.pieces.joinToString(" | ") { (when (it.kind) { PieceKind.Title -> "#"; PieceKind.Break -> "~"; else -> "" }) + it.text.replace("\n", "/") }
    private fun shape(text: String) = shape(Book.fromText(text))
    private fun open(name: String, bytes: ByteArray) = Book.open(name, bytes.inputStream())

    private fun problem(open: () -> Unit) = try { open(); "abriu" } catch (e: ReadingException) { e.message!! }

    private fun zip(vararg files: Pair<String, String>) = ByteArrayOutputStream().also { out ->
        ZipOutputStream(out).use { zip -> for ((name, text) in files) { zip.putNextEntry(ZipEntry(name)); zip.write(text.toByteArray()) } }
    }.toByteArray()

    private val container = """<?xml version="1.0"?><container xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="OEBPS/livro.opf" media-type="application/oebps-package+xml"/></rootfiles></container>"""
    private val contents = """
        <?xml version="1.0"?><package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>The Garden</dc:title></metadata>
        <manifest><item id="c2" href="Text/cap%202.xhtml" media-type="application/xhtml+xml"/><item id="c1" href="Text/cap1.xhtml" media-type="application/xhtml+xml"/><item id="capa" href="capa.jpg" media-type="image/jpeg"/><item id="nota" href="nota.xhtml" media-type="application/xhtml+xml"/></manifest>
        <spine><itemref idref="capa"/><itemref idref="c1"/><itemref idref="nota" linear="no"/><itemref idref="c2"/></spine></package>
        """.trimIndent()

    private fun garden(vararg more: Pair<String, String>) = zip(
        "mimetype" to "application/epub+zip", "META-INF/container.xml" to container, "OEBPS/livro.opf" to contents,
        "OEBPS/Text/cap1.xhtml" to "<html><head><title>x</title><style>p > a { color: red }</style></head><body><h1>Chapter 1</h1><p>It was <i>late</i>.</p><hr/><p>Rain&nbsp;fell &amp; fell.</p></body></html>",
        "OEBPS/Text/cap 2.xhtml" to "<html><body><h2>Two</h2><p>The end.</p></body></html>", "OEBPS/nota.xhtml" to "<p>note</p>", *more)

    @Test fun `texto com a margem quebrada volta a ser paragrafo`() {
        val book = Book.fromText("""
            It is a truth universally acknowledged, that a single man in possession
            of a good fortune, must be in want of a wife.

            However little known the feelings or views of such a man may be on his
            first entering a neighbourhood, this truth is so well fixed in the minds
            of the surrounding families, that he is considered as the rightful prop-
            erty of some one or other of their daughters.
            """.trimIndent())
        assertEquals(shape(book), 2, book.pieces.size)
        assertEquals("It is a truth universally acknowledged, that a single man in possession of a good fortune, must be in want of a wife.", book.pieces[0].text)
        assertTrue(book.pieces[1].text, "the rightful property of some one" in book.pieces[1].text)
        assertEquals("It is a truth universally acknowledged, that a single…", book.title)
    }

    @Test fun `cada linha e um paragrafo, verso continua verso e o recuo abre paragrafo`() {
        assertEquals("He looked at the door and waited for a long time. | \"Who is there?\" | Nobody answered him, and the wind went on.",
            shape("He looked at the door and waited for a long time.\n\"Who is there?\"\nNobody answered him, and the wind went on."))
        assertEquals("Tyger Tyger, burning bright,/In the forests of the night; | What immortal hand or eye,/Could frame thy fearful symmetry?",
            shape("Tyger Tyger, burning bright,\nIn the forests of the night;\n\nWhat immortal hand or eye,\nCould frame thy fearful symmetry?"))
        assertEquals(2, Book.fromText("    The first paragraph of this very old book goes on until the margin\nand then it stops here, in the middle of everything that we know about\n    The second one begins with an indent and also goes on to the margin\nand stops.").pieces.size)
        assertEquals("吾輩は猫である。 | 名前はまだ無い。", shape("吾輩は猫である。\r\n名前はまだ無い。"))
    }

    @Test fun `titulos, pausas e o que o Gutenberg poe em volta do livro`() {
        assertEquals("#CHAPTER I | #The door | It began. | ~ | It went on. | #第三章 猫 | 終わり。 | #IV | Last.",
            shape("The Project Gutenberg eBook\n\n*** START OF THE PROJECT GUTENBERG EBOOK CATS ***\n\nCHAPTER I\n\nThe door\n\nIt began.\n\n* * *\n\nIt went on.\n\n***\n\n第三章 猫\n\n終わり。\n\nIV\n\nLast.\n\n*** END OF THE PROJECT GUTENBERG EBOOK CATS ***\n\nLicence text."))
        for (title in listOf("Chapter One", "Capítulo 3", "PART TWO", "Prologue", "THE LAST WOLF", "12", "제1장", "Глава 2")) assertTrue(title, Book.looksLikeTitle(title))
        for (plain in listOf("Part of the reason was fear", "He left.", "NO!", "Act now and save", "Introduction to the history of the old world was his favourite", "猫"))
            assertTrue(plain, !Book.looksLikeTitle(plain))
    }

    @Test fun `um paragrafo enorme e partido entre frases, sem perder nada`() {
        val long = List(120) { "Sentence number $it is here to be read." }.joinToString(" ")
        val book = Book.fromText(long)
        assertTrue("${book.pieces.size} pedacos", book.pieces.size > 3 && book.pieces.all { it.text.length < 1200 })
        assertEquals(long, book.pieces.joinToString(" ") { it.text })
    }

    @Test fun `pagina da web, mesmo com marca errada`() {
        val page = Markup.read("""
            <!DOCTYPE html><html><head><title>My &amp; story</title><script>if (a < b) document.write("<p>no</p>")</script></head>
            <body><nav><ul><li>Menu</li></ul></nav><h1 title="a > b">Hello <br/> world</h1><p>First <b>bold</b>
            line<p>Second one<br>new verse<br><br>third<div>5 < 6 and <ruby>漢<rt>かん</rt></ruby>字</div><!-- <p>nada</p> --><p></p>&#8220;Yes&#8221;
            """.trimIndent())
        assertEquals("My & story", page.title)
        assertEquals("Hello/world|First bold line|Second one/new verse|third|5 < 6 and 漢字|“Yes”", page.pieces.joinToString("|") { it.text.replace('\n', '/') })
        assertEquals(PieceKind.Title, page.pieces[0].kind)
        fun first(html: String) = Markup.read(html).pieces.firstOrNull()?.text ?: ""
        assertEquals("marcas cortadas no fim e aspas sem par", "|texto|a <", "${first("<p")}|${first("<a href='x>texto")}|${first("a <")}")
    }

    @Test fun `livro EPUB na ordem do indice`() {
        val book = open("jardim.epub", garden())
        assertEquals("The Garden", book.title)
        assertEquals("#Chapter 1 | It was late. | ~ | Rain fell & fell. | #Two | The end.", shape(book))
        fun locked(uri: String) = garden("META-INF/encryption.xml" to "<encryption><CipherReference URI=\"$uri\"/></encryption>")
        assertTrue("com protecao", "proteção contra cópia" in problem { open("a.epub", locked("OEBPS/Text/cap1.xhtml")) })
        assertEquals("so a letra e cifrada: abre", "The Garden", open("a.epub", locked("OEBPS/fontes/a.otf")).title)
        assertEquals("O arquivo está danificado ou incompleto.", problem { open("a.epub", byteArrayOf(1, 2, 3, 4)) })
        assertEquals("O arquivo está danificado ou incompleto.", problem { open("a.epub", zip("nada.txt" to "x")) })
    }

    @Test fun `o que nao abre diz por que`() {
        assertTrue("PDF", "tradução da tela" in problem { open("a.pdf", "%PDF-1.4".toByteArray()) })
        assertTrue("programa", "não é um texto" in problem { open("a.exe", byteArrayOf(0x4D, 0x5A, 0, 0, 3, 0)) })
        assertEquals("Não há texto para ler aqui.", problem { Book.fromText(" \n 12 \n --- ") })
    }

    @Test fun `textos antigos com letra de outra lingua`() {
        for ((page, text) in listOf(
            "UTF-8" to "Ação à mão, 猫", "windows-1252" to "Le garçon était déjà là, près de la fenêtre.", "windows-31j" to "吾輩は猫である。名前はまだ無い。どこで生れたかとんと見当がつかぬ。",
            "x-windows-949" to "옛날 옛적에 호랑이가 살았습니다. 그는 배가 고팠다.", "GBK" to "从前有一座山，山上有一座庙，庙里有一个老和尚。", "windows-1251" to "Все счастливые семьи похожи друг на друга.",
        )) assertEquals(page, text, TextEncoding.decode(text.toByteArray(Charset.forName(page))))
        assertEquals("plain UTF-16", TextEncoding.decode(byteArrayOf(-1, -2) + "plain UTF-16".toByteArray(Charsets.UTF_16LE)))
    }

    private fun line(x: Int, y: Int, w: Int, h: Int, text: String) = Line(Box(x, y, w, h), text, .95f)

    @Test fun `foto de pagina com titulo e duas colunas sai na ordem de ler`() {
        val book = PageText.read(listOf(
            line(100, 40, 800, 60, "The Old Lighthouse"),
            line(80, 160, 400, 28, "The keeper climbed the stairs every"), line(80, 196, 400, 28, "night with a lamp in his hand."),
            line(80, 280, 400, 28, "One night the lamp went out and the"), line(80, 316, 400, 28, "whole coast was dark until the"),
            line(540, 160, 400, 28, "morning came over the water and the"), line(540, 196, 400, 28, "ships went home."),
            line(540, 280, 400, 28, "Nobody ever told him about it."), line(500, 900, 30, 24, "17"),
        ), "foto")
        assertEquals("#The Old Lighthouse | The keeper climbed the stairs every night with a lamp in his hand. | One night the lamp went out and the whole coast was dark until the morning came over the water and the ships went home. | Nobody ever told him about it.", shape(book))
        assertEquals("Não encontrei texto nesta imagem.", problem { PageText.read(emptyList(), "foto") })
        // Titulo so um pouco maior que o texto, com ou sem letra que desce, e um paragrafo que a linha curta partiu.
        for (tall in listOf(54, 43)) assertEquals("#Down the Rabbit-Hole | There was nothing so very remarkable in that; nor did Alice think it so very much out of the way.", shape(PageText.read(listOf(
            line(120, 90, 480, tall, "Down the Rabbit-Hole"), line(160, 230, 640, 42, "There was nothing so very remarkable in that;"), line(110, 282, 700, 42, "nor did Alice think it so very much out of the way."),
        ), "foto")))
    }

    @Test fun `traduz primeiro o que esta na tela, depois adiante, e para`() {
        val pieces = List(400) { i -> if (i == 52) Piece("", PieceKind.Break) else Piece("Paragraph $i " + "x".repeat(180)) }
        val asked = ArrayList<String>()
        val here = Executor { it.run() }
        val feed = ReadingFeed(pieces, here, here) { texts, _ -> asked += texts.map { it.split(' ')[1] }; texts.map { "PT $it" } }
        feed.look(50, 54)
        assertEquals("a comecar pela primeira linha a vista", "50,51,53,54,55", asked.take(5).joinToString(","))
        assertNull("a pausa nao vai ao tradutor", feed[52])
        assertTrue("adiante e um pouco atras", feed[50]!!.startsWith("PT Paragraph 50") && feed[70] != null && feed[46] != null && feed[120] == null && feed[20] == null)
        val before = asked.size
        feed.look(51, 55)
        assertTrue("andar uma linha pede so o que falta", asked.size - before <= 2)
        feed.ask(listOf(300, 301))
        assertTrue("capitulos distantes", feed[300] != null && feed[302] == null)
    }

    @Test fun `um paragrafo de outra lingua fica no original ate ela chegar`() {
        val here = Executor { it.run() }
        var french = false
        val arrived = ArrayList<Int>()
        val feed = ReadingFeed(listOf(Piece("One"), Piece("Deux"), Piece("Three")), here, here) { texts, _ -> texts.map { if (it == "Deux" && !french) null else "PT $it" } }
        feed.arrived = { arrived += it }
        feed.look(0, 2)
        assertEquals("PT One|Deux|PT Three", "${feed[0]}|${feed[1]}|${feed[2]}")
        assertTrue("e nao entra no que se guarda", feed.isLater(1) && !feed.isLater(0))
        french = true
        feed.again()
        assertEquals("PT Deux", feed[1])
        assertTrue("so ele volta para a fila", !feed.isLater(1) && arrived == listOf(0, 1, 2, 1))
    }

    @Test fun `falha do tradutor avisa e a proxima olhada tenta de novo`() {
        var calls = 0
        val here = Executor { it.run() }
        val feed = ReadingFeed(listOf(Piece("One"), Piece("Two")), here, here) { texts, _ -> if (++calls == 1) throw IllegalStateException("sem rede") else texts.map { if (it == "Two") " " else "Um" } }
        var failed: Exception? = null
        feed.failed = { failed = it }
        feed.look(0, 1)
        assertEquals("sem rede", failed?.message)
        feed.look(0, 1)
        assertEquals("resposta vazia: fica o original", "Um|Two", "${feed[0]}|${feed[1]}")
    }

    @Test fun `continuar lendo guarda o texto, onde parou e as traducoes`() {
        val shelf = File(folder.root, "leituras")
        val library = Library(shelf)
        val book = Book.fromText("Chapter 1\n\nIt was late.\n\nRain fell.", "O jardim")
        var reading = library.add(book)
        library.keep(reading.copy(place = 2, language = "en").also { reading = it })
        library.remember(reading, "pt-BR", mapOf(1 to "Era tarde.", 2 to "Chovia\nmuito."))

        val again = Library(shelf)
        assertEquals("O jardim 100% en", again.items.single().let { "${it.title} ${it.percent}% ${it.language}" })
        assertEquals(shape(book), shape(again.open(again.items[0])))
        assertEquals(mapOf(1 to "Era tarde.", 2 to "Chovia\nmuito."), again.translations(again.items[0], "pt-BR"))
        assertEquals("outra lingua, outras traducoes", emptyMap<Int, String>(), again.translations(again.items[0], "es"))
        assertEquals("o mesmo texto e a mesma leitura", 1, again.add(book).let { again.items.size })
        assertEquals("e volta para onde estava", 2, again.items[0].place)
        again.remove(again.items[0])
        assertTrue("nada fica para tras", again.items.isEmpty() && shelf.walk().none { it.isFile && it.name.contains(reading.id) })
        shelf.walk().filter { it.isFile }.forEach { it.writeText("{estragado") }
        assertTrue(Library(shelf).items.isEmpty())
    }
}
