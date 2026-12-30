package com.lnstudios.telatradutor.pages

import android.graphics.Rect
import android.text.Editable
import android.text.TextWatcher
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.AbsListView
import android.widget.BaseAdapter
import android.widget.EditText
import android.widget.ListView
import android.widget.TextView
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Entry
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.ui.*
import java.text.DateFormat
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale

/** O que ja foi traduzido, do mais novo para o mais antigo, com busca. */
class HistoryPage(stage: Stage) : TabPage(stage) {
    private val app = context.app
    private val palette = context.palette
    private val large: TextView = context.label("Histórico", 34f, 700) { typeface = Fonts.display(context); setPadding(context.dp(20), 0, context.dp(20), context.dp(14)) }
    private val search = EditText(context)
    private val empty = context.column(10) {
        gravity = Gravity.CENTER_HORIZONTAL
        setPadding(context.dp(30), context.dp(90), context.dp(30), 0)
        addView(IconView(context, "tempo", 54f, palette.faint, 1.4f), size(WRAP, WRAP))
        addView(context.label("Nada por aqui ainda", 20f, 700) { gravity = Gravity.CENTER }, size())
        addView(context.label("O que você traduzir aparece aqui, só neste aparelho.", 15.5f, color = palette.dim) { gravity = Gravity.CENTER }, size())
        visibility = View.GONE
    }
    private val list = object : ListView(context) {
        override fun onScrollChanged(l: Int, t: Int, oldl: Int, oldt: Int) { super.onScrollChanged(l, t, oldl, oldt); follow() }
    }
    private val host = TitledHost(context, list, "Histórico", null)
    override val root: View = host
    private var all: List<Entry> = emptyList()

    /** Um dia (String) ou uma traducao (Entry). */
    private var items: List<Any> = emptyList()
    private val adapter = Entries()

    override var scroll: Int
        get() = list.firstVisiblePosition
        set(value) { list.post { list.setSelection(value) } }

    init {
        search.background = rounded(palette.field, context.dpf(14f))
        search.setPadding(context.dp(40), context.dp(11), context.dp(14), context.dp(11))
        search.typeface = Fonts.of(context, 400)
        search.setTextSize(TypedValue.COMPLEX_UNIT_SP, 17f)
        search.setTextColor(palette.ink)
        search.setHintTextColor(palette.dim)
        search.hint = "Buscar"
        search.isSingleLine = true
        search.imeOptions = android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH
        search.setOnEditorActionListener { _, _, _ -> stage.hideKeyboard(); true }
        search.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable) = fill()
        })
        list.divider = null
        list.isVerticalScrollBarEnabled = false
        list.clipToPadding = false
        list.selector = android.graphics.drawable.ColorDrawable(0)
        list.overScrollMode = View.OVER_SCROLL_IF_CONTENT_SCROLLS
        list.addHeaderView(context.column {
            addView(large)
            addView(android.widget.FrameLayout(context).apply {
                addView(search, frame { setMargins(context.dp(16), 0, context.dp(16), 0) })
                addView(IconView(context, "buscar", 19f, palette.dim, 2.1f), frame(WRAP, WRAP, Gravity.CENTER_VERTICAL or Gravity.START) { marginStart = context.dp(28) })
            })
            addView(empty)
        }, null, false)
        list.adapter = adapter
        list.setOnScrollListener(object : AbsListView.OnScrollListener {
            override fun onScrollStateChanged(view: AbsListView?, state: Int) { if (state == AbsListView.OnScrollListener.SCROLL_STATE_TOUCH_SCROLL) stage.hideKeyboard() }
            override fun onScroll(view: AbsListView?, first: Int, visible: Int, total: Int) = follow()
        })
        host.actions.addView(context.roundButton("lixeira", "Apagar o histórico", 36f, picture = 21f, back = 0, action = ::clear))
    }

    private fun follow() {
        val head = list.getChildAt(0) ?: return
        host.scrolled(if (list.firstVisiblePosition > 0) context.dp(400) else list.paddingTop - head.top, context.dp(44))
    }

    private fun load() {
        app.disk.execute {
            val now = app.history.all()
            App.handler.post { all = now; fill() }
        }
    }

    private fun fill() {
        val wanted = search.text.toString().trim()
        val found = if (wanted.isEmpty()) all else all.filter { it.original.contains(wanted, true) || it.translation.contains(wanted, true) }
        val days = ArrayList<Any>()
        var last = ""
        for (entry in found) {
            val day = day(entry.at)
            if (day != last) { days += day; last = day }
            days += entry
        }
        items = days
        search.visibility = if (all.isEmpty()) View.GONE else View.VISIBLE
        (search.parent as View).visibility = search.visibility
        host.actions.visibility = if (all.isEmpty()) View.GONE else View.VISIBLE
        empty.visibility = if (found.isEmpty()) View.VISIBLE else View.GONE
        (empty.getChildAt(1) as TextView).text = if (all.isEmpty()) "Nada por aqui ainda" else "Nenhum resultado"
        (empty.getChildAt(2) as TextView).text = if (!app.prefs.keepHistory && all.isEmpty()) "Guardar histórico está desligado nos Ajustes." else if (all.isEmpty()) "O que você traduzir aparece aqui, só neste aparelho." else "Tente outra palavra, no original ou na tradução."
        adapter.notifyDataSetChanged()
    }

    private fun day(at: Long): String {
        val then = Calendar.getInstance().apply { timeInMillis = at }
        val now = Calendar.getInstance()
        fun same() = then.get(Calendar.YEAR) == now.get(Calendar.YEAR) && then.get(Calendar.DAY_OF_YEAR) == now.get(Calendar.DAY_OF_YEAR)
        if (same()) return "Hoje"
        now.add(Calendar.DAY_OF_YEAR, -1)
        if (same()) return "Ontem"
        return SimpleDateFormat(if (then.get(Calendar.YEAR) == Calendar.getInstance().get(Calendar.YEAR)) "d 'de' MMMM" else "d 'de' MMMM 'de' yyyy", BR).format(Date(at))
    }

    private fun clear() = stage.sheet("Apagar o histórico?") {
        add(context.note("As ${all.size} traduções guardadas somem deste aparelho. Os livros do Leitor ficam."))
        add(PillButton(context, "Apagar tudo", "lixeira", Tone.Danger) { close(); app.disk.execute { app.history.clear() }; load() })
    }

    private fun open(entry: Entry) = stage.sheet(null) {
        add(context.column(6) {
            setPadding(context.dp(6), context.dp(4), context.dp(6), 0)
            addView(context.label(Languages.name(entry.from), 14f, 600, palette.dim))
            addView(context.label(entry.original, 17f, color = palette.dim) { setTextIsSelectable(true) })
        })
        add(context.column(6) {
            setPadding(context.dp(6), 0, context.dp(6), 0)
            addView(context.label(Languages.name(entry.to), 14f, 600, palette.orange))
            addView(context.label(entry.translation, 21f) { setTextIsSelectable(true); setLineSpacing(0f, 1.2f) })
        })
        add(context.row(4) {
            addView(context.roundButton("som", "Ouvir a tradução", 44f, picture = 22f) { app.voice.say(entry.translation, entry.to, app.prefs.speed) { } })
            addView(context.roundButton("copiar", "Copiar a tradução", 44f, picture = 22f) { context.copy(entry.translation); stage.notice("Tradução copiada.", "confirmar") })
            addView(context.roundButton("compartilhar", "Compartilhar", 44f, picture = 22f) { context.share(entry.translation) })
            addView(View(context), size(0, 1, 1f))
            addView(context.roundButton("lixeira", "Apagar", 44f, palette.red, picture = 22f) { close(); app.disk.execute { app.history.remove(entry) }; load() })
        })
    }

    private inner class Entries : BaseAdapter() {
        override fun getCount() = items.size
        override fun getItem(position: Int) = items[position]
        override fun getItemId(position: Int) = position.toLong()
        override fun getViewTypeCount() = 2
        override fun getItemViewType(position: Int) = if (items[position] is String) 0 else 1
        override fun isEnabled(position: Int) = false

        override fun getView(position: Int, old: View?, parent: ViewGroup): View {
            val item = items[position]
            if (item is String) return ((old ?: context.label("", 20f, 700) { setPadding(context.dp(34), context.dp(22), context.dp(20), context.dp(10)) }) as TextView).apply { text = item }
            item as Entry
            val view = old ?: Line()
            (view as Line).set(item, items.getOrNull(position - 1) is Entry, items.getOrNull(position + 1) is Entry)
            return view
        }
    }

    /** Uma traducao na lista. As do mesmo dia formam um cartao so. */
    private inner class Line : android.widget.FrameLayout(context) {
        private val translation = context.label("", 17f, lines = 2)
        private val original = context.label("", 14f, color = palette.dim, lines = 1)
        private val time = context.label("", 13f, color = palette.faint, lines = 1)
        private val rule = View(context).apply { setBackgroundColor(palette.line) }
        private val card = context.column(3) {
            setPadding(context.dp(18), context.dp(12), context.dp(16), context.dp(12))
            addView(translation)
            addView(context.row(8) { addView(original, size(0, WRAP, 1f)); addView(time) })
        }
        private var entry: Entry? = null

        init {
            addView(card, frame { setMargins(context.dp(16), 0, context.dp(16), 0) })
            addView(rule, frame(MATCH, maxOf(1, context.dp(.5f))) { setMargins(context.dp(34), 0, context.dp(16), 0) })
            card.isClickable = true
            card.setOnClickListener { entry?.let(::open) }
        }

        fun set(entry: Entry, above: Boolean, below: Boolean) {
            this.entry = entry
            translation.text = entry.translation.replace('\n', ' ')
            original.text = entry.original.replace('\n', ' ')
            time.text = clock.format(Date(entry.at))
            rule.visibility = if (above) View.VISIBLE else View.GONE
            val r = context.dpf(22f)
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

    private val clock = DateFormat.getTimeInstance(DateFormat.SHORT, BR)

    override fun shown() = load()
    override fun insets(edges: Rect, keyboard: Int) {
        host.insets(edges)
        list.setPadding(0, edges.top + context.dp(18), 0, maxOf(edges.bottom, keyboard) + context.dp(20))
    }
    override fun toTop() = list.smoothScrollToPosition(0)

    private companion object { val BR: Locale = Locale.forLanguageTag("pt-BR") }
}
