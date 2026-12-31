package com.lnstudios.telatradutor

import android.content.Context
import kotlin.properties.ReadWriteProperty
import kotlin.reflect.KProperty

/** As escolhas da pessoa. Cada uma vale na hora em que muda. */
class Prefs(context: Context) {
    private val store = context.getSharedPreferences("ajustes", Context.MODE_PRIVATE)
    private val watchers = ArrayList<(String) -> Unit>()

    /** Avisa, com o nome da escolha, quando alguma muda. Na thread das telas. */
    fun watch(watcher: (String) -> Unit): () -> Unit {
        watchers += watcher
        return { watchers -= watcher }
    }
    private fun changed(name: String) = watchers.toList().forEach { it(name) }

    private inner class Kept<T>(private val read: (String) -> T, private val write: (String, T) -> Unit) : ReadWriteProperty<Any?, T> {
        override fun getValue(thisRef: Any?, property: KProperty<*>) = read(property.name)
        override fun setValue(thisRef: Any?, property: KProperty<*>, value: T) {
            if (read(property.name) == value) return
            write(property.name, value)
            changed(property.name)
        }
    }
    private fun flag(default: Boolean) = Kept({ store.getBoolean(it, default) }, { n, v -> store.edit().putBoolean(n, v).apply() })
    private fun number(default: Float) = Kept({ store.getFloat(it, default) }, { n, v -> store.edit().putFloat(n, v).apply() })
    private fun choice(default: Int) = Kept({ store.getInt(it, default) }, { n, v -> store.edit().putInt(n, v).apply() })
    private fun text(default: String) = Kept({ store.getString(it, default)!! }, { n, v -> store.edit().putString(n, v).apply() })

    /** Vazio = descobrir a lingua. */
    var source by text("")
    var target by text("pt-BR")
    val sourceOrNull get() = source.ifEmpty { null }

    /** 0 = igual ao aparelho, 1 = claro, 2 = escuro. */
    var theme by choice(0)
    var intro by flag(true)
    var introSeen by flag(false)

    /** Na tela: traduzir sozinho ao parar de rolar, ou so ao tocar no botao. */
    var automatic by flag(true)
    var scale by number(1f)
    var bubbleRight by flag(true)
    var bubbleHeight by number(.42f)

    /** A versao dos termos que a pessoa aceitou; 0 = nenhuma ainda. */
    var agreed by choice(0)
    val mayStart get() = agreed >= com.lnstudios.telatradutor.nucleo.Legal.VERSION
    /** A permissao para guardar o caderno de treino. So a pessoa liga. */
    var training by flag(false)

    var freeNetworkOnly by flag(true)
    var keepHistory by flag(true)
    var speed by number(1f)

    // Leitor
    var readerSize by number(19f)
    /** 0 = igual ao tema, 1 = sepia, 2 = cinza, 3 = noite. */
    var readerPaper by choice(0)
    var readerSerif by flag(true)
    var readerOriginal by flag(false)
}
