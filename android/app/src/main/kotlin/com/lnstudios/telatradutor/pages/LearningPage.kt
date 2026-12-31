package com.lnstudios.telatradutor.pages

import android.content.ClipData
import android.content.Intent
import android.graphics.Rect
import android.text.InputType
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.BaseAdapter
import android.widget.EditText
import android.widget.ListView
import android.widget.TextView
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Entry
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.Lesson
import com.lnstudios.telatradutor.Photos
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Legal
import com.lnstudios.telatradutor.ui.*

/** Escrever a traducao certa. O aplicativo passa a usa-la para este texto, e [done] recebe a entrada ja corrigida. */
fun correct(stage: Stage, entry: Entry, done: (Entry) -> Unit) {
    val context = stage.context
    val app = context.app
    stage.sheet("Corrigir a tradução") {
        val field = EditText(context).apply {
            background = rounded(palette.inSheet, dpf(18f))
            setPadding(dp(16), dp(14), dp(16), dp(14))
            typeface = Fonts.of(context, 400)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 19f)
            setTextColor(palette.ink)
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
            maxLines = 7
            contentDescription = "A tradução certa"
            setText(entry.translation)
            setSelection(text.length)
        }
        add(context.label(entry.original, 16f, color = context.palette.dim, lines = 6) { setPadding(dp(6), 0, dp(6), 0) })
        add(field)
        add(context.note("Da próxima vez que este texto aparecer, ele sai como você escreveu."))
        add(PillButton(context, "Guardar a correção", "confirmar", Tone.Filled) {
            val right = field.text.toString().trim()
            close()
            if (right.isEmpty() || right == entry.translation.trim()) return@PillButton
            val new = entry.copy(translation = right)
            app.disk.execute {
                app.lessons.correct(entry, right, app.prefs.training)
                app.history.replace(entry, new)
                app.engine.learned()
                App.handler.post { stage.notice("Correção guardada.", "confirmar"); done(new) }
            }
        })
        field.postDelayed({ field.requestFocus() }, 420)
    }
}

/** O que o aplicativo aprende com a pessoa: as correcoes dela, e o caderno de treino se ela permitir. */
class LearningPage(stage: Stage) : Page(stage) {
    private val screen = ScrollScreen(context, "Aprender com você", stage::pop, "Ajustes")
    override val root: View = screen.host
    private val app = context.app
    private val palette = context.palette
    private val corrections = Row(context, "Suas correções", null, Tile(context, "lapis", palette.tileBlue), arrow = true) { stage.push(LessonsPage(stage, notebook = false)) }
    private val notebook = Row(context, "Caderno de treino", null, Tile(context, "livro", palette.tileOrange), arrow = true) { stage.push(LessonsPage(stage, notebook = true)) }

    init {
        screen.add(context.column(8) {
            addView(Group(context).apply { addView(corrections) })
            addView(context.note("Achou uma tradução ruim? No Histórico, toque nela e escolha Corrigir. No Leitor, segure o parágrafo. O mesmo texto passa a sair do seu jeito, e isso funciona sem internet."))
        })
        screen.add(context.column(8) {
            addView(context.heading("Treino da IA"))
            addView(Group(context).apply {
                addView(Row(context, "Ajudar a treinar a IA", null, Tile(context, "aprender", palette.tileOrange), Toggle(context, app.prefs.training, ::allow)))
                addView(notebook)
            })
            addView(context.note("Com a permissão, o aplicativo anota neste aparelho trechos traduzidos e as suas correções. Ficam de fora a imagem, a data, o nome do aplicativo e o que parece dado pessoal. Nada é enviado sozinho: você vê o caderno e manda o arquivo, se quiser. Desligar apaga o caderno."))
        })
        screen.add(Group(context).apply { addView(Row(context, "Política de privacidade", null, Tile(context, "cadeado", palette.tileGray), arrow = true) { stage.push(LegalPage(stage, Legal.PRIVACY, "Voltar")) }) })
    }

    private fun allow(on: Boolean) {
        app.prefs.training = on
        if (on) return shown()
        app.disk.execute {
            val had = app.lessons.noted().isNotEmpty()
            app.lessons.forget()
            App.handler.post { shown(); if (had) stage.notice("O caderno de treino foi apagado.", "lixeira") }
        }
    }

    override fun shown() {
        notebook.visibility = if (app.prefs.training) View.VISIBLE else View.GONE
        app.disk.execute {
            val fixed = app.lessons.corrected().size
            val noted = app.lessons.noted().size
            App.handler.post { corrections.say("$fixed"); notebook.say("$noted") }
        }
    }

    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
}

/** As correcoes, ou o caderno inteiro: tudo o que seria enviado esta aqui, um por um. */
class LessonsPage(stage: Stage, private val notebook: Boolean) : Page(stage) {
    private val app = context.app
    private val palette = context.palette
    private val name = if (notebook) "Caderno de treino" else "Suas correções"
    private val large = context.label(name, 34f, 700) { typeface = Fonts.display(context); setPadding(dp(20), 0, dp(20), 0) }
    private val about = context.label("", 15f, color = palette.dim) { setPadding(dp(20), dp(8), dp(20), dp(16)) }
    private val sender = PillButton(context, "Enviar o caderno", "compartilhar", Tone.Filled) { send() }
    private val list = object : ListView(context) {
        override fun onScrollChanged(l: Int, t: Int, oldl: Int, oldt: Int) { super.onScrollChanged(l, t, oldl, oldt); follow() }
    }
    private val host = TitledHost(context, list, name, stage::pop)
    override val root: View = host
    private var items: List<Lesson> = emptyList()
    private val lines: BaseAdapter = object : BaseAdapter() {
        override fun getCount() = items.size
        override fun getItem(position: Int) = items[position]
        override fun getItemId(position: Int) = position.toLong()
        override fun isEnabled(position: Int) = false
        override fun getView(position: Int, old: View?, parent: ViewGroup): View = ((old ?: PairLine(context)) as PairLine).also {
            val lesson = items[position]
            it.set(lesson.correction ?: lesson.translation, lesson.original, if (notebook && lesson.correction != null) "corrigida" else "", position > 0, position < items.lastIndex) { open(lesson) }
        }
    }

    init {
        list.divider = null
        list.isVerticalScrollBarEnabled = false
        list.clipToPadding = false
        list.selector = android.graphics.drawable.ColorDrawable(0)
        list.overScrollMode = View.OVER_SCROLL_IF_CONTENT_SCROLLS
        list.addHeaderView(context.column {
            addView(large)
            addView(about)
            if (notebook) addView(sender, size { setMargins(dp(16), 0, dp(16), dp(20)) })
        }, null, false)
        list.adapter = lines
        list.setOnScrollListener(object : android.widget.AbsListView.OnScrollListener {
            override fun onScrollStateChanged(view: android.widget.AbsListView?, state: Int) {}
            override fun onScroll(view: android.widget.AbsListView?, first: Int, visible: Int, total: Int) = follow()
        })
        host.actions.addView(context.roundButton("lixeira", "Apagar tudo", 36f, picture = 21f, back = 0, action = ::clear))
        sender.visibility = View.GONE
        host.actions.visibility = View.GONE
    }

    private fun follow() {
        val head = list.getChildAt(0) ?: return
        host.scrolled(if (list.firstVisiblePosition > 0) context.dp(400) else list.paddingTop - head.top, context.dp(44))
    }

    private fun load(): Unit = app.disk.execute {
        val now = if (notebook) app.lessons.noted() else app.lessons.corrected()
        App.handler.post {
            items = now
            about.text = when {
                notebook && now.isEmpty() -> "O caderno está vazio. Ele se enche enquanto você traduz."
                notebook -> "É isto, e só isto, que vai no arquivo se você enviar. Toque em um trecho para tirar do caderno."
                now.isEmpty() -> "Nenhuma ainda. No Histórico, toque em uma tradução e escolha Corrigir."
                else -> "Estes textos saem como você escreveu. Toque em um para mudar ou desfazer."
            }
            sender.visibility = if (notebook && now.isNotEmpty()) View.VISIBLE else View.GONE
            host.actions.visibility = if (now.isEmpty()) View.GONE else View.VISIBLE
            lines.notifyDataSetChanged()
        }
    }

    /** Muda o que esta guardado e mostra como ficou. */
    private fun change(action: () -> Unit) { app.disk.execute { action(); app.engine.learned() }; load() }

    private fun open(lesson: Lesson): Sheet = stage.sheet(null) {
        fun block(title: String, text: String, color: Int, size: Float, ink: Int = palette.ink) = add(context.column(6) {
            setPadding(dp(6), dp(2), dp(6), 0)
            addView(context.label(title, 14f, 600, color))
            addView(context.label(text, size, color = ink) { setTextIsSelectable(true); setLineSpacing(0f, 1.15f) })
        })
        block(Languages.name(lesson.from), lesson.original, palette.dim, 17f, palette.dim)
        if (lesson.correction != null) {
            block("O aplicativo disse", lesson.translation, palette.dim, 17f, palette.dim)
            block("Você corrigiu", lesson.correction, palette.orange, 20f)
        } else block(Languages.name(lesson.to), lesson.translation, palette.orange, 20f)
        if (notebook) add(PillButton(context, "Tirar do caderno", "lixeira", Tone.Danger) { close(); change { app.lessons.remove(lesson) } })
        else {
            add(PillButton(context, "Mudar a correção", "lapis", Tone.Tinted) { correct(stage, Entry(0, lesson.original, lesson.correction ?: lesson.translation, lesson.from, lesson.to)) { load() } })
            add(PillButton(context, "Voltar à tradução do aplicativo", null, Tone.Danger) { close(); change { app.lessons.undo(lesson) } })
        }
    }

    private fun clear() = stage.sheet(if (notebook) "Apagar o caderno?" else "Desfazer as correções?") {
        add(context.note(if (notebook) "Os ${items.size} trechos somem deste aparelho. As suas correções continuam valendo." else "Os textos corrigidos voltam a sair como o aplicativo traduz."))
        add(PillButton(context, if (notebook) "Apagar tudo" else "Desfazer todas", "lixeira", Tone.Danger) { close(); change { if (notebook) app.lessons.forget() else app.lessons.undoAll() } })
    }

    private fun send() = stage.sheet("Enviar o caderno") {
        add(context.note("Vai um arquivo de texto com ${items.size} ${if (items.size == 1) "trecho" else "trechos"}. Escolha por onde mandar à LN STUDIOS. Não publique o arquivo na internet: ele tem partes do que você leu."))
        add(PillButton(context, "Escolher o aplicativo", "compartilhar", Tone.Filled) {
            close()
            val file = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_STREAM, Photos.notebookUri).putExtra(Intent.EXTRA_SUBJECT, "Caderno de treino do Tela Tradutor").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            file.clipData = ClipData.newRawUri(null, Photos.notebookUri)
            try { context.startActivity(Intent.createChooser(file, null)) } catch (_: RuntimeException) { stage.notice("Este aparelho não tem um aplicativo para isso.") }
        })
    }

    override fun shown() { load() }
    override fun insets(edges: Rect, keyboard: Int) {
        host.insets(edges)
        list.setPadding(0, edges.top + context.dp(52), 0, maxOf(edges.bottom, keyboard) + context.dp(20))
    }
    override fun toTop() = list.smoothScrollToPosition(0)
}

/** Uma traducao numa lista comprida: a traducao, o original embaixo e uma palavra no canto. As vizinhas formam um cartao so. */
class PairLine(context: android.content.Context) : android.widget.FrameLayout(context) {
    private val translation = context.label("", 17f, lines = 2)
    private val original = context.label("", 14f, color = palette.dim, lines = 1)
    private val end: TextView = context.label("", 13f, color = palette.faint, lines = 1)
    private val rule = View(context).apply { setBackgroundColor(palette.line) }
    private val card = context.column(3) {
        setPadding(dp(18), dp(12), dp(16), dp(12))
        addView(translation)
        addView(context.row(8) { addView(original, size(0, WRAP, 1f)); addView(end) })
    }

    init {
        addView(card, frame { setMargins(dp(16), 0, dp(16), 0) })
        addView(rule, frame(MATCH, maxOf(1, dp(.5f)), Gravity.TOP) { setMargins(dp(34), 0, dp(16), 0) })
        card.isClickable = true
    }

    fun set(translation: String, original: String, end: String, above: Boolean, below: Boolean, open: () -> Unit) {
        this.translation.text = translation.replace('\n', ' ')
        this.original.text = original.replace('\n', ' ')
        this.end.text = end
        card.setOnClickListener { open() }
        rule.visibility = if (above) View.VISIBLE else View.GONE
        val r = dpf(22f)
        val a = if (above) 0f else r
        val b = if (below) 0f else r
        val corners = floatArrayOf(a, a, a, a, b, b, b, b)
        card.background = android.graphics.drawable.StateListDrawable().apply {
            setExitFadeDuration(260)
            addState(intArrayOf(android.R.attr.state_pressed), rounded(palette.pressed, 0f).apply { cornerRadii = corners })
            addState(intArrayOf(), rounded(palette.card, 0f).apply { cornerRadii = corners })
        }
    }
}
