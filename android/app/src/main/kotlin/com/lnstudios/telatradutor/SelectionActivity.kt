package com.lnstudios.telatradutor

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.view.View
import android.window.OnBackInvokedDispatcher
import com.lnstudios.telatradutor.pages.Opener
import com.lnstudios.telatradutor.pages.Translating
import com.lnstudios.telatradutor.ui.PillButton
import com.lnstudios.telatradutor.ui.Stage
import com.lnstudios.telatradutor.ui.Tone
import com.lnstudios.telatradutor.ui.isDark

/** "Traduzir" no menu de um texto selecionado: uma folha por cima do aplicativo em que a pessoa esta lendo. */
class SelectionActivity : Activity() {
    private lateinit var stage: Stage
    private var pieces: Translating? = null

    override fun attachBaseContext(base: Context) = super.attachBaseContext(themed(base))

    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        val text = intent.getCharSequenceExtra(Intent.EXTRA_PROCESS_TEXT)?.toString()?.trim()
        if (text.isNullOrEmpty()) return finish()
        // Quem ainda nao aceitou os termos passa pelo aplicativo, e o texto vai junto.
        if (!app.prefs.mayStart) {
            startActivity(Intent(this, MainActivity::class.java).setAction(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, text).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            return finish()
        }
        stage = Stage(this)
        stage.setBackgroundColor(0)
        setContentView(stage)
        overlap(isDark)
        stage.sheet("Traduzir", closed = ::leave) {
            pieces = Translating(this@SelectionActivity, stage, inSheet = true, editable = false).also { add(it.view); it.set(text) }
            // Um texto comprido se le melhor na tela inteira, paragrafo por paragrafo.
            if (text.length > 600) add(PillButton(this@SelectionActivity, "Abrir no Leitor", "livro", Tone.Tinted) {
                Opener.pending = try { com.lnstudios.telatradutor.nucleo.Book.fromText(text) } catch (_: com.lnstudios.telatradutor.nucleo.ReadingException) { null }
                startActivity(Intent(this@SelectionActivity, MainActivity::class.java).setAction(MainActivity.OPEN_TEXT).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                close()
            })
        }
        if (Build.VERSION.SDK_INT >= 33) onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT) { stage.back() }
    }

    internal val answer get() = pieces?.ready ?: ""

    private fun leave() {
        finish()
        @Suppress("DEPRECATION") overridePendingTransition(0, 0)
    }

    @Deprecated("para antes do Android 13")
    @Suppress("DEPRECATION", "GestureBackNavigation")
    override fun onBackPressed() { if (!stage.back()) super.onBackPressed() }

    override fun onStop() {
        super.onStop()
        app.voice.stop()
    }

    override fun onDestroy() {
        pieces?.keep()
        super.onDestroy()
    }
}
