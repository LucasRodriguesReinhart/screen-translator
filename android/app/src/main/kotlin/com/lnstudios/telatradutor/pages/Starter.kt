package com.lnstudios.telatradutor.pages

import com.lnstudios.telatradutor.MainActivity
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.screen.Live
import com.lnstudios.telatradutor.ui.*

/** Liga a traducao da tela: uma permissao de cada vez, dizendo antes para que serve. */
object Starter {
    fun start(window: MainActivity) {
        if (!Live.mayDraw(window)) { explain(window); return }
        val ask = { window.ask(Live.captureRequest(window)) { result, data -> if (Live.begin(window, result, data)) begun(window) else window.stage.notice("Sem ler a tela não há o que traduzir. Toque em Ligar para tentar de novo.") } }
        // Sem os avisos ela funciona igual: so nao ha o botao de desligar na barra do Android.
        val name = Live.notifications
        if (name != null) window.permission(name) { ask() } else ask()
    }

    private fun begun(window: MainActivity) {
        window.app.prefs.let { prefs -> window.stage.notice(if (prefs.automatic) "Abra o que você quer ler. A tradução aparece sozinha." else "Abra o que você quer ler e toque no botão flutuante.", "confirmar") }
    }

    private fun explain(window: MainActivity) = window.stage.sheet("Antes de ligar") {
        val context = window.stage.context
        add(context.label("A tradução aparece por cima dos outros aplicativos, no lugar do texto. Para isso o Android pede duas permissões:", 16f, color = palette.dim) { setPadding(context.dp(6), 0, context.dp(6), 0) })
        add(Group(context, true).apply {
            addView(Row(context, "Aparecer sobre outros apps", "Na tela que vai abrir, ligue a chave de Tradutor de Tela e volte.", Tile(context, "tela", palette.tileBlue)))
            addView(Row(context, "Ler a tela", "O Android pergunta toda vez que você liga.", Tile(context, "olho", palette.tileOrange)))
        })
        add(context.note("O que está na tela é lido e traduzido aqui no aparelho. Nada é enviado para a internet."))
        add(PillButton(context, "Continuar", null, Tone.Filled) {
            close()
            window.onReturn { if (Live.mayDraw(window)) start(window) }
            try { window.startActivity(Live.drawSettings(window)) } catch (_: RuntimeException) { window.startActivity(android.content.Intent(android.provider.Settings.ACTION_MANAGE_OVERLAY_PERMISSION)) }
        })
    }
}
