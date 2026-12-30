package com.lnstudios.telatradutor

import com.lnstudios.telatradutor.nucleo.Corrected
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.Personal
import com.lnstudios.telatradutor.nucleo.Script
import org.json.JSONException
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.io.IOException

/** Um texto, como o aplicativo o traduziu e como a pessoa corrigiu (null = nao corrigiu). */
data class Lesson(val original: String, val translation: String, val correction: String?, val from: String, val to: String)

/**
 * O que o aplicativo aprende com quem usa. Duas coisas diferentes, as duas so neste aparelho:
 *
 * As correcoes valem sempre: o mesmo texto, na proxima vez, sai como a pessoa escreveu.
 *
 * O caderno de treino so existe com a permissao dela: pares de texto e traducao para ensinar o tradutor, sem imagem, data nem nome do
 * aplicativo, e sem o que parece dado pessoal ([Personal]). Nada aqui sai do aparelho sozinho: a pessoa manda o arquivo, se quiser.
 */
class Lessons(folder: File) {
    private val corrections = File(folder, "correcoes")

    /** O arquivo que a pessoa manda: um trecho por linha, em JSON. `tools/tradutor` le este formato, e o do PC e o mesmo. */
    val notebook = File(folder, "caderno-de-treino.txt")

    private var fixed: LinkedHashMap<String, Lesson>? = null
    private var pages: LinkedHashMap<String, Lesson>? = null
    private var written = 0
    /** Quase ninguem corrigiu nada ainda: a pergunta de cada frase acaba aqui, sem trava. */
    @Volatile private var none = false

    // ---- as correcoes ----

    private fun fixed() = fixed ?: read(corrections).also { fixed = it; none = it.isEmpty() }

    /** A traducao que a pessoa ja escreveu para este texto, ou null. */
    fun known(text: String, target: String): String? {
        if (none) return null
        val key = Corrected.key(text, target)
        if (key.isEmpty()) return null
        return synchronized(this) { fixed()[key]?.correction }
    }

    @Synchronized fun corrected(): List<Lesson> = fixed().values.reversed()

    /** Guarda a correcao. Com a permissao ligada, ela tambem entra no caderno. */
    @Synchronized fun correct(entry: Entry, right: String, training: Boolean) {
        val key = Corrected.key(entry.original, entry.to)
        if (key.isEmpty() || right.isBlank()) return
        val list = fixed()
        // Corrigir de novo nao perde o que o aplicativo tinha dito.
        val said = list.remove(key)?.translation ?: entry.translation
        val lesson = Lesson(entry.original, said, right.trim(), entry.from, entry.to)
        list[key] = lesson
        while (list.size > CORRECTIONS) list.remove(list.keys.first())
        none = false
        write(corrections, list.values)
        if (training && fits(lesson)) { pages().remove(key); pages()[key] = lesson; save() }
    }

    /** Esquece a correcao: volta a valer o que o aplicativo traduz. */
    @Synchronized fun undo(lesson: Lesson) {
        val key = Corrected.key(lesson.original, lesson.to)
        if (fixed().remove(key) != null) write(corrections, fixed().values)
        none = fixed().isEmpty()
        if (pages()[key]?.correction != null) { pages().remove(key); save() }
    }

    @Synchronized fun undoAll() { fixed().values.toList().forEach(::undo) }

    // ---- o caderno ----

    private fun pages() = pages ?: read(notebook).also { pages = it }

    /** Anota o que foi traduzido. So chame com a permissao ligada. */
    @Synchronized fun note(entries: List<Entry>) {
        val list = pages()
        val fresh = ArrayList<Lesson>()
        for (entry in entries) {
            val key = Corrected.key(entry.original, entry.to)
            val lesson = Lesson(entry.original, entry.translation, null, entry.from, entry.to)
            if (key.isEmpty() || key in list || !fits(lesson)) continue
            list[key] = lesson
            fresh += lesson
        }
        if (fresh.isEmpty()) return
        while (list.size > PAGES) list.remove(list.keys.first())
        if (written + fresh.size > PAGES * 2) save()
        else try {
            FileOutputStream(notebook, true).bufferedWriter().use { out -> fresh.forEach { out.appendLine(json(it)) } }
            written += fresh.size
        } catch (_: IOException) { }
    }

    /** Serve para ensinar: tem palavras, mudou de lingua, nao e grande demais e nao parece dado de ninguem. */
    private fun fits(lesson: Lesson) = lesson.original.length in 2..LONGEST && lesson.translation.isNotBlank() && Script.hasWords(lesson.original) &&
        LanguagePack.code(lesson.from) != LanguagePack.code(lesson.to) &&
        !Personal.inside(lesson.original) && !Personal.inside(lesson.translation) && lesson.correction?.let(Personal::inside) != true

    /** Do mais novo para o mais antigo. */
    @Synchronized fun noted(): List<Lesson> = pages().values.reversed()
    @Synchronized fun remove(lesson: Lesson) { if (pages().remove(Corrected.key(lesson.original, lesson.to)) != null) save() }

    /** Acaba com o caderno. As correcoes ficam: elas servem a pessoa, e nao ao treino. */
    @Synchronized fun forget() {
        pages = LinkedHashMap()
        written = 0
        notebook.delete()
    }

    // ---- os arquivos ----

    private fun save() { if (pages().isEmpty()) notebook.delete() else write(notebook, pages().values); written = pages().size }

    private fun read(file: File) = LinkedHashMap<String, Lesson>().also { list ->
        if (file == notebook) written = 0
        try {
            file.forEachLine { line ->
                if (file == notebook) written++
                try {
                    val o = JSONObject(line)
                    val lesson = Lesson(o.getString("o"), o.getString("t"), o.optString("c").ifEmpty { null }, o.getString("de"), o.getString("para"))
                    val key = Corrected.key(lesson.original, lesson.to)
                    list.remove(key)
                    if (key.isNotEmpty()) list[key] = lesson
                } catch (_: JSONException) { }
            }
        } catch (_: IOException) { }
    }

    /** Escreve ao lado e troca: se o aparelho desligar no meio, o arquivo antigo continua inteiro. */
    private fun write(file: File, lessons: Collection<Lesson>) {
        val new = File(file.path + ".novo")
        try {
            new.bufferedWriter().use { out -> lessons.forEach { out.appendLine(json(it)) } }
            if (!new.renameTo(file)) new.delete()
        } catch (_: IOException) { new.delete() }
    }

    private fun json(l: Lesson) = JSONObject().put("o", l.original).put("t", l.translation).put("de", l.from).put("para", l.to).apply { if (l.correction != null) put("c", l.correction) }.toString()

    companion object {
        const val CORRECTIONS = 3000
        const val PAGES = 5000
        const val LONGEST = 1000
    }
}
