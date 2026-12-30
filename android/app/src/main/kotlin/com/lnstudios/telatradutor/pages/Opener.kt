package com.lnstudios.telatradutor.pages

import android.app.Activity
import android.content.Intent
import android.net.Uri
import android.provider.MediaStore
import android.provider.OpenableColumns
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.MainActivity
import com.lnstudios.telatradutor.Photos
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.Book
import com.lnstudios.telatradutor.nucleo.ReadingException
import com.lnstudios.telatradutor.ui.palette
import java.io.IOException

/** Leva um arquivo, um texto ou uma foto ate a tela que o mostra. */
object Opener {
    /** Um livro feito fora daqui (o texto da tela, pelo botao flutuante) a espera da janela abrir. */
    var pending: Book? = null

    fun camera(window: MainActivity, reading: Boolean) {
        val file = Photos.camera(window)
        file.delete()
        val intent = Intent(MediaStore.ACTION_IMAGE_CAPTURE).putExtra(MediaStore.EXTRA_OUTPUT, Photos.cameraUri).addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION or Intent.FLAG_GRANT_READ_URI_PERMISSION)
        window.ask(intent) { result, _ -> if (result == Activity.RESULT_OK && file.length() > 0) photo(window, Photos.cameraUri, reading) }
    }

    fun gallery(window: MainActivity, reading: Boolean) {
        val intent = if (android.os.Build.VERSION.SDK_INT >= 33) Intent(MediaStore.ACTION_PICK_IMAGES) else Intent(Intent.ACTION_GET_CONTENT).setType("image/*").addCategory(Intent.CATEGORY_OPENABLE)
        window.ask(intent) { _, data -> data?.data?.let { photo(window, it, reading) } }
    }

    fun file(window: MainActivity) = window.ask(Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*").addCategory(Intent.CATEGORY_OPENABLE)
        .putExtra(Intent.EXTRA_MIME_TYPES, arrayOf("application/epub+zip", "text/*", "application/xhtml+xml", "image/*", "application/octet-stream"))) { _, data -> data?.data?.let { open(window, it, null) } }

    private fun photo(window: MainActivity, file: Uri, reading: Boolean) = window.stage.push(PhotoPage(window.stage, file, reading))

    /** Pelo tipo: uma imagem vai para a tela de foto, o resto para o Leitor. */
    fun open(window: MainActivity, file: Uri, type: String?) {
        val kind = type?.takeIf { '*' !in it } ?: window.contentResolver.getType(file) ?: ""
        if (kind.startsWith("image/")) return photo(window, file, false)
        window.app.disk.execute {
            try {
                val book = (window.contentResolver.openInputStream(file) ?: throw IOException("sem arquivo")).use { Book.open(name(window, file), it) }
                App.handler.post { show(window, book) }
            } catch (e: ReadingException) { App.handler.post { window.stage.notice(e.message!!, tint = window.palette.red) }
            } catch (_: Exception) { App.handler.post { window.stage.notice("O arquivo não pôde ser aberto.", tint = window.palette.red) } }
        }
    }

    private fun name(window: MainActivity, file: Uri): String = try {
        window.contentResolver.query(file, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null }
    } catch (_: RuntimeException) { null } ?: file.lastPathSegment ?: "Texto"

    fun text(window: MainActivity, text: String, title: String?) = try { show(window, Book.fromText(text, title?.takeIf { it.isNotBlank() })) } catch (e: ReadingException) { window.stage.notice(e.message!!) }

    fun show(window: MainActivity, book: Book) {
        val stage = window.stage
        stage.push(ReadingPage(stage, book, window.app.library.add(book)))
    }
}
