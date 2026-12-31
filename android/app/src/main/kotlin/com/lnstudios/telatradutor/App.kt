package com.lnstudios.telatradutor

import android.app.Application
import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.os.Handler
import android.os.Looper
import android.os.Process
import com.lnstudios.telatradutor.nucleo.Engine
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.Library
import com.lnstudios.telatradutor.nucleo.PackStore
import com.lnstudios.telatradutor.nucleo.TranslationException
import java.io.File
import java.util.concurrent.Executor
import java.util.concurrent.Executors

/** O que existe uma vez so no aplicativo. Tudo nasce no primeiro uso: abrir e rapido, e quem so le nao carrega o resto. */
class App : Application() {
    val prefs by lazy { Prefs(this) }
    val engine by lazy { Engine(PackStore(File(filesDir, "idiomas"))).also { it.mayDownload = ::mayDownload; it.known = { text, target -> lessons.known(text, target) } } }
    val packs get() = engine.packs
    val library by lazy { Library(File(filesDir, "leituras")) }
    val history by lazy { History(File(filesDir, "historico")) }
    val lessons by lazy { Lessons(filesDir) }
    val voice by lazy { Voice(this) }

    /** Guarda o que acabou de ser traduzido: no historico e no caderno de treino, cada um so se a pessoa quer. */
    fun keep(entries: List<Entry>) {
        val history = prefs.keepHistory
        val training = prefs.training
        if (entries.isEmpty() || !history && !training) return
        disk.execute {
            if (history) this.history.add(entries)
            if (training) lessons.note(entries)
        }
    }

    override fun onCreate() {
        super.onCreate()
        com.lnstudios.telatradutor.screen.Live.follow(this)
    }

    /** Sem internet nenhuma nao ha o que perguntar: diz o que falta. */
    private fun mayDownload(absent: List<LanguagePack>): Boolean {
        if (!online()) throw TranslationException("Falta baixar ${Languages.short(absent[0].foreign)}, e o aparelho está sem internet.")
        return online(freeOnly = prefs.freeNetworkOnly && !allowedNow)
    }

    /** A pessoa mandou baixar mesmo pela internet do chip. Vale ate o aplicativo fechar. */
    @Volatile var allowedNow = false

    /** Trabalho que nao pode parar a tela: um de cada vez para arquivos, varios para traduzir. */
    val disk: Executor by lazy { Executors.newSingleThreadExecutor { Thread({ Process.setThreadPriority(Process.THREAD_PRIORITY_BACKGROUND); it.run() }, "arquivos") } }
    val work: Executor by lazy { Executors.newCachedThreadPool { Thread({ Process.setThreadPriority(Process.THREAD_PRIORITY_DEFAULT); it.run() }, "trabalho") } }
    val main = Executor { if (Looper.myLooper() == Looper.getMainLooper()) it.run() else handler.post(it) }

    fun online(freeOnly: Boolean = false): Boolean {
        val manager = getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
        val now = manager.getNetworkCapabilities(manager.activeNetwork ?: return false) ?: return false
        return now.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET) && (!freeOnly || now.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED))
    }

    /** O aplicativo saiu da frente e nada esta traduzindo: devolve a memoria dos modelos. */
    override fun onTrimMemory(level: Int) {
        super.onTrimMemory(level)
        if (level >= TRIM_MEMORY_BACKGROUND) work.execute { engine.rest() }
    }

    companion object { val handler = Handler(Looper.getMainLooper()) }
}

val Context.app get() = applicationContext as App
