package com.lnstudios.telatradutor.screen

import android.graphics.PixelFormat
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.Image
import android.media.ImageReader
import android.media.projection.MediaProjection
import android.os.Handler
import android.view.Surface
import com.lnstudios.telatradutor.nucleo.Pixels

/**
 * A copia da tela que o Android entrega: um quadro novo so quando algo muda. Tudo na thread de [eyes]. Parada, nao custa nada: a tela
 * virtual fica sem onde desenhar.
 */
class Capture(private val projection: MediaProjection, private val eyes: Handler, private val follower: Follower) {
    private var reader: ImageReader? = null
    private var display: VirtualDisplay? = null
    private var held: Image? = null
    private var on = false

    @android.annotation.SuppressLint("WrongConstant")
    fun resize(width: Int, height: Int, dpi: Int) {
        val old = reader
        val new = ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 3)
        new.setOnImageAvailableListener({ take(it) }, eyes)
        reader = new
        val screen = display
        // Uma permissao vale para uma tela virtual so: ao girar o aparelho, a mesma muda de tamanho.
        if (screen == null) display = projection.createVirtualDisplay("legendas", width, height, dpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, surface(), null, eyes)
        else {
            screen.surface = null
            screen.resize(width, height, dpi)
            screen.surface = surface()
        }
        release()
        old?.close()
    }

    private fun surface(): Surface? = if (on) reader?.surface else null

    /** Liga e desliga a copia. Ao ligar, o Android manda a tela de agora. */
    fun run(value: Boolean) {
        if (on == value) return
        on = value
        display?.surface = surface()
        if (!value) release()
    }

    private fun take(from: ImageReader) {
        if (from !== reader) return
        val image = try { from.acquireLatestImage() } catch (_: IllegalStateException) { null } ?: return
        if (!on) return image.close()
        val before = held
        held = image
        val plane = image.planes[0]
        follower.frame(Pixels(plane.buffer, image.width, image.height, plane.rowStride))
        before?.close()
    }

    private fun release() {
        follower.blind()
        held?.close()
        held = null
    }

    fun close() {
        on = false
        display?.release()
        display = null
        release()
        reader?.close()
        reader = null
    }
}
