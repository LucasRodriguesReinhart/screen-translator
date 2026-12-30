package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** As regras de lingua que cercam o modelo. Os mesmos casos do programa de PC: as duas versoes respondem igual. */
class LanguageTest {
    @Test fun `as frases se separam sem partir abreviacoes, falas e linhas`() {
        fun cut(text: String) = Sentences.split(text).joinToString("|") { it.text }
        assertEquals("Mr. Darcy bowed.|She smiled!|\"Really?\" he asked.", cut("Mr. Darcy bowed. She smiled! \"Really?\" he asked."))
        assertEquals("J. K. Rowling wrote it.|So did I.", cut("J. K. Rowling wrote it. So did I."))
        assertEquals("Wait... what?|No.", cut("Wait... what? No."))
        assertEquals("行こう！|もう遅い。", cut("行こう！もう遅い。"))
        assertEquals("「はい。」と彼は言った。|そして去った。", cut("「はい。」と彼は言った。そして去った。"))
        assertEquals("Chapter 1|It rained.", cut("Chapter 1\nIt rained."))
        for (text in listOf("One. Two?  Three!\n\nFour", "a".repeat(1000), "a, " + "palavra comum, ".repeat(80), ""))
            assertEquals(text, Sentences.split(text).joinToString("") { it.text + it.gap })
    }

    @Test fun `aspas curvas no livro, aspas curvas na traducao`() {
        assertEquals("“Você veio”, disse ela. (“Sim.”) — “Eu”", LocalText.quotes("\"Você veio\", disse ela. (\"Sim.\") — \"Eu\"", "“You came,” she said."))
        assertEquals("“Sim”, disse ela, “eu vim.”", LocalText.quotes("“Sim\", disse ela, \"eu vim.”", "Yes"))
        assertEquals("\"Você veio\"", LocalText.quotes("\"Você veio\"", "\"You came\""))
    }

    @Test fun `a lingua sai da escrita, das palavras pequenas ou do que veio antes`() {
        val guess = LanguageGuess()
        for ((language, text) in listOf(
            "ja" to "もう寝よう。", "ko" to "안녕하세요", "zh-CN" to "这个游戏很难", "zh-TW" to "這個遊戲很難", "ru" to "Привет, как дела?", "uk" to "Як справи, друже? Її тут немає.", "ar" to "مرحبا بك", "hi" to "नमस्ते दुनिया",
            "en" to "The king is dead and the castle is ours.", "es" to "¿Dónde está el castillo que me dijiste?", "fr" to "Je ne sais pas où est le château.", "de" to "Ich weiß nicht, wo das Schloss ist.",
            "it" to "Non so dove sia il castello della regina.", "pl" to "Nie wiem, gdzie jest ten zamek.", "tr" to "Bu kale çok güzel ve büyük değil mi?", "nl" to "Ik weet niet waar het kasteel is.",
        )) assertEquals(text, language, guess.of(text, "pt-BR"))
        val english = LanguageGuess()
        assertEquals("sem nada antes, ingles", "en", english.of("Continue", "pt-BR"))
        english.of("¿Dónde está el castillo que me dijiste?", "pt-BR")
        assertEquals("curto demais: a lingua da frase anterior", "es", english.of("Continuar", "pt-BR"))
        // A tela tem as duas linguas: o navegador em portugues e o quadrinho em ingles.
        english.of("Você não vai acreditar no que aconteceu.", "pt-BR")
        assertEquals("uma palavra do ingles e nenhuma do portugues", "en", english.of("THE LAST TRAIN", "pt-BR"))
        assertEquals("nada que diga: a lingua da frase anterior", "pt", english.of("Final", "pt-BR"))
        assertEquals("uma palavra que existe nas duas nao decide", "pt", english.of("as casas", "pt-BR"))
        assertEquals("nem a que existe em outras tres", "pt", english.of("la casa", "pt-BR"))
        val careful = LanguageGuess()
        assertEquals("uma frase que pode ser de duas linguas nao vale um download", "en", careful.of("la casa de", "pt-BR") { it == "en" })
        assertEquals("nem uma frase curta", "en", careful.of("el rey está", "pt-BR") { it == "en" })
        assertEquals("a segunda na mesma lingua confirma", "es", careful.of("el castillo es", "pt-BR") { it == "en" })
        assertEquals("uma frase inteira basta", "es", LanguageGuess().of("la casa de el rey no es muy grande", "pt-BR") { it == "en" })
    }

    @Test fun `o portugues sai do Brasil`() {
        for ((from, to) in listOf(
            "Ele está a fazer o jantar." to "Ele está fazendo o jantar.", "O meu pai deu-me um livro." to "O meu pai me deu um livro.", "Amo-te." to "Te amo.", "Chama-me amanhã." to "Chama-me amanhã.",
            "O telemóvel caiu no autocarro." to "O celular caiu no ônibus.", "É um fenómeno económico." to "É um fenômeno econômico.", "Porque você veio?" to "Por que você veio?", "Vim porque quis." to "Vim porque quis.",
            "Onde esteve? Procurei-te a noite toda!" to "Onde esteve? Te procurei a noite toda!", "Senta-te." to "Sente-se.", "Vou-te mostrar o mapa." to "Vou te mostrar o mapa.", "Ela quer-me ver." to "Ela quer me ver.",
            "O FACTO É ESSE" to "O FATO É ESSE", "Começou a chover." to "Começou a chover.",
        )) assertEquals(to, Brazilian.fix(from))
        for ((english, from, to) in listOf(
            Triple("Where is the letter?", "Onde está a letra?", "Onde está a carta?"), Triple("The letters were lost.", "As letras foram perdidas.", "As cartas foram perdidas."), Triple("THE LETTER", "A LETRA", "A CARTA"),
            Triple("The letter I wrote was short.", "A letra que escrevi era curta.", "A carta que escrevi era curta."), Triple("The letter B is missing.", "Falta a letra B.", "Falta a letra B."),
            Triple("Write it in capital letters.", "Escreva em letras maiúsculas.", "Escreva em letras maiúsculas."), Triple("Her handwriting is bad.", "A letra dela é ruim.", "A letra dela é ruim."),
        )) assertEquals(to, Brazilian.fix(from, english))
        assertEquals(Fault.Person, Brazilian.judge("comeste", "não"))
        assertEquals(Fault.None, Brazilian.judge("teste", "o"))
        assertEquals("Salvar jogo?", Brazilian.phrase("Save game?"))
        assertNull(Brazilian.phrase("Save the king"))
        assertTrue(Brazilian.appliesTo("pt-BR") && !Brazilian.appliesTo("es"))
    }

    @Test fun `o caminho entre as linguas passa pelo ingles`() {
        fun path(from: String, to: String) = LanguagePack.route(from, to)?.joinToString(" ") { it.id } ?: "?"
        assertEquals("en-pt", path("en", "pt-BR"))
        assertEquals("ja-en en-pt", path("ja", "pt-BR"))
        assertEquals("pt-en en-ja", path("pt", "ja"))
        assertEquals("", path("pt", "pt-BR"))
        assertEquals("?", path("ja", "xx"))
        val all = LanguagePack.all.flatMap { listOf(it.source, it.target) }.toSet()
        for (from in all) for (to in all) assertNotNull("$from para $to", LanguagePack.route(from, to))
        assertTrue(LanguagePack.all.all { p -> p.files.size in 3..4 && p.files.all { it.sha256.length == 64 && it.bytes > it.packed } })
    }

    @Test fun `o que nao tem palavras nao vai ao tradutor`() {
        for (text in listOf("", "12:45", "…", "100%", "★★★", "—")) assertTrue(text, !Script.hasWords(text))
        for (text in listOf("Hi", "猫", "OK", "안녕", "Où ?")) assertTrue(text, Script.hasWords(text))
        assertEquals("Hello world", Script.join("Hello", "world"))
        assertEquals("今日は雨", Script.join("今日は", "雨"))
        assertEquals("rightful", Script.join("right-", "ful"))
    }
}
