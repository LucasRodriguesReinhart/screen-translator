package com.lnstudios.telatradutor.screen

import android.app.Activity
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import com.lnstudios.telatradutor.MainActivity
import com.lnstudios.telatradutor.app

/** Pede para ler a tela sem abrir o aplicativo: o atalho da barra do Android e o aviso de religar passam por aqui. */
class AskActivity : Activity() {
    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        (getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager).cancel(8)
        if (state != null) return
        // Sem os termos aceitos ou sem a permissao de aparecer por cima, quem explica e o aplicativo.
        if (!app.prefs.mayStart || !Live.mayDraw(this)) { startActivity(Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); return leave() }
        @Suppress("DEPRECATION") startActivityForResult(Live.captureRequest(this), 1)
    }

    @Deprecated("a Activity simples ainda usa este")
    override fun onActivityResult(code: Int, result: Int, data: Intent?) {
        Live.begin(this, result, data)
        leave()
    }

    private fun leave() { finish(); @Suppress("DEPRECATION") overridePendingTransition(0, 0) }
}

/** O atalho na barra que desce do alto da tela: liga e desliga a traducao de onde a pessoa estiver. */
class TileSwitch : TileService() {
    private var unwatch: (() -> Unit)? = null

    override fun onStartListening() { unwatch = Live.watch(::paint); paint() }
    override fun onStopListening() { unwatch?.invoke(); unwatch = null }

    private fun paint() {
        val tile = qsTile ?: return
        tile.state = if (Live.on) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE
        if (Build.VERSION.SDK_INT >= 29) tile.subtitle = if (Live.on) "Ligada" else "Desligada"
        tile.updateTile()
    }

    @android.annotation.SuppressLint("StartActivityAndCollapseDeprecated")
    override fun onClick() {
        if (Live.on) return Live.stop(this)
        val ask = Intent(this, AskActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        if (Build.VERSION.SDK_INT >= 34) startActivityAndCollapse(PendingIntent.getActivity(this, 0, ask, PendingIntent.FLAG_IMMUTABLE))
        else @Suppress("DEPRECATION") startActivityAndCollapse(ask)
    }
}
