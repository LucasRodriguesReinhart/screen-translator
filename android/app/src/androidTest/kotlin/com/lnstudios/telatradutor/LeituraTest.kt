package com.lnstudios.telatradutor

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.SystemClock
import android.util.Log
import androidx.test.platform.app.InstrumentationRegistry
import com.google.android.gms.tasks.Tasks
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import org.junit.Test

/** O que o leitor do Google devolve, cru, nas paginas de prova (tools/paginas), em tres tamanhos. */
class LeituraTest {
    @Test fun o_que_o_leitor_ve() {
        val assets = InstrumentationRegistry.getInstrumentation().context.assets
        TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS).use { client ->
            for (name in assets.list("paginas")!!.filter { it.endsWith(".jpg") }.sorted()) {
                val page = assets.open("paginas/$name").use { BitmapFactory.decodeStream(it) }
                for (scale in listOf(1f, 1.5f, 2f)) {
                    val picture = if (scale == 1f) page else Bitmap.createScaledBitmap(page, (page.width * scale).toInt(), (page.height * scale).toInt(), true)
                    val began = SystemClock.uptimeMillis()
                    val text = Tasks.await(client.process(InputImage.fromBitmap(picture, 0)))
                    Log.i("prova", "LE|$name|$scale|tempo|${SystemClock.uptimeMillis() - began}")
                    for ((g, block) in text.textBlocks.withIndex()) for (line in block.lines) line.boundingBox?.let { b ->
                        val c = line.cornerPoints?.joinToString(",") { "${it.x},${it.y}" }
                        Log.i("prova", "LE|$name|$scale|$g|${b.left},${b.top},${b.width()},${b.height()}|$c|${"%.1f".format(java.util.Locale.ROOT, line.angle)}|${"%.2f".format(java.util.Locale.ROOT, line.confidence)}|${line.text}")
                    }
                }
            }
        }
    }
}
