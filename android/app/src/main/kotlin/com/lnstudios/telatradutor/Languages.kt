package com.lnstudios.telatradutor

import com.lnstudios.telatradutor.nucleo.LanguagePack
import java.util.Locale

/** Os idiomas do aplicativo, com o nome em portugues. Os mesmos do PC, na mesma ordem. */
object Languages {
    val all = listOf(
        "pt-BR" to "Português (Brasil)", "en" to "Inglês", "es" to "Espanhol", "ja" to "Japonês", "zh-CN" to "Chinês simplificado", "zh-TW" to "Chinês tradicional", "ko" to "Coreano",
        "fr" to "Francês", "de" to "Alemão", "ru" to "Russo", "ar" to "Árabe", "it" to "Italiano", "nl" to "Holandês", "pl" to "Polonês", "tr" to "Turco", "uk" to "Ucraniano",
        "vi" to "Vietnamita", "id" to "Indonésio", "hi" to "Híndi",
    )

    fun name(code: String?) = if (code.isNullOrEmpty()) "Detectar idioma" else all.firstOrNull { LanguagePack.code(it.first) == LanguagePack.code(code) }?.second ?: code

    /** Sem o que esta entre parenteses, para lugares estreitos. */
    fun short(code: String?) = name(code).substringBefore(" (")

    /** O nome do idioma nele mesmo: quem o procura talvez o reconheca assim. */
    fun own(code: String): String {
        val locale = locale(code)
        return locale.getDisplayLanguage(locale).replaceFirstChar { it.titlecase(locale) }
    }

    fun locale(code: String): Locale = Locale.forLanguageTag(code)

    /** O leitor de tela le estes idiomas numa imagem. Os outros so entram por texto: colado, aberto ou selecionado. */
    fun seen(code: String) = LanguagePack.code(code) !in setOf("ru", "uk", "ar", "hi")

    fun megabytes(bytes: Long) = "${(bytes + 500_000) / 1_000_000} MB"
}
