package com.lnstudios.telatradutor.pages

import android.graphics.Rect
import android.view.Gravity
import android.view.View
import android.widget.ImageView
import android.widget.ScrollView
import com.lnstudios.telatradutor.R
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Legal
import com.lnstudios.telatradutor.ui.*

/**
 * A primeira tela de quem acabou de instalar, ou de quem ja usava quando os termos mudaram: o que o aplicativo faz com o que le, os
 * textos inteiros a um toque, e a permissao de treino, desligada e separada do resto. Sem concordar, o aplicativo nao comeca.
 */
class AgreePage(stage: Stage, private val agreed: () -> Unit) : Page(stage) {
    private val prefs = context.app.prefs
    private val palette = context.palette
    private val content = context.column(22)
    private val below = context.column(12)
    private val scroll = ScrollView(context).apply {
        isVerticalScrollBarEnabled = false
        isFillViewport = true
        isVerticalFadingEdgeEnabled = true
        setFadingEdgeLength(context.dp(28))
        addView(content)
    }
    override val root: View = context.column { clipChildren = true; setBackgroundColor(palette.base); addView(scroll, size(MATCH, 0, 1f)); addView(below, size()) }
    private var training = prefs.training

    init {
        content.gravity = Gravity.CENTER_VERTICAL
        content.addView(context.column(14) {
            gravity = Gravity.CENTER_HORIZONTAL
            addView(ImageView(context).apply { setImageDrawable(context.getDrawable(R.mipmap.icone)); importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO }, size(context.dp(72), context.dp(72)))
            addView(context.label(if (prefs.agreed == 0) "Boas-vindas ao\nTela Tradutor" else "Os termos mudaram", 32f, 700) {
                typeface = Fonts.display(context)
                gravity = Gravity.CENTER
                if (android.os.Build.VERSION.SDK_INT >= 28) isAccessibilityHeading = true
            }, size())
        })
        content.addView(context.column(18) {
            setPadding(context.dp(8), 0, context.dp(8), 0)
            point("olho", palette.blueText, "Lido e traduzido no aparelho", "A imagem da sua tela não é guardada nem enviada a ninguém.")
            point("tempo", palette.orange, "Você manda no que fica", "Histórico, livros e correções moram só aqui, e você apaga quando quiser.")
            point("livro", palette.blueText, "Feito para ler", "A tradução fica no lugar do original. Ela ajuda a entender, mas pode errar.")
        })
        content.addView(Group(context).apply {
            addView(Row(context, "Ajudar a treinar a IA", "Opcional. Guarda aqui trechos e correções, sem imagem nem nome. Nada é enviado sem você mandar.",
                Tile(context, "aprender", palette.tileOrange), Toggle(context, training) { training = it }).apply { detail.maxLines = 9 })
            addView(Row(context, "Termos de uso", null, Tile(context, "arquivo", palette.tileGray), arrow = true) { stage.push(LegalPage(stage, Legal.TERMS, "Voltar")) })
            addView(Row(context, "Política de privacidade", null, Tile(context, "cadeado", palette.tileBlue), arrow = true) { stage.push(LegalPage(stage, Legal.PRIVACY, "Voltar")) })
        })
        below.addView(context.label("Ao continuar, você aceita os termos e a política.", 13.5f, color = palette.dim) { gravity = Gravity.CENTER }, size())
        below.addView(PillButton(context, "Concordar e começar", null, Tone.Filled) {
            prefs.training = training
            prefs.agreed = Legal.VERSION
            agreed()
        }, size())
    }

    private fun android.widget.LinearLayout.point(icon: String, color: Int, title: String, detail: String) = addView(context.row(16) {
        addView(IconView(context, icon, 32f, color, 1.8f))
        addView(context.column(3) { addView(context.label(title, 17f, 600)); addView(context.label(detail, 15f, color = palette.dim)) }, size(0, WRAP, 1f))
    })

    override fun insets(edges: Rect, keyboard: Int) {
        val side = context.dp(16) + maxOf(0, (context.resources.displayMetrics.widthPixels - context.dp(560)) / 2)
        content.setPadding(edges.left + side, edges.top + context.dp(20), edges.right + side, context.dp(18))
        below.setPadding(edges.left + side, context.dp(10), edges.right + side, edges.bottom + context.dp(16))
    }
}
