package com.lnstudios.telatradutor.nucleo

/**
 * O que o leitor de texto erra no ingles dos quadrinhos, e o jeito de escrever deles que confunde o tradutor: apostrofo perdido
 * ("DONT"), o "O" que virou zero ("TO0"), o "I" colado na palavra ("IALWAYS"), quem gagueja ("W-WAIT") e quem grita ("NOOOO"). As mesmas regras do programa de PC.
 */
internal object English {
    private val lost = mapOf(
        "im" to "I'm", "ive" to "I've", "dont" to "don't", "cant" to "can't", "youre" to "you're", "theyre" to "they're", "hes" to "he's", "shes" to "she's", "thats" to "that's", "whats" to "what's",
        "theres" to "there's", "wheres" to "where's", "whos" to "who's", "didnt" to "didn't", "doesnt" to "doesn't", "isnt" to "isn't", "wasnt" to "wasn't", "werent" to "weren't", "wouldnt" to "wouldn't", "couldnt" to "couldn't",
        "shouldnt" to "shouldn't", "havent" to "haven't", "hasnt" to "hasn't", "hadnt" to "hadn't", "arent" to "aren't", "aint" to "ain't", "youve" to "you've", "weve" to "we've", "theyve" to "they've", "youll" to "you'll",
        "theyll" to "they'll", "itll" to "it'll", "youd" to "you'd", "theyd" to "they'd", "lets" to "let's",
        // Duas palavras que chegam numa so.
        "nameis" to "name is", "itis" to "it is", "thisis" to "this is", "thatis" to "that is", "whatis" to "what is", "whereis" to "where is", "hereis" to "here is", "thereis" to "there is", "heis" to "he is", "sheis" to "she is", "youare" to "you are", "weare" to "we are",
        "theyare" to "they are", "ofthe" to "of the", "inthe" to "in the", "onthe" to "on the", "tothe" to "to the", "forthe" to "for the", "andthe" to "and the", "fromthe" to "from the", "withthe" to "with the", "atthe" to "at the", "isthe" to "is the", "isthis" to "is this",
        "isthat" to "is that", "myname" to "my name", "tobe" to "to be", "willbe" to "will be", "donot" to "do not", "areyou" to "are you", "doyou" to "do you", "didyou" to "did you", "canyou" to "can you", "willyou" to "will you", "toyou" to "to you", "foryou" to "for you",
        "withyou" to "with you", "forme" to "for me", "thankyou" to "thank you",
        // Pequenas demais para Spelling.
        "yov" to "you", "yuo" to "you", "tbe" to "the", "tne" to "the", "wbo" to "who", "wby" to "why", "hcr" to "her",
        // O "rn" que chega como "m".
        "mne" to "me", "moming" to "morning", "retum" to "return", "retumed" to "returned", "tum" to "turn", "tumed" to "turned", "tums" to "turns", "leam" to "learn", "leamed" to "learned",
        "bumed" to "burned", "wam" to "warn", "wamed" to "warned", "comer" to "corner", "etemal" to "eternal", "etemity" to "eternity", "intemet" to "internet", "concemed" to "concerned", "govemor" to "governor",
        "northem" to "northern", "southem" to "southern", "eastem" to "eastern", "westem" to "western", "pattem" to "pattern", "lantem" to "lantern", "tavem" to "tavern",
    )
    private val word = Regex("(?<![\\p{L}'’-])\\p{L}{2,8}(?![\\p{L}'’-])")

    private const val AFTER = "am|was|have|had|will|would|can|can't|could|couldn't|should|do|don't|did|didn't|know|knew|think|thought|want|wanted|need|never|always|just|said|swear|promise|heard|saw|love|hate|like|guess|mean|see|remember|understand|won't|really|already|also|only|still"
    private const val BEFORE = "before|when|if|that|what|and|but|because|since|until|where|how|why|did|do|am|will|should|could|while|than|then|all|everything"
    private val glued = Regex("(?<![\\p{L}'’-])i($AFTER)(?![\\p{L}-])", RegexOption.IGNORE_CASE)
    private val glue = Regex("(?<![\\p{L}'’-])($BEFORE)i(?![\\p{L}'’-])", RegexOption.IGNORE_CASE)

    // O "I" do comeco que o contorno do balao engoliu: "TS BEEN TEN YEARS". E o "a" grudado: "HOW DARE YOU LAYA HAND ON HER".
    private val beheaded = Regex("^([^\\p{L}\\p{N}]*)t['’]?s(?= (?:been|a|an|the|not|just|so|all|my|your|me|you|him|her|us|them|time|over|okay|ok|fine|too|no|only|really|about|like|gonna|going|almost|still|good|bad)(?!\\p{L}))", RegexOption.IGNORE_CASE)
    private val named = Regex("(?<=(?<![\\p{L}'’-])name)is(?=\\p{L})", RegexOption.IGNORE_CASE)
    private val lay = Regex("(?<=(?<![\\p{L}'’-])lay)a(?= (?:hand|finger)(?!\\p{L}))", RegexOption.IGNORE_CASE)

    // Uma palavra de cada vez, para dar enfase: "Best. Day. Ever."
    private val spaced = Regex("(?<!\\p{L})(best|worst)\\. (\\p{L}+)\\. (ever)(?!\\p{L})", RegexOption.IGNORE_CASE)

    // Reticencias de que o leitor so viu uma parte: "DAMN IT..", ".I SEE.". Um caminho de pasta e ".NET" ficam.
    private val dotted = Regex("(?<![./\\\\\\p{N}])\\.\\.(?![./\\\\\\p{N}])|^\\.(?=(?!NET\\b)\\p{Lu})")

    // Quem gagueja repete o comeco: "W-WAIT", "I-I'M", "Th-that".
    private val stutter = Regex("(?<![\\p{L}'’-])(\\p{L}{1,2})-(?:\\1-)*(?=\\1)", RegexOption.IGNORE_CASE)
    // O "O" lido como zero: "TO0 LATE", "N0BODY", "S0 WHAT". "0KB" e "H20" ficam.
    private val zero = Regex("(?<=\\p{L})0(?=\\p{L})|(?<=o)0(?!\\d)|(?<![\\p{L}\\d])0(?=(?:ne|nly|ut|ver|kay|urs?|thers?|pen)(?!\\p{L}))|(?<=(?<![\\p{L}\\d])[tnsgd])0(?= \\p{L})", RegexOption.IGNORE_CASE)
    // "6OOD MORNING", "5TOP", "1T'S": so nas palavras em que o numero nao pode ser numero.
    private val digit = Regex("(?<![\\p{L}\\d.,:-])(?:6(?=(?:ood|et|o|reat|ive|irls?|uys?|one|ot|od|onna|otta|uess)(?!\\p{L}))|5(?=(?:top|o|ee|he|he's|till|hould|orry|ome|omeone|omething|ure)(?!\\p{L}))|8(?=(?:oss|ut|ack|ecause|rother|efore|oth)(?!\\p{L}))|1(?=(?:['’](?:m|ll|ve|d)|t['’]s|sn['’]t)(?!\\p{L})))", RegexOption.IGNORE_CASE)
    private val letters = mapOf('6' to "G", '5' to "S", '8' to "B", '1' to "I")
    private val scream = Regex("\\p{L}*?(\\p{L})\\1{2,}\\p{L}*", RegexOption.IGNORE_CASE)
    private val again = Regex("(\\p{L})\\1{2,}", RegexOption.IGNORE_CASE)
    // "SSS-RANK", "World War III" e "AAA" nao sao gritos.
    private val quiet = Regex("[IVXLCDM]+|(\\p{L})\\1\\1", RegexOption.IGNORE_CASE)
    // O posto dos cacadores e uma letra maiuscula; em minuscula, "e-rank" virava "rank eletronico".
    private val rank = Regex("(?<![\\p{L}\\d'’-])([a-f]|s{1,3})-(?=(?:rank|class|grade|tier|level)(?:s|ed|er|ers)?(?!\\p{L}))", RegexOption.IGNORE_CASE)

    // O modelo aprendeu com aspas retas: com as curvas dos livros, ou com as simples dos livros ingleses, uma em cada cinco falas perdia a
    // que abre ou a que fecha. Na resposta elas voltam a ser curvas (LocalText.quotes).
    private val opened = Regex("(?<![\\p{L}\\p{N}])‘(?!(?:em|cause|til|tis|twas|bout|round|n)(?!\\p{L}))(?=[\\p{L}\\p{N}…—–.-])", RegexOption.IGNORE_CASE)
    private val closed = Regex("(?<=[,.!?…—–-])’(?![\\p{L}\\p{N}])")
    private val closing = Regex("(“[^“”]*[\\p{L}\\p{N}])’(?![\\p{L}\\p{N}])(?![^“]*”)")
    // A aspa que fecha, tao pequena, o leitor de texto as vezes nao ve: "'Great, he thought."
    private val unclosed = Regex("^([^\"'\\p{L}]*)([\"'])((?:[^\"']|'(?=\\p{L}))+[,!?]) ((?:he|she|I|they|we|the \\p{L}+|\\p{Lu}\\p{L}+) (?:thought|said|asked|whispered|muttered|shouted|cried|replied|answered|yelled|murmured|mumbled|added|called|screamed|sighed|snapped|growled|laughed|wondered|continued|exclaimed|explained|insisted|demanded|begged|warned)(?: \\p{L}+ly)?[.,!…]*)$")
    private val them = Regex("(?<![\\p{L}\\p{N}])['’‘]em(?!\\p{L})", RegexOption.IGNORE_CASE)

    private fun straight(text: String): String {
        if (text.none { it in "“”‘’" }) return text
        val double = if (text.any { it in "“”\"" }) text else closing.replace(closed.replace(opened.replace(text, "“"), "”"), "$1”")
        return double.replace('“', '"').replace('”', '"')
    }

    /** O que so parece ser mais de uma frase, e as reticencias lidas pela metade: visto antes de partir o texto em frases. */
    fun whole(text: String): String {
        val dots = if (".." in text || text.startsWith('.')) dotted.replace(text, "...") else text
        return if (". " in dots) spaced.replace(dots) { it.groupValues[1] + " " + it.groupValues[2].lowercase() + " " + it.groupValues[3].lowercase() } else dots
    }

    fun mend(text: String): String {
        val round = if ('0' in text) zero.replace(text) { val at = it.range.first; if (at > 0 && (text[at - 1].isLowerCase() || at + 1 < text.length && text[at + 1].isLowerCase())) "o" else "O" } else text
        val whole = if (round.any(letters::containsKey)) digit.replace(round) { letters.getValue(it.value[0]) } else round
        var t = word.replace(whole) { found -> lost[found.value.lowercase()]?.let { like(found.value, it) } ?: found.value }
        t = glued.replace(t) { "I " + it.groupValues[1] }
        t = glue.replace(t) { it.groupValues[1] + " I" }
        t = scream.replace(t) { if (quiet.matches(it.value)) it.value else again.replace(it.value) { letter -> letter.groupValues[1] } }
        t = lay.replace(t) { " " + it.value }
        t = named.replace(t) { " " + it.value + " " }
        t = beheaded.replace(t) { it.groupValues[1] + if (it.value.last() == 'S') "IT'S" else "It's" }
        t = Spelling.mend(t)
        t = straight(them.replace(t) { if (it.value.last() == 'M') "THEM" else "them" })
        if ('"' in t || '\'' in t) t = unclosed.replace(t, "$1$2$3$2 $4")
        return if ('-' in t) rank.replace(t) { it.value.uppercase() } else t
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
