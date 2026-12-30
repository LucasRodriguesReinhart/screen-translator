package com.lnstudios.telatradutor

import org.json.JSONException
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.io.IOException

/** Um texto traduzido: quando, de onde e para onde. */
data class Entry(val at: Long, val original: String, val translation: String, val from: String, val to: String)

/** O que ja foi traduzido, guardado so neste aparelho, um por linha. Escreve no fim do arquivo: gravar custa quase nada. */
class History(private val file: File) {
    private var entries: MutableList<Entry>? = null
    private var written = 0

    /** Do mais novo para o mais antigo. */
    @Synchronized fun all(): List<Entry> = load().asReversed().toList()

    private fun load(): MutableList<Entry> = entries ?: ArrayList<Entry>().also { list ->
        entries = list
        try {
            file.forEachLine { line ->
                try {
                    val o = JSONObject(line)
                    list += Entry(o.getLong("t"), o.getString("o"), o.getString("r"), o.getString("de"), o.getString("para"))
                } catch (_: JSONException) { }
            }
        } catch (_: IOException) { }
        written = list.size
        if (list.size > LIMIT) { list.subList(0, list.size - LIMIT).clear() }
    }

    /** Guarda os que ainda nao estao entre os ultimos: a mesma tela lida de novo nao enche a lista. */
    @Synchronized fun add(new: List<Entry>) {
        val list = load()
        val recent = list.takeLast(60).mapTo(HashSet()) { it.original }
        val fresh = new.filter { it.original.isNotBlank() && recent.add(it.original) }
        if (fresh.isEmpty()) return
        list += fresh
        while (list.size > LIMIT) list.removeAt(0)
        if (written + fresh.size > LIMIT * 2) save()
        else try {
            FileOutputStream(file, true).bufferedWriter().use { out -> fresh.forEach { out.appendLine(json(it)) } }
            written += fresh.size
        } catch (_: IOException) { }
    }

    private fun json(e: Entry) = JSONObject().put("t", e.at).put("o", e.original).put("r", e.translation).put("de", e.from).put("para", e.to).toString()

    private fun save() {
        try {
            file.bufferedWriter().use { out -> load().forEach { out.appendLine(json(it)) } }
            written = load().size
        } catch (_: IOException) { }
    }

    /** A pessoa corrigiu esta traducao: a linha fica no lugar, com o texto novo. */
    @Synchronized fun replace(old: Entry, new: Entry) {
        val list = load()
        val at = list.indexOf(old)
        if (at >= 0) { list[at] = new; save() }
    }

    @Synchronized fun remove(entry: Entry) { if (load().remove(entry)) save() }

    @Synchronized fun clear() {
        entries = ArrayList()
        written = 0
        file.delete()
    }

    companion object { const val LIMIT = 1000 }
}
