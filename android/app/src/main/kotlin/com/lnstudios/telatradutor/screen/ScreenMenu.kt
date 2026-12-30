package com.lnstudios.telatradutor.screen

import android.view.Gravity
import android.view.View
import android.widget.ScrollView
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.Prefs
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.ui.*

/** O que ha dentro do menu do botao flutuante. */
class ScreenMenu(private val menu: Menu, private val prefs: Prefs, private val does: Does) {
    interface Does { fun translate(); fun text(); fun open(); fun stop() }

    private val context = menu.context
    private val colors = context.palette
    private fun icon(name: String, color: Int = colors.blueText) = IconView(context, name, 22f, color, 2f)

    fun main() = menu.fill(context.column(10) {
        setPadding(context.dp(12), context.dp(12), context.dp(12), context.dp(12))
        addView(context.row(6) {
            addView(language(prefs.source, "De") { languages(true) }, size(0, WRAP, 1f))
            addView(IconView(context, "seta-direita", 18f, colors.dim, 2.2f))
            addView(language(prefs.target, "Para") { languages(false) }, size(0, WRAP, 1f))
        }, size())
        addView(Group(context, true).apply {
            addView(Row(context, "Traduzir agora", null, icon("regiao")) { does.translate() })
            addView(Row(context, "Ler como texto", null, icon("livro")) { does.text() })
            addView(Row(context, "Traduzir sozinho", "Quando a tela para de rolar.", icon("raio", colors.orange), Toggle(context, prefs.automatic) { prefs.automatic = it }))
        }, size())
        addView(Group(context, true).apply {
            addView(Row(context, "Abrir o aplicativo", null, icon("ajustes")) { does.open() })
            addView(Row(context, "Desligar", null, icon("fechar", colors.red)) { does.stop() }.apply { title.setTextColor(colors.red) })
        }, size())
    })

    private fun language(code: String, says: String, open: () -> Unit) = context.column(1) {
        background = rounded(colors.inSheet, context.dpf(16f))
        setPadding(context.dp(8), context.dp(9), context.dp(8), context.dp(10))
        gravity = Gravity.CENTER_HORIZONTAL
        addView(context.label(says, 12f, color = colors.dim, lines = 1), size(WRAP, WRAP))
        addView(context.label(if (code.isEmpty()) "Detectar" else Languages.short(code), 15f, 600, colors.blueText, 1), size(WRAP, WRAP))
        contentDescription = "$says: ${Languages.name(code)}"
        pressable(.96f, open)
    }

    private fun languages(from: Boolean) = menu.fill(context.column(0) {
        addView(context.row(2) {
            setPadding(context.dp(8), context.dp(8), context.dp(16), context.dp(4))
            addView(context.roundButton("v-esquerda", "Voltar", 34f, back = 0, picture = 22f, action = ::main))
            addView(context.label(if (from) "Idioma da tela" else "Traduzir para", 18f, 700, lines = 1), size(0, WRAP, 1f))
        }, size())
        val chosen = if (from) prefs.source else prefs.target
        val list = context.column(10) {
            setPadding(context.dp(12), context.dp(4), context.dp(12), context.dp(12))
            addView(Group(context, true).apply {
                val codes = if (from) listOf("") + Languages.all.map { it.first }.filter(Languages::seen) else Languages.all.map { it.first }
                for (code in codes) {
                    val here = code.isEmpty() == chosen.isEmpty() && LanguagePack.code(code) == LanguagePack.code(chosen)
                    addView(Row(context, Languages.name(code), null, null, if (here) IconView(context, "confirmar", 20f, colors.blueText, 2.4f) else null) { pick(from, code) }.apply { isSelected = here })
                }
            }, size())
        }
        addView(ScrollView(context).apply { isVerticalScrollBarEnabled = false; overScrollMode = View.OVER_SCROLL_IF_CONTENT_SCROLLS; addView(list) }, size(MATCH, WRAP, 1f))
    })

    private fun pick(from: Boolean, code: String) {
        if (from) { if (LanguagePack.code(code) == LanguagePack.code(prefs.target) && code.isNotEmpty()) prefs.target = if (LanguagePack.code(code) == "en") "pt-BR" else "en"; prefs.source = code }
        else { if (prefs.source.isNotEmpty() && LanguagePack.code(code) == LanguagePack.code(prefs.source)) prefs.source = ""; prefs.target = code }
        main()
    }
}
