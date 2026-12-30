package com.lnstudios.telatradutor.screen

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.media.projection.MediaProjectionConfig
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import com.lnstudios.telatradutor.App

/** A traducao da tela, vista de fora: se esta ligada, ligar e desligar. O trabalho e do ScreenService. */
object Live {
    var on = false
        private set
    private val watchers = ArrayList<() -> Unit>()

    /** Avisa quando liga ou desliga. Na thread das telas. */
    fun watch(watcher: () -> Unit): () -> Unit {
        watchers += watcher
        return { watchers -= watcher }
    }

    internal fun set(value: Boolean) {
        if (on == value) return
        on = value
        App.handler.post { watchers.toList().forEach { it() } }
    }

    fun mayDraw(context: Context) = Settings.canDrawOverlays(context)
    fun drawSettings(context: Context) = Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:${context.packageName}"))
    val notifications = if (Build.VERSION.SDK_INT >= 33) Manifest.permission.POST_NOTIFICATIONS else null

    /** O pedido do Android para ler a tela. No 14 em diante, ja com a tela inteira escolhida. */
    fun captureRequest(context: Context): Intent {
        val manager = context.getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        return if (Build.VERSION.SDK_INT >= 34) manager.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay()) else manager.createScreenCaptureIntent()
    }

    fun begin(context: Context, result: Int, data: Intent?): Boolean {
        if (result != Activity.RESULT_OK || data == null) return false
        context.startForegroundService(Intent(context, ScreenService::class.java).setAction(ScreenService.START).putExtra(ScreenService.RESULT, data))
        return true
    }

    fun stop(context: Context) { if (on) context.startService(Intent(context, ScreenService::class.java).setAction(ScreenService.STOP)) }
}
