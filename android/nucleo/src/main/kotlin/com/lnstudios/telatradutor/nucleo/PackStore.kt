package com.lnstudios.telatradutor.nucleo

import java.io.File
import java.io.FilterInputStream
import java.io.IOException
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URI
import java.security.MessageDigest
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicBoolean
import java.util.zip.GZIPInputStream

/** Falha que chega a pessoa; a mensagem ja esta pronta para ela. */
open class TranslationException(message: String, cause: Throwable? = null) : Exception(message, cause)

/** Falta um idioma, e baixa-lo gastaria o plano de dados: quem decide e a pessoa. */
class PackMissing(val packs: List<LanguagePack>) : TranslationException("Falta baixar um idioma.")

/** Andamento de um idioma que esta sendo baixado. */
data class PackProgress(val pack: LanguagePack, val done: Long, val total: Long) {
    val share get() = if (total == 0L) 0f else (done.toFloat() / total).coerceIn(0f, 1f)
}

/**
 * Os idiomas guardados neste aparelho. O nosso vem dentro do aplicativo; os outros sao baixados uma vez, do site da Mozilla, na
 * primeira vez em que sao precisos. Baixar nao envia nenhum texto. Nada entra em uso sem conferir tamanho e SHA-256.
 */
class PackStore(private val folder: File, private val carried: (String) -> InputStream? = ::inside, private val open: (String) -> InputStream = ::fetch) {
    private class Download(val pack: LanguagePack) {
        var done = 0L
        var failure: TranslationException? = null
        var over = false
        @Volatile var cancelled = false
    }

    private val lock = Object()
    private val running = LinkedHashMap<String, Download>()
    private val watchers = CopyOnWriteArrayList<() -> Unit>()

    /** Esperas entre as tentativas de uma ligacao que caiu. */
    var retryWaits = longArrayOf(1000, 4000)

    /** Um download comecou, andou ou terminou, ou um idioma foi apagado. Chega em qualquer thread. */
    fun watch(watcher: () -> Unit): () -> Unit {
        watchers += watcher
        return { watchers -= watcher }
    }

    /** Chama [then] uma vez, quando todos estes idiomas estiverem aqui, venham de onde vierem. O que volta e como desistir. */
    fun await(packs: Collection<LanguagePack>, then: () -> Unit): () -> Unit {
        val over = AtomicBoolean()
        val look = { if (!over.get() && packs.all(::has) && over.compareAndSet(false, true)) then() }
        val undo = watch(look)
        look()
        return { over.set(true); undo() }
    }

    private fun changed() = watchers.forEach { it() }

    private fun place(pack: LanguagePack) = File(folder, pack.id)

    private fun whole(pack: LanguagePack) = pack.files.all { File(place(pack), it.fileName).length() == it.bytes }

    /** A pasta com os arquivos do idioma, prontos para abrir. O que vem no aplicativo sai do pacote na primeira vez: menos de um segundo. */
    fun folderOf(pack: LanguagePack): File {
        if (pack.own) synchronized(carried) { if (!whole(pack)) unpack(pack) }
        return place(pack)
    }

    private fun unpack(pack: LanguagePack) {
        val target = place(pack)
        try {
            if (!target.isDirectory && !target.mkdirs()) throw FullDisk()
            // O que ficou de uma versao anterior sai antes: sao 30 MB que podem fazer falta agora.
            target.listFiles()?.filter { old -> pack.files.none { it.fileName == old.name } }?.forEach { it.delete() }
            for (file in pack.files) {
                val path = File(target, file.fileName)
                if (path.length() == file.bytes) continue
                val partial = File(path.path + ".parcial")
                try {
                    (carried("${pack.path}/${file.name}") ?: throw IOException("falta ${file.name}")).use { input -> pour(input, file, partial, { false }) { } }
                    if (!partial.renameTo(path)) throw FullDisk()
                } finally { partial.delete() }
            }
        } catch (e: FullDisk) {
            throw TranslationException("Falta espaço no aparelho para abrir o tradutor. Libere uns 40 MB e tente de novo.", e)
        } catch (e: IOException) {
            throw TranslationException("O tradutor que vem no aplicativo não abriu. Instale o aplicativo de novo.", e)
        }
    }

    /** Esta no aparelho, ou dentro do aplicativo. */
    fun has(pack: LanguagePack) = pack.own || whole(pack)

    /** O que falta baixar para traduzir de uma lingua a outra; null se nao ha caminho. */
    fun missing(source: String, target: String) = LanguagePack.route(source, target)?.filterNot { has(it) }

    val downloading: PackProgress?
        get() = synchronized(lock) {
            if (running.isEmpty()) null
            else PackProgress(running.values.first().pack, running.values.sumOf { it.done }, running.values.sumOf { it.pack.downloadBytes })
        }

    fun progressOf(pack: LanguagePack) = synchronized(lock) { running[pack.id]?.let { PackProgress(pack, it.done, pack.downloadBytes) } }

    /** Comeca a baixar, se falta e ninguem esta baixando. */
    fun start(pack: LanguagePack) { if (!has(pack)) begin(pack) }

    private fun begin(pack: LanguagePack): Download = synchronized(lock) {
        running.getOrPut(pack.id) { Download(pack).also { Thread({ download(it) }, "idioma ${pack.id}").start() } }
    }

    /** Espera o idioma estar no aparelho. Dois pedidos ao mesmo tempo esperam o mesmo download. */
    fun ensure(pack: LanguagePack, stop: Stop = Stop()) {
        if (has(pack)) return
        val download = begin(pack)
        synchronized(lock) { while (!download.over && !stop.stopped) lock.wait(200) }
        stop.check()
        download.failure?.let { throw it }
    }

    fun cancel(pack: LanguagePack) { synchronized(lock) { running[pack.id]?.cancelled = true } }

    private fun download(download: Download) {
        val pack = download.pack
        changed()
        try {
            val target = place(pack)
            if (!target.isDirectory && !target.mkdirs()) throw FullDisk()
            var before = 0L
            for (file in pack.files) {
                val path = File(target, file.fileName)
                if (path.length() != file.bytes) receive(download, file, path, before)
                before += file.packed
                report(download, before)
            }
        } catch (e: Exception) {
            download.failure = when (e) {
                is FullDisk -> TranslationException("Não foi possível guardar o idioma. Veja se há espaço livre no aparelho.", e)
                is Stopped -> TranslationException("O download foi cancelado.", e)
                else -> TranslationException("Não foi possível baixar o idioma. Verifique a internet e tente de novo.", e)
            }
        } finally {
            synchronized(lock) {
                download.over = true
                running.remove(pack.id)
                lock.notifyAll()
            }
            changed()
        }
    }

    private class FullDisk(cause: Throwable? = null) : IOException(cause)

    private fun receive(download: Download, file: PackFile, path: File, before: Long) {
        val partial = File(path.path + ".parcial")
        var attempt = 0
        while (true) {
            try {
                copy(download, file, partial, before)
                if (!partial.renameTo(path)) throw FullDisk()
                return
            } catch (e: IOException) {
                if (e is FullDisk || attempt >= retryWaits.size) throw e
                Thread.sleep(retryWaits[attempt++])
                if (download.cancelled) throw Stopped()
            } finally { partial.delete() }
        }
    }

    private fun copy(download: Download, file: PackFile, partial: File, before: Long) {
        var passed = 0L
        val counted = object : FilterInputStream(open(download.pack.url(file))) {
            override fun read(b: ByteArray, off: Int, len: Int) = super.read(b, off, len).also { if (it > 0) passed += it }
        }
        GZIPInputStream(counted, 1 shl 16).use { input -> pour(input, file, partial, { download.cancelled }) { report(download, before + passed) } }
    }

    /** Grava em [partial] o que chega e so aceita se for o arquivo publicado, inteiro. */
    private fun pour(input: InputStream, file: PackFile, partial: File, cancelled: () -> Boolean, moved: () -> Unit) {
        val digest = MessageDigest.getInstance("SHA-256")
        var total = 0L
        val output = try { partial.outputStream() } catch (e: IOException) { throw FullDisk(e) }
        output.use {
            val buffer = ByteArray(1 shl 16)
            while (true) {
                if (cancelled()) throw Stopped()
                val n = input.read(buffer)
                if (n < 0) break
                total += n
                // Arquivo que se abre em mais do que o publicado nao e o nosso: para antes de encher o disco.
                if (total > file.bytes) throw IOException("veio mais do que o publicado")
                digest.update(buffer, 0, n)
                try { output.write(buffer, 0, n) } catch (e: IOException) { throw FullDisk(e) }
                moved()
            }
        }
        if (total != file.bytes) throw IOException("veio menos do que o publicado")
        if (digest.digest().joinToString("") { "%02x".format(it) } != file.sha256) throw IOException("a soma SHA-256 nao confere")
    }

    private fun report(download: Download, done: Long) {
        synchronized(lock) {
            // De um em um por cento: mais que isso so faria a tela trabalhar.
            val total = download.pack.downloadBytes
            if (done < total && done - download.done in 0 until total / 100) return
            download.done = done.coerceAtMost(total)
        }
        changed()
    }

    /** Apaga um idioma baixado. Falso se ele esta sendo baixado ou se vem no aplicativo. */
    fun remove(pack: LanguagePack): Boolean {
        if (pack.own) return false
        synchronized(lock) { if (pack.id in running) return false }
        place(pack).deleteRecursively()
        changed()
        return !has(pack)
    }

    val downloaded get() = LanguagePack.all.filter { !it.own && whole(it) }

    companion object {
        /** O que vem dentro do proprio aplicativo. */
        private fun inside(path: String): InputStream? = PackStore::class.java.getResourceAsStream("/$path")

        private fun fetch(url: String): InputStream {
            val connection = URI(url).toURL().openConnection() as HttpURLConnection
            connection.connectTimeout = 15_000
            connection.readTimeout = 20_000
            // Sem isto o Android pede e abre outra compressao por cima da nossa.
            connection.setRequestProperty("Accept-Encoding", "identity")
            if (connection.responseCode != 200) {
                connection.disconnect()
                throw IOException("resposta ${connection.responseCode}")
            }
            return connection.inputStream
        }
    }
}
