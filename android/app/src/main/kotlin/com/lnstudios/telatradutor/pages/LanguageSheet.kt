package com.lnstudios.telatradutor.pages

import android.view.View
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.ui.Group
import com.lnstudios.telatradutor.ui.IconView
import com.lnstudios.telatradutor.ui.Row
import com.lnstudios.telatradutor.ui.Stage
import com.lnstudios.telatradutor.ui.note
import com.lnstudios.telatradutor.ui.palette
import com.lnstudios.telatradutor.ui.tick

/** Escolher um idioma. O que ainda nao esta no aparelho mostra o tamanho do download. */
object LanguageSheet {
    /** [detect]: oferece "Detectar idioma", que e o codigo vazio. */
    fun open(stage: Stage, title: String, chosen: String, detect: Boolean, other: String?, seenOnly: Boolean = false, pick: (String) -> Unit) = stage.sheet(title) {
        val context = stage.context
        val packs = context.app.packs
        fun row(code: String): View {
            val here = LanguagePack.code(code) == LanguagePack.code(chosen) && code.isEmpty() == chosen.isEmpty()
            val mark = if (here) IconView(context, "confirmar", 22f, palette.blueText, 2.4f) else null
            val absent = if (code.isEmpty()) null else (if (detect) packs.missing(code, other ?: "pt-BR") else packs.missing(other ?: "en", code))?.sumOf { it.downloadBytes } ?: 0L
            return Row(context, Languages.name(code), if (code.isEmpty()) "Descobre sozinho em que língua o texto está" else Languages.own(code), end = mark) {
                stage.tick()
                close()
                pick(code)
            }.apply { if (!here && absent != null && absent > 0) say(Languages.megabytes(absent)); isSelected = here }
        }
        if (detect) add(Group(context, true).apply { addView(row("")) })
        add(Group(context, true).apply { Languages.all.filter { !seenOnly || Languages.seen(it.first) }.forEach { addView(row(it.first)) } })
        add(context.note("O tamanho ao lado é o que falta baixar, uma vez só. Depois a tradução funciona sem internet."))
    }
}
