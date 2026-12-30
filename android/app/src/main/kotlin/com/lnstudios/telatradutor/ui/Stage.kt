package com.lnstudios.telatradutor.ui

import android.animation.ValueAnimator
import android.annotation.SuppressLint
import android.app.Activity
import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Rect
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.WindowInsets
import android.view.inputmethod.InputMethodManager
import android.widget.FrameLayout
import android.widget.ScrollView
import kotlin.math.max

/** Uma tela do aplicativo. */
abstract class Page(val stage: Stage) {
    val activity: Activity get() = stage.activity
    val context: Context get() = stage.context
    abstract val root: View

    /** Passou a ser a tela a vista, e deixou de ser. */
    open fun shown() {}
    open fun hidden() {}

    /** Saiu de vez. */
    open fun closed() {}

    /** Os pedacos da tela ocupados pelas barras do sistema e pelo teclado. */
    open fun insets(edges: Rect, keyboard: Int) {}

    /** O gesto de voltar foi usado aqui dentro. */
    open fun back() = false

    /** Rolar para o alto: tocar de novo na aba. */
    open fun toTop() {}
}

/** O palco: as telas empilhadas que entram pela direita e saem com o dedo na borda, as folhas que sobem de baixo e os avisos. */
@SuppressLint("ViewConstructor")
class Stage(val activity: Activity) : FrameLayout(activity) {
    private val pages = ArrayList<Page>()
    private val layer = FrameLayout(activity)
    private val veil = Paint()
    private val edges = Rect()
    private var keyboard = 0
    private var run: ValueAnimator? = null
    private var sheet: Sheet? = null
    private val drag = Drag(this, false)
    private var swiping = false

    /** O que esta entrando ou saindo por cima da tela de baixo, e quanto falta (1 = ainda fora da tela). */
    private var moving: View? = null
    private var away = 0f

    val top get() = pages.lastOrNull()
    val home get() = pages.firstOrNull()

    /** A pilha mudou: quem cuida do gesto de voltar do Android precisa saber. */
    var changed: () -> Unit = {}

    init {
        addView(layer, frame(MATCH, MATCH))
        setBackgroundColor(palette.base)
        setOnApplyWindowInsetsListener { _, insets -> read(insets); insets }
    }

    /** A barra de baixo, antes do Android 11. */
    private var bar = 0

    @Suppress("DEPRECATION")
    private fun read(insets: WindowInsets) {
        if (android.os.Build.VERSION.SDK_INT >= 30) {
            val bars = insets.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout())
            edges.set(bars.left, bars.top, bars.right, bars.bottom)
            keyboard = insets.getInsets(WindowInsets.Type.ime()).bottom
        } else {
            // O Android 8 as vezes diz zero em stableInsetBottom, mesmo com a barra na tela: a medida dela e a de quando nao ha teclado.
            val typing = insets.systemWindowInsetBottom > dp(120)
            if (!typing) bar = insets.systemWindowInsetBottom
            edges.set(insets.systemWindowInsetLeft, insets.systemWindowInsetTop, insets.systemWindowInsetRight, bar)
            keyboard = if (typing) insets.systemWindowInsetBottom else 0
        }
        pages.forEach { it.insets(edges, keyboard) }
        sheet?.insets(edges, keyboard)
    }

    fun open(page: Page) {
        pages += page
        layer.addView(page.root, frame(MATCH, MATCH))
        page.insets(edges, keyboard)
        page.shown()
        changed()
    }

    fun push(page: Page) {
        hideKeyboard()
        settle()
        val below = top
        open(page)
        below?.hidden()
        slide(page.root, 1f, 0f, 460) { below?.root?.visibility = INVISIBLE }
    }

    fun pop() {
        if (pages.size < 2) return
        hideKeyboard()
        settle()
        leave(0f)
    }

    /** Tira a tela de cima, a partir de onde ela esta. */
    private fun leave(from: Float) {
        val page = pages.removeAt(pages.lastIndex)
        val below = pages.last()
        below.root.visibility = VISIBLE
        page.hidden()
        below.shown()
        changed()
        slide(page.root, from, 1f, (380 * (1 - from * .5f)).toLong()) { layer.removeView(page.root); page.closed() }
    }

    private fun slide(view: View, from: Float, to: Float, ms: Long, done: () -> Unit) {
        moving = view
        place(from)
        run = Motion.run(ms, Motion.glide, from, to, { end(); done() }, ::place)
        finish = { end(); done() }
    }

    private var finish: (() -> Unit)? = null

    private fun end() {
        moving?.translationX = 0f
        below()?.translationX = 0f
        moving = null
        finish = null
        invalidate()
    }

    /** Termina na hora o que estiver andando. */
    private fun settle() {
        run?.cancel()
        finish?.invoke()
    }

    private fun below(): View? = moving?.let { view -> layer.indexOfChild(view).let { if (it > 0) layer.getChildAt(it - 1) else null } }

    private fun place(amount: Float) {
        away = amount
        val w = width.toFloat()
        moving?.translationX = w * amount
        below()?.translationX = -w * .3f * (1 - amount)
        layer.invalidate()
        invalidate()
    }

    override fun dispatchDraw(canvas: Canvas) {
        super.dispatchDraw(canvas)
        val view = moving ?: return
        // A tela de baixo escurece um pouco, e a de cima faz sombra nela.
        val x = view.translationX
        veil.color = fade(0x2E000000, 1 - away)
        canvas.drawRect(0f, 0f, x, height.toFloat(), veil)
        val shade = dpf(9f)
        for (i in 0 until 9) {
            veil.color = fade(0x14000000, 1 - i / 9f)
            canvas.drawRect(x - shade * (i + 1) / 9, 0f, x - shade * i / 9, height.toFloat(), veil)
        }
    }

    override fun onInterceptTouchEvent(e: MotionEvent): Boolean {
        if (sheet != null || pages.size < 2) return false
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> { drag.down(e); fromEdge = e.x < dpf(28f) && moving == null }
            MotionEvent.ACTION_MOVE -> if (fromEdge && drag.caught(e, true)) { startSwipe(); drag.catchHere(e); return true }
        }
        return false
    }

    private var fromEdge = false

    private fun startSwipe() {
        hideKeyboard()
        swiping = true
        pages[pages.lastIndex - 1].root.visibility = VISIBLE
        moving = pages.last().root
    }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        if (!swiping) return moving != null
        when (e.actionMasked) {
            MotionEvent.ACTION_MOVE -> { drag.move(e); place((drag.moved / width).coerceIn(0f, 1f)) }
            MotionEvent.ACTION_UP -> endSwipe(drag.speed > dpf(500f) || away > .45f && drag.speed > -dpf(300f))
            MotionEvent.ACTION_CANCEL -> endSwipe(false)
        }
        return true
    }

    private fun endSwipe(gone: Boolean) {
        swiping = false
        if (gone) leave(away)
        else slide(pages.last().root, away, 0f, 320) { pages[pages.lastIndex - 1].root.visibility = INVISIBLE }
    }

    /** O gesto de voltar do Android 14, que vai mostrando a tela de baixo enquanto o dedo anda. */
    fun backProgress(amount: Float) {
        if (sheet != null || pages.size < 2) return
        if (!swiping) { settle(); startSwipe() }
        place((amount * .4f).coerceIn(0f, 1f))
    }
    fun backCancelled() { if (swiping) endSwipe(false) }

    /** Voltar. Falso = nao havia para onde: o Android fecha o aplicativo. */
    fun back(): Boolean {
        if (swiping) { endSwipe(true); return true }
        sheet?.let { it.close(); return true }
        if (top?.back() == true) return true
        if (pages.size < 2) return false
        pop()
        return true
    }
    /** Ha uma tela ou uma folha por cima da primeira. */
    val deep get() = sheet != null || pages.size > 1

    val canGoBack get() = sheet != null || pages.size > 1 || (top as? Tabs)?.canGoBack == true

    // ---- folhas ----

    val hasSheet get() = sheet != null

    /** Uma folha que sobe de baixo. Arrastar para baixo, tocar fora ou voltar a fecham. */
    fun sheet(title: String?, closed: () -> Unit = {}, fill: Sheet.() -> Unit): Sheet {
        hideKeyboard()
        sheet?.close()
        val new = Sheet(this, title, closed)
        sheet = new
        new.fill()
        addView(new, frame(MATCH, MATCH))
        new.insets(edges, keyboard)
        new.open()
        layer.importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS
        changed()
        return new
    }

    internal fun gone(old: Sheet) {
        removeView(old)
        if (sheet == null) recede(0f)
    }

    internal fun leaving(old: Sheet) {
        if (sheet !== old) return
        sheet = null
        layer.importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_AUTO
        changed()
    }

    /** A tela de tras recua um pouco quando a folha sobe, como no iOS. */
    internal fun recede(amount: Float) {
        val s = 1 - .04f * amount
        layer.pivotY = height * .5f
        layer.pivotX = width * .5f
        layer.scaleX = s
        layer.scaleY = s
    }

    // ---- avisos ----

    private var notice: View? = null

    /** Um aviso curto no alto, que some sozinho. */
    fun notice(text: String, icon: String = "info", tint: Int = palette.orange) {
        notice?.let(::removeView)
        val pill = context.row(10) {
            background = rounded(if (palette.dark) 0xFF3A3A3D.toInt() else 0xFFFFFFFF.toInt(), dpf(26f))
            elevation = dpf(14f)
            setPadding(dp(16), dp(12), dp(20), dp(12))
            addView(IconView(context, icon, 22f, tint, 2f))
            addView(context.label(text, 15f, 600, lines = 3), size(0, WRAP, 1f))
            accessibilityLiveRegion = View.ACCESSIBILITY_LIVE_REGION_POLITE
        }
        notice = pill
        addView(pill, frame(MATCH, WRAP, Gravity.TOP) { setMargins(dp(16) + edges.left, edges.top + dp(8), dp(16) + edges.right, 0) })
        pill.translationY = -dpf(120f)
        pill.animate().translationY(0f).setDuration(520).setInterpolator(Motion.spring).start()
        fun away() { if (pill.parent != null) pill.animate().translationY(-dpf(160f)).setDuration(300).setInterpolator(Motion.ease).withEndAction { removeView(pill); if (notice === pill) notice = null }.start() }
        pill.setOnClickListener { away() }
        pill.postDelayed(::away, max(2600L, text.length * 65L))
    }

    fun hideKeyboard() {
        val focus = findFocus() ?: return
        (context.getSystemService(Context.INPUT_METHOD_SERVICE) as InputMethodManager).hideSoftInputFromWindow(focus.windowToken, 0)
        focus.clearFocus()
    }

    fun close() { pages.asReversed().forEach { it.hidden(); it.closed() }; pages.clear(); layer.removeAllViews() }
    fun each(action: (Page) -> Unit) = pages.toList().forEach(action)
}

/** Uma tela que e varias, como as abas: diz se o gesto de voltar tem o que fazer nela. */
interface Tabs { val canGoBack: Boolean }

/** A folha que sobe de baixo. */
@SuppressLint("ViewConstructor", "ClickableViewAccessibility")
class Sheet(private val stage: Stage, title: String?, private val closed: () -> Unit) : FrameLayout(stage.context) {
    private val dark = View(context).apply { setBackgroundColor(palette.veil); alpha = 0f; setOnClickListener { close() }; contentDescription = "Fechar" }
    private val card = object : FrameLayout(context) {
        // O que precisar, ate o limite; dai para cima o miolo rola. Uma lista propria ja comeca com a folha inteira.
        override fun onMeasure(w: Int, h: Int) = super.onMeasure(w, MeasureSpec.makeMeasureSpec(this@Sheet.height0 - topEdge - dp(12) + extra, if (list != null) MeasureSpec.EXACTLY else MeasureSpec.AT_MOST))
    }
    private var height0 = 0
    private val extra = dp(40)
    val content = context.column(18) { setPadding(dp(16), dp(4), dp(16), dp(20)) }
    private val scroll = ScrollView(context).apply { isVerticalScrollBarEnabled = false; clipToPadding = false; overScrollMode = View.OVER_SCROLL_IF_CONTENT_SCROLLS; addView(content) }
    private val body: Stack
    private val drag = Drag(this, true)
    private var dragging = false
    private var run: ValueAnimator? = null
    private var leaving = false

    /** Uma lista propria no lugar do conteudo que rola: a folha pergunta a ela se ja esta no alto. */
    var list: View? = null
        set(value) { field = value; if (value != null) { body.removeView(scroll); body.addView(value, size(MATCH, 0, 1f)) } }

    init {
        addView(dark, frame(MATCH, MATCH))
        card.background = rounded(palette.sheet, dpf(30f))
        card.roundCorners(dpf(30f))
        card.isClickable = true
        body = context.column {
            addView(View(context).apply { background = rounded(palette.off, dpf(3f)) }, size(dp(38), dp(5)) { gravity = Gravity.CENTER_HORIZONTAL; topMargin = dp(8); bottomMargin = dp(if (title == null) 8 else 2) })
            if (title != null) addView(context.row {
                setPadding(dp(20), dp(6), dp(10), dp(8))
                addView(context.label(title, 22f, 700, lines = 2) { if (android.os.Build.VERSION.SDK_INT >= 28) isAccessibilityHeading = true }, size(0, WRAP, 1f))
                addView(context.roundButton("fechar", "Fechar", 30f, palette.dim, palette.field, 14f) { close() })
            })
            addView(scroll, size(MATCH, WRAP, 1f))
        }
        card.addView(body, frame())
        addView(card, frame(MATCH, WRAP, Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL))
        card.visibility = INVISIBLE
    }

    private var bottom = 0
    private var topEdge = 0

    fun insets(edges: Rect, keyboard: Int) {
        bottom = max(edges.bottom, keyboard)
        topEdge = edges.top
        // Embaixo ela passa da tela: os cantos de baixo nao aparecem, e a mola pode passar do lugar.
        body.setPadding(edges.left, 0, edges.right, bottom + extra)
        requestLayout()
    }

    override fun onMeasure(w: Int, h: Int) {
        height0 = MeasureSpec.getSize(h)
        (card.layoutParams as LayoutParams).let { it.width = minOf(MeasureSpec.getSize(w), dp(640)); it.bottomMargin = -extra }
        super.onMeasure(w, h)
    }

    private fun place(y: Float) {
        card.translationY = y
        val share = 1 - (y / max(1, card.height)).coerceIn(0f, 1f)
        dark.alpha = share
        stage.recede(share)
    }

    fun open() = post {
        card.visibility = VISIBLE
        run = Motion.run(520, Motion.glide, card.height.toFloat(), 0f) { place(it) }
        card.sendAccessibilityEvent(android.view.accessibility.AccessibilityEvent.TYPE_VIEW_FOCUSED)
    }

    fun close() {
        if (leaving) return
        leaving = true
        stage.hideKeyboard()
        stage.leaving(this)
        run?.cancel()
        run = Motion.run(300, Motion.out, card.translationY, card.height.toFloat(), { stage.gone(this); closed() }) { place(it) }
    }

    private fun atTop(): Boolean = !(list ?: scroll).canScrollVertically(-1)

    override fun onInterceptTouchEvent(e: MotionEvent): Boolean {
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> { drag.down(e); dragging = false }
            MotionEvent.ACTION_MOVE -> if (e.y > card.top && drag.caught(e, true) && (atTop() || e.y < card.top + dp(56))) { dragging = true; run?.cancel(); drag.catchHere(e); return true }
        }
        return false
    }

    override fun onTouchEvent(e: MotionEvent): Boolean {
        if (!dragging) return true
        when (e.actionMasked) {
            MotionEvent.ACTION_MOVE -> { drag.move(e); place(max(0f, drag.moved)) }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                dragging = false
                if (e.actionMasked == MotionEvent.ACTION_UP && (drag.speed > dpf(700f) || card.translationY > card.height * .35f)) close()
                else run = Motion.run(420, Motion.spring, card.translationY, 0f) { place(max(0f, it)) }
            }
        }
        return true
    }

    fun add(view: View, params: android.widget.LinearLayout.LayoutParams = size()) = content.addView(view, params)
}
