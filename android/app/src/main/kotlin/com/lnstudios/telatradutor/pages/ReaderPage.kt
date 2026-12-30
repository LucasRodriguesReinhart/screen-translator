package com.lnstudios.telatradutor.pages

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Rect
import android.view.Gravity
import android.view.View
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Reading
import com.lnstudios.telatradutor.nucleo.ReadingException
import com.lnstudios.telatradutor.ui.*
import com.lnstudios.telatradutor.window0

/** A segunda aba: abrir um livro, um texto ou a foto de uma pagina, e continuar o que ja estava sendo lido. */
class ReaderPage(stage: Stage) : TabPage(stage) {
    private val screen = ScrollScreen(context, "Leitor")
    override val root: View = screen.host
    private val shelf = context.column(8)

    override var scroll: Int
        get() = screen.scroll.scrollY
        set(value) { screen.scroll.post { screen.scroll.scrollTo(0, value) } }

    init {
        val window = context.window0!!
        screen.add(context.label("Livros e textos traduzidos parágrafo por parágrafo, com a letra do tamanho que você gosta.", 16f, color = context.palette.dim) { setPadding(context.dp(4), 0, context.dp(4), 0) }, size { topMargin = -context.dp(8) })
        screen.add(Group(context).apply {
            addView(Row(context, "Abrir um livro ou texto", "EPUB, TXT ou página da web salva", Tile(context, "livro", palette.tileBlue, 38f), arrow = true) { Opener.file(window) })
            addView(Row(context, "Fotografar uma página", "De um livro de papel, de uma revista", Tile(context, "camera", palette.tileOrange, 38f), arrow = true) { Opener.camera(window, reading = true) })
            addView(Row(context, "Colar um texto copiado", null, Tile(context, "colar", palette.tileNight, 38f), arrow = true) { paste() })
        })
        screen.add(shelf)
    }

    private fun paste() {
        val text = context.pasted() ?: return stage.notice("Não há texto copiado. Copie um texto e volte aqui.")
        Opener.text(context.window0!!, text, null)
    }

    private fun fill() {
        val items = context.app.library.items
        shelf.removeAllViews()
        if (items.isEmpty()) return
        shelf.addView(context.heading("Continuar lendo"))
        shelf.addView(Group(context).apply {
            for (item in items) addView(Row(context, item.title, "${if (item.percent == 0) "No começo" else if (item.percent >= 100) "Lido até o fim" else "${item.percent}% lido"}${item.language?.let { " · ${Languages.short(it)}" } ?: ""}", Cover(context, item), arrow = true) { open(item) }.apply {
                title.maxLines = 2
                setOnLongClickListener { more(item); true }
            })
        })
        shelf.addView(context.note("Segure um livro para tirá-lo da lista."))
    }

    private fun open(item: Reading) = context.app.disk.execute {
        try {
            val book = context.app.library.open(item)
            App.handler.post { stage.push(ReadingPage(stage, book, item)) }
        } catch (e: ReadingException) { App.handler.post { stage.notice(e.message!!) } }
    }

    private fun more(item: Reading) = stage.sheet(item.title) {
        add(context.note("O texto e as traduções guardadas deste livro saem do aparelho. O arquivo original não é tocado."))
        add(PillButton(context, "Tirar da lista", "lixeira", Tone.Danger) { close(); context.app.library.remove(item); fill() })
    }

    override fun shown() = fill()
    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
    override fun toTop() = screen.toTop()
}

/** A capa pequena de um livro: a primeira letra dele e, embaixo, quanto ja foi lido. */
private class Cover(context: Context, private val item: Reading) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val letter = item.title.firstOrNull { it.isLetterOrDigit() }?.uppercase() ?: "·"
    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(dp(38), dp(50))
    override fun onDraw(canvas: Canvas) {
        val w = width.toFloat()
        val h = height.toFloat()
        val r = dpf(8f)
        paint.shader = android.graphics.LinearGradient(0f, 0f, 0f, h, if (item.id.hashCode() % 3 == 0) 0xFFFF9A45.toInt() else 0xFF4B95FF.toInt(), if (item.id.hashCode() % 3 == 0) 0xFFEB6600.toInt() else 0xFF0A5FE8.toInt(), android.graphics.Shader.TileMode.CLAMP)
        canvas.drawRoundRect(0f, 0f, w, h, r, r, paint)
        paint.shader = null
        paint.color = 0x2E000000
        canvas.drawRect(dpf(4f), 0f, dpf(5f), h, paint)
        paint.color = -1
        paint.typeface = Fonts.of(context, 700)
        paint.textAlign = Paint.Align.CENTER
        paint.textSize = dpf(19f)
        canvas.drawText(letter, w / 2 + dpf(1.5f), h / 2 + dpf(4f), paint)
        paint.color = 0x59FFFFFF
        val y = h - dpf(8f)
        val from = dpf(9f)
        val to = w - dpf(6f)
        canvas.drawRoundRect(from, y, to, y + dpf(2.5f), r, r, paint)
        paint.color = -1
        canvas.drawRoundRect(from, y, from + (to - from) * item.percent / 100, y + dpf(2.5f), r, r, paint)
    }
}
