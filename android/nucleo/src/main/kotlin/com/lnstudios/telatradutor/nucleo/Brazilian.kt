package com.lnstudios.telatradutor.nucleo

/** O que ha de errado com uma palavra da resposta para quem vai le-la. */
internal enum class Fault {
    None,

    /** O verbo esta na pessoa errada: com o sujeito dito antes dele, sai na certa. */
    Person,
}

/**
 * Os modelos aprenderam com o portugues dos dois lados do Atlantico, e a resposta mistura "voce fez" com "fizeste". Para quem
 * escolheu o do Brasil, as formas de Portugal perdem pontos na hora de escolher a palavra, e o que ainda passar e trocado pela
 * forma daqui. As mesmas regras do programa de PC (Brazilian.cs).
 */
internal object Brazilian {
    const val SUBJECT = "você"

    fun appliesTo(target: String) = LanguagePack.code(target) == "pt"

    /** Quanto cada palavra perde: o bastante para "voce" ganhar de "tu", sem inventar outra frase. */
    val costs: Map<String, Float> = BrazilianWords.avoided.associateWith { 4f } +
        // "te" tambem se usa aqui ("eu te amo"), mas puxa o resto da frase para o "tu" ("nao te preocupes").
        ("te" to 2f)

    private val past = Regex("^\\p{L}{2,}(?:a|e|i|í)stes?$", RegexOption.IGNORE_CASE)

    private fun letters(word: String) = word.trim { !it.isLetter() }

    fun judge(raw: String, previous: String): Fault {
        val word = letters(raw).lowercase()
        val before = letters(previous).lowercase()
        val hyphen = word.indexOf('-')
        val verb = if (hyphen > 0) word.substring(0, hyphen) else word
        // Depois de "me" ou "te" so vem verbo: "nunca me derrotas", "o livro que me deste".
        if ((before == "me" || before == "te") && verb.length > 3 && (verb.endsWith("as") || verb.endsWith("es") || verb.endsWith("este"))) return Fault.Person
        return if (verb in BrazilianWords.present || verb !in BrazilianWords.notPast && past.matches(verb)) Fault.Person else Fault.None
    }

    /** Palavras que ficam entre o sujeito e o verbo ("voce [ja nao me] ligou"). */
    fun comesAfterSubject(word: String) = letters(word).lowercase() in BrazilianWords.between

    /** Frases curtas que sozinhas nao dizem o sentido ("Save", "HUH?"); null = traduzir. */
    fun phrase(english: String): String? {
        val start = english.indexOfFirst { it.isLetterOrDigit() }
        if (start < 0) return null
        val end = english.indexOfLast { it.isLetterOrDigit() } + 1
        val found = BrazilianWords.phrases[english.substring(start, end).replace('’', '\'').lowercase()] ?: return null
        val close = english.substring(end)
        // "Hã? O quê" ja traz a sua pergunta: so a do fim vem do original.
        return english.substring(0, start) + found + close
    }

    // Antes de m e n o Brasil fecha a vogal: "-ónico", "-émico".
    private val open = Regex("(?<=\\p{L})[óé](?=(?:mi|ni)(?:c[oa]s?|cas?mente|o|a|os|as)(?![\\p{L}\\d_]))", RegexOption.IGNORE_CASE)

    // "esta a fazer" -> "esta fazendo". So depois de "estar": "comecou a fazer" e igual nos dois lugares.
    private val doing = Regex(
        "(?<![\\p{L}\\d_])(estou|está|estás|estamos|estão|estava|estavam|estávamos|esteve|estiveram|estive|estar|estaria|estariam|estará|estarão|esteja|estejam|estivesse|estivessem|estiver|estiverem)" +
            "( não| ainda| sempre| só| já| apenas| agora| também)? a (\\p{L}+)(ar|er|ir|or|ôr)(-se|-me|-lo|-la|-los|-las|-lhe|-nos)?(?![\\p{L}\\d_])",
        RegexOption.IGNORE_CASE)

    // "vou-te mostrar" -> "vou te mostrar": o pronome fica junto do segundo verbo.
    private val helped = Regex(
        "(?<![\\p{L}\\d_])(vou|vai|vamos|vão|ia|iam|quero|quer|queremos|querem|queria|queriam|posso|pode|podemos|podem|podia|podiam|poderia|poderiam|devo|deve|devemos|devem|devia|deveria|deveriam|tento|tentou|tentei|estou|está|estamos|estão|estava|estavam|venho|veio|vim)" +
            "-(me|te|se|lhe|lhes|nos)(?= \\p{L}+(?:ar|er|ir|or|ôr|ndo)(?![\\p{L}\\d_]))",
        RegexOption.IGNORE_CASE)

    // "o meu pai deu-me" -> "o meu pai me deu". No comeco da frase o portugues escrito mantem ("Chama-me"), menos com "te":
    // "Amo-te", "Procurei-te".
    private val after = Regex("(\\p{L}+) (\\p{L}{2,})-(me|te|se|lhe|lhes|nos)(?![\\p{L}\\d_])|(?<![\\p{L}\\-])(\\p{L}+(?:o|i|u|am|em|ia|ava|amos|emos|imos))-(te)(?![\\p{L}\\d_])", RegexOption.IGNORE_CASE)

    private val known = Regex("(?<![\\p{L}-])(?:" + BrazilianWords.words.keys.sortedByDescending { it.length }.joinToString("|") { Regex.escape(it) } + ")(?![\\p{L}-])", RegexOption.IGNORE_CASE)

    // "Porque nao me ligou?" -> "Por que": aqui a pergunta se escreve separado.
    private val why = Regex("(^|[.!?…]\\s+|[\"“‘(¿-]\\s*|(?<![\\p{L}])(?:e|mas|então),?\\s+)(porque|Porque|PORQUE)(?![\\p{L}\\d_])(?=[^.!?…]*\\?)")

    // "letter" que nao fala de escrita e a do correio, e o tradutor as vezes escolhe a do alfabeto ("Onde esta a letra?").
    private val mail = Regex("\\bletters?\\b", RegexOption.IGNORE_CASE)

    // Com uma destas na frase, vale a escolha do tradutor.
    private val writing = Regex(
        "\\b(?:alphabet|capitals?|uppercase|lowercase|small|block|big|huge|tall|first|last|initials?|spell\\w*|words?|lyrics?|fonts?|print\\w*|typ(?:e|ed|es|ing)|characters?|vowels?|consonants?|handwriting|numbers?|digits?|passwords?|codes?|names?|symbols?|carved|engraved|gold|golden|neon|signs?)\\b|(?-i:etters? [\"“'‘]?[A-HJ-Z]\\b)",
        RegexOption.IGNORE_CASE)
    private val letra = Regex("(?<![\\p{L}\\d_])letra(s?)(?![\\p{L}\\d_])", RegexOption.IGNORE_CASE)

    fun fix(answer: String, english: String = ""): String {
        val meant = if (mail.containsMatchIn(english) && !writing.containsMatchIn(english)) letra.replace(answer) { cased(it.value, "carta" + it.groupValues[1].lowercase()) } else answer
        var text = why.replace(meant) { it.groupValues[1] + when (it.groupValues[2]) { "PORQUE" -> "POR QUE"; "Porque" -> "Por que"; else -> "por que" } }
        text = known.replace(text) { cased(it.value, BrazilianWords.words.getValue(it.value.lowercase())) }
        text = open.replace(text) { when (it.value) { "ó" -> "ô"; "é" -> "ê"; "Ó" -> "Ô"; else -> "Ê" } }
        text = doing.replace(text) {
            val (be, adverb, verb, end, pronoun) = it.destructured
            val gerund = when (end.lowercase()[0]) { 'a' -> "ando"; 'e' -> "endo"; 'i' -> "indo"; else -> "ondo" }
            // "a ve-lo" ja perdeu o r e nao casa; "a chamar-se" vira "se chamando".
            val before = if (pronoun.lowercase() in setOf("-se", "-me", "-lhe", "-nos")) pronoun.drop(1) + " " else ""
            be + adverb + " " + before + verb + (if (verb.last().isUpperCase()) gerund.uppercase() else gerund) + (if (before.isEmpty()) pronoun else "")
        }
        text = helped.replace(text, "$1 $2")
        return after.replace(text) {
            val previous = it.groupValues[1]
            if (previous.lowercase() in BrazilianWords.restart) return@replace it.value
            val verb = it.groupValues[2].ifEmpty { it.groupValues[4] }
            val who = it.groupValues[3].ifEmpty { it.groupValues[5] }
            val title = verb[0].isUpperCase() && !(verb.length > 1 && verb[1].isUpperCase())
            (if (previous.isEmpty()) "" else "$previous ") + if (title) who.replaceFirstChar(Char::uppercaseChar) + " " + verb.replaceFirstChar(Char::lowercaseChar) else "$who $verb"
        }
    }

    private fun cased(old: String, text: String) = when {
        old.length > 1 && old.none { it.isLowerCase() } -> text.uppercase()
        old[0].isUpperCase() -> text.replaceFirstChar(Char::uppercaseChar)
        else -> text
    }
}
