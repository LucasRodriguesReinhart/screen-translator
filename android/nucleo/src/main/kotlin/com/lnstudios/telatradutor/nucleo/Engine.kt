package com.lnstudios.telatradutor.nucleo

import java.io.IOException
import java.util.concurrent.Callable
import java.util.concurrent.ExecutionException
import java.util.concurrent.Executors
import java.util.concurrent.Future
import java.util.concurrent.ThreadFactory
import java.util.concurrent.atomic.AtomicInteger

/** Uma traducao e a lingua de que ela veio. */
data class Translated(val text: String, val language: String)

/**
 * O tradutor deste aparelho: descobre a lingua, junta os modelos do caminho e traduz varias frases ao mesmo tempo. Um so para o
 * app inteiro; os modelos abrem quando sao precisos e fecham com [rest]. Tudo aqui espera a resposta: chame fora da tela.
 */
class Engine(val packs: PackStore, hands: Int = (Runtime.getRuntime().availableProcessors() / 2).coerceIn(2, 4)) {
    private val guess = LanguageGuess()
    private val lock = Object()
    private val models = HashMap<String, PairTranslator>()
    private var busy = 0
    private val memory = object : LinkedHashMap<String, Translated>(256, .75f, true) {
        override fun removeEldestEntry(eldest: Map.Entry<String, Translated>) = size > REMEMBERED
    }

    private val workers = Executors.newFixedThreadPool(hands, object : ThreadFactory {
        private val number = AtomicInteger()
        override fun newThread(work: Runnable) = Thread(work, "tradutor ${number.incrementAndGet()}").apply { isDaemon = true }
    })

    /** Diz se um idioma que falta pode ser baixado agora sem perguntar. Na internet do chip, a pessoa decide. */
    var mayDownload: (List<LanguagePack>) -> Boolean = { true }

    /** A lingua em que o texto esta. */
    fun languageOf(text: String, target: String) = guess.of(text, target) { packs.missing(it, target)?.isEmpty() == true }

    /** A lingua do ultimo texto que nao deixou duvida: serve de palpite para a proxima tela. */
    val latestLanguage get() = guess.latest

    /** Traduz cada texto. [source] null = descobrir. Idioma que falta e baixado antes; falha vira [TranslationException]. */
    fun translate(texts: List<String>, source: String?, target: String, stop: Stop = Stop()): List<Translated> {
        val results = arrayOfNulls<Translated>(texts.size)
        val pending = ArrayList<Int>()
        for (i in texts.indices) {
            val known = synchronized(memory) { memory[key(texts[i], source, target)] }
            if (known != null) results[i] = known else pending += i
        }
        if (pending.isEmpty()) return results.map { it!! }

        val languages = pending.map { source ?: languageOf(texts[it], target) }
        val routes = languages.distinct().associateWith {
            LanguagePack.route(it, target) ?: throw TranslationException("Este par de idiomas ainda não tem tradução.")
        }
        val absent = routes.values.flatten().distinct().filterNot { packs.has(it) }
        if (absent.isNotEmpty() && absent.any { packs.progressOf(it) == null } && !mayDownload(absent)) throw PackMissing(absent)
        // Todos de uma vez: o andamento mostra a soma deles.
        absent.forEach { packs.start(it) }
        absent.forEach { packs.ensure(it, stop) }

        enter()
        try {
            val opened = routes.mapValues { (_, route) -> route.map { model(it) } }
            val plans = pending.indices.map { LocalText.plan(texts[pending[it]], opened.getValue(languages[it]), target) }
            // A mesma frase aparece varias vezes numa tela ("Curtir", "Responder"): traduzida uma vez.
            val once = LinkedHashMap<Pair<String, String>, MutableList<LocalText.Work>>()
            for ((k, plan) in plans.withIndex()) for (work in plan.works) once.getOrPut(languages[k] to work.sentence) { ArrayList(1) } += work
            // As mais compridas primeiro: nenhuma fica sozinha no fim com os outros nucleos parados.
            val waits = ArrayList<Future<*>>(once.size)
            for (same in once.values.sortedByDescending { it[0].sentence.length })
                waits += workers.submit(Callable {
                    if (!stop.stopped) {
                        same[0].run()
                        for (other in same) other.answer = same[0].answer
                    }
                })
            var failure: Throwable? = null
            for (wait in waits) try { wait.get() } catch (e: ExecutionException) { failure = e.cause ?: e }
            stop.check()
            failure?.let { throw it }
            for (k in pending.indices) {
                val i = pending[k]
                val answer = Translated(plans[k].result().ifBlank { texts[i] }, languages[k])
                results[i] = answer
                synchronized(memory) { memory[key(texts[i], source, target)] = answer }
            }
        } catch (e: IOException) {
            throw TranslationException("O idioma guardado no aparelho não abriu. Em Ajustes, apague-o e baixe de novo.", e)
        } finally { leave() }
        return results.map { it!! }
    }

    private fun key(text: String, source: String?, target: String) = "${source ?: ""}>$target:$text"

    /** Abre os modelos antes do primeiro texto, para ele nao esperar por isso. So os que ja estao no aparelho. */
    fun warmUp(source: String?, target: String) {
        val route = LanguagePack.route(source ?: guess.latest ?: "en", target) ?: return
        if (route.any { !packs.has(it) }) return
        enter()
        try { route.forEach { model(it).translate("Hello, how are you?") } } catch (_: IOException) { } finally { leave() }
    }

    private fun model(pack: LanguagePack): PairTranslator = synchronized(lock) { models.getOrPut(pack.id) { PairTranslator(packs.folderOf(pack), pack) } }

    private fun enter() = synchronized(lock) { busy++ }

    private fun leave() = synchronized(lock) {
        busy--
        if (busy == 0) lock.notifyAll()
    }

    /** Fecha os modelos se ninguem esta usando: com a traducao desligada o app volta a ocupar pouco. */
    fun rest() {
        synchronized(lock) {
            if (busy > 0) return
            models.values.forEach { it.close() }
            models.clear()
        }
    }

    /** Apaga um idioma, esperando a traducao em andamento acabar. */
    fun remove(pack: LanguagePack): Boolean {
        synchronized(lock) {
            val until = System.currentTimeMillis() + 3000
            while (busy > 0 && System.currentTimeMillis() < until) lock.wait(100)
            if (busy > 0) return false
            models.remove(pack.id)?.close()
        }
        return packs.remove(pack)
    }

    /** A memoria do que ja foi traduzido: voltar a uma pagina mostra a traducao na hora. */
    fun forget() {
        synchronized(memory) { memory.clear() }
        guess.forget()
    }

    private companion object { const val REMEMBERED = 3000 }
}
