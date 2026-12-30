package com.lnstudios.telatradutor.pages

import android.content.Intent
import android.graphics.Rect
import android.net.Uri
import android.view.View
import com.lnstudios.telatradutor.nucleo.Legal
import com.lnstudios.telatradutor.ui.*

/** Os termos de uso ou a politica de privacidade, dentro do aplicativo: da para ler sem internet. */
class LegalPage(stage: Stage, which: String, backTo: String? = "Ajustes") : Page(stage) {
    private val screen = ScrollScreen(context, if (which == Legal.TERMS) "Termos de uso" else "Privacidade", stage::pop, backTo)
    override val root: View = screen.host

    init {
        screen.add(context.prose(Legal.read(which)))
        screen.add(Group(context).apply {
            addView(Row(context, "Falar com a gente", "A página do projeto no GitHub. O que você escreve ali é público.", Tile(context, "conversa", palette.tileBlue), arrow = true) {
                try { context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(Legal.CONTACT))) } catch (_: RuntimeException) { stage.notice("Este aparelho não tem um navegador.") }
            })
        }, size { topMargin = context.dp(10) })
    }

    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
}
