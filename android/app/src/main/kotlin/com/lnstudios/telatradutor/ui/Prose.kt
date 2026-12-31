package com.lnstudios.telatradutor.ui

import android.content.Context
import android.graphics.Typeface
import android.text.SpannableString
import android.text.Spanned
import android.text.TextPaint
import android.text.style.MetricAffectingSpan
import android.view.Gravity
import android.widget.LinearLayout
import com.lnstudios.telatradutor.nucleo.Legal

/** A letra do aplicativo no meio de um texto: o TypefaceSpan so aceita uma letra nossa do Android 9 em diante. */
private class Face(private val face: Typeface, private val color: Int) : MetricAffectingSpan() {
    override fun updateMeasureState(paint: TextPaint) { paint.typeface = face }
    override fun updateDrawState(paint: TextPaint) { paint.typeface = face; paint.color = color }
}

/** Um texto comprido para ler: titulos, paragrafos e itens. O titulo do documento fica para a tela, que ja tem um. */
fun Context.prose(parts: List<Legal.Part>): LinearLayout = column {
    setPadding(dp(4), 0, dp(4), 0)
    for (part in parts) {
        val words = SpannableString(part.text).apply { part.bold.forEach { setSpan(Face(Fonts.of(context, 600), palette.ink), it.first, it.last + 1, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE) } }
        when (part.kind) {
            Legal.Kind.Title -> { }
            Legal.Kind.Heading -> addView(label(words, 20f, 700) { if (android.os.Build.VERSION.SDK_INT >= 28) isAccessibilityHeading = true }, size { topMargin = dp(26); bottomMargin = dp(2) })
            Legal.Kind.Text -> addView(label(words, 16f, color = palette.dim) { setLineSpacing(0f, 1.3f) }, size { topMargin = dp(8) })
            Legal.Kind.Item -> addView(row {
                gravity = Gravity.TOP
                addView(label("•", 16f, 700, palette.blueText) { setLineSpacing(0f, 1.3f) }, size(dp(18), WRAP))
                addView(label(words, 16f, color = palette.dim) { setLineSpacing(0f, 1.3f) }, size(0, WRAP, 1f))
            }, size { topMargin = dp(8) })
        }
    }
}
