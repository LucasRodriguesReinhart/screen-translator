package com.lnstudios.telatradutor.screen

import android.accessibilityservice.AccessibilityService
import android.content.Context
import android.content.Intent
import android.os.Build
import android.provider.Settings
import android.view.accessibility.AccessibilityEvent

/**
 * As janelas de um servico de acessibilidade nao tem o limite de opacidade do Android: por elas a legenda sai com a cor exata da pagina.
 * De quebra, ele avisa na hora em que algo rola. E opcional, a pessoa liga nos Ajustes do Android, e nao le o conteudo das telas.
 */
class ExactService : AccessibilityService() {
    override fun onServiceConnected() { set(this) }
    override fun onUnbind(intent: Intent?): Boolean { set(null); return super.onUnbind(intent) }
    override fun onDestroy() { if (current === this) set(null); super.onDestroy() }
    override fun onInterrupt() {}
    override fun onAccessibilityEvent(event: AccessibilityEvent) {
        if (event.packageName != packageName) moved?.invoke()
    }

    companion object {
        /** O servico ligado, se estiver. */
        var current: ExactService? = null
            private set
        var changed: (() -> Unit)? = null

        /** Algo rolou ou trocou de tela em outro aplicativo. */
        var moved: (() -> Unit)? = null

        private fun set(new: ExactService?) { current = new; changed?.invoke() }

        /** Antes do Android 12 nao ha limite, e ele nao faz falta. */
        val useful get() = Build.VERSION.SDK_INT >= 31
        val settings get() = Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        fun details(context: Context) = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, android.net.Uri.parse("package:${context.packageName}")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
    }
}
