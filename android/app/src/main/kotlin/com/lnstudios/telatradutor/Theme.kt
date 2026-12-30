package com.lnstudios.telatradutor

import android.app.Activity
import android.content.Context
import android.content.res.Configuration
import android.os.Build
import android.view.View
import android.view.WindowInsetsController
import android.view.WindowManager

/** O tema escolhido no aplicativo vale sobre o do aparelho, nas telas dele e no que ele desenha por cima dos outros. */
fun themed(base: Context): Context {
    val wanted = when ((base.applicationContext as? App)?.prefs?.theme ?: 0) { 1 -> Configuration.UI_MODE_NIGHT_NO; 2 -> Configuration.UI_MODE_NIGHT_YES; else -> return base }
    val change = Configuration(base.resources.configuration)
    change.uiMode = change.uiMode and Configuration.UI_MODE_NIGHT_MASK.inv() or wanted
    return base.createConfigurationContext(change)
}

/** A tela vai de uma borda a outra, por baixo das barras do sistema, com as letras delas na cor certa. */
@Suppress("DEPRECATION")
fun Activity.overlap(night: Boolean) {
    if (Build.VERSION.SDK_INT >= 30) {
        window.setDecorFitsSystemWindows(false)
        val light = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS or WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS
        window.insetsController?.setSystemBarsAppearance(if (night) 0 else light, light)
    } else {
        var flags = View.SYSTEM_UI_FLAG_LAYOUT_STABLE or View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        if (!night) flags = flags or View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR or View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR
        window.decorView.systemUiVisibility = flags
    }
    if (Build.VERSION.SDK_INT >= 28) window.attributes = window.attributes.apply { layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES }
    if (Build.VERSION.SDK_INT >= 29) window.isNavigationBarContrastEnforced = false
}
