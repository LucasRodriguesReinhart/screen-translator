package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.awt.Font
import java.awt.font.FontRenderContext
import java.io.File
import kotlin.math.abs
import kotlin.math.roundToInt

/** As mesmas fontes do aplicativo, desenhadas pelo Java: servem para medir e para fazer paginas de prova. */
internal object Inter {
    private val folder = generateSequence(File("").absoluteFile) { it.parentFile }.map { File(it, "src/TelaTradutor.App/Fonts") }.first { it.isDirectory }
    private val fonts = listOf(400, 600, 700).associateWith { Font.createFont(Font.TRUETYPE_FONT, File(folder, "Inter-$it.ttf")) }
    private val book = listOf(400, 700).associateWith { Font.createFont(Font.TRUETYPE_FONT, File(folder, "../FontsLivro/NotoSerif-$it.ttf")) }
    fun of(weight: Int, size: Float): Font = if (weight and Look.SERIF != 0) book.getValue(weight - Look.SERIF).deriveFont(size) else fonts.getValue(if (weight < 450) 400 else if (weight < 650) 600 else 700).deriveFont(size)
    private val context = FontRenderContext(null, true, true)
    val measurer = TextMeasurer { text, weight -> of(weight, 100f).getStringBounds(text, context).width.toFloat() / 100f }
}

/** As linhas lidas na tela viram frases, e cada traducao encontra o lugar dela. */
class ScreenTest {
    private fun line(text: String, x: Int, y: Int, w: Int, h: Int, vertical: Boolean = false) = Line(Box(x, y, w, h), text, .95f, vertical)
    @Test fun `quem escreveu a postagem nao se mistura com ela`() {
        assertEquals("Nora Bell @norabell 2h|Reading a novel in your second language is like walking through a city", texts(
            line("Nora Bell @norabell 2h", 167, 175, 405, 36), line("Reading a novel in your second", 167, 219, 640, 38), line("language is like walking through a city", 167, 267, 660, 38)))
    }

    private fun texts(vararg lines: Line) = Grouper.group(lines.toList()).joinToString("|") { it.text }

    @Test fun `linhas da mesma frase se juntam`() {
        assertEquals("今日はとてもいい天気なので、公園へ散歩に行きました。", texts(line("今日はとてもいい天気なので、", 100, 100, 320, 24), line("公園へ散歩に行きました。", 100, 130, 280, 24)))
        assertEquals("This update improves the overall stability of the application and fixes several known problems.",
            texts(line("This update improves the overall stability of the", 100, 100, 380, 18), line("application and fixes several known problems.", 100, 122, 350, 18)))
        assertEquals("明日は雨が降るから傘を持ってね。", texts(line("明日は", 100, 100, 72, 24), line("雨が降るから", 100, 128, 144, 24), line("傘を持ってね。", 100, 156, 168, 24)))
        assertEquals("Press the button to open the door.", texts(line("Press the button", 100, 100, 130, 18), line("to open the door.", 100, 122, 140, 18)))
        assertEquals("Press any key|Exit", texts(line("Press any", 100, 100, 90, 20), line("key", 196, 100, 30, 20), line("Exit", 600, 100, 40, 20)))
        assertEquals("吾輩は猫である名前はまだ無い", texts(line("名前はまだ無い", 100, 60, 30, 200, true), line("吾輩は猫である", 142, 60, 30, 200, true)))
    }

    /** A caixa justa na tinta de cada linha, como o leitor de texto do celular a devolve. */
    private fun tight(text: String, size: Float, x: Int, baseline: Float, weight: Int = 400): Box {
        val ink = Inter.of(weight, size).createGlyphVector(FontRenderContext(null, true, true), text).visualBounds
        return Box((x + ink.x).roundToInt(), (baseline + ink.y).roundToInt(), ink.width.roundToInt(), ink.height.roundToInt())
    }

    @Test fun `o tamanho da letra sai certo com qualquer palavra`() {
        for (size in listOf(24f, 40f, 64f)) for (weight in listOf(400, 700))
            for (text in listOf("The keeper climbed the stairs", "we saw no one near us", "a young man sang songs", "the old boat is lost at sea", "CHAPTER ONE", "12,500 years", "Ação e reação", "come back.")) {
                val line = Line(Ink.fit(tight(text, size, 100, 300f, weight), text), text)
                val letter = Block(listOf(line), false).letter
                assertTrue("$text $size $weight: $letter", abs(letter / size - 1) < .1f)
                assertTrue("$text $size: o meio em ${line.box.centerY}", abs(line.box.centerY - (300 - size * .36f)) < size * .08f + 1)
            }
    }

    @Test fun `as linhas de um balao lidas no celular formam uma frase`() {
        fun balloon(size: Float, step: Float, vararg rows: String) = rows.mapIndexed { i, text ->
            val wide = tight(text, size, 0, 0f, 700).w
            Line(Ink.fit(tight(text, size, 500 - wide / 2, 300 + i * size * step, 700), text), text, group = i)
        }
        for (step in listOf(1.17f, 1.3f, 1.5f)) {
            assertEquals("I was trying to find the old map before the storm.", texts(*balloon(50f, step, "I was trying to find the", "old map before the", "storm.").toTypedArray()))
            assertEquals("Then we have to leave tonight.", texts(*balloon(50f, step, "Then we have to", "leave tonight.").toTypedArray()))
            assertEquals("Where have you been? I looked for you all night!", texts(*balloon(50f, step, "Where have you been? |", "looked for you all night!").toTypedArray()))
        }
    }

    @Test fun `a frase que para no meio segue na linha de baixo, mesmo lida com maiuscula`() {
        fun row(text: String, y: Int, w: Int, letter: Float) = Line(Box(65, y, w, 48), text, letter = letter)
        // Como o leitor viu num Android 16: o "c" de "come" virou "C", e a letra dele pareceu maior.
        assertEquals("other side of the ocean, and asked her to Come back.", texts(row("other side of the ocean, and asked her to", 1322, 862, 38f), row("Come back.", 1386, 227, 46f)))
        assertEquals("um titulo e o texto dele", "The lighthouse keeper|Every evening the ships went home.", texts(row("The lighthouse keeper", 1322, 862, 46f), row("Every evening the ships went home.", 1386, 700, 38f)))
    }

    @Test fun `o I lido como traco ou como l volta a ser I`() {
        assertEquals("I'm late, and I know it.", Script.mend("|'m late, and l know it."))
        assertEquals("Início | Sobre | Contato", Script.mend("Início | Sobre | Contato"))
        assertEquals("L'ami et l'autre", Script.mend("L'ami et l'autre"))
        assertEquals("(I think so)", Script.mend("(| think so)"))
    }

    @Test fun `itens independentes continuam separados`() {
        assertEquals("New game|Continue|Options", texts(line("New game", 100, 100, 90, 20), line("Continue", 100, 124, 88, 20), line("Options", 100, 148, 80, 20)))
        assertEquals("ニューゲーム|コンティニュー|オプション", texts(line("ニューゲーム", 100, 100, 144, 24), line("コンティニュー", 100, 130, 168, 24), line("オプション", 100, 160, 120, 24)))
        val mixed = Grouper.group(listOf(line("The quick brown fox jumps over the lazy dog.", 100, 100, 344, 17), line("Press any key to continue your adventure", 100, 121, 330, 17),
            line("Settings were saved", 100, 142, 160, 17), line("Another independent notice here", 100, 163, 250, 17)))
        assertTrue("${mixed.size}", mixed.size >= 3)
    }

    @Test fun `a leitura em cima do kanji nao entra na frase`() {
        val main = line("今日は学校へ行く。", 100, 100, 300, 34)
        assertEquals("今日は学校へ行く。", texts(main, line("きょう", 102, 84, 60, 14), line("がっこう", 200, 84, 66, 14), line("い", 300, 84, 14, 14)))
        for (other in listOf(line("ねえ", 100, 76, 44, 22), line("ねえ", 100, 66, 40, 18), line("ねえねえ", 60, 82, 80, 16))) assertEquals(2, Grouper.group(listOf(other, main)).size)
    }

    private val screen = Box(0, 0, 1080, 2340)
    private fun block(text: String, translation: String, vararg boxes: Box, look: Look? = null) =
        Block(boxes.map { Line(it, text) }, false).also { it.translation = translation; it.look = look }
    private fun arrange(vararg blocks: Block, screen: Box = this.screen, options: LayoutOptions = LayoutOptions()) = Layout(Wrapper(Inter.measurer), screen, blocks.toList(), options).arrange()
    private fun look(room: Box, inset: Int = 0) = Look(0xFFFFFF, 0, -1, .088f, room, inset)

    @Test fun `a traducao copia o lado e o passo das linhas do original`() {
        fun lines(vararg rows: Pair<Int, Int>) = block("original words", "Uma tradução com tamanho parecido com o do original, em mais de uma linha.", *rows.mapIndexed { i, (x, w) -> Box(x, 200 + i * 60, w, 40) }.toTypedArray())
        val left = arrange(lines(100 to 700, 100 to 690, 100 to 320)).single()
        assertEquals(Align.Start, left.align)
        assertEquals("as linhas na altura das do original", 60, left.leading)
        assertEquals("a primeira na altura da primeira", 220, left.box.y + left.top + left.leading / 2)
        assertEquals("o texto comeca onde o original comecava", 100, left.box.x + left.pad)
        assertEquals(Align.Center, arrange(lines(150 to 600, 100 to 700, 250 to 400)).single().align)
        assertEquals(Align.End, arrange(lines(350 to 450, 100 to 700, 480 to 320)).single().align)
        assertEquals("no meio de um botao", Align.Center, arrange(block("Play", "Jogar", Box(200, 300, 80, 40), look = look(Box(160, 280, 160, 80)))).single().align)
        assertEquals("solta", Align.Start, arrange(block("Play", "Jogar", Box(200, 300, 80, 40), look = look(Box(196, 280, 300, 80)))).single().align)
    }

    @Test fun `a mais comprida usa o fundo liso em volta antes de encolher, e os itens ficam parecidos`() {
        val room = Box(290, 290, 420, 80)
        val roomy = arrange(block("Save", "Configurações", Box(300, 300, 100, 48), look = look(room))).single()
        assertTrue("no balao, a letra de sempre: $roomy", abs(roomy.fontPx - 48 * .8f) < 1 && room.contains(roomy.box))
        val sign = Box(260, 280, 300, 88)
        val inside = arrange(block("KEEP OUT", "ENTRADA PROIBIDA", Box(300, 298, 220, 52), look = look(sign))).single()
        assertTrue("numa placa, a letra encolhe em vez de passar da borda: $inside", sign.contains(inside.box) && inside.fontPx in 52 * .8f * .67f..52 * .8f)
        val tag = Box(284, 769, 473, 66)
        val tight = arrange(block("Best decision ever.", "Melhor decisão de todos os tempos.", Box(318, 776, 405, 52), look = look(tag))).single()
        assertTrue("numa etiqueta estreita, menor ainda, e nunca para fora dela: $tight", tag.contains(tight.box) && tight.fontPx > 52 * .8f * .5f)
        val items = listOf("Mapa", "Itens", "Equipamentos e acessórios", "Sair", "Configurações gerais")
        val sizes = arrange(*items.mapIndexed { i, text -> block("Menu", text, Box(40, 100 + i * 64, 300, 44)) }.toTypedArray(), screen = Box(0, 0, 420, 900)).map { it.fontPx }
        assertEquals(items.size, sizes.size)
        assertTrue("letras parecidas: $sizes", sizes.max() / sizes.min() < 1.3)
    }

    @Test fun `um paragrafo que precisa de mais uma linha cresce para o espaco de baixo, com a letra dos outros`() {
        fun paragraph(y: Int, translation: String) = block("one of the lines that the original has", translation, Box(60, y, 700, 44), Box(60, y + 58, 700, 44), Box(60, y + 116, 420, 44), look = look(Box(0, y - 40, 900, 240)))
        val short = "Depois do jantar o velho saiu para ver o mar, como fazia todas as noites."
        val long = "O faroleiro ficou acordado até o amanhecer, contando os navios que passavam ao longe, e nenhum deles respondeu ao sinal que ele tinha mandado."
        val (a, b, c) = arrange(paragraph(100, short), paragraph(340, long), paragraph(580, short)).sortedBy { it.box.y }
        assertTrue("a mesma letra: ${a.fontPx} ${b.fontPx} ${c.fontPx}", abs(a.fontPx - b.fontPx) < .6f && abs(b.fontPx - c.fontPx) < .6f && b.fontPx >= 44 * .8f * .92f)
        assertTrue("mais alta que o original, sem encostar no seguinte: ${b.box}", b.lines.size == 4 && b.box.bottom + 8 < 580 && b.box.y >= 334)
    }

    @Test fun `uma linha solta medida maior nao deixa os paragrafos com letras diferentes`() {
        fun paragraph(y: Int, translation: String) = block("one of the lines that the original has", translation, Box(60, y, 700, 44), Box(60, y + 58, 700, 44), Box(60, y + 116, 420, 44), look = look(Box(0, y - 10, 900, 180)))
        val short = "Depois do jantar o velho saiu para ver o mar, como fazia todas as noites."
        val long = "O faroleiro ficou acordado até o amanhecer, contando os navios que passavam ao longe, e nenhum deles viu o sinal."
        val placed = arrange(paragraph(100, short), paragraph(340, long), paragraph(580, short), block("Come back.", "Volta.", Box(60, 800, 220, 50), look = look(Box(0, 780, 900, 100))))
        val sizes = placed.map { it.fontPx }
        assertTrue("a mesma letra: $sizes", placed.size == 4 && sizes.max() - sizes.min() < .6f)
    }

    @Test fun `um grito inclinado e coberto por inteiro, e o contorno nao aumenta a letra`() {
        val tilted = Ink.seen(Box(630, 2025, 421, 215), 134f, -12f, "BOOM!", .7f, 0)!!
        val shout = Block(listOf(tilted), false).also { it.translation = "BUM!"; it.look = Look(0x200000, 0xFFD83A, -1, .2f, it.box, 0) }
        val placed = arrange(shout).single()
        assertTrue("${placed.box}", placed.box.contains(Box(630, 2025, 421, 215)) && placed.align == Align.Center)
        fun text(outline: Int) = Block(listOf(Line(Box(100, 300, 600, 60), "THE GATES FIRST", letter = 61f), Line(Box(100, 360, 600, 60), "APPEARED AGAIN.", letter = 49f)), false).also { it.look = Look(0x808080, 0xFFFFFF, outline, .1f, it.box, 0) }.letter
        assertTrue("${text(-1)} ${text(0)}", text(-1) > 54 && text(0) in 40f..45f)
    }

    @Test fun `por cima de uma foto, duas palavras ficam numa linha e a palavra comprida nao atravessa a tela`() {
        fun seen(box: Box, tall: Float, angle: Float, text: String, translation: String, room: Box) = Block(listOf(Ink.seen(box, tall, angle, text, .8f, 0)!!), false).also { it.translation = translation; it.look = Look(0x200000, 0xFFD83A, -1, .1f, room, 0) }
        // O fundo liso acaba logo depois do texto; dois graus sao a medida do leitor, e nao um texto inclinado.
        val label = arrange(seen(Box(61, 2240, 246, 41), 34f, 1.8f, "Send message", "Enviar mensagem", Box(0, 2234, 307, 106))).single()
        assertTrue("uma palavra em cada linha: $label", label.lines.size == 1 && label.align == Align.Start && label.fontPx > 30)
        val shout = arrange(seen(Box(282, 1504, 514, 129), 71.5f, -6.4f, "NO REGRETS", "SEM ARREPENDIMENTOS", Box(282, 1504, 514, 129))).single()
        assertTrue("de um lado ao outro: $shout", shout.align == Align.Center && shout.box.w <= 540 * 1.36 && shout.fontPx > 60)
    }

    @Test fun `num quadrinho a fala sem balao fica no meio, e na margem so se as outras comecam nela`() {
        fun said(text: String, translation: String, box: Box) = block(text, translation, box, look = look(Box(556, 1276, 489, 400)).also { it.weight = Look.COMIC })
        val (first, second) = arrange(said("Good morning!", "Bom dia!", Box(620, 1360, 359, 60)), said("Why do you look so tired?", "Por que essa cara de cansaço?", Box(626, 1480, 350, 56))).sortedBy { it.box.y }
        assertEquals("da mesma largura que a de baixo", Align.Center, first.align)
        assertEquals(Align.Center, second.align)
        assertEquals("sozinha", Align.Center, arrange(said("Good morning!", "Bom dia!", Box(620, 1360, 359, 60))).single().align)
        assertEquals("numa lista", Align.Start, arrange(said("Good morning!", "Bom dia!", Box(620, 1360, 359, 60)), said("Why?", "Por quê?", Box(622, 1440, 120, 60))).first().align)
    }

    @Test fun `num balao, linhas da mesma largura continuam no meio`() {
        val balloon = Box(200, 250, 420, 200)
        assertEquals(Align.Center, arrange(block("Then we have to leave tonight", "Então temos de partir esta noite.", Box(260, 300, 300, 40), Box(258, 350, 304, 40), look = look(balloon))).single().align)
        assertEquals("numa pagina, na margem", Align.Start, arrange(block("Then we have to leave tonight", "Então temos de partir esta noite.", Box(60, 300, 300, 40), Box(60, 350, 304, 40), look = look(Box(0, 250, 500, 200)))).single().align)
    }

    @Test fun `o peso do texto curto segue o do texto corrido parecido`() {
        fun text(stem: Float, w: Int, color: Int = 0x202020) = block("words", "palavras", Box(60, 100, w, 40)).also { it.look = Look(0xFFFFFF, color, -1, stem, it.box, 0, it.prose) }
        val body = listOf(text(.095f, 900), text(.104f, 880), text(.1f, 900))
        val short = text(.115f, 300)
        val title = text(.15f, 300)
        val other = text(.115f, 300, 0xC03020)
        assertEquals(600, short.look!!.weight)
        Look.agree(body + short + title + other)
        assertEquals(400, short.look!!.weight)
        assertEquals("negrito de verdade fica", 700, title.look!!.weight)
        assertEquals("de outra cor, fica o que se mediu", 600, other.look!!.weight)
        assertTrue(body.all { it.look!!.weight == 400 })

        // Uma caixa de aviso num romance: um pouco mais grossa e de outra cor, embora escura tambem.
        for ((stem, weight) in listOf(.112f to 600, .103f to 400)) {
            val box = text(stem, 900, 0x5A3C14)
            Look.agree(listOf(text(.094f, 900), text(.093f, 900), text(.095f, 900), box))
            assertEquals(weight, box.look!!.weight)
        }

        // O negrito da Roboto, a letra do Android, e o da Arial medem .134: um balao inteiro com ela saia com a letra fina.
        assertEquals(700, text(.132f, 900).look!!.weight)
        assertEquals(600, text(.121f, 900).look!!.weight)
        assertEquals("texto comum, nunca", 400, text(.108f, 900).look!!.weight)

        // O titulo de varias linhas de uma noticia e corrido no comprimento, e nao na letra.
        fun lines(stem: Float, h: Int, count: Int) = Block(List(count) { Line(Box(60, 100 + it * h * 3 / 2, 900, h), "words that go on for the whole line") }, false).also { it.look = Look(0xFFFFFF, 0x202020, -1, stem, it.box, 0, it.prose) }
        val page = lines(.1f, 40, 6)
        val headline = lines(.128f, 66, 3)
        val key = lines(.134f, 40, 2)
        assertTrue(headline.prose && key.prose)
        Look.agree(listOf(page, headline, key))
        assertEquals(listOf(400, 700, 700), listOf(page, headline, key).map { it.look!!.weight })
    }

    @Test fun `quem comeca numa margem continua nela, e uma linha so continua uma`() {
        val page = look(Box(0, 0, 1080, 900))
        val margin = arrange(block("He did not run. He was too tired.", "O Kai não fugiu. Ele estava cansado demais para correr dali.", Box(70, 300, 720, 44), look = page)).single()
        assertTrue("na margem, e longe da borda: ${margin.box}", margin.box.x + margin.pad in 68..71 && margin.box.right <= 1080)
        val drawn = arrange(block("CRITICAL HIT!", "ACERTO CRÍTICO!", Box(420, 600, 300, 60), look = Look(0x304050, 0xFFD83A, 0x401000, .2f, Box(420, 600, 300, 60), 0))).single()
        assertEquals("uma linha so em cima do desenho", 1, drawn.lines.size)
    }

    @Test fun `a letra ganha contorno so onde o fundo tem o tom dela`() {
        fun mesh(light: Int) = Mesh(10, 10, IntArray(100) { if (it < light) 0xF0EEE8 else 0x401000 })
        assertEquals(-1, mesh(3).rim(0xFFFFFF))
        assertEquals(0x101214, mesh(6).rim(0xFFFFFF))
        assertEquals(0xFFFFFF, mesh(20).rim(0x301010))
        assertEquals("fundo liso fica como o original", -1, Mesh(1, 1, intArrayOf(0xEEEEEE)).rim(0xFFFFFF))
    }

    @Test fun `pedir letra maior nunca da letra menor, e nenhuma legenda encobre outra`() {
        val items = listOf("Mapa", "Opções", "Mina", "Equipamento", "Voltar ao jogo", "Configurações")
        val last = FloatArray(items.size)
        for (percent in 70..180 step 5) {
            val menu = items.mapIndexed { i, text -> block("地図", text, Box(100, 160 + i * 72, 96, 48)) }
            val captions = arrange(*menu.toTypedArray(), options = LayoutOptions(scale = percent / 100f))
            assertEquals("$percent%", items.size, captions.size)
            for ((i, item) in menu.withIndex()) {
                val now = captions.single { it.block === item }.fontPx
                assertTrue("'${items[i]}': ${last[i]} px, e a $percent% $now px", now > last[i] * .975f)
                last[i] = now
            }
            for (a in captions) for (b in captions) assertTrue(a === b || !a.box.intersects(b.box))
        }
        assertTrue("cresce de verdade", last.all { it > 48 * .8f * 1.1f })
    }

    @Test fun `o texto cabe na caixa e nenhuma palavra e partida`() {
        val random = java.util.Random(3)
        val words = "a casa velha ficava no fim da estrada e ninguém lembrava quem tinha morado lá antes do incêndio extraordinariamente devastador".split(' ')
        repeat(300) { round ->
            val text = List(1 + random.nextInt(24)) { words[random.nextInt(words.size)] }.joinToString(" ")
            val height = 24 + random.nextInt(50)
            val rows = 1 + random.nextInt(4)
            val x = random.nextInt(500)
            val y = random.nextInt(1800)
            val width = 60 + random.nextInt(520)
            val caption = arrange(block("words", text, *Array(rows) { Box(x, y + it * height * 5 / 4, width, height) })).singleOrNull() ?: return@repeat
            assertEquals("$round", text, caption.lines.joinToString(" "))
            assertTrue("$round dentro da tela", screen.contains(caption.box))
            for (line in caption.lines) assertTrue("$round: '$line' em ${caption.box}", Inter.measurer.width(line, caption.weight) * caption.fontPx <= caption.box.w - caption.pad + 1.5f)
            assertTrue("$round altura", caption.top + (caption.lines.size - 1) * caption.leading + Layout.lineOf(caption.fontPx) + (caption.leading - Layout.lineOf(caption.fontPx)) / 2 <= caption.box.h + 1)
        }
    }
}
