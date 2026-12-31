package com.lnstudios.telatradutor.nucleo

/** O que o caderno de treino nao pode guardar: textos com jeito de dado pessoal. Na duvida, fica de fora. */
object Personal {
    private val signs = listOf(
        Regex("""[\w.+-]+\s?@\s?[\w-]+\.\w+"""),                                             // e-mail
        Regex("""(?:^|[\s(,;:])@\w{2,}"""),                                                  // nome de perfil
        Regex("""https?:|www\.|\b[\w-]+\.(?:com|net|org|br|io|gg|me|tv|app|dev|link|ly)\b""", RegexOption.IGNORE_CASE),
        Regex("""\d(?:[\s().,/+-]{0,2}\d){6,}"""),                                           // telefone, documento, cartao, conta
        Regex("""\b(?=\w*\d)(?=\w*[A-Za-z])\w{8,}\b"""),                                    // codigo, chave, placa, serie
        Regex("""\b(?:senha|password|passcode|pin|cpf|cnpj|rg|cvv|token|otp|verification code|c[oó]digo de verifica[cç][aã]o|security code)\b""", RegexOption.IGNORE_CASE))

    fun inside(text: String) = signs.any { it.containsMatchIn(text) }
}

/**
 * Reconhecer um texto que a pessoa ja corrigiu: so letras e numeros contam. O leitor troca um ponto ou quebra a linha em outro lugar,
 * e a fala continua a mesma. O sinal de pergunta conta: "You did it" e "You did it?" nao dizem o mesmo.
 */
object Corrected {
    fun key(text: String, target: String): String {
        val letters = StringBuilder(text.length + 8).append(LanguagePack.code(target)).append(':')
        val from = letters.length
        for (c in text) if (c.isLetterOrDigit()) letters.append(c.lowercaseChar())
        if (letters.length == from) return ""
        if (text.trimEnd { !it.isLetterOrDigit() && it != '?' && it != '？' }.let { it.endsWith('?') || it.endsWith('？') }) letters.append('?')
        return letters.toString()
    }

    /** A correcao com a caixa do texto na tela: a fala em maiusculas continua em maiusculas. */
    fun fit(correction: String, original: String) = if (LocalText.capitals(original) >= 2) correction.uppercase() else correction
}
