package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Assume.assumeTrue
import org.junit.Test
import java.io.File

/** O motor de verdade, com o pacote ingles-portugues de verdade. Sem ele no computador, o teste nao roda (o GitHub sempre tem). */
class EngineTest {
    private val languages = File(System.getProperty("idiomas") ?: "")
    private fun engine() = Engine(PackStore(languages) { throw java.io.IOException("sem rede") })

    @Test fun `traduz de verdade, rapido e no portugues do Brasil`() {
        assumeTrue(File(languages, "en-pt").isDirectory)
        val engine = engine()
        fun one(text: String, source: String? = null) = engine.translate(listOf(text), source, "pt-BR")[0].text
        engine.warmUp("en", "pt-BR")
        assertEquals("Onde está o livro?", one("Where is the book?"))
        assertEquals("quadrinhos em maiusculas", "O REI ESTÁ MORTO.", one("THE KING IS DEAD."))
        assertEquals("e os botoes tambem", "INÍCIO", engine.translate(listOf("HOME"), "en", "pt-BR")[0].text)
        assertEquals("Novo jogo", one("New Game"))
        assertEquals("o que ja esta na lingua fica como esta", "Já está em português.", one("Já está em português."))
        assertTrue(one("I love you, but you never call me."), "você" in one("I love you, but you never call me."))
        assertEquals("os paragrafos continuam separados", 2, one("First paragraph.\n\nSecond paragraph.").split("\n\n").size)
        for (odd in listOf("", " ", "...", "🙂🙂", "\u0000", "x".repeat(3000), "a\u0301\u0301\u0301", "\uD83D")) one(odd, "en")

        val page = List(10) { "The old house stood at the end of the road, and nobody in the village remembered who had lived there $it years before." }
        engine.translate(page, "en", "pt-BR")
        engine.forget()
        val began = System.nanoTime()
        val answers = engine.translate(page, "en", "pt-BR")
        val took = (System.nanoTime() - began) / 1_000_000
        assertTrue(answers[0].text, answers.all { "casa" in it.text })
        println("       pagina de ${page.size} paragrafos: $took ms")
        assertTrue("uma pagina em $took ms", took < 3000)

        engine.rest()
        assertTrue("depois de descansar, acorda", one("Good night, my friend.").isNotEmpty())
        val again = System.nanoTime()
        repeat(1000) { engine.translate(page, "en", "pt-BR") }
        assertTrue("o que ja foi traduzido sai da memoria", (System.nanoTime() - again) / 1_000_000 < 500)
    }

    @Test fun `sem o idioma e sem poder baixar, diz qual falta`() {
        val engine = engine()
        engine.mayDownload = { false }
        try {
            engine.translate(listOf("もう寝よう。"), null, "pt-BR")
            fail("traduziu sem o pacote")
        } catch (e: PackMissing) { assertTrue(e.packs.any { it.id == "ja-en" }) }
    }

    @Test fun `uma frase numa lingua que falta nao segura as outras`() {
        assumeTrue(File(languages, "en-pt").isDirectory)
        val engine = engine()
        engine.mayDownload = { throw TranslationException("sem internet") }
        val page = listOf("She opened the letter and read it twice before she sat down.", "Je ne sais pas ce que tu as fait.", "Then she put it in the fire.")
        repeat(2) {
            val answers = engine.translate(page, null, "pt-BR")
            assertTrue("o ingles sai na hora: $answers", "carta" in answers[0].text && "fogo" in answers[2].text && !answers[0].later && !answers[2].later)
            assertEquals("o frances fica como esta, mesmo com o resto ja na memoria", Translated(page[1], "fr", later = true), answers[1])
        }
        // Quando o que falta e o principal, ou so ha ele e a lingua da pessoa, ela precisa saber.
        for (texts in listOf(listOf(page[1]), listOf(page[1], "Toque aqui para ver todas as respostas desta conversa."), listOf(page[1] + " " + page[1], "Read it.")))
            try { engine.translate(texts, null, "pt-BR"); fail("calou o que faltou: $texts") } catch (e: TranslationException) { assertEquals("sem internet", e.message) }
    }

    @Test fun `parar vale na hora`() {
        val stop = Stop().also { it.stop() }
        try {
            engine().translate(listOf("Where is the book?"), "en", "pt-BR", stop)
            fail("nao parou")
        } catch (_: Stopped) { }
    }
}
