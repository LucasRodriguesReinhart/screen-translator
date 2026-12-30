package com.lnstudios.telatradutor.ui

import android.content.Context
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.drawable.GradientDrawable
import android.text.TextUtils
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView

const val MATCH = ViewGroup.LayoutParams.MATCH_PARENT
const val WRAP = ViewGroup.LayoutParams.WRAP_CONTENT

fun Context.label(text: CharSequence, size: Float = 17f, weight: Int = 400, color: Int = palette.ink, lines: Int = 0, make: TextView.() -> Unit = {}) = TextView(this).apply {
    this.text = text
    setTextSize(TypedValue.COMPLEX_UNIT_SP, size)
    typeface = Fonts.of(context, weight)
    setTextColor(color)
    includeFontPadding = false
    setLineSpacing(0f, 1.12f)
    if (size >= 20) letterSpacing = -.018f
    if (lines > 0) { maxLines = lines; ellipsize = TextUtils.TruncateAt.END }
    make()
}

fun Context.column(gap: Int = 0, make: LinearLayout.() -> Unit = {}) = Stack(this, true, gap).apply(make)
fun Context.row(gap: Int = 0, make: LinearLayout.() -> Unit = {}) = Stack(this, false, gap).apply { gravity = Gravity.CENTER_VERTICAL }.apply(make)

/** Um LinearLayout com o mesmo vao entre os filhos visiveis. */
open class Stack(context: Context, vertical: Boolean, gap: Int) : LinearLayout(context) {
    init {
        orientation = if (vertical) VERTICAL else HORIZONTAL
        clipChildren = false
        clipToPadding = false
        if (gap > 0) {
            showDividers = SHOW_DIVIDER_MIDDLE
            dividerDrawable = GradientDrawable().apply { setSize(dp(gap), dp(gap)); setColor(0) }
        }
    }
    override fun hasOverlappingRendering() = false
}

fun size(width: Int = MATCH, height: Int = WRAP, weight: Float = 0f, make: LinearLayout.LayoutParams.() -> Unit = {}) = LinearLayout.LayoutParams(width, height, weight).apply(make)
fun frame(width: Int = MATCH, height: Int = WRAP, gravity: Int = Gravity.TOP or Gravity.START, make: FrameLayout.LayoutParams.() -> Unit = {}) = FrameLayout.LayoutParams(width, height, gravity).apply(make)

fun View.pad(x: Int, y: Int) = setPadding(dp(x), dp(y), dp(x), dp(y))
fun rounded(color: Int, radius: Float) = GradientDrawable().apply { setColor(color); cornerRadius = radius }

/** O quadradinho colorido de um icone, como nos Ajustes do iOS. */
class Tile(context: Context, private val icon: String, private val color: Int, size: Float = 30f, private val ink: Int = -1) : View(context) {
    private val side = dp(size)
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }
    override fun onMeasure(w: Int, h: Int) = setMeasuredDimension(side, side)
    override fun onDraw(canvas: Canvas) {
        paint.color = color
        val s = side.toFloat()
        canvas.drawRoundRect(0f, 0f, s, s, s * .26f, s * .26f, paint)
        val inner = s * .64f
        Icons.draw(canvas, icon, (s - inner) / 2, (s - inner) / 2, inner, ink, 2f)
    }
}
