package com.lnstudios.telatradutor

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.content.res.Configuration
import android.graphics.Bitmap
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.view.PixelCopy
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageView
import android.window.BackEvent
import android.window.OnBackAnimationCallback
import android.window.OnBackInvokedCallback
import android.window.OnBackInvokedDispatcher
import com.lnstudios.telatradutor.pages.AgreePage
import com.lnstudios.telatradutor.pages.HomePage
import com.lnstudios.telatradutor.pages.Opener
import com.lnstudios.telatradutor.ui.Intro
import com.lnstudios.telatradutor.ui.MATCH
import com.lnstudios.telatradutor.ui.Motion
import com.lnstudios.telatradutor.ui.Stage
import com.lnstudios.telatradutor.ui.isDark
import com.lnstudios.telatradutor.ui.palette

/** A janela do aplicativo. As telas vivem no palco (Stage); aqui ficam o tema, a abertura e o que so uma Activity faz. */
class MainActivity : Activity() {
    lateinit var stage: Stage
        private set
    private lateinit var holder: FrameLayout
    private var intro: Intro? = null
    private var unwatch: () -> Unit = {}
    private val results = HashMap<Int, (Int, Intent?) -> Unit>()
    private val permissions = HashMap<Int, (Boolean) -> Unit>()
    private var number = 100
    private var night = false
    private var backCallback: Any? = null
    private var resumed = ArrayList<() -> Unit>()

    override fun attachBaseContext(base: Context) = super.attachBaseContext(themed(base))

    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        holder = FrameLayout(this)
        setContentView(holder)
        night = isDark
        font = resources.configuration.fontScale
        edgeToEdge()
        build(state?.getInt("aba") ?: 0)
        unwatch = app.prefs.watch { if (it == "theme") retheme() }
        val called = intent?.action == Intent.ACTION_SEND || intent?.action == Intent.ACTION_VIEW
        if (state == null && app.prefs.intro && !called && motionOn()) playIntro()
        if (state == null) take(intent)
    }

    private fun build(tab: Int) {
        stage = Stage(this)
        holder.addView(stage, 0, FrameLayout.LayoutParams(MATCH, MATCH))
        stage.changed = ::listenBack
        stage.open(if (app.prefs.mayStart) HomePage(stage, tab) else AgreePage(stage) { snapshot { dress(it); waiting?.let(::take); waiting = null } })
        stage.requestApplyInsets()
        listenBack()
    }

    /** O que chegou de outro aplicativo antes de a pessoa aceitar os termos. */
    private var waiting: Intent? = null

    private fun motionOn() = android.animation.ValueAnimator.areAnimatorsEnabled()

    private fun playIntro() {
        val page = stage
        val cover = Intro(this, first = !app.prefs.introSeen, behind = { ready ->
            // Primeiro o quadro da marca inteira chega na tela: no mesmo quadro, a tela inicial o atrasaria e o nome ficaria pela metade.
            holder.onceDrawn { page.visibility = View.VISIBLE; holder.onceDrawn(ready) }
        }) {
            page.visibility = View.VISIBLE
            holder.removeView(intro)
            intro = null
            app.prefs.introSeen = true
        }
        intro = cover
        // Ate a marca estar inteira, a tela inicial ja tem lugar e tamanho, mas nao e desenhada: ela pesa, e o Android 16 tira a tela
        // branca dele sem esperar o primeiro quadro acabar. Com ela no quadro, um aparelho lento mostrava preto antes da marca.
        page.visibility = View.INVISIBLE
        holder.addView(cover, FrameLayout.LayoutParams(MATCH, MATCH))
        holder.onceDrawn(cover::play)
    }

    /** Chama [ready] quando o proximo quadro da janela estiver desenhado. Se ela nao desenhar (outra tela na frente), nao espera para sempre. */
    private fun View.onceDrawn(ready: () -> Unit) {
        var told = false
        val tell = Runnable { if (!told) { told = true; ready() } }
        if (Build.VERSION.SDK_INT >= 29) viewTreeObserver.registerFrameCommitCallback { post(tell) } else postOnAnimation { postOnAnimation(tell) }
        postDelayed(tell, 2500)
    }

    // ---- tema ----

    override fun onConfigurationChanged(new: Configuration) {
        super.onConfigurationChanged(new)
        retheme()
    }

    /** Refaz as telas no novo tema, e a foto da tela antiga some por cima: a cor muda sem piscar. */
    private fun retheme() {
        val wanted = when (app.prefs.theme) {
            1 -> false
            2 -> true
            else -> applicationContext.resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK == Configuration.UI_MODE_NIGHT_YES
        }
        val now = Configuration(resources.configuration)
        now.uiMode = now.uiMode and Configuration.UI_MODE_NIGHT_MASK.inv() or if (wanted) Configuration.UI_MODE_NIGHT_YES else Configuration.UI_MODE_NIGHT_NO
        @Suppress("DEPRECATION") resources.updateConfiguration(now, resources.displayMetrics)
        if (wanted == night && font == now.fontScale) return
        // Quem esta no meio de um livro nao perde o lugar porque anoiteceu: as telas mudam de cor quando a pessoa voltar.
        if (stage.deep) { late = true; return }
        late = false
        night = wanted
        font = now.fontScale
        intro?.finish()
        snapshot(::dress)
    }

    private fun dress(old: View?) {
        if (isDestroyed) return
        val home = stage.home as? HomePage
        val tab = home?.chosen ?: 0
        val scroll = home?.scroll ?: 0
        stage.close()
        holder.removeView(stage)
        build(tab)
        (stage.home as? HomePage)?.scroll = scroll
        edgeToEdge()
        if (old != null) {
            holder.addView(old, FrameLayout.LayoutParams(MATCH, MATCH))
            old.animate().alpha(0f).setDuration(420).setInterpolator(Motion.out).withEndAction { holder.removeView(old) }.start()
        }
    }
    private var font = 1f
    private var late = false

    /** Uma foto da janela como ela esta, com os cantos e o vidro. Sem ela, a troca so nao tem a passagem suave. */
    private fun snapshot(then: (View?) -> Unit) {
        if (holder.width == 0 || !hasWindowFocus()) return then(null)
        val picture = try { Bitmap.createBitmap(holder.width, holder.height, Bitmap.Config.ARGB_8888) } catch (_: OutOfMemoryError) { return then(null) }
        try {
            PixelCopy.request(window, picture, { result -> then(if (result == PixelCopy.SUCCESS) ImageView(this).apply { setImageBitmap(picture) } else null) }, App.handler)
        } catch (_: IllegalArgumentException) { then(null) }
    }

    private fun edgeToEdge() {
        window.setBackgroundDrawable(android.graphics.drawable.ColorDrawable(palette.base))
        overlap(night)
    }

    // ---- voltar ----

    /** So escuta o gesto quando ha para onde voltar aqui dentro: na primeira tela, o Android mostra a dele. */
    private fun listenBack() {
        if (late && !stage.deep) stage.postOnAnimation(::retheme)
        if (Build.VERSION.SDK_INT < 33) return
        val wanted = stage.canGoBack
        if (wanted == (backCallback != null)) return
        if (!wanted) {
            onBackInvokedDispatcher.unregisterOnBackInvokedCallback(backCallback as OnBackInvokedCallback)
            backCallback = null
            return
        }
        val callback: OnBackInvokedCallback = if (Build.VERSION.SDK_INT >= 34) object : OnBackAnimationCallback {
            override fun onBackProgressed(event: BackEvent) = stage.backProgress(event.progress)
            override fun onBackCancelled() = stage.backCancelled()
            override fun onBackInvoked() { stage.back() }
        } else OnBackInvokedCallback { stage.back() }
        onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, callback)
        backCallback = callback
    }

    @Deprecated("para antes do Android 13")
    @Suppress("DEPRECATION", "GestureBackNavigation")
    override fun onBackPressed() {
        if (intro != null) intro?.finish()
        if (!stage.back()) super.onBackPressed()
    }

    // ---- pedir coisas ao Android ----

    /** Abre outra tela do aparelho e entrega o resultado. */
    fun ask(what: Intent, answer: (Int, Intent?) -> Unit) {
        val code = ++number
        results[code] = answer
        try { @Suppress("DEPRECATION") startActivityForResult(what, code) } catch (_: RuntimeException) {
            results.remove(code)
            stage.notice("Este aparelho não tem um aplicativo para isso.")
        }
    }

    @Deprecated("a Activity simples ainda usa este")
    override fun onActivityResult(code: Int, result: Int, data: Intent?) { results.remove(code)?.invoke(result, data) }

    fun permission(name: String, answer: (Boolean) -> Unit) {
        if (checkSelfPermission(name) == android.content.pm.PackageManager.PERMISSION_GRANTED) return answer(true)
        val code = ++number
        permissions[code] = answer
        requestPermissions(arrayOf(name), code)
    }

    override fun onRequestPermissionsResult(code: Int, names: Array<out String>, answers: IntArray) {
        permissions.remove(code)?.invoke(answers.firstOrNull() == android.content.pm.PackageManager.PERMISSION_GRANTED)
    }

    /** Faz isto na volta ao aplicativo, uma vez: depois de uma permissao dada nos Ajustes do Android. */
    fun onReturn(action: () -> Unit) { resumed += action }

    override fun onResume() {
        super.onResume()
        val waiting = resumed
        resumed = ArrayList()
        waiting.forEach { it() }
        stage.top?.shown()
    }

    override fun onPause() {
        super.onPause()
        stage.top?.hidden()
    }

    override fun onSaveInstanceState(state: Bundle) {
        super.onSaveInstanceState(state)
        state.putInt("aba", (stage.home as? HomePage)?.chosen ?: 0)
    }

    override fun onDestroy() {
        unwatch()
        stage.close()
        super.onDestroy()
    }

    // ---- o que chega de fora ----

    override fun onNewIntent(new: Intent) {
        super.onNewIntent(new)
        intent = new
        take(new)
    }

    /** Um texto, uma foto ou um livro compartilhado com o aplicativo. */
    private fun take(from: Intent?) {
        if (!app.prefs.mayStart) { if (from?.action != Intent.ACTION_MAIN) waiting = from; return }
        when (from?.action) {
            Intent.ACTION_SEND -> {
                @Suppress("DEPRECATION") val file = from.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)
                val text = from.getStringExtra(Intent.EXTRA_TEXT)
                if (file != null) Opener.open(this, file, from.type) else if (!text.isNullOrBlank()) Opener.text(this, text, from.getStringExtra(Intent.EXTRA_SUBJECT))
            }
            Intent.ACTION_VIEW -> from.data?.let { Opener.open(this, it, from.type) }
            OPEN_TEXT -> Opener.pending?.let { Opener.pending = null; Opener.show(this, it) }
        }
        // Para o Android nao entregar de novo quando refizer a janela.
        if (from?.action != Intent.ACTION_MAIN) intent = Intent(this, MainActivity::class.java)
    }

    companion object { const val OPEN_TEXT = "com.lnstudios.telatradutor.LER" }
}

val Context.window0: MainActivity? get() = generateSequence(this) { (it as? android.content.ContextWrapper)?.baseContext }.firstOrNull { it is MainActivity } as MainActivity?
val ViewGroup.children get() = (0 until childCount).map { getChildAt(it) }
