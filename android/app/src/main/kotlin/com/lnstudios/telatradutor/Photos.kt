package com.lnstudios.telatradutor

import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Matrix
import android.media.ExifInterface
import android.net.Uri
import android.os.ParcelFileDescriptor
import java.io.File
import java.io.IOException
import kotlin.math.max

/** Abrir fotos no tamanho certo para ler: grande o bastante para letra miuda, pequeno o bastante para a memoria do aparelho. */
object Photos {
    const val LARGEST = 2600

    /** Abre em pe, como a camera a tirou. Fora da thread das telas. */
    fun load(context: Context, file: Uri): Bitmap {
        val resolver = context.contentResolver
        fun open() = resolver.openInputStream(file) ?: throw IOException("sem arquivo")
        val size = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        open().use { BitmapFactory.decodeStream(it, null, size) }
        if (size.outWidth <= 0) throw IOException("nao e uma imagem")
        val options = BitmapFactory.Options().apply {
            inSampleSize = 1
            while (max(size.outWidth, size.outHeight) / (inSampleSize * 2) >= LARGEST) inSampleSize *= 2
            inPreferredConfig = Bitmap.Config.ARGB_8888
        }
        val picture = open().use { BitmapFactory.decodeStream(it, null, options) } ?: throw IOException("a imagem nao abriu")
        val turn = try {
            open().use {
                when (ExifInterface(it).getAttributeInt(ExifInterface.TAG_ORIENTATION, 1)) { 3 -> 180f; 6 -> 90f; 8 -> 270f; else -> 0f }
            }
        } catch (_: IOException) { 0f }
        val scale = minOf(1f, LARGEST.toFloat() / max(picture.width, picture.height))
        if (turn == 0f && scale == 1f) return picture
        return Bitmap.createBitmap(picture, 0, 0, picture.width, picture.height, Matrix().apply { postScale(scale, scale); postRotate(turn) }, true)
    }

    fun camera(context: Context) = File(File(context.cacheDir, "fotos").apply { mkdirs() }, "camera.jpg")
    val cameraUri: Uri = Uri.parse("content://com.lnstudios.telatradutor.fotos/camera.jpg")
}

/** Entrega a camera do aparelho um lugar para guardar a foto, e so esse. */
class PhotoProvider : ContentProvider() {
    override fun onCreate() = true
    override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
        if (uri.lastPathSegment != "camera.jpg") throw java.io.FileNotFoundException()
        return ParcelFileDescriptor.open(Photos.camera(context!!), ParcelFileDescriptor.parseMode(mode))
    }
    override fun getType(uri: Uri) = "image/jpeg"
    override fun query(uri: Uri, projection: Array<String>?, selection: String?, args: Array<String>?, order: String?) = null
    override fun insert(uri: Uri, values: ContentValues?) = null
    override fun delete(uri: Uri, selection: String?, args: Array<String>?) = 0
    override fun update(uri: Uri, values: ContentValues?, selection: String?, args: Array<String>?) = 0
}
