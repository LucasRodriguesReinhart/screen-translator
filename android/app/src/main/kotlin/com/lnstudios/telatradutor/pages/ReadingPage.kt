package com.lnstudios.telatradutor.pages

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Rect
import android.graphics.Typeface
import android.graphics.drawable.ColorDrawable
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.AbsListView
import android.widget.BaseAdapter
import android.widget.ListView
import android.widget.TextView
import com.lnstudios.telatradutor.Entry
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Book
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.PackMissing
import com.lnstudios.telatradutor.nucleo.PieceKind
import com.lnstudios.telatradutor.nucleo.Reading
import com.lnstudios.telatradutor.nucleo.ReadingFeed
import com.lnstudios.telatradutor.nucleo.Script
import com.lnstudios.telatradutor.ui.*
import kotlin.math.roundToInt

/** As cores da folha em que se le. */
private class Paper(val name: String, val back: Int, val ink: Int, val dim: Int, val dark: Boolean)

/** Um livro aberto: a traducao corrida, com a letra e a folha que a pessoa escolheu. Tocar num paragrafo mostra o original dele. */
class ReadingPage(stage: Stage, private val book: Book, private var reading: Reading) : Page(stage) {
    private val app = context.app
    private val prefs = app.prefs
    private val target = prefs.target
    private val right = Script.isRightToLeft(target)
    private val papers = listOf(
        if (context.isDark) Paper("Escuro", 0xFF000000.toInt(), 0xFFE9E9EC.toInt(), 0xFF8C8C94.toInt(), true) else Paper("Branco", -1, 0xFF17171B.toInt(), 0xFF6B6B74.toInt(), false),
        Paper("Sépia", 0xFFF6EEDD.toInt(), 0xFF3B2F20.toInt(), 0xFF857355.toInt(), false),
        Paper("Cinza", 0xFF4A4A4D.toInt(), 0xFFF0F0F2.toInt(), 0xFFB6B6BC.toInt(), true),
        Paper("Noite", 0xFF0E1420.toInt(), 0xFFCAD3E2.toInt(), 0xFF7F8BA0.toInt(), true))
    private var paper = papers[prefs.readerPaper.coerceIn(0, 3)]
    private val opened = HashSet<Int>()
    private val adapter = Pieces()
    private val list = object : ListView(context) {
        override fun onSizeChanged(w: Int, h: Int, ow: Int, oh: Int) { super.onSizeChanged(w, h, ow, oh); post(::look) }
    }
    private val host = TitledHost(context, list, book.title, stage::pop)
    private val progress = context.label("", 12.5f, 600, 0, 1)
    private val play = context.roundButton("jogar", "Ouvir", 36f, back = 0, picture = 22f, action = ::speak)
    override val root = android.widget.FrameLayout(context).apply { addView(host, frame(MATCH, MATCH)); addView(progress, frame(WRAP, WRAP, Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL)) }

    private var feed = feed()
    private var spoken = -1
    private var asked = false
    private var last = reading.place
    private val fresh = HashMap<Int, String>()
    private val chapters = book.pieces.indices.filter { book.pieces[it].kind == PieceKind.Title }

    init {
        host.actions.addView(play)
        if (chapters.isNotEmpty()) host.actions.addView(context.roundButton("lista", "Capítulos", 36f, back = 0, picture = 22f, action = ::contents))
        host.actions.addView(context.roundButton("letras", "Letra e folha", 36f, back = 0, picture = 23f, action = ::looks))
        (host.small.layoutParams as ViewGroup.MarginLayoutParams).let { it.marginStart = context.dp(52); it.marginEnd = context.dp(if (chapters.isEmpty()) 100 else 144) }
        host.small.gravity = Gravity.CENTER_VERTICAL or Gravity.START
        host.small.alpha = 1f
        list.divider = null
        list.isVerticalScrollBarEnabled = false
        list.clipToPadding = false
        list.selector = ColorDrawable(0)
        list.overScrollMode = View.OVER_SCROLL_IF_CONTENT_SCROLLS
        list.adapter = adapter
        list.setOnItemClickListener { _, _, i, _ -> tap(i) }
        list.setOnItemLongClickListener { _, _, i, _ -> menu(i); true }
        list.setOnScrollListener(object : AbsListView.OnScrollListener {
            override fun onScrollStateChanged(view: AbsListView?, state: Int) { awake(); if (state == AbsListView.OnScrollListener.SCROLL_STATE_IDLE) look() }
            override fun onScroll(view: AbsListView?, first: Int, visible: Int, total: Int) { host.bar.strength = if (first > 0 || (list.getChildAt(0)?.top ?: 0) < list.paddingTop - context.dp(4)) 1f else 0f; place() }
        })
        list.setSelection(reading.place.coerceIn(0, book.pieces.lastIndex))
        dress()
        listenFeed()
    }

    private fun feed(): ReadingFeed {
        val source = reading.language
        return ReadingFeed(book.pieces, app.work, app.main) { texts, stop ->
            val answers = app.engine.translate(texts, source, target, stop)
            if (source == null) answers.groupingBy { it.language }.eachCount().maxByOrNull { it.value }?.let { guessed = it.key }
            val away = answers.filter { it.later }.flatMap { app.packs.missing(it.language, target).orEmpty() }
            if (away.isNotEmpty()) app.main.execute { if (!stop.stopped) await(away) }
            answers.map { if (it.later) null else it.text }
        }.also { feed -> app.library.translations(reading, target).forEach { (i, text) -> feed.restore(i, text) } }
    }
    @Volatile private var guessed: String? = null

    /** Idiomas de um ou outro paragrafo do livro. Quando chegam, eles saem do original. */
    private val lacking = HashSet<LanguagePack>()
    private var giveUp: () -> Unit = {}
    private fun await(packs: List<LanguagePack>) {
        if (!lacking.addAll(packs)) return
        giveUp()
        giveUp = app.packs.await(lacking.toList()) { app.main.execute { lacking.clear(); feed.again() } }
    }

    private fun listenFeed() {
        feed.arrived = { arrived ->
            arrived.forEach { i -> if (!feed.isLater(i)) feed[i]?.let { fresh[i] = it } }
            if (fresh.size >= 24) save()
            for (k in 0 until list.childCount) {
                val i = list.firstVisiblePosition + k
                if (i in arrived) (list.getChildAt(k) as? Paragraph)?.arrive(i)
            }
            if (spoken in arrived) speakFrom(spoken)
        }
        feed.failed = { e ->
            if (e is PackMissing) missing(e) else stage.notice(e.message ?: "A tradução falhou. Role a página para tentar de novo.")
            if (spoken >= 0) stopVoice()
        }
    }

    /** O que esta a vista vai ao tradutor primeiro. */
    private fun look() {
        if (list.childCount == 0) return
        feed.look(list.firstVisiblePosition, list.lastVisiblePosition)
    }

    private fun missing(e: PackMissing) {
        if (asked) return
        asked = true
        stage.sheet("Baixar ${Languages.short(e.packs[0].foreign)}?") {
            add(context.note("Este texto precisa de um idioma que ainda não está no aparelho: ${Languages.megabytes(e.packs.sumOf { it.downloadBytes })}, uma vez só. Você está na internet do celular."))
            add(PillButton(context, "Baixar agora", "baixar", Tone.Filled) { close(); app.allowedNow = true; stage.notice("Baixando. A tradução aparece assim que chegar.", "baixar", context.palette.blueText); look() })
        }
    }

    internal val atStart get() = list.firstVisiblePosition == 0 && list.getChildAt(0).top == list.paddingTop
    internal fun translated(count: Int) = (0 until minOf(count, book.pieces.size)).all { book.pieces[it].kind == PieceKind.Break || feed[it] != null }

    private fun tap(i: Int) {
        if (book.pieces[i].kind == PieceKind.Break) return
        if (spoken >= 0) return speakFrom(i)
        if (prefs.readerOriginal || feed[i] == null) return
        if (!opened.add(i)) opened.remove(i)
        (list.getChildAt(i - list.firstVisiblePosition) as? Paragraph)?.toggle(i)
    }

    internal fun menu(i: Int) {
        val piece = book.pieces[i]
        if (piece.kind == PieceKind.Break) return
        stage.sheet(null) {
            val answer = feed[i]
            if (answer != null) add(context.label(answer, 20f) { setTextIsSelectable(true); setLineSpacing(0f, 1.2f); setPadding(context.dp(6), context.dp(6), context.dp(6), 0) })
            add(context.label(piece.text, 16f, color = context.palette.dim) { setTextIsSelectable(true); setLineSpacing(0f, 1.2f); setPadding(context.dp(6), 0, context.dp(6), 0) })
            add(Group(context, true).apply {
                addView(Row(context, "Ouvir a partir daqui", null, IconView(context, "som", 22f, palette.blueText)) { close(); speakFrom(i) })
                if (answer != null && answer != piece.text) addView(Row(context, "Corrigir a tradução", null, IconView(context, "lapis", 22f, palette.blueText)) { close(); fix(i, piece.text, answer) })
                if (answer != null) addView(Row(context, "Copiar a tradução", null, IconView(context, "copiar", 22f, palette.blueText)) { close(); context.copy(answer); stage.notice("Tradução copiada.", "confirmar") })
                addView(Row(context, "Copiar o original", null, IconView(context, "copiar", 22f, palette.blueText)) { close(); context.copy(piece.text); stage.notice("Original copiado.", "confirmar") })
            })
        }
    }

    private fun fix(i: Int, original: String, answer: String) = correct(stage, Entry(System.currentTimeMillis(), original, answer, reading.language ?: guessed ?: "", target)) {
        feed.restore(i, it.translation)
        fresh[i] = it.translation
        save()
        adapter.notifyDataSetChanged()
    }

    // ---- voz ----

    private fun speak() = if (spoken >= 0) stopVoice() else speakFrom(list.firstVisiblePosition + if ((list.getChildAt(0)?.bottom ?: 0) < list.paddingTop + context.dp(30)) 1 else 0)

    private fun speakFrom(start: Int) {
        val i = (start until book.pieces.size).firstOrNull { book.pieces[it].kind != PieceKind.Break } ?: return stopVoice()
        app.voice.stop()
        spoken = i
        (play.getChildAt(1) as IconView).icon = "pausar"
        play.contentDescription = "Parar de ouvir"
        awake()
        mark()
        if (i !in list.firstVisiblePosition..list.lastVisiblePosition || (list.getChildAt(i - list.firstVisiblePosition)?.top ?: 0) > list.height * .6f) list.smoothScrollToPositionFromTop(i, list.paddingTop + context.dp(20), 420)
        // Ainda nao chegou: a voz comeca quando chegar.
        val text = feed[i] ?: return feed.look(i, i + 3)
        app.voice.say(text, target, prefs.speed) { whole ->
            if (spoken != i) return@say
            if (whole) speakFrom(i + 1) else { stopVoice(); if (!paused) stage.notice("Este aparelho não tem voz para ${Languages.short(target)}. Ela é instalada nos Ajustes do Android, em Conversão de texto em voz.") }
        }
        feed.look(i, i + 4)
    }
    private var paused = false

    private fun stopVoice() {
        if (spoken < 0) return
        spoken = -1
        paused = true
        app.voice.stop()
        paused = false
        (play.getChildAt(1) as IconView).icon = "jogar"
        play.contentDescription = "Ouvir"
        awake()
        mark()
    }

    private fun mark() { for (k in 0 until list.childCount) (list.getChildAt(k) as? Paragraph)?.spoken(list.firstVisiblePosition + k == spoken) }

    /** Lendo ou ouvindo, a tela nao apaga. Sem ninguem mexer por um tempo, volta a valer o que a pessoa escolheu no aparelho. */
    private fun awake() {
        window(true)
        root.removeCallbacks(sleep)
        root.postDelayed(sleep, 5 * 60_000L)
    }
    private val sleep: Runnable = Runnable { if (spoken >= 0) awake() else window(false) }
    private fun window(on: Boolean) = if (on) activity.window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON) else activity.window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)

    // ---- capitulos, letra e folha ----

    internal fun contents() {
        feed.ask(chapters.take(200))
        val here = chapters.lastOrNull { it <= list.firstVisiblePosition } ?: -1
        stage.sheet("Capítulos") {
            val rows = ArrayList<Pair<Int, TextView>>()
            val inside = ListView(context)
            inside.divider = null
            inside.isVerticalScrollBarEnabled = false
            inside.selector = ColorDrawable(0)
            inside.adapter = object : BaseAdapter() {
                override fun getCount() = chapters.size
                override fun getItem(p: Int) = chapters[p]
                override fun getItemId(p: Int) = p.toLong()
                override fun getView(p: Int, old: View?, parent: ViewGroup) = ((old as? TextView) ?: context.label("", 17f, lines = 2) { setPadding(context.dp(24), context.dp(14), context.dp(24), context.dp(14)) }).apply {
                    val i = chapters[p]
                    text = (feed[i] ?: book.pieces[i].text).replace('\n', ' ')
                    typeface = Fonts.of(context, if (i == here) 700 else 400)
                    setTextColor(if (i == here) context.palette.blueText else context.palette.ink)
                    rows += i to this
                }
            }
            inside.setOnItemClickListener { _, _, p, _ -> close(); stopVoice(); this@ReadingPage.list.setSelection(chapters[p]); this@ReadingPage.list.post(::look) }
            list = inside
            inside.setSelection(maxOf(0, chapters.indexOf(here) - 2))
        }
    }

    internal fun looks() {
        stage.sheet("Letra e folha") {
            add(context.row(10) {
                setPadding(context.dp(6), 0, context.dp(6), 0)
                addView(context.label("A", 15f, 600, context.palette.dim))
                addView(Slider(context, "Tamanho da letra", 14f, 34f, 1f, prefs.readerSize, { "${it.roundToInt()}" }) { value, _ -> prefs.readerSize = value; restyle() }, size(0, WRAP, 1f))
                addView(context.label("A", 27f, 600, context.palette.dim))
            })
            add(Segmented(context, listOf("Com serifa", "Sem serifa"), if (prefs.readerSerif) 0 else 1) { prefs.readerSerif = it == 0; restyle() })
            val swatches = ArrayList<Swatch>()
            add(context.row(0) {
                for ((i, p) in papers.withIndex()) addView(Swatch(context, p, i == prefs.readerPaper) {
                    prefs.readerPaper = i
                    paper = p
                    swatches.forEachIndexed { k, s -> s.set(k == i) }
                    dress()
                }.also { swatches += it }, size(0, WRAP, 1f))
            })
            add(Group(context, true).apply {
                addView(Row(context, "Mostrar o original junto", "Embaixo de cada parágrafo.", end = Toggle(context, prefs.readerOriginal) { prefs.readerOriginal = it; opened.clear(); restyle() }))
                addView(Row(context, "Idioma do texto", null, arrow = true) { language() }.apply { say(Languages.short(reading.language ?: guessed)) })
            })
        }
    }

    private fun language() = LanguageSheet.open(stage, "Idioma do texto", reading.language ?: "", true, target) { code ->
        stopVoice()
        save()
        reading = reading.copy(language = code.ifEmpty { null })
        feed.close()
        fresh.clear()
        giveUp()
        lacking.clear()
        guessed = null
        asked = false
        feed = feed()
        listenFeed()
        adapter.notifyDataSetChanged()
        list.post(::look)
    }

    /** Muda a letra sem perder a linha que estava sendo lida. */
    private fun restyle() {
        val first = list.firstVisiblePosition
        val child = list.getChildAt(0)
        // A mesma fracao do paragrafo continua no alto da tela.
        val share = if (child == null || child.height == 0) 0f else (list.paddingTop - child.top).toFloat() / child.height
        adapter.notifyDataSetChanged()
        list.setSelectionFromTop(first, 0)
        list.viewTreeObserver.addOnPreDrawListener(object : android.view.ViewTreeObserver.OnPreDrawListener {
            override fun onPreDraw(): Boolean {
                list.viewTreeObserver.removeOnPreDrawListener(this)
                val now = list.getChildAt(0) ?: return true
                if (share > 0) list.setSelectionFromTop(first, -(now.height * share).roundToInt())
                look()
                return share <= 0
            }
        })
    }

    private fun dress() {
        host.setBackgroundColor(paper.back)
        list.setBackgroundColor(paper.back)
        progress.setTextColor(paper.dim)
        adapter.notifyDataSetChanged()
        bars()
    }

    /** As barras do sistema acompanham a folha: letras escuras numa folha clara. */
    @Suppress("DEPRECATION")
    private fun bars(light: Boolean = !paper.dark) {
        if (android.os.Build.VERSION.SDK_INT >= 30) {
            val both = android.view.WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS
            activity.window.insetsController?.setSystemBarsAppearance(if (light) both else 0, both)
        }
    }

    private fun place() {
        if (list.childCount == 0) return
        val here = list.firstVisiblePosition
        val end = list.lastVisiblePosition >= book.pieces.lastIndex && (list.getChildAt(list.childCount - 1)?.bottom ?: Int.MAX_VALUE) <= list.height - list.paddingBottom + context.dp(8)
        last = if (end) book.pieces.lastIndex else here
        val percent = if (book.pieces.size <= 1) 100 else Math.round(100f * last / (book.pieces.size - 1))
        val text = "$percent%"
        if (progress.text.toString() != text) progress.text = text
    }

    private fun save() {
        val answers = HashMap(fresh)
        fresh.clear()
        val now = reading.copy(place = last)
        reading = now
        app.disk.execute { app.main.execute { app.library.keep(now) }; if (answers.isNotEmpty()) app.library.remember(now, target, answers) }
    }

    override fun shown() { list.post(::look); bars(); awake() }
    override fun hidden() { stopVoice(); save(); bars(!context.isDark); root.removeCallbacks(sleep); window(false) }
    override fun closed() { giveUp(); feed.close(); window(false) }

    /** O paragrafo no alto da pagina, e quanto dele ja passou. */
    private var high = reading.place.coerceIn(0, book.pieces.lastIndex) to 0

    override fun insets(edges: Rect, keyboard: Int) {
        host.insets(edges)
        val side = maxOf(context.dp(22), (context.resources.displayMetrics.widthPixels - context.dp(620)) / 2)
        // A linha que estava no alto continua no alto, embaixo da barra. Dois avisos seguidos chegam antes de a lista se arrumar: as
        // linhas ainda estao onde o primeiro as achou, e vale o que ele viu.
        if (!list.isLayoutRequested && list.childCount > 0) high = list.firstVisiblePosition to list.getChildAt(0).top - list.paddingTop
        list.setPadding(edges.left + side - context.dp(10), edges.top + context.dp(56), edges.right + side - context.dp(10), edges.bottom + context.dp(56))
        // A lista conta a partir da margem que tinha na ultima arrumacao, e nao da nova.
        list.setSelectionFromTop(high.first, high.second + list.paddingTop - list.listPaddingTop)
        (progress.layoutParams as ViewGroup.MarginLayoutParams).bottomMargin = edges.bottom + context.dp(10)
        progress.requestLayout()
    }

    // ---- os paragrafos ----

    private inner class Pieces : BaseAdapter() {
        override fun getCount() = book.pieces.size
        override fun getItem(i: Int) = book.pieces[i]
        override fun getItemId(i: Int) = i.toLong()
        override fun getView(i: Int, old: View?, parent: ViewGroup): View = ((old as? Paragraph) ?: Paragraph(context)).apply { set(i) }
    }

    private inner class Paragraph(context: Context) : Stack(context, true, 0) {
        private val main = context.label("")
        private val under = context.label("")
        private val back = Paint(Paint.ANTI_ALIAS_FLAG)
        private var lit = false

        init {
            setWillNotDraw(false)
            setPadding(context.dp(10), 0, context.dp(10), 0)
            addView(main, size())
            addView(under, size())
            layoutParams = AbsListView.LayoutParams(MATCH, WRAP)
        }

        fun set(i: Int) {
            val piece = book.pieces[i]
            val title = piece.kind == PieceKind.Title
            val size = prefs.readerSize * if (!title) 1f else if (piece.text.length < 40) 1.5f else 1.25f
            main.animate().cancel()
            main.alpha = 1f
            main.typeface = if (prefs.readerSerif) Typeface.create(Typeface.SERIF, if (title) Typeface.BOLD else Typeface.NORMAL) else Fonts.of(context, if (title) 700 else 400)
            main.setTextSize(TypedValue.COMPLEX_UNIT_SP, size)
            main.setLineSpacing(0f, if (title) 1.12f else 1.32f)
            main.textDirection = if (this@ReadingPage.right) View.TEXT_DIRECTION_RTL else View.TEXT_DIRECTION_FIRST_STRONG
            val gap = context.sp(prefs.readerSize)
            main.setPadding(0, (if (title) gap * 1.5f else gap * .34f).roundToInt(), 0, (gap * if (title) .5f else .34f).roundToInt())
            if (piece.kind == PieceKind.Break) {
                main.text = "·  ·  ·"
                main.gravity = Gravity.CENTER
                main.setTextColor(paper.dim)
                under.visibility = GONE
                return
            }
            main.gravity = Gravity.START
            val answer = feed[i]
            main.text = answer ?: piece.text
            // O original fica apagado enquanto a traducao nao chega: da para comecar a ler, e se ve o que falta.
            main.setTextColor(if (answer == null) paper.dim else paper.ink)
            original(i, answer)
            spoken(i == spoken)
        }

        private fun original(i: Int, answer: String?) {
            val show = answer != null && answer != book.pieces[i].text && (prefs.readerOriginal || i in opened)
            under.visibility = if (show) VISIBLE else GONE
            if (!show) return
            under.text = book.pieces[i].text
            under.typeface = if (prefs.readerSerif) Typeface.create(Typeface.SERIF, Typeface.ITALIC) else Fonts.of(context, 400)
            under.setTextSize(TypedValue.COMPLEX_UNIT_SP, prefs.readerSize * .82f)
            under.setLineSpacing(0f, 1.25f)
            under.setTextColor(paper.dim)
            under.setPadding(0, 0, 0, context.sp(prefs.readerSize * .5f).roundToInt())
        }

        /** A traducao chegou: troca no lugar, sem a pagina pular. */
        fun arrive(i: Int) {
            set(i)
            main.alpha = .15f
            main.animate().alpha(1f).setDuration(320).setInterpolator(Motion.out).start()
        }

        fun toggle(i: Int) {
            original(i, feed[i])
            if (under.visibility == VISIBLE) { under.alpha = 0f; under.animate().alpha(1f).setDuration(260).start() }
        }

        fun spoken(on: Boolean) { if (lit != on) { lit = on; invalidate() } }

        override fun onDraw(canvas: Canvas) {
            if (!lit) return
            back.color = fade(if (paper.dark) 0xFF5E9BFF.toInt() else 0xFF0A66F0.toInt(), .14f)
            canvas.drawRoundRect(0f, 0f, width.toFloat(), height.toFloat(), context.dpf(12f), context.dpf(12f), back)
        }
    }

    /** Uma folha para escolher. */
    private class Swatch(context: Context, private val paper: Paper, private var on: Boolean, pick: () -> Unit) : Stack(context, true, 6) {
        private val round = object : View(context) {
            private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
            override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(dp(56), dp(56))
            override fun onDraw(canvas: Canvas) {
                val c = width / 2f
                paint.style = Paint.Style.FILL
                paint.color = paper.back
                canvas.drawCircle(c, c, c - dpf(4f), paint)
                paint.style = Paint.Style.STROKE
                paint.strokeWidth = dpf(if (on) 3f else 1f)
                paint.color = if (on) palette.blue else palette.line
                canvas.drawCircle(c, c, c - dpf(if (on) 2f else 4f), paint)
                paint.style = Paint.Style.FILL
                paint.color = paper.ink
                paint.typeface = Fonts.of(context, 600)
                paint.textSize = dpf(18f)
                paint.textAlign = Paint.Align.CENTER
                canvas.drawText("Aa", c, c + dpf(6.5f), paint)
            }
        }
        private val name = context.label(paper.name, 13f, 400, lines = 1)
        init {
            gravity = Gravity.CENTER_HORIZONTAL
            addView(round, size(WRAP, WRAP))
            addView(name, size(WRAP, WRAP))
            contentDescription = "Folha: ${paper.name}"
            pressable(.93f) { tick(); pick() }
            set(on)
        }
        fun set(chosen: Boolean) {
            on = chosen
            isSelected = chosen
            name.setTextColor(if (on) palette.blueText else palette.dim)
            round.invalidate()
        }
    }
}
