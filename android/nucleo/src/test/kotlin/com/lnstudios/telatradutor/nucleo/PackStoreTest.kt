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
import java.util.zip.GZIPInputStream
import java.util.zip.GZIPOutputStream
import kotlin.concurrent.thread

class PackStoreTest {
    @get:Rule val folder = TemporaryFolder()

    private val site = HashMap<String, ByteArray>()
    private val inside = HashMap<String, ByteArray>()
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

    private fun store() = PackStore(folder.root, { inside[it]?.inputStream() }) { url ->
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

    @Test fun `o nosso idioma sai de dentro do aplicativo, sem internet, e toma o lugar do antigo`() {
        val model = noise(200_000)
        val own = LanguagePack("en", "xx", "idiomas/en-xx", listOf(publish(PackRole.Model, "modelo.2", model).copy(name = "modelo.2"), publish(PackRole.Vocabulary, "vocabulario", noise(500)).copy(name = "vocabulario")), own = true)
        val place = File(folder.root, "en-xx").apply { mkdirs() }
        File(place, "modelo.1").writeBytes(model)
        val store = store()
        assertTrue("pronto antes mesmo de abrir", store.has(own))
        fun fails(): String = try { store.folderOf(own); "abriu" } catch (e: TranslationException) { e.message!! }
        assertTrue("faltando no aplicativo", "Instale" in fails())
        inside["idiomas/en-xx/modelo.2"] = noise(200_000)
        assertTrue("estragado", "Instale" in fails())
        inside["idiomas/en-xx/modelo.2"] = model
        inside["idiomas/en-xx/vocabulario"] = GZIPInputStream(site.getValue("vocabulario.gz").inputStream()).readBytes()
        assertEquals(listOf("modelo.2", "vocabulario"), store.folderOf(own).list()!!.sorted())
        assertTrue(File(place, "modelo.2").readBytes().contentEquals(model))
        val made = File(place, "modelo.2").apply { setLastModified(1_000_000) }.lastModified()
        store.folderOf(own)
        assertEquals("a segunda vez nao refaz nada", made, File(place, "modelo.2").lastModified())
        assertFalse("nao se apaga", store.remove(own))
        assertEquals(0, asked.size)
    }

    @Test fun `o modelo que vai no aplicativo e o do catalogo`() {
        val own = LanguagePack.all.single { it.own }
        assertEquals("en-pt", own.id)
        assertEquals(own.files.map { it.fileName }.sorted(), PackStore(folder.root) { throw IOException("sem rede") }.folderOf(own).list()!!.sorted())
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
