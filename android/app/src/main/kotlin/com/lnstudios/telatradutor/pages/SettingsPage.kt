package com.lnstudios.telatradutor.pages

import android.annotation.SuppressLint
import android.graphics.Rect
import android.view.Gravity
import android.view.View
import android.widget.LinearLayout
import com.lnstudios.telatradutor.App
import com.lnstudios.telatradutor.Languages
import com.lnstudios.telatradutor.app
import com.lnstudios.telatradutor.nucleo.LanguagePack
import com.lnstudios.telatradutor.nucleo.Legal
import com.lnstudios.telatradutor.screen.Live
import com.lnstudios.telatradutor.screen.ExactService
import com.lnstudios.telatradutor.ui.*
import kotlin.math.roundToInt

/** A quarta aba. */
class SettingsPage(stage: Stage) : TabPage(stage) {
    private val screen = ScrollScreen(context, "Ajustes")
    override val root: View = screen.host
    private val prefs = context.app.prefs
    private val languages = Row(context, "Idiomas baixados", null, Tile(context, "globo", palette.tileBlue), arrow = true) { stage.push(PacksPage(stage)) }
    private val palette get() = context.palette
    private val learning = Row(context, "Aprender com você", "As suas correções, e a permissão para treinar a IA.", Tile(context, "aprender", palette.tileOrange), arrow = true) { stage.push(LearningPage(stage)) }

    override var scroll: Int
        get() = screen.scroll.scrollY
        set(value) { screen.scroll.post { screen.scroll.scrollTo(0, value) } }

    private val exact = Row(context, "Cores exatas", "Sem ela, o Android faz a página traduzida ficar um pouco mais escura.", Tile(context, "olho", palette.tileBlue), arrow = true) { exactly() }.apply { if (!ExactService.useful) visibility = View.GONE }
    private val unwatch = ArrayList<() -> Unit>()

    init {
        section("Aparência", null,
            block("Tema", Segmented(context, listOf("Automático", "Claro", "Escuro"), prefs.theme) { chosen -> root.postDelayed({ prefs.theme = chosen }, 220) }),
            Row(context, "Abertura da LN STUDIOS", null, Tile(context, "jogar", palette.tileNight), Toggle(context, prefs.intro) { prefs.intro = it }))
        section("Tradução da tela", "A letra parte do tamanho do original. Maior, ela usa o espaço livre em volta e nunca cobre outro texto.",
            Row(context, "Traduzir sozinha ao parar de rolar", null, Tile(context, "raio", palette.tileOrange), Toggle(context, prefs.automatic) { prefs.automatic = it }),
            block("Tamanho da letra", TextSize(context, prefs.scale) { prefs.scale = it }), exact)
        section("Idiomas", null, languages,
            Row(context, "Baixar só no Wi-Fi", "Na internet do celular, pergunta antes.", Tile(context, "nuvem", palette.tileBlue), Toggle(context, prefs.freeNetworkOnly) { prefs.freeNetworkOnly = it }))
        section("Voz", null, block("Velocidade da leitura", Slider(context, "Velocidade da leitura", .6f, 1.8f, .1f, prefs.speed, { speed(it) }) { value, _ -> prefs.speed = value }, { speed(prefs.speed) }))
        section("Privacidade", "Tudo é lido e traduzido no aparelho, e o que você lê nunca sai dele. A internet serve para baixar os idiomas. A peça do Google que lê imagens conta a ele o modelo do aparelho, a velocidade e os erros dela, nunca o texto ou a imagem.",
            Row(context, "Guardar histórico", "Só neste aparelho.", Tile(context, "tempo", palette.tileGray), Toggle(context, prefs.keepHistory) { prefs.keepHistory = it }),
            learning)
        section("Sobre", null,
            Row(context, "Versão", null, Tile(context, "info", palette.tileGray)).apply { say(version()) },
            Row(context, "Termos de uso", null, Tile(context, "arquivo", palette.tileGray), arrow = true) { stage.push(LegalPage(stage, Legal.TERMS)) },
            Row(context, "Política de privacidade", null, Tile(context, "cadeado", palette.tileBlue), arrow = true) { stage.push(LegalPage(stage, Legal.PRIVACY)) },
            Row(context, "Licenças", null, Tile(context, "lista", palette.tileGray), arrow = true) { licences() })
        screen.add(CompanyName(context), size(WRAP, WRAP) { gravity = Gravity.CENTER_HORIZONTAL; topMargin = context.dp(14) })
    }

    private fun speed(value: Float) = if (value in .95f..1.05f) "Normal" else "${(value * 10).roundToInt() / 10f}×".replace('.', ',')
    private fun version() = try { context.packageManager.getPackageInfo(context.packageName, 0).versionName ?: "" } catch (_: Exception) { "" }

    private fun section(name: String, note: String?, vararg rows: View) = screen.add(context.column(8) {
        addView(context.heading(name))
        addView(Group(context).apply { rows.forEach { addView(it) } })
        if (note != null) addView(context.note(note))
    })

    private fun block(name: String, control: View, value: (() -> String)? = null) = context.column(10) {
        setPadding(context.dp(18), context.dp(14), context.dp(18), context.dp(14))
        val end = context.label(value?.invoke() ?: "", 17f, color = palette.dim)
        addView(context.row { addView(context.label(name, 17f), size(0, WRAP, 1f)); if (value != null) addView(end) })
        addView(control)
        if (value != null) prefs.watch { end.text = value() }.let(unwatch::add)
    }

    private fun licences() = stage.sheet("Licenças") {
        fun text(title: String, body: String) = add(context.column(4) { setPadding(context.dp(6), 0, context.dp(6), 0); addView(context.label(title, 17f, 600)); addView(context.label(body, 15f, color = palette.dim)) })
        text("Modelos de tradução", "Firefox Translations, da Mozilla. O do inglês para o português parte do deles e foi treinado por nós. Mozilla Public License 2.0.\ngithub.com/mozilla/translations")
        text("Leitura de imagens", "ML Kit Text Recognition, do Google, dentro do aparelho.\ndevelopers.google.com/ml-kit/terms")
        text("Kotlin", "JetBrains e colaboradores. Apache License 2.0.\nkotlinlang.org")
        text("Letra Inter", "The Inter Project Authors. SIL Open Font License 1.1.\nrsms.me/inter")
        text("Letras dos quadrinhos", "Comic Neue, de Craig Rozynski, e Bangers, de Vernon Adams. SIL Open Font License 1.1.\ncomicneue.com, github.com/googlefonts/bangers")
    }

    /** O servico de acessibilidade, explicado antes de mandar a pessoa para os Ajustes do Android. */
    private fun exactly() = stage.sheet("Cores exatas") {
        add(context.label("O Android não deixa uma janela comum ser opaca por cima de outro aplicativo, e por isso a página traduzida escurece um pouco. Um serviço de acessibilidade pode: a tradução fica com a cor exata da página e some assim que você rola.", 16f, color = palette.dim) { setPadding(context.dp(6), 0, context.dp(6), 0) })
        add(Group(context, true).apply {
            addView(Row(context, "Ligue a chave", "Em Acessibilidade, escolha “Cores exatas da tradução” e ligue.", Tile(context, "mao", palette.tileBlue)))
            addView(Row(context, "Se o Android bloquear", "Toque aqui, abra o menu ⋮ no alto e escolha “Permitir configurações restritas”. Depois volte.", Tile(context, "info", palette.tileGray), arrow = true) { context.startActivity(ExactService.details(context)) })
        })
        add(context.note("O serviço só desenha a tradução e percebe quando algo rola. Ele não lê o que está nas suas telas."))
        add(PillButton(context, if (ExactService.current == null) "Abrir Acessibilidade" else "Já está ligado. Abrir Acessibilidade", null, Tone.Filled) { close(); context.startActivity(ExactService.settings) })
    }

    override fun shown() {
        exact.say(if (ExactService.current != null) "Ligadas" else null)
        val packs = context.app.packs
        languages.say(LanguagePack.all.filter { packs.has(it) && it.foreign != LanguagePack.code(prefs.target) }.map { it.foreign }.distinct().size.let { if (it == 0 && packs.downloaded.isNotEmpty()) "1" else "$it" })
    }
    override fun closed() = unwatch.forEach { it() }
    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
    override fun toTop() = screen.toTop()
}

/** O tamanho da letra das legendas, com uma amostra que cresce junto. */
@SuppressLint("ViewConstructor")
private class TextSize(context: android.content.Context, start: Float, changed: (Float) -> Unit) : LinearLayout(context) {
    init {
        orientation = VERTICAL
        val sample = context.label("Era uma vez, no fim da estrada", 16f * start, 600, lines = 1) { gravity = Gravity.CENTER }
        addView(android.widget.FrameLayout(context).apply { background = rounded(palette.soft, context.dpf(14f)); addView(sample, frame(MATCH, context.dp(58))) }, size { bottomMargin = context.dp(6) })
        addView(context.row(10) {
            addView(context.label("A", 14f, 600, palette.dim))
            addView(Slider(context, "Tamanho da letra", .8f, 1.6f, .1f, start, { "${(it * 100).roundToInt()} por cento" }) { value, done -> sample.setTextSize(android.util.TypedValue.COMPLEX_UNIT_SP, 16f * value); if (done) changed(value) }, size(0, WRAP, 1f))
            addView(context.label("A", 23f, 600, palette.dim))
        })
    }
}

/** Baixar e apagar idiomas. */
class PacksPage(stage: Stage) : Page(stage) {
    private val screen = ScrollScreen(context, "Idiomas", stage::pop, "Ajustes")
    override val root: View = screen.host
    private val app = context.app
    private val packs = app.packs
    private val target = app.prefs.target
    private val lines = ArrayList<() -> Unit>()
    private val others = context.column(8)
    private var unwatch: (() -> Unit)? = null

    init {
        screen.add(context.column(8) {
            addView(context.note("Para traduzir para ${Languages.name(target)}. " + if (LanguagePack.code(target) == "pt") "O inglês já vem com o aplicativo. Os outros são baixados uma vez e depois funcionam sem internet." else "Cada idioma é baixado uma vez, e depois funciona sem internet."))
            addView(Group(context).apply { Languages.all.filter { LanguagePack.code(it.first) != LanguagePack.code(target) }.forEach { addView(line(it.first)) } })
        })
        screen.add(others)
        update()
    }

    private fun line(code: String): Row {
        val ring = Ring(context).apply { contentDescription = "Parar o download"; visibility = View.GONE }
        val route = LanguagePack.route(code, target) ?: emptyList()
        // O que e so deste idioma: o caminho do ingles para o portugues serve a todos.
        val own = route.first()
        lateinit var row: Row
        if (own.own) return Row(context, Languages.name(code), "Vem com o aplicativo").apply { detail.setTextColor(context.palette.blueText) }
        row = Row(context, Languages.name(code), "", end = ring) {
            val absent = route.filterNot { packs.has(it) }
            when {
                absent.any { packs.progressOf(it) != null } -> absent.forEach(packs::cancel)
                absent.isNotEmpty() -> if (!app.online()) stage.notice("Sem internet. Conecte-se para baixar o idioma.") else absent.forEach(packs::start)
                else -> remove(Languages.name(code), listOf(own))
            }
        }
        lines += {
            val absent = route.filterNot { packs.has(it) }
            val running = absent.mapNotNull { packs.progressOf(it) }
            ring.visibility = if (running.isEmpty()) View.GONE else View.VISIBLE
            if (running.isNotEmpty()) ring.share = running.sumOf { it.done }.toFloat() / absent.sumOf { it.downloadBytes }
            row.explain(if (running.isNotEmpty()) "Baixando…" else if (absent.isEmpty()) "No aparelho" else "Baixar ${Languages.megabytes(absent.sumOf { it.downloadBytes })}")
            row.detail.setTextColor(if (absent.isEmpty()) context.palette.blueText else context.palette.dim)
        }
        return row
    }

    private fun remove(name: String, what: List<LanguagePack>) = stage.sheet(name) {
        add(context.note("Apagar libera ${Languages.megabytes(what.sumOf { it.bytes })}. Dá para baixar de novo quando quiser."))
        add(PillButton(context, "Apagar do aparelho", "lixeira", Tone.Danger) {
            close()
            app.work.execute { what.forEach { app.engine.remove(it) } }
        })
    }

    private fun update() {
        lines.forEach { it() }
        // Pacotes de quando a pessoa traduzia para outro idioma.
        val used = Languages.all.flatMap { LanguagePack.route(it.first, target) ?: emptyList() }.toSet()
        val left = packs.downloaded.filter { it !in used }
        others.removeAllViews()
        if (left.isEmpty()) return
        others.addView(context.heading("Outros guardados"))
        others.addView(Group(context).apply {
            for (pack in left) addView(Row(context, "${Languages.short(pack.source)} para ${Languages.short(pack.target).lowercase()}", Languages.megabytes(pack.bytes)) { remove("${Languages.short(pack.source)} para ${Languages.short(pack.target).lowercase()}", listOf(pack)) })
        })
    }

    override fun shown() { unwatch?.invoke(); unwatch = packs.watch { App.handler.post(::update) }; update() }
    override fun hidden() { unwatch?.invoke(); unwatch = null }
    override fun insets(edges: Rect, keyboard: Int) = screen.insets(edges, keyboard)
}
