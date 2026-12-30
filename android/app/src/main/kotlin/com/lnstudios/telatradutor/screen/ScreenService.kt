package com.lnstudios.telatradutor.screen

import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.content.res.Configuration
import android.graphics.Bitmap
import android.graphics.Insets
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import android.os.PowerManager
import android.os.Process
import android.util.DisplayMetrics
import android.view.WindowInsets
import android.view.WindowManager
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Entry
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.MainActivity
import com.lnstudios.telatradutor.MlKitReader
import com.lnstudios.telatradutor.R
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Book
import com.lnstudios.telatradutor.nucleo.Box
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.PackMissing
import com.lnstudios.telatradutor.nucleo.Shade
import com.lnstudios.telatradutor.nucleo.TranslationException
import com.lnstudios.telatradutor.pages.Opener
import com.lnstudios.telatradutor.themed
import com.lnstudios.telatradutor.ui.palette
import java.util.concurrent.Executors
import kotlin.math.ceil
import kotlin.math.floor
import kotlin.math.min
import kotlin.math.roundToInt

/** A traducao da tela enquanto a pessoa usa outros aplicativos: guarda a permissao de ler a tela, o botao e as legendas. */
class ScreenService : Service(), Hands {
    private var projection: MediaProjection? = null
    private var capture: Capture? = null
    private lateinit var follower: Follower
    private lateinit var thread: HandlerThread
    private lateinit var eyes: Handler
    private val reader = MlKitReader()
    private val work = Executors.newSingleThreadExecutor { Thread({ Process.setThreadPriority(Process.THREAD_PRIORITY_DISPLAY); it.run() }, "leitura") }
    private var overlay: Overlay? = null
    private var bubble: Bubble? = null
    private var whisper: Whisper? = null
    private var menu: Menu? = null
    private lateinit var look: Context
    private var size = Box(0, 0, 0, 0)
    private var area = Box(0, 0, 0, 0)
    private var factor = 1f
    private val undo = ArrayList<() -> Unit>()
    private var awake = true
    private var ended = false
    private val told = HashSet<String>()

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, id: Int): Int {
        when (intent?.action) {
            START -> {
                @Suppress("DEPRECATION") val permission = intent.getParcelableExtra<Intent>(RESULT)
                front()
                if (permission == null) { end(); return START_NOT_STICKY }
                if (projection != null) release()
                begin(permission)
            }
            else -> end()
        }
        return START_NOT_STICKY
    }

    // ---- ligar ----

    private fun front() {
        val note = notification()
        if (Build.VERSION.SDK_INT >= 29) startForeground(NOTE, note, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION) else startForeground(NOTE, note)
    }

    private fun begin(permission: Intent) {
        val manager = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        val projection = try { manager.getMediaProjection(Activity.RESULT_OK, permission) } catch (_: RuntimeException) { null } ?: return end()
        this.projection = projection
        projection.registerCallback(object : MediaProjection.Callback() {
            // O Android desligou: a tela foi bloqueada, ou a pessoa parou pela barra dele.
            override fun onStop() { if (this@ScreenService.projection === projection) { again(); end() } }
        }, App.handler)

        thread = HandlerThread("olho", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
        eyes = Handler(thread.looper)
        follower = Follower(this, reader, app.engine, eyes, App.handler, work, this)
        look = themed(this)
        val capture = Capture(projection, eyes, follower)
        this.capture = capture
        cover()
        ExactService.changed = ::cover
        ExactService.moved = { if (app.prefs.automatic && !paused) eyes.post { follower.moved() } }
        undo += { ExactService.changed = null; ExactService.moved = null }
        whisper = Whisper(look).apply { gone = ::tellEyes }
        bubble = Bubble(look, app.prefs.bubbleRight, app.prefs.bubbleHeight, ::tapped, ::openMenu) { right, level -> app.prefs.bubbleRight = right; app.prefs.bubbleHeight = level; tellEyes() }
        choose()
        try { measure() } catch (_: RuntimeException) { return end() }

        undo += app.prefs.watch(::changed)
        undo += Live.watchInside { inside -> if (inside) { overlay?.clear(true) {}; fresh() } else power() }
        undo += app.packs.watch { App.handler.post(::progress) }
        val lights = object : BroadcastReceiver() { override fun onReceive(context: Context?, intent: Intent) { awake = intent.action == Intent.ACTION_SCREEN_ON; power() } }
        registerReceiver(lights, IntentFilter(Intent.ACTION_SCREEN_ON).apply { addAction(Intent.ACTION_SCREEN_OFF) })
        undo += { unregisterReceiver(lights) }
        // A pessoa foi para o inicio ou para a lista de aplicativos: o que abrimos por cima nao vai junto.
        val leaving = object : BroadcastReceiver() { override fun onReceive(context: Context?, intent: Intent) { menu?.close {}; if (!app.prefs.automatic) fresh() } }
        @Suppress("DEPRECATION") val away = IntentFilter(Intent.ACTION_CLOSE_SYSTEM_DIALOGS)
        if (Build.VERSION.SDK_INT >= 33) registerReceiver(leaving, away, Context.RECEIVER_NOT_EXPORTED) else registerReceiver(leaving, away)
        undo += { unregisterReceiver(leaving) }
        awake = (getSystemService(Context.POWER_SERVICE) as PowerManager).isInteractive
        Live.set(true)
        power()
        // O primeiro uso de cada motor e o mais demorado: que aconteca antes de haver o que traduzir.
        work.execute { try { reader.read(Bitmap.createBitmap(64, 64, Bitmap.Config.ARGB_8888), app.prefs.sourceOrNull) } catch (_: Exception) { } }
        app.work.execute { app.engine.warmUp(app.prefs.sourceOrNull, app.prefs.target) }
    }

    /** A janela das legendas: a do servico de cores exatas, se a pessoa o ligou. */
    private fun cover() {
        overlay?.remove()
        val new = Overlay(look, ExactService.current)
        overlay = new
        if (!size.isEmpty) { new.prepare(size.w, size.h); bubble?.raise() }
        eyes.post { follower.opacity = new.opacity; follower.restart() }
    }

    private fun choose() {
        val prefs = app.prefs
        val wanted = Wanted(prefs.sourceOrNull, prefs.target, prefs.automatic, prefs.scale)
        paused = false
        bubble?.live = prefs.automatic
        eyes.post { follower.wanted = wanted }
    }

    private fun changed(name: String) {
        if (name !in setOf("source", "target", "automatic", "scale", "theme")) return
        if (name == "theme") return retheme()
        choose()
        told.clear()
        fresh()
    }

    /** Tira tudo da tela e larga o que estava sendo lido. No modo sozinho, a tela de agora e lida de novo. */
    private fun fresh() {
        asking = false
        power()
        eyes.post { follower.restart() }
    }

    private fun retheme() {
        look = themed(this)
        menu?.remove()
        menu = null
        whisper?.remove()
        whisper = Whisper(look).apply { gone = ::tellEyes }
    }

    /** A copia da tela so anda quando ha para que: sozinho, com a tela acesa e em outro aplicativo; ou no toque. */
    private var asking = false
    private fun power() {
        val on = awake && !Live.inside && menu == null && (app.prefs.automatic && !paused || asking)
        eyes.post { capture?.run(on) }
    }

    /** O tamanho da tela, o que as barras do Android ocupam, e a captura na medida de ler. */
    @Suppress("DEPRECATION")
    private fun measure() {
        val windows = getSystemService(Context.WINDOW_SERVICE) as WindowManager
        val metrics = DisplayMetrics()
        val bars: Insets
        if (Build.VERSION.SDK_INT >= 30) {
            val now = windows.maximumWindowMetrics
            size = Box(0, 0, now.bounds.width(), now.bounds.height())
            bars = now.windowInsets.getInsetsIgnoringVisibility(WindowInsets.Type.statusBars() or WindowInsets.Type.navigationBars() or WindowInsets.Type.displayCutout())
        } else {
            windows.defaultDisplay.getRealMetrics(metrics)
            size = Box(0, 0, metrics.widthPixels, metrics.heightPixels)
            fun of(name: String) = resources.getIdentifier(name, "dimen", "android").let { if (it > 0) resources.getDimensionPixelSize(it) else 0 }
            bars = if (Build.VERSION.SDK_INT >= 29) Insets.of(0, of("status_bar_height"), 0, of("navigation_bar_height")) else return sized(0, of("status_bar_height"), 0, of("navigation_bar_height"))
        }
        sized(bars.left, bars.top, bars.right, bars.bottom)
    }

    private fun sized(left: Int, top: Int, right: Int, bottom: Int) {
        area = Box.edges(left, top, size.w - right, size.h - bottom)
        factor = maxOf(1f, min(size.w, size.h) / LONG_ENOUGH)
        val width = (size.w / factor).roundToInt()
        val height = (size.h / factor).roundToInt()
        val density = resources.displayMetrics.density
        val dpi = resources.displayMetrics.densityDpi
        overlay?.clear(true) {}
        asking = false
        power()
        // Primeiro a janela das legendas: o botao fica por cima dela.
        overlay?.prepare(size.w, size.h)
        bubble?.place(area)
        whisper?.hide()
        val edges = bars()
        val button = scaled(bubble!!.box)
        val real = size.w.toFloat() / width
        eyes.post {
            follower.ignore(edges, button)
            follower.resize(width, height, real, density)
            capture?.resize(width, height, dpi)
        }
    }

    /** As faixas das barras, em pontos da captura. */
    private fun bars() = listOf(Box(0, 0, size.w, area.y), Box(0, area.bottom, size.w, size.h - area.bottom), Box(0, 0, area.x, size.h), Box(area.right, 0, size.w - area.right, size.h)).filterNot { it.isEmpty }.map(::scaled)
    private fun scaled(box: Box) = Box.edges(floor(box.x / factor).toInt(), floor(box.y / factor).toInt(), ceil(box.right / factor).toInt(), ceil(box.bottom / factor).toInt())

    private fun tellEyes() {
        if (ended) return
        val edges = bars() + (whisper?.box?.takeIf { !it.isEmpty }?.let { listOf(scaled(it)) } ?: emptyList())
        val button = scaled(bubble?.box ?: return)
        eyes.post { follower.ignore(edges, button) }
    }

    override fun onConfigurationChanged(new: Configuration) {
        super.onConfigurationChanged(new)
        if (projection == null) return
        val before = size
        val inner = area
        val night = look.palette.dark
        retheme()
        if (night != look.palette.dark) menu?.close {}
        try { measureIfNew(before, inner) } catch (_: RuntimeException) { end() }
    }

    private fun measureIfNew(before: Box, inner: Box) {
        @Suppress("DEPRECATION") val now = DisplayMetrics().also { (getSystemService(Context.WINDOW_SERVICE) as WindowManager).defaultDisplay.getRealMetrics(it) }
        if (now.widthPixels != before.w || now.heightPixels != before.h || inner.isEmpty) { menu?.remove(); menu = null; measure() }
    }

    // ---- o botao ----

    /** Sozinho, o toque mostra o original e, no seguinte, volta a traduzir. No outro modo, traduz a tela de agora. */
    private fun tapped() {
        if (!app.prefs.automatic) return ask(Follower.Wish.Translate, false)
        paused = !paused
        bubble?.live = !paused
        if (paused && !toldPause) { toldPause = true; say("O original está à vista. Toque de novo para voltar à tradução.") } else whisper?.hide()
        power()
        eyes.post { follower.restart() }
    }
    private var paused = false
    private var toldPause = false

    private fun ask(wish: Follower.Wish, settle: Boolean) {
        told.clear()
        whisper?.hide()
        asking = true
        power()
        eyes.post { follower.ask(wish, settle) }
    }

    private fun openMenu() {
        if (menu != null) return
        whisper?.hide()
        val menu = Menu(look, bubble!!.box, area) { this.menu = null; power() }
        this.menu = menu
        power()
        ScreenMenu(menu, app.prefs, object : ScreenMenu.Does {
            override fun translate() = menu.close { if (paused) tapped() else ask(Follower.Wish.Translate, true) }
            override fun text() = menu.close { ask(Follower.Wish.Text, true) }
            override fun open() = menu.close { startActivity(Intent(this@ScreenService, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
            override fun stop() = menu.close { end() }
        }).main()
        menu.open(size.w, size.h)
    }

    private fun say(text: String, ms: Long = -1, action: (() -> Unit)? = null) {
        val near = bubble?.box ?: return
        if (ms < 0) whisper?.say(text, near, area, action = action) else whisper?.say(text, near, area, ms, action)
        tellEyes()
    }

    // ---- o que chega da leitura ----

    override fun show(captions: List<Picture>, shade: Shade, touchable: Boolean, drawn: () -> Unit) {
        if (ended || Live.inside) return
        done()
        if (waiting) { waiting = false; whisper?.hide() }
        overlay?.show(captions, shade, touchable, size.w, size.h, drawn)
        if (app.prefs.keepHistory) {
            val at = System.currentTimeMillis()
            val target = app.prefs.target
            app.disk.execute { app.history.add(captions.map { Entry(at, it.placed.caption.block.text, it.placed.caption.text, it.placed.language, target) }) }
        }
    }

    private fun done() { if (asking) { asking = false; power() } }

    override fun hide(all: Boolean, done: () -> Unit) { overlay?.clear(all, done) ?: done() }
    override fun busy(on: Boolean) { bubble?.busy = on }
    override fun empty() { done(); say("Não encontrei nada para traduzir nesta tela.") }

    private var waiting = false
    override fun failed(problem: TranslationException) {
        done()
        if (problem !is PackMissing) { if (told.add(problem.message ?: "")) say(problem.message!!); return }
        val names = problem.packs.joinToString { it.id }
        if (!told.add(names)) return
        say("Falta baixar ${Languages.short(problem.packs[0].foreign)} (${Languages.megabytes(problem.packs.sumOf { it.downloadBytes })}). Toque aqui para baixar pela internet do celular.", 9000) {
            app.allowedNow = true
            waiting = true
            problem.packs.forEach { app.packs.start(it) }
            if (app.prefs.automatic) eyes.post { follower.restart() } else ask(Follower.Wish.Translate, false)
        }
    }

    /** Um idioma esta chegando: diz quanto falta. */
    private fun progress() {
        if (ended || Live.inside) return
        val prefs = app.prefs
        val route = LanguagePack.route(prefs.sourceOrNull ?: app.engine.latestLanguage ?: "en", prefs.target) ?: return
        val running = route.mapNotNull { app.packs.progressOf(it) }
        if (running.isEmpty()) { if (waiting) { waiting = false; whisper?.hide() }; return }
        waiting = true
        val done = running.sumOf { it.done } * 100 / running.sumOf { it.total }.coerceAtLeast(1)
        if (menu == null) say("Baixando ${Languages.short(running[0].pack.foreign)}: $done%", 0)
    }

    override fun read(book: Book) {
        done()
        Opener.pending = book
        startActivity(Intent(this, MainActivity::class.java).setAction(MainActivity.OPEN_TEXT).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    // ---- avisos do Android ----

    private fun channel(id: String, name: String, importance: Int) {
        (getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager).createNotificationChannel(NotificationChannel(id, name, importance).apply { setShowBadge(false) })
    }

    private fun notification(): Notification {
        channel("tela", "Tradução da tela", NotificationManager.IMPORTANCE_LOW)
        val open = PendingIntent.getActivity(this, 1, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val stop = PendingIntent.getService(this, 2, Intent(this, ScreenService::class.java).setAction(STOP), PendingIntent.FLAG_IMMUTABLE)
        return Notification.Builder(this, "tela").setSmallIcon(R.drawable.sinal).setColor(0xFF0A66F0.toInt())
            .setContentTitle("Tradução da tela ligada").setContentText("O que você abrir aparece em ${Languages.short(app.prefs.target)}.")
            .setContentIntent(open).setOngoing(true).setCategory(Notification.CATEGORY_SERVICE)
            .addAction(Notification.Action.Builder(null, "Desligar", stop).build())
            .apply { if (Build.VERSION.SDK_INT >= 31) setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE) }.build()
    }

    /** O Android desliga a leitura ao bloquear a tela: deixa um aviso para religar com um toque. */
    private fun again() {
        if (ended) return
        val ask = PendingIntent.getActivity(this, 3, Intent(this, AskActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        (getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager).notify(NOTE + 1, Notification.Builder(this, "tela").setSmallIcon(R.drawable.sinal).setColor(0xFF0A66F0.toInt())
            .setContentTitle("A tradução da tela parou").setContentText("O Android a desliga quando a tela é bloqueada. Toque para ligar de novo.").setContentIntent(ask).setAutoCancel(true).build())
    }

    // ---- desligar ----

    private fun release() {
        undo.forEach { it() }
        undo.clear()
        menu?.remove()
        whisper?.remove()
        bubble?.remove()
        overlay?.remove()
        menu = null
        whisper = null
        bubble = null
        overlay = null
        val old = capture
        val permission = projection
        capture = null
        projection = null
        if (old != null) {
            eyes.removeCallbacksAndMessages(null)
            eyes.post { follower.restart(); old.close(); permission?.stop() }
            thread.quitSafely()
        } else permission?.stop()
    }

    private fun end() {
        if (ended) return
        ended = true
        release()
        Live.set(false)
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    override fun onDestroy() {
        end()
        work.execute { reader.close() }
        work.shutdown()
        // Desligada, nao fica nada pesado na memoria.
        app.work.execute { app.engine.rest() }
        super.onDestroy()
    }

    companion object {
        const val START = "ligar"
        const val STOP = "desligar"
        const val RESULT = "permissao"
        private const val NOTE = 7

        /** O lado menor da captura: o bastante para a letra miuda, sem pesar. */
        private const val LONG_ENOUGH = 1080f
    }
}
