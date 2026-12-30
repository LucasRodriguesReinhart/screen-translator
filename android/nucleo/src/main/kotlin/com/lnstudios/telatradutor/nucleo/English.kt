package com.lnstudios.telatradutor.nucleo

/**
 * O que o leitor de texto erra no ingles dos quadrinhos, e o jeito de escrever deles que confunde o tradutor: apostrofo perdido
 * ("DONT"), o "I" colado na palavra ("IALWAYS"), quem gagueja ("W-WAIT") e quem grita ("NOOOO"). As mesmas regras do programa de PC.
 */
internal object English {
    private val lost = mapOf(
        "im" to "I'm", "ive" to "I've", "dont" to "don't", "cant" to "can't", "youre" to "you're", "theyre" to "they're", "hes" to "he's", "shes" to "she's", "thats" to "that's", "whats" to "what's",
        "theres" to "there's", "wheres" to "where's", "whos" to "who's", "didnt" to "didn't", "doesnt" to "doesn't", "isnt" to "isn't", "wasnt" to "wasn't", "werent" to "weren't", "wouldnt" to "wouldn't", "couldnt" to "couldn't",
        "shouldnt" to "shouldn't", "havent" to "haven't", "hasnt" to "hasn't", "hadnt" to "hadn't", "arent" to "aren't", "aint" to "ain't", "youve" to "you've", "weve" to "we've", "theyve" to "they've", "youll" to "you'll",
        "theyll" to "they'll", "itll" to "it'll", "youd" to "you'd", "theyd" to "they'd", "lets" to "let's",
    )
    private val word = Regex("(?<![\\p{L}'’-])\\p{L}{2,8}(?![\\p{L}'’-])")

    private const val AFTER = "am|was|have|had|will|would|can|can't|could|couldn't|should|do|don't|did|didn't|know|knew|think|thought|want|wanted|need|never|always|just|said|swear|promise|heard|saw|love|hate|like|guess|mean|see|remember|understand|won't|really|already|also|only|still"
    private const val BEFORE = "before|when|if|that|what|and|but|because|since|until|where|how|why|did|do|am|will|should|could|while|than|then|all|everything"
    private val glued = Regex("(?<![\\p{L}'’-])i($AFTER)(?![\\p{L}-])", RegexOption.IGNORE_CASE)
    private val glue = Regex("(?<![\\p{L}'’-])($BEFORE)i(?![\\p{L}'’-])", RegexOption.IGNORE_CASE)

    // Quem gagueja repete o comeco: "W-WAIT", "I-I'M", "Th-that".
    private val stutter = Regex("(?<![\\p{L}'’-])(\\p{L}{1,2})-(?:\\1-)*(?=\\1)", RegexOption.IGNORE_CASE)
    private val scream = Regex("(\\p{L})\\1{2,}", RegexOption.IGNORE_CASE)

    fun mend(text: String): String {
        var t = word.replace(text) { found -> lost[found.value.lowercase()]?.let { like(found.value, it) } ?: found.value }
        t = glued.replace(t) { "I " + it.groupValues[1] }
        t = glue.replace(t) { it.groupValues[1] + " I" }
        return scream.replace(t) { it.groupValues[1] }
    }

    /** O texto sem gaguejar, e se a primeira palavra gaguejava. */
    fun steady(text: String): Pair<String, Boolean> {
        val first = stutter.find(text)
        if (first == null) return text to false
        val opens = text.substring(0, first.range.first).none { it.isLetterOrDigit() }
        val plain = stutter.replace(text, "")
        val at = first.range.first
        return (if (opens && first.value[0].isUpperCase()) plain.substring(0, at) + plain.substring(at).replaceFirstChar(Char::uppercaseChar) else plain) to opens
    }

    /** Devolve o gaguejo a primeira palavra da resposta: "Espera!" -> "E-Espera!". */
    fun shake(answer: String): String {
        val at = answer.indexOfFirst { it.isLetter() }
        if (at < 0 || at + 1 >= answer.length || !answer[at + 1].isLetter()) return answer
        return answer.substring(0, at + 1) + "-" + answer.substring(at).let { if (at + 2 < answer.length && answer[at + 1].isLowerCase()) it.replaceFirstChar(Char::lowercaseChar) else it }
    }

    private fun like(old: String, new: String) = when {
        old.none { it.isLowerCase() } -> new.uppercase()
        old[0].isUpperCase() -> new.replaceFirstChar(Char::uppercaseChar)
        else -> new
    }
}
