package com.lnstudios.telatradutor.pages

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.graphics.Rect
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Entry
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.PackMissing
import com.lnstudios.telatradutor.nucleo.Stop
import com.lnstudios.telatradutor.nucleo.Stopped
import com.lnstudios.telatradutor.nucleo.TranslationException
import com.lnstudios.telatradutor.ui.*

fun Context.copy(text: String) = (getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).setPrimaryClip(ClipData.newPlainText("tradução", text))
fun Context.pasted(): String? = (getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this)?.toString()?.takeIf { it.isNotBlank() }
fun Context.share(text: String) = startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, text), null))

/**
 * O original em cima e a traducao embaixo, que muda enquanto se escreve. A mesma peca serve a tela "Escrever" e a folha que abre
 * quando se seleciona um texto em outro aplicativo.
 */
class Translating(private val context: Context, private val stage: Stage?, inSheet: Boolean, private val editable: Boolean) {
    private val app = context.app
    private val prefs = app.prefs
    private val back = if (inSheet) context.palette.inSheet else context.palette.card
    private val from = context.label("", 14f, 600, context.palette.dim, 1)
    private val to = context.label("", 14f, 600, context.palette.orange, 1)
    private val answer = context.label("", 20f, 400) { setTextIsSelectable(true); setLineSpacing(0f, 1.2f) }
    private val spinner = Spinner(context, 18f).apply { visibility = View.GONE }
    private val problem = context.label("", 15f, color = context.palette.dim) { visibility = View.GONE }
    private val fix = PillButton(context, "Baixar", "baixar", Tone.Tinted, ::download).apply { visibility = View.GONE }
    private val actions = context.row(2)
    private val listen = context.roundButton("som", "Ouvir a tradução", 38f, picture = 20f, action = ::speak)
    private val result = context.column(12)
    val input: EditText? = if (editable) EditText(context) else null
    private var text = ""
    private var stop = Stop()
    private var latest: Entry? = null
    private var missing: PackMissing? = null
    val view = context.column(12)

    init {
        val upper = context.column(8) {
            background = rounded(back, context.dpf(22f))
            setPadding(context.dp(18), context.dp(16), context.dp(18), context.dp(16))
            addView(from)
        }
        if (input != null) {
            input.background = null
            input.setPadding(0, 0, 0, 0)
            input.typeface = Fonts.of(context, 400)
            input.setTextSize(TypedValue.COMPLEX_UNIT_SP, 20f)
            input.setTextColor(context.palette.ink)
            input.setHintTextColor(context.palette.faint)
            input.hint = "Escreva ou cole aqui"
            input.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
            input.gravity = Gravity.TOP or Gravity.START
            input.minLines = 3
            input.maxLines = 9
            input.filters = arrayOf(android.text.InputFilter.LengthFilter(LONGEST))
            input.addTextChangedListener(object : TextWatcher {
                override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
                override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
                override fun afterTextChanged(s: Editable) = later(s.toString())
            })
            upper.addView(input, size())
        }
        view.addView(upper)
        result.background = rounded(back, context.dpf(22f))
        result.setPadding(context.dp(18), context.dp(16), context.dp(18), context.dp(8))
        result.addView(context.row { addView(to, size(0, WRAP, 1f)); addView(spinner) })
        result.addView(answer)
        result.addView(problem)
        result.addView(fix)
        actions.addView(listen)
        actions.addView(context.roundButton("copiar", "Copiar a tradução", 38f, picture = 20f) { latest?.let { context.copy(it.translation); stage?.notice("Tradução copiada.", "confirmar") ?: view.tick() } })
        actions.addView(context.roundButton("compartilhar", "Compartilhar a tradução", 38f, picture = 20f) { latest?.let { context.share(it.translation) } })
        // Na folha por cima de outro aplicativo nao cabe outra folha.
        if (editable && stage != null) actions.addView(context.roundButton("lapis", "Corrigir a tradução", 38f, picture = 20f) { latest?.let { entry -> correct(stage, entry) { if (latest == entry) show(it) } } })
        actions.translationX = -context.dpf(6f)
        result.addView(actions)
        view.addView(result)
        show(null)
    }

    internal val ready get() = latest?.translation ?: ""

    private val upperText get() = (view.getChildAt(0) as Stack)

    /** O texto fixo, quando ele veio de outro aplicativo. */
    fun set(new: String) {
        if (input != null) { input.setText(new); input.setSelection(input.text.length); return }
        upperText.addView(context.label(new.trim(), 17f, color = context.palette.dim, lines = 7), size())
        run(new)
    }

    private val waiting = Runnable { run(text) }

    /** Espera um respiro na escrita: traduzir a cada letra faria a frase tremer. */
    private fun later(new: String) {
        text = new
        view.removeCallbacks(waiting)
        stop.stop()
        if (new.isBlank()) show(null) else view.postDelayed(waiting, if (latest == null) 120 else 220)
    }

    private fun run(new: String) {
        text = new
        stop.stop()
        val mine = Stop()
        stop = mine
        missing = null
        val target = prefs.target
        val source = prefs.sourceOrNull
        // So aparece se demorar: a resposta costuma chegar antes.
        view.postDelayed({ if (stop === mine && latest?.original != new) spinner.visibility = View.VISIBLE }, 350)
        app.work.execute {
            try {
                var answer = app.engine.translate(listOf(new), source, target, mine)[0]
                // Ja estava na lingua da pessoa: ela quer o caminho contrario.
                var into = target
                if (source == null && com.lnstudios.telatradutor.nucleo.LanguagePack.code(answer.language) == com.lnstudios.telatradutor.nucleo.LanguagePack.code(target)) {
                    into = if (com.lnstudios.telatradutor.nucleo.LanguagePack.code(target) == "en") "pt-BR" else "en"
                    answer = app.engine.translate(listOf(new), answer.language, into, mine)[0]
                }
                val entry = Entry(System.currentTimeMillis(), new.trim(), answer.text, answer.language, into)
                App.handler.post { if (stop === mine) { mine.stop(); show(entry) } }
            } catch (_: Stopped) {
            } catch (e: PackMissing) { App.handler.post { if (stop === mine) { missing = e; fail("Falta baixar ${Languages.short(e.packs[0].foreign)}: ${Languages.megabytes(e.packs.sumOf { it.downloadBytes })}, uma vez só.", true) } }
            } catch (e: TranslationException) { App.handler.post { if (stop === mine) fail(e.message!!, false) } }
        }
    }

    private fun download() { app.allowedNow = true; fix.visibility = View.GONE; problem.text = "Baixando…"; run(text) }

    private fun fail(message: String, fixable: Boolean) {
        mineDone()
        problem.text = message
        problem.visibility = View.VISIBLE
        fix.visibility = if (fixable) View.VISIBLE else View.GONE
        answer.visibility = View.GONE
        actions.visibility = View.GONE
        result.visibility = View.VISIBLE
    }
    private fun mineDone() { spinner.visibility = View.GONE }

    private fun show(entry: Entry?) {
        mineDone()
        latest = entry
        problem.visibility = View.GONE
        fix.visibility = View.GONE
        from.text = if (entry != null) Languages.name(entry.from) else Languages.name(prefs.source)
        to.text = Languages.name(entry?.to ?: prefs.target)
        answer.visibility = View.VISIBLE
        actions.visibility = if (entry == null) View.INVISIBLE else View.VISIBLE
        answer.text = entry?.translation ?: ""
        answer.minLines = if (editable) 3 else 1
        if (entry != null && result.alpha == 1f && !editable) answer.enter(context.dpf(8f), 300)
    }

    private fun speak() {
        val entry = latest ?: return
        if (app.voice.speaking) return app.voice.stop()
        app.voice.say(entry.translation, entry.to, prefs.speed) { }
        if (!app.voice.speaking) stage?.notice("Este aparelho não tem voz para ${Languages.short(entry.to)}.")
    }

    /** Guarda no historico o que ficou escrito, e nao cada versao do meio do caminho. */
    fun keep() {
        stop.stop()
        view.removeCallbacks(waiting)
        app.voice.stop()
        val entry = latest ?: return
        app.keep(listOf(entry))
    }

    private companion object { const val LONGEST = 5000 }
}

/** Escrever ou colar um texto. */
class TextPage(stage: Stage) : Page(stage) {
    private val screen = ScrollScreen(context, "Escrever", stage::pop, "Traduzir")
    override val root: View = screen.host
    private val pieces = Translating(context, stage, inSheet = false, editable = true)

    init {
        screen.add(pieces.view)
        screen.host.actions.addView(context.roundButton("colar", "Colar", 36f, picture = 20f, back = 0) {
            context.pasted()?.let(pieces::set) ?: stage.notice("Não há texto copiado.")
        })
    }

    override fun shown() {
        val input = pieces.input!!
        if (input.text.isEmpty()) input.postDelayed({
            input.requestFocus()
            (context.getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).showSoftInput(input, 0)
        }, 380)
    }
    internal fun write(text: String) = pieces.set(text)
    internal val answer get() = pieces.ready

    override fun closed() = pieces.keep()
    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
}
