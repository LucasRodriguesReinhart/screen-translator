package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.IOException
import java.security.MessageDigest
import java.util.Collections
import java.util.Random
import java.util.zip.GZIPOutputStream
import kotlin.concurrent.thread

class PackStoreTest {
    @get:Rule val folder = TemporaryFolder()

    private val site = HashMap<String, ByteArray>()
    private val asked: MutableList<String> = Collections.synchronizedList(ArrayList())
    @Volatile private var failures = 0

    private fun zip(bytes: ByteArray) = ByteArrayOutputStream().also { out -> GZIPOutputStream(out).use { it.write(bytes) } }.toByteArray()

    private fun publish(role: PackRole, name: String, bytes: ByteArray): PackFile {
        val packed = zip(bytes)
        site["$name.gz"] = packed
        return PackFile(role, "$name.gz", packed.size.toLong(), bytes.size.toLong(), MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) })
    }

    private val random = Random(7)
    private fun noise(size: Int) = ByteArray(size).also { random.nextBytes(it); it.fill(0, 0, size / 2) }

    private val pack = LanguagePack("xx", "en", "xx-en", listOf(publish(PackRole.Model, "modelo", noise(300_000)), publish(PackRole.Vocabulary, "vocabulario", noise(5_000)), publish(PackRole.Shortlist, "lista", noise(20_000))))

    private fun store() = PackStore(folder.root) { url ->
        asked += url
        if (failures > 0) { failures--; throw IOException("caiu") }
        site.getValue(url.substringAfterLast('/')).inputStream()
    }.apply { retryWaits = longArrayOf(5, 5) }

    @Test fun `um idioma so entra em uso inteiro e conferido`() {
        failures = 1
        val store = store()
        var most = 0f
        store.watch { store.progressOf(pack)?.let { most = maxOf(most, it.share) } }
        assertFalse(store.has(pack))
        // Dois pedidos ao mesmo tempo: um download so. A primeira resposta falha e e pedida de novo.
        listOf(thread { store.ensure(pack) }, thread { store.ensure(pack) }).forEach { it.join() }
        assertTrue(store.has(pack))
        assertNull(store.downloading)
        assertEquals("tres arquivos e uma repeticao", 4, asked.size)
        assertTrue("o andamento chegou a $most", most > .9f)
        assertTrue("nada pela metade", folder.root.walk().none { it.name.endsWith(".parcial") })
        store.ensure(pack)
        assertEquals("ja esta aqui: nada e pedido", 4, asked.size)
        assertTrue(store.remove(pack) && !store.has(pack))
    }

    @Test fun `conteudo trocado no caminho nao entra`() {
        val store = store()
        for (wrong in listOf(zip(ByteArray(300_000)), zip(ByteArray(3_000_000)), byteArrayOf(1, 2, 3))) {
            val good = site.getValue("modelo.gz")
            site["modelo.gz"] = wrong
            try {
                store.ensure(pack)
                fail("aceitou um arquivo errado")
            } catch (e: TranslationException) { assertTrue(e.message!!, "baixar o idioma" in e.message!!) }
            assertTrue(!store.has(pack) && store.downloading == null)
            site["modelo.gz"] = good
        }
        store.ensure(pack)
        assertTrue("e depois baixa certo", store.has(pack))
    }

    @Test fun `quem espera um idioma e avisado uma vez, quando ele chega`() {
        val store = store()
        var came = 0
        var other = 0
        store.await(listOf(pack)) { came++ }
        val giveUp = store.await(listOf(pack)) { other++ }
        giveUp()
        assertEquals(0, came)
        store.ensure(pack)
        // O aviso sai logo depois de o download soltar quem esperava.
        for (i in 0 until 200) if (came == 0) Thread.sleep(5)
        store.remove(LanguagePack("yy", "en", "yy-en", pack.files))
        assertEquals("uma vez so", 1, came)
        assertEquals("quem desistiu nao e avisado", 0, other)
        store.await(listOf(pack)) { came++ }
        assertEquals("ja esta aqui: na hora", 2, came)
    }

    @Test fun `parar um download libera quem esperava`() {
        val store = PackStore(folder.root) { url ->
            object : java.io.InputStream() {
                val real = site.getValue(url.substringAfterLast('/')).inputStream()
                override fun read() = real.read()
                override fun read(b: ByteArray, off: Int, len: Int): Int { Thread.sleep(20); return real.read(b, off, minOf(len, 512)) }
            }
        }
        var ended: Throwable? = null
        val waiting = thread { try { store.ensure(pack) } catch (e: Throwable) { ended = e } }
        while (store.downloading == null) Thread.sleep(5)
        store.cancel(pack)
        waiting.join(3000)
        assertFalse("quem esperava seguiu", waiting.isAlive)
        assertTrue("$ended", ended is Stopped || ended is TranslationException)
        assertFalse(store.has(pack))
        assertNull(store.downloading)
    }
}
