package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test
import java.io.File

/** O que o aplicativo aprende com as correcoes, o que nao pode entrar no caderno de treino, e os textos dos termos. */
class LessonsTest {
    @Test fun `a mesma fala e reconhecida mesmo com outra pontuacao e outra quebra de linha`() {
        val key = Corrected.key("I NEVER SAID\nTHAT!", "pt-BR")
        assertEquals(key, Corrected.key("I never said that.", "pt"))
        assertEquals(key, Corrected.key("I NEVER SAID THAT…", "pt-BR"))
        assertNotEquals("a pergunta e outra fala", Corrected.key("You did it.", "pt-BR"), Corrected.key("YOU DID IT?!", "pt-BR"))
        assertNotEquals("outra lingua", key, Corrected.key("I never said that.", "es"))
        assertNotEquals(Corrected.key("I can do it", "pt-BR"), Corrected.key("I can't do it", "pt-BR"))
        assertEquals("", Corrected.key("...!?", "pt-BR"))
        assertTrue("outras escritas tambem", Corrected.key("もう寝よう。", "pt-BR") == Corrected.key("もう寝よう", "pt-BR"))
    }

    @Test fun `o que parece dado pessoal fica fora do caderno`() {
        for (text in listOf("Write to ana.souza@mail.com today", "Follow @joao_silva for more", "Call me: (11) 98765-4321", "CPF 123.456.789-09", "4111 1111 1111 1111",
            "See https://example.com/a", "store.example.com has it", "Your verification code is ready", "Password: hunter", "Order 7GH2K9QX1 shipped"))
            assertTrue(text, Personal.inside(text))
        for (text in listOf("I NEVER SAID THAT!", "Chapter 128", "It was 1984, or maybe 1985.", "She paid 25,000 won for it.", "At 10:30 we leave.", "The hunters' guild gave him 3 days.", "Mr. Smith.Jones went home."))
            assertFalse(text, Personal.inside(text))
    }

    @Test fun `os textos dos termos estao inteiros e dizem a versao que o aplicativo pergunta`() {
        for (which in listOf(Legal.TERMS, Legal.PRIVACY)) {
            val parts = Legal.read(which)
            assertEquals(Legal.Kind.Title, parts[0].kind)
            assertTrue(parts[1].text, parts[1].text.startsWith("Versão ${Legal.VERSION},"))
            assertTrue(parts.count { it.kind == Legal.Kind.Heading } > 6)
            assertTrue("nenhuma marca sobrou no texto", parts.none { "**" in it.text || it.text.startsWith("#") || "`" in it.text || "](" in it.text })
            assertTrue("o contato", parts.any { Legal.CONTACT.removePrefix("https://") in it.text })
        }
        val part = Legal.parse("- **Baixar um idioma:** o pedido vai").single()
        assertEquals("Baixar um idioma: o pedido vai", part.text)
        assertEquals("Baixar um idioma:", part.text.substring(part.bold.single()))
    }

    @Test fun `uma correcao vale na hora, na fala inteira e no meio de outra`() {
        val languages = File(System.getProperty("idiomas") ?: "")
        assumeTrue(File(languages, "en-pt").isDirectory)
        val engine = Engine(PackStore(languages) { throw java.io.IOException("sem rede") })
        fun one(text: String) = engine.translate(listOf(text), "en", "pt-BR")[0].text
        val before = one("THE KING IS DEAD.")
        val learned = HashMap<String, String>()
        engine.known = { text, target -> learned[Corrected.key(text, target)] }
        assertEquals(before, one("THE KING IS DEAD."))
        learned[Corrected.key("The king is dead.", "pt-BR")] = "O rei morreu."
        assertEquals("em maiusculas, como na tela", "O REI MORREU.", one("THE KING IS DEAD."))
        assertEquals("O rei morreu.", one("The king is dead!"))
        engine.learned()
        assertTrue(one("The king is dead. Where is the book?"), one("The king is dead. Where is the book?").startsWith("O rei morreu. "))
        learned.clear()
        assertEquals("desfeita, volta a traducao do aplicativo", before, one("THE KING IS DEAD."))
        engine.rest()
    }
}
