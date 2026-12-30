package com.lnstudios.telatradutor

import android.content.Context
import android.media.AudioAttributes
import android.os.Bundle
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener

/** A voz do proprio aparelho. Liga no primeiro uso e desliga quando ninguem ouve. */
class Voice(private val context: Context) {
    private var speech: TextToSpeech? = null
    private var ready = false
    private var next: (() -> Unit)? = null
    private var number = 0
    private var ended: ((Boolean) -> Unit)? = null

    val speaking get() = ended != null

    /** Fala. [end] recebe verdadeiro se foi ate o fim, e falso se parou antes ou o aparelho nao tem voz para o idioma. */
    fun say(text: String, language: String, speed: Float, end: (Boolean) -> Unit) {
        stop()
        ended = end
        val start = start@{
            val engine = speech ?: return@start
            val locale = Languages.locale(language)
            if (engine.isLanguageAvailable(locale) < TextToSpeech.LANG_AVAILABLE) { finish(false); return@start }
            engine.language = locale
            engine.setSpeechRate(speed)
            val id = "${++number}"
            if (engine.speak(text.take(TextToSpeech.getMaxSpeechInputLength() - 1), TextToSpeech.QUEUE_FLUSH, Bundle(), id) != TextToSpeech.SUCCESS) finish(false)
        }
        if (ready) start() else {
            next = start
            if (speech == null) speech = TextToSpeech(context) { status ->
                App.handler.post {
                    ready = status == TextToSpeech.SUCCESS
                    if (ready) {
                        speech?.setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build())
                        speech?.setOnUtteranceProgressListener(Listener())
                        next?.invoke()
                    } else { speech = null; finish(false) }
                    next = null
                }
            }
        }
    }

    private inner class Listener : UtteranceProgressListener() {
        override fun onStart(id: String) {}
        override fun onDone(id: String) { App.handler.post { if (id == "$number") finish(true) } }
        @Deprecated("o Android ainda chama este") override fun onError(id: String) { App.handler.post { if (id == "$number") finish(false) } }
    }

    private fun finish(whole: Boolean) {
        val tell = ended
        ended = null
        tell?.invoke(whole)
    }

    fun stop() {
        next = null
        number++
        speech?.stop()
        finish(false)
    }

    /** Solta a voz do aparelho. */
    fun close() {
        stop()
        speech?.shutdown()
        speech = null
        ready = false
    }
}
