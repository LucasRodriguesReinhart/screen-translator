package com.lnstudios.telatradutor.ui

import android.animation.ValueAnimator
import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.RectF
import android.view.GestureDetector
import android.view.MotionEvent
import android.view.ScaleGestureDetector
import android.view.View
import android.widget.OverScroller
import kotlin.math.max
import kotlin.math.min

/** Uma imagem que se aproxima com dois dedos ou dois toques e se arrasta, com um desenho por cima no lugar certo dela. */
@SuppressLint("ViewConstructor")
class Viewer(context: Context) : View(context) {
    var picture: Bitmap? = null
        set(value) { field = value; fit(); invalidate() }

    /** Desenha por cima, nas medidas da imagem. */
    var above: (Canvas) -> Unit = {}

    /** O espaco coberto por barras em volta: a imagem inteira cabe no que sobra. */
    val edges = RectF()

    /** Quanto o desenho de cima aparece. */
    var share = 1f
        set(value) { field = value; invalidate() }

    var tapped: () -> Unit = {}

    private val matrix = Matrix()
    private val paint = Paint(Paint.FILTER_BITMAP_FLAG or Paint.ANTI_ALIAS_FLAG)
    private var base = 1f
    private var zoom = 1f
    private var x0 = 0f
    private var y0 = 0f
    private val scroller = OverScroller(context)
    private var run: ValueAnimator? = null

    private val pinch = ScaleGestureDetector(context, object : ScaleGestureDetector.SimpleOnScaleGestureListener() {
        override fun onScale(d: ScaleGestureDetector): Boolean { zoomTo((zoom * d.scaleFactor).coerceIn(.7f, MOST), d.focusX, d.focusY); return true }
        override fun onScaleEnd(d: ScaleGestureDetector) { if (zoom < 1f) animate(1f, width / 2f, height / 2f) }
    }).apply { isQuickScaleEnabled = false }
    private val touch = GestureDetector(context, object : GestureDetector.SimpleOnGestureListener() {
        override fun onDown(e: MotionEvent): Boolean { scroller.forceFinished(true); return true }
        override fun onScroll(a: MotionEvent?, b: MotionEvent, dx: Float, dy: Float): Boolean { x0 -= dx; y0 -= dy; bound(); return true }
        override fun onDoubleTap(e: MotionEvent): Boolean { animate(if (zoom > 1.3f) 1f else 2.6f, e.x, e.y); return true }
        override fun onSingleTapConfirmed(e: MotionEvent): Boolean { tapped(); return true }
        override fun onFling(a: MotionEvent?, b: MotionEvent, vx: Float, vy: Float): Boolean {
            val w = (picture?.width ?: return false) * base * zoom
            val h = picture!!.height * base * zoom
            scroller.fling(x0.toInt(), y0.toInt(), vx.toInt(), vy.toInt(), (width - edges.right - w).toInt().coerceAtMost(x0.toInt()), edges.left.toInt().coerceAtLeast(x0.toInt()), (height - edges.bottom - h).toInt().coerceAtMost(y0.toInt()), edges.top.toInt().coerceAtLeast(y0.toInt()))
            postInvalidateOnAnimation()
            return true
        }
    })

    private fun fit() {
        val picture = picture ?: return
        if (width == 0) return
        val w = width - edges.left - edges.right
        val h = height - edges.top - edges.bottom
        base = min(w / picture.width, h / picture.height)
        zoom = 1f
        bound()
    }

    fun refit() { if (zoom == 1f) fit() else bound() }

    override fun onSizeChanged(w: Int, h: Int, ow: Int, oh: Int) = fit()

    private fun zoomTo(new: Float, fx: Float, fy: Float) {
        val by = new / zoom
        x0 = fx - (fx - x0) * by
        y0 = fy - (fy - y0) * by
        zoom = new
        bound()
    }

    private fun animate(to: Float, fx: Float, fy: Float) {
        run?.cancel()
        run = Motion.run(360, Motion.glide, zoom, to) { zoomTo(it, fx, fy) }
    }

    /** A imagem nao foge da tela: menor que ela, fica no meio; maior, vai ate a borda. */
    private fun bound() {
        val picture = picture ?: return
        val w = picture.width * base * zoom
        val h = picture.height * base * zoom
        val wide = width - edges.left - edges.right
        val tall = height - edges.top - edges.bottom
        x0 = if (w <= wide) edges.left + (wide - w) / 2 else x0.coerceIn(width - edges.right - w, edges.left)
        y0 = if (h <= tall) edges.top + (tall - h) / 2 else y0.coerceIn(height - edges.bottom - h, edges.top)
        invalidate()
    }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        pinch.onTouchEvent(e)
        if (!pinch.isInProgress) touch.onTouchEvent(e)
        return true
    }

    override fun computeScroll() {
        if (!scroller.computeScrollOffset()) return
        x0 = scroller.currX.toFloat()
        y0 = scroller.currY.toFloat()
        bound()
        postInvalidateOnAnimation()
    }

    override fun onDraw(canvas: Canvas) {
        val picture = picture ?: return
        val scale = base * zoom
        matrix.setScale(scale, scale)
        matrix.postTranslate(x0, y0)
        canvas.save()
        canvas.concat(matrix)
        canvas.drawBitmap(picture, 0f, 0f, paint)
        if (share > 0f) {
            val layer = if (share < 1f) canvas.saveLayerAlpha(0f, 0f, picture.width.toFloat(), picture.height.toFloat(), (share * 255).toInt()) else 0
            above(canvas)
            if (share < 1f) canvas.restoreToCount(layer)
        }
        canvas.restore()
    }

    val zoomed get() = zoom > 1.02f
    override fun canScrollHorizontally(direction: Int) = zoomed

    private companion object { const val MOST = 8f }
}
