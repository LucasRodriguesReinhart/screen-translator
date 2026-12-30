package com.lnstudios.telatradutor.nucleo

import java.text.Normalizer

/** O que as letras dizem de um texto: de que escrita sao, se ha o que traduzir, e a limpeza antes do tradutor. */
object Script {
    fun isCjk(c: Char) = c in '\u3040'..'\u30FF' || c in '\u3400'..'\u9FFF' || c in '\uF900'..'\uFAFF' || c in '\uFF00'..'\uFFEF' || c in '\u3000'..'\u303F'

    /** Palpite pela escrita; null quando ela serve a varias linguas. */
    fun guess(text: String): String? {
        var kana = 0; var hangul = 0; var han = 0; var cyrillic = 0; var arabic = 0; var hindi = 0; var latin = 0
        for (c in text) when {
            c in '\u3041'..'\u30FF' -> kana++
            c in '\uAC00'..'\uD7A3' -> hangul++
            c in '\u4E00'..'\u9FFF' -> han++
            c in '\u0400'..'\u04FF' -> cyrillic++
            c in '\u0600'..'\u06FF' -> arabic++
            c in '\u0900'..'\u097F' -> hindi++
            c.isLetter() -> latin++
        }
        return when {
            kana > 0 -> "ja"
            hangul > 0 -> "ko"
            han > 0 && han > latin -> "zh"
            cyrillic > latin -> "ru"
            arabic > latin -> "ar"
            hindi > latin -> "hi"
            else -> null
        }
    }

    /** A escrita vai da direita para a esquerda. */
    fun isRightToLeft(language: String) = LanguagePack.code(language) == "ar"

    /** Numero, simbolo, uma letra so ou um endereco: nao ha o que traduzir. */
    fun hasWords(text: String): Boolean {
        val clean = text.trim()
        var letters = 0
        var asian = 0
        for (c in clean) {
            if (c.isLetter()) letters++
            if (c in '\u3041'..'\u9FFF' || c in '\uAC00'..'\uD7A3') asian++
        }
        if (letters == 0 || letters == 1 && asian == 0 || letters == 2 && CLOCK.matches(clean)) return false
        if (clean.length >= 400) return true
        val low = clean.lowercase()
        if (ADDRESS.matches(low) || isByline(clean)) return false
        if (' ' in clean) return true
        return !(low.startsWith("http") || low.startsWith("www.") || "://" in low || '@' in low && '.' in low)
    }

    // "3:47 A.M."
    private val CLOCK = Regex("\\d{1,2}(?:[:.]\\d{2})?\\s?[ap]\\.?\\s?m[.,]?", RegexOption.IGNORE_CASE)

    // "manhwalivre.net/ler/cap-12", inteiro ou partido pelo leitor de texto; "r/livros", "@ana".
    private val ADDRESS = Regex("(?:https?://)?[\\p{L}\\d-]+(?:\\.[\\p{L}\\d-]+)*\\.(?:com|net|org|br|io|app|co|me|tv|gg|xyz|info|dev|site|online|to|cc|pt|uk|us|edu|gov)(?:[/:?#]\\s?\\S*(?: ?/\\S*)*(?: \\S{1,3})?)?|[ru]/\\s?[\\p{L}\\d_-]+|[@#][\\p{L}\\d_.-]+")

    // "Nora Bell @norabell · 2h", "u/ana 3h": quem escreveu a postagem e ha quanto tempo.
    private val SIGNED = Regex("(?:([\\p{L}\\d][^@!?]{0,38}?)(?: |(?=@)))?(?:@|[ru]/)[\\p{L}\\d_.-]{2,30}(?: ?_\\w{1,15})?(\\s?[·•.|-]?\\s?(?:\\d{1,3}\\s?(?:s|sec|m|min|h|hr|hrs|d|w|wk|mo|y|yr)|now|agora))?", RegexOption.IGNORE_CASE)

    /** A linha de quem escreveu uma postagem: nomes nao se traduzem, e ela nao faz parte do texto embaixo. "Obrigada @ana" e texto. */
    fun isByline(text: String): Boolean {
        if ('@' !in text && '/' !in text) return false
        val found = SIGNED.matchEntire(text.trim()) ?: return false
        val name = found.groupValues[1]
        return name.isEmpty() || found.groupValues[2].isNotEmpty() || ' ' in name && name.split(' ').all { !it[0].isLowerCase() }
    }

    private const val OPENERS = "「『（(【［[〈《“‘"
    private const val CLOSERS = "」』）)】］]〉》”’"

    /**
     * Limpa o que o leitor de texto deixa e atrapalha o tradutor: letras de largura dupla, espacos soltos entre letras
     * japonesas e parenteses ou aspas sem par nas pontas. Nao muda o sentido.
     */
    fun clean(text: String): String {
        val plain = Normalizer.normalize(text, Normalizer.Form.NFKC).trim()
        val kept = StringBuilder(plain.length)
        for (i in plain.indices) {
            if (plain[i] == ' ' && i > 0 && i + 1 < plain.length && isCjk(plain[i - 1]) && isCjk(plain[i + 1])) continue
            kept.append(plain[i])
        }
        var t = kept.toString()
        // As aspas dos livros ficam: a fala que segue no outro paragrafo abre de novo sem ter fechado.
        val asian = t.any(::isCjk)
        fun loose(c: Char) = asian || c !in "“”‘’"
        while (t.length > 1) {
            val open = OPENERS.indexOf(t.first())
            val close = CLOSERS.indexOf(t.last())
            t = when {
                open >= 0 && CLOSERS[open] !in t && loose(t.first()) -> t.drop(1).trimStart()
                close >= 0 && OPENERS[close] !in t && loose(t.last()) -> t.dropLast(1).trimEnd()
                else -> break
            }
        }
        return t.ifEmpty { text }
    }

    private val BAR = Regex("(?<![^\\s\"'“‘(—-])\\|(?=['’](?:m|ll|ve|d)\\b|\\s+\\p{Ll})")
    private val SMALL_L = Regex("(?<![^\\s\"“(—-])l(?=['’](?:m|ll|ve|d)\\b|\\s+(?:am|was|have|had|will|would|could|can|can['’]t|do|don['’]t|did|didn['’]t|know|knew|think|thought|want|need|love|like|see|saw|said|just|never|went|got|feel|hope|wish|guess|mean|should|must|might|may)\\b)")

    /** O "I" sozinho do ingles, que o leitor de texto confunde com um traco em pe ou com um l. "Inicio | Sobre" fica como esta. */
    fun mend(text: String): String {
        var t = if ('|' in text || 'l' in text) SMALL_L.replace(BAR.replace(text, "I"), "I") else text
        // O colchete das janelas de sistema dos quadrinhos: "[YOU HAVE LEVELED UP!J".
        if (t.length > 3 && t[0] == '[' && ']' !in t && t.last() in "JlI1|") t = t.dropLast(1) + "]"
        return t
    }

    fun endsSentence(text: String): Boolean {
        val end = text.trimEnd('"', '\'', ')', ']', '」', '』', '）', '”', '’', '»', ' ')
        return end.isNotEmpty() && end.last() in ".!?:;…。！？：；"
    }

    private val leaning = "the a an to of and or with from my your their our its into than because de del la el los las le les des du un une et und der den dem di il che do da dos das um uma que".split(' ').toSet()

    /** A linha para numa palavra que pede outra ("asked her to"): a frase segue na de baixo, por mais que ela comece em maiuscula. */
    fun leans(text: String) = ' ' in text && text.substringAfterLast(' ').lowercase() in leaning

    /** Junta duas linhas do mesmo paragrafo. */
    fun join(a: String, b: String): String = when {
        a.isEmpty() -> b
        b.isEmpty() -> a
        isCjk(a.last()) || isCjk(b.first()) -> a + b
        // Palavra partida no fim da linha.
        a.length > 1 && a.last() == '-' && a[a.length - 2].isLowerCase() && b.first().isLowerCase() -> a.dropLast(1) + b
        // Num balao em maiusculas tambem ("I OVER-" "SLEPT"), menos quem gagueja ("W-" "WAIT").
        a.length > 2 && a.last() == '-' && a[a.length - 2].isUpperCase() && a[a.length - 3].isLetter() && b.first().isUpperCase() -> a.dropLast(1) + b
        else -> "$a $b"
    }
}
