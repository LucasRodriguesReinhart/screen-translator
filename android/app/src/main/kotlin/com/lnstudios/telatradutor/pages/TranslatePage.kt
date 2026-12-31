package com.lnstudios.telatradutor.pages

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Rect
import android.graphics.Shader
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import android.widget.TextView
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.screen.Live
import com.lnstudios.telatradutor.ui.*
import com.lnstudios.telatradutor.window0

/** A primeira aba: os idiomas, ligar a traducao da tela, traduzir uma foto ou um texto. */
class TranslatePage(stage: Stage) : TabPage(stage) {
    private val screen = ScrollScreen(context, "Traduzir")
    override val root: View = screen.host
    private val prefs = context.app.prefs
    private val from = half { pickSource() }
    private val to = half { pickTarget() }
    private val packs = PackBar(stage)
    private val hero = Hero(context, ::toggle)
    private val how = context.note("")
    private val mode = Segmented(context, listOf("Automática", "Ao tocar"), if (prefs.automatic) 0 else 1) { prefs.automatic = it == 0; explain() }
    private var unwatch: List<() -> Unit> = emptyList()

    override var scroll: Int
        get() = screen.scroll.scrollY
        set(value) { screen.scroll.post { screen.scroll.scrollTo(0, value) } }

    init {
        screen.add(context.row {
            background = rounded(palette.card, context.dpf(22f))
            addView(from, size(0, MATCH, 1f))
            addView(context.roundButton("trocar", "Trocar os idiomas", 36f, palette.blueText, palette.choice, 20f, ::swap), size(WRAP, WRAP))
            addView(to, size(0, MATCH, 1f))
        }, size(MATCH, context.dp(64)))
        screen.add(packs)
        screen.add(hero)
        screen.add(context.column(8) { addView(mode, size()); addView(how, size()) })
        screen.add(context.heading("Outras formas"), size { topMargin = context.dp(4) })
        screen.add(context.row(12) {
            addView(tile("camera", "Câmera", "Uma página, uma placa") { Opener.camera(context.window0!!, reading = false) }, size(0, MATCH, 1f))
            addView(tile("imagem", "Imagem", "Da galeria do aparelho") { Opener.gallery(context.window0!!, reading = false) }, size(0, MATCH, 1f))
        })
        screen.add(Group(context).apply {
            addView(Row(context, "Escrever ou colar um texto", null, Tile(context, "letras", palette.tileBlue), arrow = true) { stage.push(TextPage(stage)) })
        })
        show()
    }

    private fun half(action: () -> Unit) = context.label("", 16f, 600, context.palette.blueText, 2) {
        gravity = Gravity.CENTER
        setPadding(context.dp(10), 0, context.dp(10), 0)
        pressable(.95f, action)
    }

    private fun tile(icon: String, name: String, detail: String, action: () -> Unit) = context.column(10) {
        background = rounded(palette.card, context.dpf(22f))
        setPadding(context.dp(16), context.dp(16), context.dp(14), context.dp(16))
        addView(Tile(context, icon, palette.tileBlue, 38f), size(WRAP, WRAP))
        addView(context.column(3) { addView(context.label(name, 17f, 600)); addView(context.label(detail, 13.5f, color = palette.dim, lines = 2)) })
        contentDescription = "$name. $detail"
        pressable(.97f, action)
    }

    private fun show() {
        from.text = if (prefs.source.isEmpty()) "Detectar" else Languages.short(prefs.source)
        to.text = Languages.short(prefs.target)
        from.contentDescription = "Traduzir de: ${Languages.name(prefs.source)}"
        to.contentDescription = "Traduzir para: ${Languages.name(prefs.target)}"
        packs.set(prefs.sourceOrNull, prefs.target)
        hero.set(Live.on)
        explain()
    }

    private fun explain() {
        how.text = if (prefs.source.isNotEmpty() && !Languages.seen(prefs.source)) "A leitura da tela ainda não conhece as letras do ${Languages.short(prefs.source).lowercase()}. Para textos nessa língua, use o Leitor ou selecione o texto e toque em Traduzir."
        else if (prefs.automatic) "Traduz sozinha quando você para de rolar. O botão flutuante mostra e esconde o original."
        else "Traduz só quando você toca no botão flutuante, e gasta menos bateria."
    }

    private fun pickSource() = LanguageSheet.open(stage, "Traduzir de", prefs.source, true, prefs.target) { prefs.source = it; if (same()) prefs.target = if (LanguagePack.code(it) == "pt") "en" else "pt-BR"; show() }
    private fun pickTarget() = LanguageSheet.open(stage, "Traduzir para", prefs.target, false, prefs.sourceOrNull) { prefs.target = it; if (same()) prefs.source = ""; show() }
    private fun same() = prefs.source.isNotEmpty() && LanguagePack.code(prefs.source) == LanguagePack.code(prefs.target)

    private fun swap() {
        root.tick()
        val old = prefs.source.ifEmpty { context.app.engine.latestLanguage ?: "en" }
        val target = prefs.target
        prefs.target = Languages.all.firstOrNull { LanguagePack.code(it.first) == LanguagePack.code(old) }?.first ?: "en"
        prefs.source = target
        for ((view, side) in listOf(from to 1, to to -1)) {
            view.translationX = view.width * .4f * side
            view.alpha = 0f
            view.animate().translationX(0f).alpha(1f).setDuration(420).setInterpolator(Motion.spring).start()
        }
        show()
    }

    private fun toggle() = if (Live.on) Live.stop(context) else Starter.start(context.window0!!)

    override fun shown() {
        unwatch.forEach { it() }
        unwatch = listOf(Live.watch { hero.set(Live.on) }, prefs.watch { if (it == "automatic") { mode.set(if (prefs.automatic) 0 else 1); explain() } })
        show()
        hero.play(true)
    }

    override fun hidden() {
        unwatch.forEach { it() }
        unwatch = emptyList()
        hero.play(false)
    }

    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
    override fun toTop() = screen.toTop()
}

/** O cartao azul que liga a traducao da tela, com uma amostra do que ela faz. */
@SuppressLint("ViewConstructor")
private class Hero(context: Context, toggle: () -> Unit) : FrameLayout(context) {
    private val demo = Demo(context)
    private val state = context.label("", 13f, 600, -1, 1)
    private val dot = View(context).apply { background = rounded(0xFFFF9F0A.toInt(), context.dpf(5f)) }
    private val button = PillButton(context, "Ligar", "jogar", Tone.White, toggle)
    private var on = false

    init {
        roundCorners(context.dpf(28f))
        addView(context.column(0) {
            setPadding(context.dp(20), context.dp(20), context.dp(20), context.dp(20))
            addView(demo, size(MATCH, WRAP) { bottomMargin = context.dp(18) })
            addView(context.row(7) { addView(dot, size(context.dp(9), context.dp(9))); addView(state) }, size { bottomMargin = context.dp(6) })
            addView(context.label("Tradução da tela", 25f, 700, -1) { if (android.os.Build.VERSION.SDK_INT >= 28) isAccessibilityHeading = true })
            addView(context.label("Em qualquer aplicativo, a tradução entra no lugar do texto.", 15.5f, color = 0xE6FFFFFF.toInt()), size { topMargin = context.dp(5); bottomMargin = context.dp(18) })
            addView(button, size())
        }, frame())
        set(false)
    }

    private val paint = Paint()
    override fun onSizeChanged(w: Int, h: Int, ow: Int, oh: Int) { paint.shader = LinearGradient(0f, 0f, w * .25f, h.toFloat(), 0xFF3C8DFF.toInt(), 0xFF0A55D8.toInt(), Shader.TileMode.CLAMP) }
    override fun dispatchDraw(canvas: Canvas) { canvas.drawRect(0f, 0f, width.toFloat(), height.toFloat(), paint); super.dispatchDraw(canvas) }

    fun set(on: Boolean) {
        this.on = on
        state.text = if (on) "LIGADA" else "DESLIGADA"
        dot.visibility = if (on) VISIBLE else GONE
        button.set(if (on) "Desligar" else "Ligar", if (on) "parar" else "jogar")
    }

    fun play(visible: Boolean) = demo.play(visible)
}

/** Uma pagina pequena em que o ingles vira portugues no mesmo lugar, com a mesma letra. */
private class Demo(context: Context) : FrameLayout(context) {
    private val original = page("Chapter One", "The old house stood at the end of the road, and nobody remembered who had lived there.")
    private val translated = page("Capítulo Um", "A casa velha ficava no fim da estrada, e ninguém lembrava quem tinha morado ali.")
    private val chip = context.label("Inglês", 11.5f, 600, 0xFF0A5BD8.toInt(), 1) { background = rounded(0x1A0A66F0, context.dpf(10f)); setPadding(context.dp(9), context.dp(4), context.dp(9), context.dp(4)) }
    private var turned = false
    private var left = 0

    init {
        background = rounded(-1, context.dpf(18f))
        addView(original, frame())
        addView(translated, frame())
        addView(chip, frame(WRAP, WRAP, Gravity.TOP or Gravity.END) { setMargins(0, context.dp(13), context.dp(13), 0) })
        importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS
        show(true)
    }

    private fun page(title: String, text: String) = context.column(7) {
        setPadding(context.dp(16), context.dp(14), context.dp(16), context.dp(16))
        addView(context.label(title, 15f, 700, 0xFF0B0B0F.toInt(), 1))
        addView(context.label(text, 15f, color = 0xFF2A2A30.toInt()) { minLines = 3 })
    }

    private fun show(done: Boolean) {
        turned = done
        original.alpha = if (done) 0f else 1f
        translated.alpha = if (done) 1f else 0f
        name()
    }

    private fun name() {
        chip.text = if (turned) "Português" else "Inglês"
        chip.setTextColor(if (turned) 0xFFC24E00.toInt() else 0xFF0A5BD8.toInt())
        (chip.background as android.graphics.drawable.GradientDrawable).setColor(if (turned) 0x24FF7A1A else 0x1A0A66F0)
    }

    private val turn = object : Runnable {
        override fun run() {
            turned = !turned
            // A nova pagina surge inteira por cima e so depois a de baixo some: o papel nunca pisca.
            val new: TextGroup = if (turned) translated else original
            val old: TextGroup = if (turned) original else translated
            old.animate().alpha(0f).setDuration(260).setInterpolator(Motion.out).start()
            new.animate().alpha(1f).setDuration(420).setInterpolator(Motion.out).start()
            name()
            // Para sozinha: quem ja viu nao precisa que ela continue gastando bateria.
            if (--left > 0 || !turned) postDelayed(this, if (turned) 3600 else 1900)
        }
    }

    fun play(visible: Boolean) {
        removeCallbacks(turn)
        if (!visible || !android.animation.ValueAnimator.areAnimatorsEnabled()) return show(true)
        show(false)
        left = 8
        postDelayed(turn, 1500)
    }
}
private typealias TextGroup = Stack
