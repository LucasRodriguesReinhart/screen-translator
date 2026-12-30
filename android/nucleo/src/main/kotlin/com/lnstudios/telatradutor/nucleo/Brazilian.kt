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

    // "comeste", "encontraras" (com acento), "pensavas": terminacoes que quase so o "tu" tem.
    private val past = Regex("^(?:\\p{L}{2,}(?:[aeií]stes?|[aei]rás)|\\p{L}{3,}avas)$", RegexOption.IGNORE_CASE)

    private fun letters(word: String) = word.trim { !it.isLetter() }

    fun judge(raw: String, previous: String): Fault {
        val word = letters(raw).lowercase()
        val before = letters(previous).lowercase()
        val hyphen = word.indexOf('-')
        val verb = if (hyphen > 0) word.substring(0, hyphen) else word
        // Depois de "me", "te" ou "lhe" so vem verbo: "nunca me derrotas", "o livro que me deste".
        if ((before == "me" || before == "te" || before == "lhe") && verb.length > 3 && (verb.endsWith("as") || verb.endsWith("es") || verb.endsWith("este"))) return Fault.Person
        return if (verb in BrazilianWords.present || verb !in BrazilianWords.notPast && past.matches(verb)) Fault.Person else Fault.None
    }

    /** Palavras que ficam entre o sujeito e o verbo ("voce [ja nao me] ligou"). */
    fun comesAfterSubject(word: String) = letters(word).lowercase() in BrazilianWords.between

    /** Frases curtas que sozinhas nao dizem o sentido ("Save", "HUH?"); null = traduzir. */
    fun phrase(english: String): String? {
        tally(english)?.let { return it }
        if (gauge.matches(english)) return english
        val start = english.indexOfFirst { it.isLetterOrDigit() }
        if (start < 0) return null
        val end = english.indexOfLast { it.isLetterOrDigit() } + 1
        val found = BrazilianWords.phrases[english.substring(start, end).replace('’', '\'').lowercase()] ?: return null
        val close = english.substring(end)
        // "Hã? O quê" ja traz a sua pergunta: so a do fim vem do original.
        return english.substring(0, start) + found + close
    }

    // "HP: 120/500", "LV. 45", "ATK +12, DEF +5": as siglas do jogo continuam como estao, que quem joga conhece.
    private val gauge = Regex("[^\\p{L}]*(?:(?:HP|MP|SP|EP|XP|EXP|Exp|ATK|DEF|STR|AGI|INT|VIT|DEX|LUK|WIS|LV|Lv|LVL|Lvl|DPS|CP|BP|FPS|PVP|PvP)(?!\\p{L})[^\\p{L}]*)+")

    private val counted = mapOf(
        "view" to "visualização visualizações", "subscriber" to "inscrito inscritos", "follower" to "seguidor seguidores", "like" to "curtida curtidas", "comment" to "comentário comentários",
        "post" to "publicação publicações", "share" to "compartilhamento compartilhamentos", "review" to "avaliação avaliações", "rating" to "avaliação avaliações", "member" to "membro membros",
        "vote" to "voto votos", "upvote" to "voto votos", "chapter" to "capítulo capítulos", "episode" to "episódio episódios", "read" to "leitura leituras", "repost" to "republicação republicações", "download" to "download downloads",
    )
    private val times = mapOf("second" to "segundo segundos", "minute" to "minuto minutos", "hour" to "hora horas", "day" to "dia dias", "week" to "semana semanas", "month" to "mês meses", "year" to "ano anos")
    private const val DOT = "\\s*[·•|]\\s*|\\s+"

    // "Max Rivera · 3.2M views · 2 days ago": o canal, quanta gente viu e quando. O leitor de texto as vezes perde os pontos do meio.
    private val tally = Regex("(?:(.{1,40}?)($DOT))??(?:(\\d[\\d.,]*)\\s?([KMB])?\\s(${counted.keys.joinToString("|")})s?)?(?:($DOT)?(\\d{1,3}|an?|one)\\s(${times.keys.joinToString("|")})s?\\sago)?", RegexOption.IGNORE_CASE)

    private fun tally(english: String): String? {
        if (english.length > 90 || english.none { it.isDigit() } && !english.endsWith("ago", ignoreCase = true)) return null
        val (name, first, number, scale, noun, second, age, unit) = tally.matchEntire(english)?.destructured ?: return null
        if (noun.isEmpty() && unit.isEmpty()) return null
        fun dotted(gap: String) = gap.isNotBlank()
        // "I have 3 comments" e uma frase: um nome sem ponto depois precisa parecer nome, e vir com as duas contas.
        if (name.isNotEmpty() && !dotted(first) && (noun.isEmpty() || unit.isEmpty() || name.split(' ').any { it.isNotEmpty() && it[0].isLowerCase() })) return null
        val out = StringBuilder(name)
        // O leitor de texto as vezes perde o espaco em volta deles tambem.
        fun between(gap: String) = " ${gap.trim().ifEmpty { "·" }} "
        if (name.isNotEmpty()) out.append(between(first))
        fun form(pair: String, one: Boolean) = pair.split(' ')[if (one) 0 else 1]
        if (noun.isNotEmpty()) {
            // Em ingles a virgula separa os milhares, e o ponto a parte menor que um.
            out.append(number.map { if (it == ',') '.' else if (it == '.') ',' else it }.joinToString(""))
            out.append(when (scale.uppercase()) { "K" -> " mil "; "M" -> " mi de "; "B" -> " bi de "; else -> " " })
            out.append(form(counted.getValue(noun.lowercase()), number == "1" && scale.isEmpty()))
            if (unit.isNotEmpty()) out.append(between(second))
        }
        if (unit.isNotEmpty()) {
            val one = age == "1" || !age[0].isDigit()
            val feminine = unit.lowercase() in setOf("hour", "week")
            out.append("há ").append(if (age[0].isDigit()) age else if (feminine) "uma" else "um").append(' ').append(form(times.getValue(unit.lowercase()), one))
        }
        return out.toString()
    }

    // "Escapámos": aqui, sem o acento. E antes de m e n o Brasil fecha a vogal: "-ónico", "-émico".
    private val spoken = Regex("(?<=\\p{L})ámos(?![\\p{L}\\d_-])", RegexOption.IGNORE_CASE)
    private val open = Regex("(?<=\\p{L})[óé](?=(?:mi|ni)(?:c[oa]s?|cas?mente|o|a|os|as)(?![\\p{L}\\d_]))", RegexOption.IGNORE_CASE)

    // "esta a fazer" -> "esta fazendo". So depois de "estar" e dos parecidos: "comecou a fazer" e igual nos dois lugares, e em "esta a
    // mulher" nao ha verbo.
    private val doing = Regex(
        "(?<![\\p{L}\\d_])(estou|está|estás|estamos|estão|estava|estavam|estávamos|esteve|estiveram|estive|estar|estaria|estariam|estará|estarão|esteja|estejam|estivesse|estivessem|estiver|estiverem|fico|fica|ficam|ficamos|ficou|ficaram|fiquei|ficava|ficavam|ficar|ficará|fique|morreu|morreram|anda|andam|andei|andou|andava|andavam)" +
            "( não| ainda| sempre| só| já| apenas| agora| também)? a (?!(?:mulher|colher|par|líder|repórter|qualquer|caráter|militar|titular|popular|familiar|suéter|chanceler|pôster|bar)(?![\\p{L}\\d_]))(?=\\p{L}+(?:[aei]r|p[oô]r)(?![\\p{L}\\d_]))(\\p{L}+)(ar|er|ir|or|ôr)(-se|-me|-lo|-la|-los|-las|-lhe|-nos)?(?![\\p{L}\\d_])",
        RegexOption.IGNORE_CASE)

    // "vou-te mostrar" -> "vou te mostrar": o pronome fica junto do segundo verbo.
    private val helped = Regex(
        "(?<![\\p{L}\\d_])(vou|vai|vamos|vão|ia|iam|quero|quer|queremos|querem|queria|queriam|posso|pode|podemos|podem|podia|podiam|poderia|poderiam|devo|deve|devemos|devem|devia|deveria|deveriam|tento|tentou|tentei|estou|está|estamos|estão|estava|estavam|venho|veio|vim)" +
            "-(me|te|se|lhe|lhes|nos)(?= \\p{L}+(?:ar|er|ir|or|ôr|ndo)(?![\\p{L}\\d_]))",
        RegexOption.IGNORE_CASE)

    // "o meu pai deu-me" -> "o meu pai me deu". No comeco da frase o portugues escrito mantem ("Chama-me"), menos com "te":
    // "Amo-te", "Procurei-te", e com "me" depois de "Sinto", "Lembro", "Chamo".
    private val after = Regex("(\\p{L}+) (\\p{L}{2,})-(me|te|se|lhe|lhes|nos)(?![\\p{L}\\d_])|(?<![\\p{L}\\-])(\\p{L}+(?:o|i|u|am|em|ia|ava|amos|emos|imos))-(te)(?![\\p{L}\\d_])|(?<![\\p{L}\\-])(?!v(?:ou|ai)-)(\\p{L}+[oiu])-(me)(?![\\p{L}\\d_])", RegexOption.IGNORE_CASE)

    private val known = Regex("(?<![\\p{L}-])(?:" + BrazilianWords.words.keys.sortedByDescending { it.length }.joinToString("|") { Regex.escape(it) } + ")(?![\\p{L}-])", RegexOption.IGNORE_CASE)

    // "Porque nao me ligou?" -> "Por que": aqui a pergunta se escreve separado.
    private val why = Regex("(^|[.!?…]\\s+|[\"“‘(¿-]\\s*|(?<![\\p{L}])(?:e|mas|então),?\\s+)(porque|Porque|PORQUE)(?![\\p{L}\\d_])(?=[^.!?…]*\\?)")

    // "letter" que nao fala de escrita e a do correio, e o tradutor as vezes escolhe a do alfabeto ("Onde esta a letra?").
    private val mail = Regex("\\bletters?\\b", RegexOption.IGNORE_CASE)

    // Com uma destas na frase, vale a escolha do tradutor.
    private val writing = Regex(
        "\\b(?:alphabet|capitals?|uppercase|lowercase|small|block|big|huge|tall|first|last|initials?|spell\\w*|words?|lyrics?|fonts?|print\\w*|typ(?:e|ed|es|ing)|characters?|vowels?|consonants?|handwriting|numbers?|digits?|passwords?|codes?|names?|symbols?|carved|engraved|gold|golden|neon|signs?)\\b|to the letter|(?-i:etters? [\"“'‘]?[A-HJ-Z]\\b)",
        RegexOption.IGNORE_CASE)
    private val letra = Regex("(?<![\\p{L}\\d_])letra(s?)(?![\\p{L}\\d_])", RegexOption.IGNORE_CASE)

    /**
     * Palavras que so o ingles diz se servem: o que ele tem de ter, o que nao pode ter, e a troca. "This guy" vira "este tipo" em Portugal,
     * e "behind you", "atras de si".
     */
    private class Meant(has: String, not: String?, from: String, val to: String) {
        val has = Regex(has, RegexOption.IGNORE_CASE)
        val not = not?.let { Regex(it, RegexOption.IGNORE_CASE) }
        val from = Regex("(?<![\\p{L}\\d_])(?:$from)(?![\\p{L}\\d_])", RegexOption.IGNORE_CASE)
    }
    private val meant = listOf(
        Meant("\\bguys?\\b", "\\b(?:types?|kinds?|sorts?)\\b", "tipo(s?)", "cara$1"),
        Meant("\\b(?:behind|for|to|by|about|with|near|against|from|of|on|in|before|around|at|without|than) you\\b", "sel(?:f|ves)\\b", "(atrás de|diante de|perto de|longe de|em volta de|dentro de|para|por|contra|sobre|em|de|entre|sem) (?:si|ti)", "$1 você"),
        Meant("\\byours?\\b", null, "t(eus?|uas?)", "s$1"),
        Meant("\\b(?:places?|spots?|sites?|\\w*where)\\b", "\\b(?:farms?|ranch|country)\\b", "sítio", "lugar"),
        Meant("\\blaptops?\\b", null, "(?:computador )?portátil", "notebook"),
        Meant("\\bwith you\\b", "\\b(?:can|could|manage|able)\\b", "consigo", "com você"),
        Meant("\\byou", null, "é melhor (\\p{L}+[aeiô]r)es", "é melhor você $1"),
        Meant("\\b(?:god)?damn", "fuck", "porra", "droga"),
        Meant("\\byou\\b", "\\byou(?:'re| are)\\b", "(?<=^|[.!?…] |, )você (idiota|imbecil|estúpido|bastardo|desgraçado|maldito|canalha|covarde|tolo|monstro|verme|miserável|cretino|otário|babaca|traidor|mentiroso|pirralho|demônio|lixo|patife|inútil)(?=\\s*[!.…,?]|$)", "seu $1"),
        Meant("\\bsongs?\\b", null, "canção", "música"),
        Meant("\\bsongs?\\b", null, "canções", "músicas"),
        Meant("\\bconcerts?\\b", "\\b(?:orchestra|symphon\\w*|classical|philharmonic|piano|violin|opera|compos\\w*|conduct\\w*)\\b", "concerto(s?)", "show$1"),
        Meant("\\bcute", null, "gir([oa]s?)", "fof$1"),
        Meant("\\b(?:screwed|doomed|trouble)\\b", null, "tramad([oa]s?)", "ferrad$1"),
        Meant("\\bdark fantas", null, "fantasia(s?) escuras?", "fantasia$1 sombria$1"),
        Meant("\\b(?:catch|catching|caught|got|get|took|picked)\\b", "\\b(?:beat|beaten|hit|slap\\w*|punch\\w*)\\b", "apanh(ei|e|em|es|emos)", "pegu$1"),
        Meant("\\b(?:catch|catching|caught|got|get|took|picked)\\b", "\\b(?:beat|beaten|hit|slap\\w*|punch\\w*)\\b", "apanh(ou|ar|aram|a|am|o|ando|ava|avam|amos)", "peg$1"),
        Meant("\\b(?:catch|catching|caught|got|get|took|picked)\\b", "\\b(?:beat|beaten|hit|slap\\w*|punch\\w*)\\b", "apanhad([oa]s?)", "peg$1"),
        Meant("\\bold times", null, "para (?:o bem d)?os velhos tempos", "pelos velhos tempos"),
        Meant("\\battributes\\b", null, "estatutos", "atributos"),
        Meant("(?-i:\\bGOAT\\b)", null, "(?:bode|cabra)", "melhor de todos"),
        Meant("\\bas far as i know\\b", null, "tanto quanto (?:eu )?sei,?", "até onde eu sei,"),
        Meant("^\\W*come on\\b", null, "(?<=^|[.!?…] )vá lá(?=[,!.])", "vamos"),
        Meant("\\bi(?:'ve| have| was)(?: been)? reborn\\b", null, "(?:eu )?renascido", "renasci"),
        Meant("^\\W*apologi[sz]e\\b", null, "peço desculpas", "peça desculpas"),
        Meant("\\babout to\\b", null, "quase para(?= \\p{L}+r\\b)", "prestes a"),
        Meant("\\b(?:art|artwork|animation|graphics|drawings?|colou?rs|skills?|view|song|soundtrack|fights?|plot)\\b.*\\binsane\\b", null, "louc[oa]", "incrível"),
        Meant("\\b(?:art|artwork|animation|graphics|drawings?|colou?rs|skills?|view|song|soundtrack|fights?|plot)\\b.*\\binsane\\b", null, "louc[oa]s", "incríveis"),
        Meant("\\bdriver.?s? licen[cs]e", null, "carta de condução", "carteira de motorista"),
        Meant("\\bdriver.?s? licen[cs]es", null, "cartas de condução", "carteiras de motorista"),
        Meant("\\blandlord\\b", null, "senhorio", "proprietário"),
        Meant("\\blandlords\\b", null, "senhorios", "proprietários"),
        Meant("\\brent\\b", null, "a renda", "o aluguel"),
        Meant("\\brent\\b", null, "da renda", "do aluguel"),
        Meant("\\brent\\b", null, "na renda", "no aluguel"),
        Meant("\\brent\\b", null, "renda", "aluguel"),
        Meant("\\b(?:breach\\w*|castle|city|town|fortress|siege|enem(?:y|ies)|army|gates?)\\b.*\\bwalls\\b|\\bwalls of the (?:castle|city|town|fortress)\\b", null, "(as|das|nas|pelas) paredes", "$1 muralhas"),
        Meant("^\\W*kneel\\b", null, "ajoelha-se", "ajoelhe-se"),
        Meant("\\b(?:handle|handling|deal|dealing|take care|taking care|leave)\\b", null, "trat((?:o|a|e|ar|arei|amos|aremos) d(?:isso|isto|ele|ela|eles|elas|o resto))", "cuid$1"),
        Meant("\\bdad jokes?\\b", null, "piada(s?) d[eo] pa(?:i|pai)", "piada$1 de tiozão"),
        Meant("(?-i:\\bHP\\b)", "\\b(?:engine|motor|car|truck|horse\\w*|torque|turbo)\\b", "CVs?", "HP"),
        Meant("(?-i:\\bMP\\b)", "\\b(?:parliament|minister|elect\\w*|vot\\w*|labour|tory|constituency)\\b", "deputad[oa]", "MP"),
        Meant("\\b(?:choose|select|pick|change|changed|hidden|rare|unique|legendary|combat|magic|job|starting|secret)\\b.*\\bclass\\b", "\\b(?:students?|teachers?|school|homeroom|transfer\\w*)\\b", "turma", "classe"),
        Meant("\\bforg[eo]t\\w* that\\b", null, "(esquec\\p{L}+) naquele", "$1 aquele"),
        Meant("\\bforg[eo]t\\w* that\\b", null, "(esquec\\p{L}+) naquela", "$1 aquela"),
        Meant("\\bturn(?:s|ed)? (?:slowly|around and around)\\b", null, "vir(ou|a|am|aram)(?= (?:lentamente|devagar))", "gir$1"),
        Meant("\\b(?:bridge|building|roof|wall|tower|house|ceiling|tunnel|cave|floor|mine|stage|dam|scaffolding|castle|gate|stairs|economy|market)s? (?:has |have |had |just |suddenly |finally )*collapsed\\b", null, "desmai(ou|aram)", "desab$1"),
        Meant("\\buntil smooth\\b", null, "(?<=até (?:ficar|que fique) )suave", "homogêneo"),
        Meant("\\banswer(?:s|ed)? (?:him|her)\\b", null, "[oa] (respond\\p{L}+)", "lhe $1"),
        Meant("\\bcall me (?-i:[A-Z]\\p{L})", null, "(?:me cham[ae]|cham[ae]-me|chama)(?: de)?(?= \\p{L})", "me chame de"),
        Meant("\\bcall me (?:the |(?-i:[A-Z]\\p{L}))", null, "(?:me chamam|chamam-me)(?: de)?(?= \\p{L})", "me chamam de"),
        Meant("\\bsunset|\\bdusk\\b", null, "pôr-do-sol", "pôr do sol"),
        // "Porquê patins?" e de Portugal: aqui se separa.
        Meant("\\bwhy\\b", null, "por ?que é que", "por que"),
        Meant("\\bwhy\\b", null, "(?<!(?<!\\p{L})(?:o|um|do|no|ao|meu|seu|pelo) )porquê(?= \\p{L})", "por que"),
        Meant("\\bwhy\\b", null, "(?<!(?<!\\p{L})(?:o|um|do|no|ao|meu|seu|pelo) )porquê", "por quê"),
        // No Brasil, quem se fere se machuca; magoar e com palavras.
        Meant("\\b(?:hurts?|injured)\\b", "\\b(?:feelings?|hearts?|words?|love[ds]?|sorry|upset|betray\\w*)\\b", "mago(ou|ar|am|aram|ei|ado|ada|ados|adas|a)", "machuc$1"),
        Meant("\\b(?:hurts?|injured)\\b", "\\b(?:feelings?|hearts?|words?|love[ds]?|sorry|upset|betray\\w*)\\b", "mago(em?)", "machuqu$1"),
        Meant("\\bshrug", null, "encolheu (?:as mãos|os ombros)", "deu de ombros"),
        Meant("\\bshrug", null, "encolhi (?:as mãos|os ombros)", "dei de ombros"),
        Meant("\\bgrit", null, "(?:arrastou|apertou|rangeu) os dentes", "cerrou os dentes"),
        Meant("\\bheart sank\\b", null, "coração afundou", "coração apertou"),
        Meant("^\\W*edited (?:about )?\\w+ \\w+ ago", null, "edição de (\\d+ \\p{L}+) atrás", "editado há $1"),
        Meant("\\bupvotes?\\b", null, "voto ascendente", "voto positivo"),
        Meant("\\bupvotes?\\b", null, "votos ascendentes", "votos positivos"),
        Meant("\\b(?:all over|everywhere|anywhere)\\b", null, "(?:por|em) todo o lado", "em toda parte"),
        Meant("\\bcameras?\\b", null, "câmara(s?)", "câmera$1"),
        Meant("\\bcosts (?:an?|too|so|over|about|more|less|[\$€£\\d])", null, "custou|custo(?= muito| um)", "custa"),
        Meant("\\bkidnap", null, "rapt(ad[oa]s?|ar|aram|aria|ou|o|ando|em|e)", "sequestr$1"),
        Meant("\\b(?:an?|that|this) (?:\\p{L}+ )?slime\\b|\\bslimes\\b", null, "lodo(s?)", "slime$1"),
        Meant("^\\W*hold to \\p{L}", null, "segura para", "segure para"),
        Meant("^\\W*(?:the )?whispering \\p{L}+\\W*\$|\\bthe whispering \\p{L}", null, "(?<=s )sussurrando", "sussurrantes"),
        Meant("^\\W*(?:the )?whispering \\p{L}+\\W*\$|\\bthe whispering \\p{L}", null, "sussurrando", "sussurrante"),
        Meant("\\bburning (?:village|city|town|house|building|forest|castle|palace|ship)", null, "(vila|aldeia|cidade|casa|floresta) queimada", "$1 em chamas"),
        Meant("\\bburning (?:village|city|town|house|building|forest|castle|palace|ship)", null, "(vilarejo|prédio|edifício|castelo|palácio|navio) queimado", "$1 em chamas"),
        Meant("\\bsix[- ]figures?\\b", null, "seis figuras", "seis dígitos"),
        Meant("\\bred flag\\b", "\\b(?:wav|hoist|rais|fly)", "uma bandeira vermelha", "um sinal de alerta"),
        Meant("\\bred flags\\b", "\\b(?:wav|hoist|rais|fly)", "(tant|muit|quant|vári)as bandeiras vermelhas", "$1os sinais de alerta"),
        Meant("\\bred flags\\b", "\\b(?:wav|hoist|rais|fly)", "as bandeiras vermelhas", "os sinais de alerta"),
        Meant("\\bred flags\\b", "\\b(?:wav|hoist|rais|fly)", "bandeiras vermelhas", "sinais de alerta"),
        Meant("\\bdeserve[sd]? better\\W*$", null, "(merec\\p{L}+) melhor", "$1 coisa melhor"),
        // Prosa de livro.
        Meant("\\bcreak", null, "rabuginho|rangido alto|estalido", "rangido"),
        Meant("\\bstomach (?:growl|rumbl)", null, "murmurou|cresceu|rosnou|resmungou|trovejou|rugiu|retumbou", "roncou"),
        Meant("\\bwhistl(?:ed|es|ing)\\b", "\\b(?:referee|train|kettle|ref|cop|police)", "apitou", "assobiou"),
        Meant("\\braining\\b", null, "chovendo (muito )?(?:duro|difícil)", "chovendo $1forte"),
        Meant("\\bheld? back an? ", null, "prendeu uma? (sorriso|riso|risada|grito|resposta)", "segurou o $1"),
        Meant("\\bcold sweat\\b", null, "(?:com|em|de) um suor frio|num suor frio|com suor frio|em suor frio", "suando frio"),
        Meant("\\bclock (?:struck|strikes|strike)\\b", null, "atingiu (?:a|à) meia-noite", "bateu meia-noite"),
        Meant("\\bclock (?:struck|strikes|strike)\\b", null, "atingiu", "bateu"),
        Meant("\\blook(?:ed|s|ing)? up from\\b", null, "olhou para cima(?= d\\p{L})", "levantou os olhos"),
        Meant("\\blook(?:ed|s|ing)? up from\\b", null, "olhei para cima(?= d\\p{L})", "levantei os olhos"),
        Meant("\\blook(?:ed|s|ing)? up from\\b", null, "olhando para cima(?= d\\p{L})", "levantando os olhos"),
        Meant("\\bran (?:a|his|her|my|your|their) (?:hand|fingers|hands) through\\b", null, "(corr(?:eu|i)) (?:uma mão|a mão|as mãos|os dedos|uma das mãos)", "passou a mão"),
        Meant("\\bl(?:ean|ay|ie)\\p{L}* against\\b", null, "inclin(\\p{L}+)(?= contra [ao]s? )", "encost$1"),
        Meant("\\bl(?:ean|ay|ie)\\p{L}* against\\b", null, "(?<=encost\\p{L}{1,5} )contra ([ao]s?)", "n$1"),
        Meant("\\bsmirk(?:ed|s|ing)?\\b", null, "(sorri(?:u|a|ndo|)|sorriso)(?! de lado| irônic\\p{L}+| malicios\\p{L}+)", "$1 de lado"),
        Meant("[\"”'’,] (?:\\p{L}+ )?snapped\\b", null, "quebr(?:ou|ei)|estalou|estalei", "retrucou"),
        Meant("\\bnodded\\b", null, "acen(?:ou|ava)(?! com| para)", "assentiu"),
        Meant("\\bnothing (?:would|will|is|was) (?:ever )?(?:be|going to be) the same\\b", null, "nada (seria|será|vai ser) o mesmo(?: de novo| novamente| outra vez| nunca mais)?", "nada mais $1 como antes"),
        Meant("\\b(?:down|across|over|in|into|on) (?:my|your|his|her) face\\b", null, "pela cara", "pelo rosto"),
        Meant("\\b(?:down|across|over|in|into|on) (?:my|your|his|her) face\\b", null, "pela (minha|sua) cara", "pelo rosto"),
        Meant("\\bfist\\b|\\bteeth\\b|\\bjaw\\b", null, "se apertou", "se contraiu"),
        Meant("[!?][\"”'’] (?:\\p{L}+ ){1,2}cried\\b", null, "chorou", "gritou"),
        Meant("[!?][\"”'’] (?:\\p{L}+ ){1,2}cried\\b", null, "chorei", "gritei"),
        Meant("^\\W*get out\\b", null, "saca", "sai daqui"),
        Meant("\\blights? (?:\\p{L}+ )?flicker", null, "cintil(ou|ava|avam|aram|ando)", "pisc$1"),
        Meant("\\bshut up\\b", null, "calha a boca", "cala a boca"),
        Meant("\\bnod", null, "acenau", "acenou"),
        Meant("\\bkn(?:elt|eel)", null, "ajoelh(?:eu|iu)", "ajoelhou"),
        Meant("^\\W*liar\\b", null, "mentiro|liar", "mentiroso"),
        Meant("\\bdisgrace\\b", null, "desgraça", "vergonha"),
        Meant("\\bmana stones?\\b", null, "pedra(s?) mana", "pedra$1 de mana"),
        Meant("\\bi underestimated\\b", null, "subestimo", "subestimei"),
        Meant("(?:\\bis|['’]s) losing\\b", null, "perde", "está perdendo"),
        Meant("\\bon (?:my|your|his|her) face\\b", null, "na cara", "no rosto"),
        Meant("\\brelief\\b", null, "(suspir\\p{L}+) com alívio", "$1 de alívio"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obter(em|mos|ei|á|ão|ia|iam|íamos)?", "conseguir$1"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtém", "consegue"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtêm", "conseguem"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtenho", "consigo"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtemos", "conseguimos"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtenha(m|mos)?", "consiga$1"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtiver(em|mos)?", "conseguir$1"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obteve", "conseguiu"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtive", "consegui"),
        Meant("\\bg[eo]t(?:s|ting)?\\b", "\\b(?:obtain|acquir|gain|earn)", "obtê(?=-l)", "consegui"),
        Meant("\\b(?:over|right) there\\b", "\\b(?:arriv|c[ao]me|g[eo]t|made it|reach)", "chegou(?: lá| mesmo| ali)?", "está ali"),
        Meant("\\b(?:over|right) there\\b", "\\b(?:arriv|c[ao]me|g[eo]t|made it|reach)", "chegaram(?: lá| mesmo| ali)?", "estão ali"),
        Meant("\\b(?:thousands?|hundreds?|dozens?|two|three|four|five|six|ten|many|several|both|everyone|everything)\\b[^.!?]*\\bat once\\b", null, "imediatamente", "de uma vez"),
        // O "nao" que se perdeu no caminho: "I don't think declining is an option" saia "Acho que diminuir e uma opcao".
        Meant("\\bi (?:don['’]?t|do not) (?:think|believe|suppose)\\b", null, "(?<!não )acho que(?![^.!?]*(?<!\\p{L})(?:não|nunca|jamais|nada|ninguém|nem|nenhum|nenhuma)(?!\\p{L}))", "não acho que"),
        Meant("\\bi (?:don['’]?t|do not) think \\p{L}+ing is\\b", null, "acho que não (\\p{L}+[aei]r) é", "acho que $1 não é"),
        Meant("\\b(?:any|no)where\\b", null, "lado (nenhum|algum)", "lugar $1"),
        Meant("(?:is|['’]s) not right\\b|\\b(?:is|ai)n['’]t right\\b", null, "não é correto", "não está certo"),
        Meant("\\bhighness\\b", null, "(?:a )?(?:sua|vossa) alta", "Alteza"),
        Meant("\\byou\\b", "\\b(?:you (?:all|two|guys|both|people|three)|(?:all|both|one|some|each|none|most) of you|everyone|everybody|guys|people|folks|boys|girls|kids|children|gentlemen|ladies|unto|ye)\\b", "(\\p{L}+)-vos", "$1-te"),
        Meant("\\byou\\b", "\\b(?:you (?:all|two|guys|both|people|three)|(?:all|both|one|some|each|none|most) of you|everyone|everybody|guys|people|folks|boys|girls|kids|children|gentlemen|ladies|unto|ye)\\b", "vos", "te"),
    )

    // "proteger-te-ei" -> "vou te proteger", "encontra-lo-emos" -> "vamos encontra-lo", "dar-lhe-ia" -> "lhe daria".
    private val middle = Regex("(?<![\\p{L}\\d_])(\\p{L}+)-(me|te|se|lhe|lhes|nos|lo|la|los|las)-(ei|ás|á|emos|ão|ia|ias|íamos|iam)(?![\\p{L}-])", RegexOption.IGNORE_CASE)

    private fun straight(verb: String, who: String, end: String): String {
        val direct = who in setOf("lo", "la", "los", "las")
        if (end[0] == 'i' || end[0] == 'í') return when {
            // "encontra-lo-ia": sem o verbo inteiro, fica "ia encontra-lo".
            direct -> (if (end == "íamos" || end == "iam") end else "ia") + " $verb-$who"
            else -> "$who $verb" + if (end == "ias") "ia" else end
        }
        val will = when (end) { "ei" -> "vou"; "emos" -> "vamos"; "ão" -> "vão"; else -> "vai" }
        return if (direct) "$will $verb-$who" else "$will $who $verb"
    }

    // "nao me consigo dar bem" -> "nao consigo me dar bem", "que me estou apaixonando" -> "que estou me apaixonando".
    private val early = Regex(
        "(?<![\\p{L}\\d_-])(me|te|lhe|nos) (?:(estou|está|estamos|estão|estava|estavam|estive|esteve)(?= \\p{L}+ndo(?![\\p{L}\\d_]))|(vou|vai|vamos|vão|consigo|consegue|conseguimos|conseguem|conseguia|conseguiu|consegui|quero|quer|queremos|querem|queria)(?= \\p{L}+[aeiô]r(?![\\p{L}\\d_]))|(tem|têm|tenho|temos|tinha|tinham)(?= (?:\\p{L}+[aiíu]do|visto|dito|feito|posto|escrito|aberto)(?![\\p{L}\\d_])))|(?<![\\p{L}\\d_-])(me|te|lhe|nos) (posso|pode|podemos|podem|podia|podiam|poderia|devo|deve|devemos|devem|devia|deveria)(?= \\p{L}+[aeiô]r(?![\\p{L}\\d_]))",
        RegexOption.IGNORE_CASE)

    // "Nao me deixes!" -> "Nao me deixe!", "Nao te mexas" -> "Nao se mexa". So quando o ingles tambem e uma ordem.
    private val forbidding = Regex("^\\W*(?:\\w+, |(?:please|hey|no|oh|now|so|and|but|well|then|just|or),? )*(?:don['’]?t|do not|never)(?! (?:i|we|you|they|he|she)\\b)\\b", RegexOption.IGNORE_CASE)
    private val forbidden = Regex("(?<![\\p{L}\\d_])((?:não|nunca)(?: mais)?) (?:(me|te|se|lhe|nos|o|a) )?(?!(?:apenas|antes|mas|nas|das|as|elas|essas|estas|outras|todas|pessoas|coisas|minhas|suas|nossas|esses|estes|eles)(?![\\p{L}\\d_]))(\\p{L}*[aeáê])s(?![\\p{L}\\d_-])", RegexOption.IGNORE_CASE)

    fun forbids(english: String) = forbidding.containsMatchIn(english)
    fun isForbidding(answer: String) = forbidden.containsMatchIn(answer)
    private fun politely(match: MatchResult): String {
        val (no, who, verb) = match.destructured
        val self = if (who.equals("te", ignoreCase = true)) cased(who, "se") else who
        return no + " " + (if (self.isEmpty()) "" else "$self ") + verb
    }

    // "tenho de ir" -> "tenho que ir"; "preciso de lhe dizer" -> "preciso lhe dizer".
    private val must = Regex(
        "(?<![\\p{L}\\d_])(tenho|tens|tem|temos|têm|tinha|tinham|tínhamos|tive|teve|tiveram|terei|terá|teremos|terão|teria|teriam|tenha|tenham) de (?=(?:(?:me|te|se|lhe|lhes|nos|o|a) )?\\p{L}+[aeiô]r(?:-\\p{L}+)?(?![\\p{L}\\d_]))",
        RegexOption.IGNORE_CASE)
    private val need = Regex(
        "(?<![\\p{L}\\d_])(precis(?:o|a|amos|am|ava|avam|ei|ou|aria|ariam|ar)) de (?=(?:(?:me|te|se|lhe|lhes|nos|o|a) )?\\p{L}{2,}[aeiô]r(?:-\\p{L}+)?(?![\\p{L}\\d_]))(?!\\p{L}*(?:lugar|mulher|colher|dólar|açúcar|celular|lazer|prazer|poder|líder|par|lar|ar|bar|mar)(?![\\p{L}\\d_]))",
        RegexOption.IGNORE_CASE)

    // "um cacador de S-rank": aqui se diz "de rank S".
    private val rank = Regex("(?<![\\p{L}\\d-])([A-FS]{1,3}\\+?)-(rank|class)(?![\\p{L}\\d-])", RegexOption.IGNORE_CASE)

    // "O herói mais fraca": as duas palavras ficam longe demais para o modelo pequeno.
    private const val ADJECTIVES = "frac|rápid|lent|bonit|lind|fei|ric|poderos|perigos|famos|corajos|velh|nov|antig|temid|odiad|procurad|sortud|estranh|patétic"
    private val weakest = Regex("(?<!\\p{L})((?:herói|homem|rapaz|menino|garoto|rei|príncipe|caçador|jogador|mago|guerreiro|cavaleiro|lutador|soldado|mestre|aluno|vilão|monstro|demônio|dragão|personagem|cara|filho|irmão) mais (?:$ADJECTIVES))a(?!\\p{L})", RegexOption.IGNORE_CASE)
    private val weakestShe = Regex("(?<!\\p{L})((?:heroína|mulher|moça|menina|garota|rainha|princesa|caçadora|jogadora|maga|guerreira|lutadora|mestra|aluna|vilã|filha|irmã) mais (?:$ADJECTIVES))o(?!\\p{L})", RegexOption.IGNORE_CASE)

    // Em Portugal, "a sanduíche"; no Brasil, "o".
    private val sandwich = Regex("(?<!\\p{L})(uma|a|da|na|pela|esta|essa|aquela|desta|dessa|nesta|nessa|minha|sua|nossa|outra|umas|as|das|nas|minhas|suas)((?: (?:minha|sua|nossa|outra|boa|bela|pequena|nova|última|primeira))*) (sanduíches?)(?!\\p{L})", RegexOption.IGNORE_CASE)
    private val masculine = mapOf(
        "uma" to "um", "a" to "o", "da" to "do", "na" to "no", "pela" to "pelo", "esta" to "este", "essa" to "esse", "aquela" to "aquele", "desta" to "deste", "dessa" to "desse",
        "nesta" to "neste", "nessa" to "nesse", "minha" to "meu", "sua" to "seu", "nossa" to "nosso", "outra" to "outro", "umas" to "uns", "as" to "os", "das" to "dos", "nas" to "nos",
        "minhas" to "meus", "suas" to "seus", "boa" to "bom", "bela" to "belo", "pequena" to "pequeno", "nova" to "novo", "última" to "último", "primeira" to "primeiro",
    )

    // "maneira de o preparar" -> "de prepara-lo". Com um nome depois seria "do mar", "do jantar".
    private val before = Regex(
        "(?<![\\p{L}\\d_])(de|por|em) (o|a|os|as) (?!(?:mar|ar|lar|par|bar|ser|jantar|lugar|olhar|colar|celular|açúcar|militar|luar|pilar|altar|exemplar|mulher|colher|poder|prazer|dever|amanhecer|anoitecer|entardecer|líder|repórter|popular|familiar|titular|qualquer|caráter|chanceler|radar|hambúrguer|dólar)(?!\\p{L}))(\\p{L}+)(ar|er|ir)(?![\\p{L}\\d_-])",
        RegexOption.IGNORE_CASE)

    // O vocabulario do tradutor nao tem "ª" nem "º": "2a temporada".
    private val ordinal = Regex("(?<![\\p{L}\\d.,:-])(\\d{1,3})([aoAO])(?= \\p{Ll})")

    // "the best decision ever": em Portugal, "a melhor de sempre".
    private val ever = Regex("\\bever\\b", RegexOption.IGNORE_CASE)
    // "Best day ever!" e da vida de quem fala; um filme, um jogo, um recorde sao mesmo de todos os tempos.
    private val lived = Regex("\\b(?:best|worst|happiest|scariest|craziest|weirdest) (?:decision|day|night|week|weekend|birthday|christmas|date|trip|vacation|holiday|gift|present|idea|mistake|feeling|surprise|purchase|meal|dinner|breakfast|lunch|nap|sleep|hug|kiss|summer|winter|party|coffee|investment)s? ever\\b(?! (?:in|of) (?:history|the world|all time)\\b)", RegexOption.IGNORE_CASE)
    private val always = Regex("(?<![\\p{L}\\d_])de sempre(?![\\p{L}\\d_])", RegexOption.IGNORE_CASE)

    fun fix(answer: String, english: String = ""): String {
        var said = if (mail.containsMatchIn(english) && !writing.containsMatchIn(english)) letra.replace(answer) { cased(it.value, "carta" + it.groupValues[1].lowercase()) } else answer
        // "...And that": o tradutor afastava as reticencias da palavra.
        if (said.startsWith("... ") && english.startsWith("...") && !english.startsWith("... ")) said = "..." + said.drop(4)
        for (word in meant) if (word.has.containsMatchIn(english) && word.not?.containsMatchIn(english) != true) said = word.from.replace(said) { cased(it.value, word.to.replace("$1", it.groupValues.getOrElse(1) { "" })) }
        said = middle.replace(said) { cased(it.value, straight(it.groupValues[1].lowercase(), it.groupValues[2].lowercase(), it.groupValues[3].lowercase())) }
        if (forbids(english)) said = forbidden.replace(said, ::politely)
        var text = why.replace(said) { it.groupValues[1] + when (it.groupValues[2]) { "PORQUE" -> "POR QUE"; "Porque" -> "Por que"; else -> "por que" } }
        text = known.replace(text) { cased(it.value, BrazilianWords.words.getValue(it.value.lowercase())) }
        text = rank.replace(text) { cased(it.groupValues[2], if (it.groupValues[2].equals("class", ignoreCase = true)) "classe" else "rank") + " " + it.groupValues[1] }
        if (ever.containsMatchIn(english)) text = always.replace(text) { cased(it.value, if (lived.containsMatchIn(english)) "da vida" else "de todos os tempos") }
        text = spoken.replace(text) { cased(it.value, "amos") }
        text = open.replace(text) { when (it.value) { "ó" -> "ô"; "é" -> "ê"; "Ó" -> "Ô"; else -> "Ê" } }
        text = doing.replace(text) {
            val (be, adverb, verb, end, pronoun) = it.destructured
            val gerund = when (end.lowercase()[0]) { 'a' -> "ando"; 'e' -> "endo"; 'i' -> "indo"; else -> "ondo" }
            // "a ve-lo" ja perdeu o r e nao casa; "a chamar-se" vira "se chamando".
            val before = if (pronoun.lowercase() in setOf("-se", "-me", "-lhe", "-nos")) pronoun.drop(1) + " " else ""
            be + adverb + " " + before + verb + (if (verb.last().isUpperCase()) gerund.uppercase() else gerund) + (if (before.isEmpty()) pronoun else "")
        }
        text = helped.replace(text, "$1 $2")
        text = early.replace(text) { it.value.split(' ').let { (who, verb) -> cased(it.value, "$verb $who".lowercase()) } }
        text = must.replace(text) { it.groupValues[1] + if (it.groupValues[1].any { letter -> letter.isLowerCase() }) " que " else " QUE " }
        text = weakest.replace(text) { it.groupValues[1] + if (it.groupValues[1].last().isUpperCase()) "O" else "o" }
        text = weakestShe.replace(text) { it.groupValues[1] + if (it.groupValues[1].last().isUpperCase()) "A" else "a" }
        text = sandwich.replace(text) { m -> (m.groupValues[1] + m.groupValues[2]).split(' ').joinToString(" ") { word -> masculine[word.lowercase()]?.let { cased(word, it) } ?: word } + " " + m.groupValues[3] }
        text = need.replace(text, "$1 ").replace("US $ ", "US$ ")
        text = before.replace(text) {
            val (of, who, verb, end) = it.destructured
            val open = when (end.lowercase()) { "ar" -> "á"; "er" -> "ê"; else -> if (verb.last().lowercaseChar() in "ua") "í" else "i" }
            if (end[0].isUpperCase()) "$of $verb${open.uppercase()}-L${who.uppercase()}" else "$of $verb$open-l${who.lowercase()}"
        }
        if ("[ " in text && "[ " !in english) text = text.replace("[ ", "[")
        if ("  " in text && "  " !in english) text = text.replace("  ", " ")
        text = ordinal.replace(text) { it.groupValues[1] + if (it.groupValues[2].equals("a", ignoreCase = true)) "ª" else "º" }
        return after.replace(text) {
            val previous = it.groupValues[1]
            if (previous.lowercase() in BrazilianWords.restart) return@replace it.value
            val verb = it.groupValues[2].ifEmpty { it.groupValues[4].ifEmpty { it.groupValues[6] } }
            val who = it.groupValues[3].ifEmpty { it.groupValues[5].ifEmpty { it.groupValues[7] } }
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
