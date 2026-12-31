package com.lnstudios.telatradutor.ui

import android.content.Context
import android.content.res.Configuration
import android.graphics.Color
import android.graphics.Typeface
import android.util.TypedValue
import android.view.View
import kotlin.math.roundToInt

/** As cores do aplicativo: as mesmas chaves do PC. Azul no que se toca, laranja no que esta ao vivo, o resto neutro. */
class Palette(val dark: Boolean) {
    private fun of(light: Long, night: Long) = (if (dark) night else light).toInt()

    /** A tela atras dos cartoes, e os cartoes. */
    val base = of(0xFFF2F2F7, 0xFF000000)
    val card = of(0xFFFFFFFF, 0xFF1C1C1E)
    val ink = of(0xFF0B0B0F, 0xFFFFFFFF)
    val dim = of(0xFF5F5F68, 0xFFA8A8B0)
    val faint = of(0xFF9A9AA2, 0xFF6A6A70)
    val soft = of(0xFFF2F2F7, 0xFF2C2C2E)
    val pressed = of(0xFFE3E3E9, 0xFF333336)
    val line = of(0xFFDEDEE3, 0xFF38383A)
    val field = of(0x1F787880, 0x3D787880)
    val off = of(0xFFD1D1D6, 0xFF48484A)
    val thumb = of(0xFFFFFFFF, 0xFF6E6E73)
    val sheet = of(0xFFF7F7FA, 0xFF1C1C1E)
    /** Um cartao dentro da folha, que ja e clara. */
    val inSheet = of(0xFFFFFFFF, 0xFF2C2C2E)
    val veil = of(0x59000000, 0x8C000000)
    /** O vidro da barra de baixo e do alto: por cima do que passa embaixo, borrado. */
    val glass = of(0xB8FFFFFF, 0xA8202023)
    val glassSolid = of(0xF7FCFCFD, 0xF7202023)
    val glassEdge = of(0x14000000, 0x24FFFFFF)

    val blue = 0xFF0A66F0.toInt()
    val blueText = of(0xFF0A5BD8, 0xFF6CB0FF)
    val choice = of(0x1A0A66F0, 0x3D0A66F0)
    val orange = of(0xFFEB6600, 0xFFFF9F0A)
    val red = of(0xFFE5251C, 0xFFFF453A)
    val green = of(0xFF1F9D55, 0xFF30D158)

    /** Os fundos dos icones em linha, como nos Ajustes do iOS. So azul, laranja e neutros: a identidade do aplicativo. */
    val tileBlue = 0xFF1F7BFF.toInt()
    val tileOrange = 0xFFFF7A1A.toInt()
    val tileNight = of(0xFF1C2A4A, 0xFF33507F)
    val tileGray = of(0xFF8E8E93, 0xFF636366)

    companion object {
        private val light = Palette(false)
        private val night = Palette(true)
        fun of(context: Context) = if (context.isDark) night else light
    }
}

val Context.isDark get() = resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK == Configuration.UI_MODE_NIGHT_YES
val Context.palette get() = Palette.of(this)
val View.palette get() = context.palette

fun Context.dp(value: Float) = (value * resources.displayMetrics.density).roundToInt()
fun Context.dp(value: Int) = dp(value.toFloat())
fun Context.dpf(value: Float) = value * resources.displayMetrics.density
fun View.dp(value: Float) = context.dp(value)
fun View.dp(value: Int) = context.dp(value)
fun View.dpf(value: Float) = context.dpf(value)
fun Context.sp(value: Float) = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP, value, resources.displayMetrics)

fun mix(a: Int, b: Int, t: Float): Int {
    fun part(shift: Int) = ((a ushr shift and 255) + ((b ushr shift and 255) - (a ushr shift and 255)) * t).roundToInt() shl shift
    return part(24) or part(16) or part(8) or part(0)
}
fun fade(color: Int, alpha: Float) = Color.argb((Color.alpha(color) * alpha).roundToInt(), Color.red(color), Color.green(color), Color.blue(color))

/** A letra do aplicativo, a mesma do PC. O que ela nao tem (japones, arabe, hindi) o Android completa com as dele. */
object Fonts {
    private val loaded = HashMap<String, Typeface>()

    @Synchronized private fun get(context: Context, file: String) = loaded.getOrPut(file) {
        try { Typeface.createFromAsset(context.applicationContext.assets, "$file.ttf") } catch (_: RuntimeException) { Typeface.DEFAULT }
    }

    private val book by lazy { listOf(Typeface.create(Typeface.SERIF, Typeface.NORMAL), Typeface.create(Typeface.SERIF, Typeface.BOLD)) }

    /** [weight]: o peso, com a letra de livro (Look.SERIF), a do proprio Android; ou a letra dos quadrinhos (Look.COMIC, Look.SHOUT). */
    fun of(context: Context, weight: Int) = if (weight and com.lnstudios.telatradutor.nucleo.Look.SERIF != 0) book[if (weight < 550) 0 else 1] else get(context, if (weight >= com.lnstudios.telatradutor.nucleo.Look.SHOUT) "Bangers-400" else if (weight >= com.lnstudios.telatradutor.nucleo.Look.COMIC) "ComicNeue-700" else if (weight < 450) "Inter-400" else if (weight < 650) "Inter-600" else "Inter-700")
    fun display(context: Context) = get(context, "InterDisplay-700")
}
