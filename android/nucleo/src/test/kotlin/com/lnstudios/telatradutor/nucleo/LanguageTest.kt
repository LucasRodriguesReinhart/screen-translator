package com.lnstudios.telatradutor.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** As regras de lingua que cercam o modelo. Os mesmos casos do programa de PC: as duas versoes respondem igual. */
class LanguageTest {
    @Test fun `as frases se separam sem partir abreviacoes, falas e linhas`() {
        fun cut(text: String) = Sentences.split(text).joinToString("|") { it.text }
        assertEquals("Mr. Darcy bowed.|She smiled!|\"Really?\" he asked.", cut("Mr. Darcy bowed. She smiled! \"Really?\" he asked."))
        assertEquals("J. K. Rowling wrote it.|So did I.", cut("J. K. Rowling wrote it. So did I."))
        assertEquals("Wait... what?|No.", cut("Wait... what? No."))
        assertEquals("NO.|YOU CAN'T.", cut("NO. YOU CAN'T."))
        assertEquals("See No. 5 and Vol. 2 now.|Swords, shields, etc.|We have it all.", cut("See No. 5 and Vol. 2 now. Swords, shields, etc. We have it all."))
        assertEquals("行こう！|もう遅い。", cut("行こう！もう遅い。"))
        assertEquals("「はい。」と彼は言った。|そして去った。", cut("「はい。」と彼は言った。そして去った。"))
        assertEquals("Chapter 1|It rained.", cut("Chapter 1\nIt rained."))
        for (text in listOf("One. Two?  Three!\n\nFour", "a".repeat(1000), "a, " + "palavra comum, ".repeat(80), ""))
            assertEquals(text, Sentences.split(text).joinToString("") { it.text + it.gap })
    }

    @Test fun `aspas curvas no livro, aspas curvas na traducao`() {
        assertEquals("“Você veio”, disse ela. (“Sim.”) — “Eu”", LocalText.quotes("\"Você veio\", disse ela. (\"Sim.\") — \"Eu\"", "“You came,” she said."))
        assertEquals("“Sim”, disse ela, “eu vim.”", LocalText.quotes("“Sim\", disse ela, \"eu vim.”", "Yes"))
        assertEquals("“Ótimo”, pensou ele.", LocalText.quotes("\"Ótimo\", pensou ele.", "‘Great,’ he thought."))
        assertEquals("“Espera—”", LocalText.quotes("\"Espera—\"", "“Wait—”"))
        assertEquals("“Ele disse: ‘Corra’ para mim.”", LocalText.quotes("\"Ele disse: ‘Corra' para mim.\"", "“He said ‘run’ to me.”"))
        assertEquals("\"Você veio\"", LocalText.quotes("\"Você veio\"", "\"You came\""))
    }

    @Test fun `a lingua sai da escrita, das palavras pequenas ou do que veio antes`() {
        val guess = LanguageGuess()
        for ((language, text) in listOf(
            "ja" to "もう寝よう。", "ko" to "안녕하세요", "zh-CN" to "这个游戏很难", "zh-TW" to "這個遊戲很難", "ru" to "Привет, как дела?", "uk" to "Як справи, друже? Її тут немає.", "ar" to "مرحبا بك", "hi" to "नमस्ते दुनिया",
            "en" to "The king is dead and the castle is ours.", "es" to "¿Dónde está el castillo que me dijiste?", "fr" to "Je ne sais pas où est le château.", "de" to "Ich weiß nicht, wo das Schloss ist.",
            "it" to "Non so dove sia il castello della regina.", "pl" to "Nie wiem, gdzie jest ten zamek.", "tr" to "Bu kale çok güzel ve büyük değil mi?", "nl" to "Ik weet niet waar het kasteel is.",
        )) assertEquals(text, language, guess.of(text, "pt-BR"))
        val english = LanguageGuess()
        assertEquals("sem nada antes, ingles", "en", english.of("Continue", "pt-BR"))
        english.of("¿Dónde está el castillo que me dijiste?", "pt-BR")
        assertEquals("curto demais: a lingua da frase anterior", "es", english.of("Continuar", "pt-BR"))
        // A tela tem as duas linguas: o navegador em portugues e o quadrinho em ingles.
        english.of("Você não vai acreditar no que aconteceu.", "pt-BR")
        assertEquals("uma palavra do ingles e nenhuma do portugues", "en", english.of("THE LAST TRAIN", "pt-BR"))
        assertEquals("o que e da pessoa continua sendo", "pt", english.of("as casas", "pt-BR"))
        for (few in listOf("la casa de", "el rey está", "HUH?", "MANA", "KIM DOKJA", "Sung Jin-Woo")) assertTrue("nao vale um download: $few", LanguageGuess().of(few, "pt-BR") { it == "en" } in listOf("en", "pt"))
        // O balao de uma ou duas palavras comuns do ingles ficava sem traduzir.
        for (few in listOf("LIAR.", "Escape!", "Grandpa, come in.", "Dad?", "Die!", "A decade ago.", "I do, daddy.", "DESTROY IT!", "Don't climb.", "Get 'em!", "Let 'em go.")) assertEquals(few, "en", LanguageGuess().of(few, "pt-BR"))
        for (few in listOf("Mais chocolate!", "Ele mora ali.", "Corra!", "Final feliz", "Não, Will!", "Me ajude", "Sou eu.", "Que dia!")) assertEquals(few, "pt", LanguageGuess().of(few, "pt-BR"))
        assertEquals("uma frase inteira basta", "es", LanguageGuess().of("la casa de el rey no es muy grande", "pt-BR") { it == "en" })
    }

    @Test fun `titulo de post e fala curta sao ingles numa tela com os menus em portugues`() {
        val menus = listOf("Início", "Pesquisar", "Curtir", "Comentar", "Compartilhar", "Responder", "Ver mais", "há 3 h", "Notificações", "Mensagens", "Seguindo", "Para você", "Curtido por ana e outras pessoas", "Ver tradução",
            "Próximo capítulo", "Capítulo 12", "Voltar", "Todos", "Mais lidas", "Adicionar aos favoritos", "Lista de capítulos")
        val titles = listOf("Season 2 release date confirmed", "Homemade ramen from scratch", "Top 5 hidden gems on Steam", "Breaking: Strong earthquake hits northern Japan", "Best anime openings", "Story of my life", "Next chapter", "Latest updates")
        val balloons = listOf("HUH?", "DAMN IT...", "WHAT?!", "NO!", "RUN!", "QUEST INFO", "YES", "SKILL ACTIVATED", "LEVEL UP!", "MY LADY!", "YOUNG MASTER!", "NOW.", "HE LOOKS.", "GO HOME.", "MONSTER!", "DIE!")
        val ready = { it: String -> it == "en" }
        // Nesta ordem de proposito: os menus vem antes, e o que se le primeiro nao pode decidir o resto.
        val page = menus + titles + balloons
        val guess = LanguageGuess()
        guess.page(page, "pt-BR", ready)
        val wrong = page.filter { guess.of(it, "pt-BR", ready) != if (it in menus) "pt" else "en" }
        assertEquals("$wrong", 0, wrong.size)
        for (address in listOf("manhwalivre.net/ler/cap-12", "manhwalivre.net/ ler/cap-12", "https://a.com/b", "r/manhwa", "@ana.lima")) assertFalse(address, Script.hasWords(address))
        for (line in listOf("Nora Bell @norabell 2h", "Daily Science @dailysci · 4h", "Theo @theo _draws 6h", "u/ana · 3 h", "Mira Lee @mira.reads", "Daily Science@dailysci·4h")) assertFalse(line, Script.hasWords(line))
        for (text in listOf("Wait...what", "He said no.Then", "and/or", "Thanks @ana", "I love this @ana", "w/ milk and sugar")) assertTrue(text, Script.hasWords(text))
    }

    @Test fun `expressoes viram ingles simples antes de traduzir`() {
        for ((from, to) in listOf(
            "She's way out of your league." to "She's too good for you.",
            "You owe me big time." to "You owe me a lot.",
            "Don't look down on us!" to "Don't despise us!",
            "I won't let you lay a finger on her." to "I won't let you touch her.",
            "No one has ever cleared this floor alone." to "No one has ever completed this level alone.",
            "He's going to kick your ass!" to "He's going to beat you up!",
            "Hey, knock it off, you two!" to "Hey, stop that, you two!",
            "AITA for leaving?" to "Am I wrong for leaving?",
            "IDK what to do" to "I don't know what to do",
            "This is the best one IMO." to "This is the best one, in my opinion.",
            "TL;DR my dog did it" to "In short: my dog did it",
            "I’m so tired rn" to "I’m so tired right now",
            "Are you hitting  on me?" to "Are you flirting with me?",
            "Now the tables have turned." to "Now the situation has changed.",
            "Blood drained from her face." to "She turned pale.",
            "He let out a breath he didn't know he was holding." to "He sighed with relief.",
            "It dawned on me that I was alone." to "I realized that I was alone.",
            "He's a pain in the neck." to "He's very annoying.",
            "I have a pain in the neck." to "I have a pain in the neck.",
            "She might have a point." to "She might be right.",
            "It's coming this way!" to "It's coming toward us!",
            "I fell for her." to "I fell in love with her.",
            "We can beat it together." to "We can beat it together.",
            "He fell for the trap." to "He fell for the trap.",
            "Is my bad grade there?" to "Is my bad grade there?",
            "Turn the page on the left." to "Turn the page on the left.",
            "The stage clearly shook." to "The stage clearly shook.",
            "I like the screw you bought." to "I like the screw you bought.",
            "Until tomorrow" to "Until tomorrow",
            "The drinks are on the house's table" to "The drinks are on the house's table",
            "It's been ten years since that day." to "Ten years have passed since that day.",
            "But it's only been a week since we started" to "But only a week has passed since we started",
            "It has been more than a hundred years since the dragon was sealed." to "More than a hundred years have passed since the dragon was sealed.",
            "It's been a few days since he left" to "A few days have passed since he left",
            "It's been a while since we last talked." to "A while has passed since we last talked.",
            "It's been so long since then" to "A long time has passed since then",
            "It's been years since the war." to "Years have passed since the war.",
            "It's been ten days since I ate anything." to "It's been ten days since I ate anything.",
            "It's been years since anyone came here." to "It's been years since anyone came here.",
            "It's been ten years. Since then" to "It's been ten years. Since then",
            "I dunno, maybe." to "I don't know, maybe.", "I make sure to finish my job." to "I always finish my job.", "Make sure to lock it." to "Make sure to lock it.",
            "Nobody dies on my watch." to "Nobody dies while I'm here.",
            "" to "",
        )) assertEquals(to, Idioms.plain(from))
        // Toda linha do arquivo vale: a expressao, com uma pessoa no lugar dela, e trocada.
        val lines = Idioms::class.java.getResourceAsStream("/expressoes.txt")!!.bufferedReader().readLines().filter { '=' in it && !it.startsWith("#") }
        assertTrue("${lines.size}", lines.size > 300)
        for (line in lines) {
            var said = line.substringBefore('=').removePrefix("^").removeSuffix("$").replace("{me}", "them").replace("{my}", "their")
            // Igual dos dois lados: a que so tira a maiuscula de titulo.
            if (said == line.substringAfter('=')) said = "The " + said.replaceFirstChar(Char::uppercaseChar)
            val plain = Idioms.plain(said)
            assertTrue("$line: $plain", plain != said && '{' !in plain && plain.isNotBlank())
        }
    }

    @Test fun `a palavra lida com uma letra trocada vira a que era`() {
        for ((from, to) in listOf(
            "The kinq is dead." to "The king is dead.", "Every evering, tomorro and beautilul" to "Every evening, tomorrow and beautiful", "I don't undersland, brotber." to "I don't understand, brother.",
            "Thls is wiong" to "This is wrong", "HE IS HUNGRV, THE MONSTCR!" to "HE IS HUNGRY, THE MONSTER!", "Get dowm! Belleve me, pleaso." to "Get down! Believe me, please.", "Openod" to "Opened", "NO RERETS." to "NO REGRETS.", "a conscius freind" to "a conscious friend",
            "NOBODY GOFS DOWN" to "NOBODY GOES DOWN", "Before the sun gofs down" to "Before the sun goes down", "ARE YOV PICKING A FIGHT?" to "ARE YOU PICKING A FIGHT?",
            // As grudadas se separam.
            "I have to go to bed earlytonight! Ofcourse." to "I have to go to bed early tonight! Of course.", "Ifinally finished, and Ifinally slept" to "I finally finished, and I finally slept", "WHATAREYOU doing" to "WHATAREYOU doing", "WHATAREYOU DOING?" to "WHAT ARE YOU DOING?", "HOW DARE YOU LAYA HAND ON HER" to "HOW DARE YOU LAY A HAND ON HER", "TS BEEN TEN YEARS" to "IT'S BEEN TEN YEARS", "MY NAMEISSEO-JUN." to "MY NAME IS SEO-JUN.", "he was thinkin about callin her" to "he was thinking about calling her", "Good mornin'! WHAT'RE YOU DOIN'?" to "Good morning! WHAT'RE YOU DOING?", "'We begin again' within the 'cabin'" to "'We begin again' within the 'cabin'", "Asher and Laya said hehe" to "Asher and Laya said hehe", "the backdoor, moreover, a waypoint" to "the backdoor, moreover, a waypoint",
            // Nome, sigla, giria, palavra rara, endereco e o que tem mais de uma saida ficam.
            "Kael and Dokja met Kinq there" to "Kael and Dokja met Kinq there", "the NAVR file, NASA" to "the NAVR file, NASA", "a lich, an orc and a wyvern with mana" to "a lich, an orc and a wyvern with mana", "NAVER WEBTOON" to "NAVER WEBTOON",
            "an impassible, flaying gacha noob" to "an impassible, flaying gacha noob", "see kinq.com, @kinq, #kinq, kinq_1 and kinq-size" to "see kinq.com, @kinq, #kinq, kinq_1 and kinq-size", "KRAK! THWIP! SHNK! FWOOSH!" to "KRAK! THWIP! SHNK! FWOOSH!",
            "tather than a bcat" to "tather than a bcat",
        )) assertEquals(to, English.mend(from))
    }

    @Test fun `os tropecos do ingles dos quadrinhos`() {
        for ((from, to) in listOf(
            "To0 late." to "Too late.", "N0BODY MOVES" to "NOBODY MOVES", "S0 WHAT, B0SS?" to "SO WHAT, BOSS?", "0kay, 200 km" to "Okay, 200 km", "H20 has 0KB" to "H20 has 0KB",
            "DONT TELL ME YOURE SCARED." to "DON'T TELL ME YOU'RE SCARED.", "Ive been reborn" to "I've been reborn", "IALWAYS HAVE." to "I ALWAYS HAVE.", "NOT BEFOREI DIED." to "NOT BEFORE I DIED.",
            "WORLD WAR III" to "WORLD WAR III", "An SSS-RANK gate" to "An SSS-RANK gate", "AAA games" to "AAA games", "Louis XIII" to "Louis XIII", "NOOOOOBODY" to "NOBODY",
            "still an e-rank, an s-class hunter" to "still an E-rank, an S-class hunter", "Pre-class and re-level" to "Pre-class and re-level",
            "NOOOO!" to "NO!", "HELLLP!" to "HELP!", "I'LL COOL OFF" to "I'LL COOL OFF", "His image is ideal." to "His image is ideal.", "Wed, 10 am" to "Wed, 10 am",
            "6OOD MORNING" to "GOOD MORNING", "5TOP! 1T'S A TRAP" to "STOP! IT'S A TRAP", "8OSS" to "BOSS", "6 o'clock, 5 to 8" to "6 o'clock, 5 to 8", "1-6et" to "1-6et",
            "MY NAMEIS SEO-JUN." to "MY NAME IS SEO-JUN.", "Itis in the inbox" to "It is in the inbox",
            "GOOD MOMING!" to "GOOD MORNING!", "Get 'em! GET ’EM!" to "Get them! GET THEM!",
            "'Great, he thought." to "'Great,' he thought.", "\"I can't go! Kai shouted angrily." to "\"I can't go!\" Kai shouted angrily.", "“No, she said." to "\"No,\" she said.", "\"No, he said.\"" to "\"No, he said.\"", "\"No, he said he would come." to "\"No, he said he would come.", "Well, he thought." to "Well, he thought.",
            // As aspas curvas e as simples chegam ao modelo retas e duplas; o apostrofo fica.
            "“Don’t,” he said." to "\"Don’t,\" he said.", "‘Great,’ he thought." to "\"Great,\" he thought.", "‘I can’t believe it." to "\"I can’t believe it.", "He left me here.’" to "He left me here.\"",
            "‘The boys’ room is there,’ he said." to "\"The boys’ room is there,\" he said.", "The ‘Sword Saint’ is here" to "The \"Sword Saint\" is here", "“He said ‘run’ to me.”" to "\"He said ‘run’ to me.\"", "The boys’ room" to "The boys’ room", "‘cause I said so" to "‘cause I said so",
            "Retum the lantem" to "Return the lantern", "It is time." to "It is time.",
        )) assertEquals(to, English.mend(from))
        for (time in listOf("3:47 A.M.", "3:47 A.M,", "11 pm", "7.30pm")) assertFalse(time, Script.hasWords(time))
        for (text in listOf("I am", "3:47 A.M. again", "2 AM club")) assertTrue(text, Script.hasWords(text))
        assertEquals("Wait! Please" to true, English.steady("W-wait! Please"))
        assertEquals("I'm sorry" to true, English.steady("I-I'm sorry"))
        assertEquals("he is an E-rank" to false, English.steady("he is an E-rank"))
        assertEquals("well-being, X-ray, T-shirt" to false, English.steady("well-being, X-ray, T-shirt"))
        assertEquals("E-espera!", English.shake("Espera!"))
        assertEquals(0, LocalText.capitals("The King"))
        assertEquals(12, LocalText.capitals("THE KlNG IS DEAD"))
        for ((english, answer) in listOf("...HUH?" to "...Hã?", "TCH." to "Tsc.", "KNOCK IT OFF!" to "Para com isso!", "Don’t worry." to "Não se preocupe.", "Save" to "Salvar")) assertEquals(answer, Brazilian.phrase(english))
    }

    @Test fun `o portugues sai do Brasil`() {
        for ((from, to) in listOf(
            "Ele está a fazer o jantar." to "Ele está fazendo o jantar.", "O meu pai deu-me um livro." to "O meu pai me deu um livro.", "Amo-te." to "Te amo.", "Chama-me amanhã." to "Chama-me amanhã.",
            "O telemóvel caiu no autocarro." to "O celular caiu no ônibus.", "É um fenómeno económico." to "É um fenômeno econômico.", "Porque você veio?" to "Por que você veio?", "Vim porque quis." to "Vim porque quis.",
            "Onde esteve? Procurei-te a noite toda!" to "Onde esteve? Te procurei a noite toda!", "Senta-te." to "Sente-se.", "Vou-te mostrar o mapa." to "Vou te mostrar o mapa.", "Ela quer-me ver." to "Ela quer me ver.",
            "O FACTO É ESSE" to "O FATO É ESSE", "Começou a chover." to "Começou a chover.",
        )) assertEquals(to, Brazilian.fix(from))
        for ((english, from, to) in listOf(
            Triple("Where is the letter?", "Onde está a letra?", "Onde está a carta?"), Triple("The letters were lost.", "As letras foram perdidas.", "As cartas foram perdidas."), Triple("THE LETTER", "A LETRA", "A CARTA"),
            Triple("The letter I wrote was short.", "A letra que escrevi era curta.", "A carta que escrevi era curta."), Triple("The letter B is missing.", "Falta a letra B.", "Falta a letra B."),
            Triple("Write it in capital letters.", "Escreva em letras maiúsculas.", "Escreva em letras maiúsculas."), Triple("Her handwriting is bad.", "A letra dela é ruim.", "A letra dela é ruim."),
            Triple("An S-rank hunter!", "Um caçador de S-rank!", "Um caçador de rank S!"), Triple("E-CLASS", "UM E-CLASS", "UM CLASSE E"), Triple("Bring me his head.", "Traz-me a cabeça dele.", "Me traga a cabeça dele."),
            Triple("I'll protect you.", "Eu proteger-te-ei.", "Eu vou te proteger."), Triple("We will find him.", "Encontrá-lo-emos.", "Vamos encontrá-lo."), Triple("I would give her everything.", "Dar-lhe-ia tudo.", "Lhe daria tudo."), Triple("This guy is strong.", "Este tipo é forte.", "Este cara é forte."), Triple("What type of guy is he?", "Que tipo de homem é ele?", "Que tipo de homem é ele?"), Triple("Watch out, behind you!", "Cuidado, atrás de si!", "Cuidado, atrás de você!"),
            Triple("He looked behind himself.", "Ele olhou para trás de si.", "Ele olhou para trás de si."), Triple("I want to go with you.", "Quero ir consigo.", "Quero ir com você."), Triple("You idiot!", "Você idiota!", "Seu idiota!"), Triple("YOU FOOL!", "VOCÊ TOLO!", "SEU TOLO!"), Triple("Hold on tight!", "Segura-te com força!", "Segure-se com força!"), Triple("What is going on?", "O que se passa?", "O que está acontecendo?"),
            Triple("I have to get stronger.", "Tenho de ficar mais forte.", "Tenho que ficar mais forte."), Triple("There is something I need to tell you.", "Há uma coisa que preciso de lhe dizer.", "Há uma coisa que preciso lhe dizer."), Triple("I need sugar and a woman's touch.", "Preciso de açúcar.", "Preciso de açúcar."), Triple("I need air.", "Preciso de ar.", "Preciso de ar."),
            Triple("Stay away from this place.", "Fique longe deste sítio.", "Fique longe deste lugar."), Triple("I did it for you.", "Fiz por ti.", "Fiz por você."), Triple("YOUR SWORD", "A TUA ESPADA", "A SUA ESPADA"), Triple("Orders over \$50", "Pedidos acima de US \$ 50", "Pedidos acima de US\$ 50"),
            Triple("They died trying.", "Morreram a tentar.", "Morreram tentando."), Triple("I can't get along with them.", "Não me consigo dar bem com eles.", "Não consigo me dar bem com eles."), Triple("I think I'm falling for you.", "Acho que me estou apaixonando.", "Acho que estou me apaixonando."), Triple("As you can see.", "Como se pode ver.", "Como se pode ver."), Triple("If I am dreaming, let me.", "Se estou sonhando, me deixe.", "Se estou sonhando, me deixe."), Triple("He will kill you.", "Ele te vai matar.", "Ele vai te matar."),
            Triple("Where is the woman?", "Onde está a mulher?", "Onde está a mulher?"), Triple("Where is the spoon?", "Onde fica a colher?", "Onde fica a colher?"), Triple("Keep me informed.", "Fique a par de tudo.", "Fique a par de tudo."), Triple("Where is the flower?", "Onde está a flor?", "Onde está a flor?"),
            Triple("I need to go to the bathroom.", "Preciso ir à casa de banho.", "Preciso ir ao banheiro."), Triple("Look at the screen.", "Olhe para o ecrã.", "Olhe para a tela."), Triple("Follow it to the letter.", "Siga ao pé da letra.", "Siga ao pé da letra."),
            Triple("Don't leave me!", "Não me deixes!", "Não me deixe!"), Triple("Hey, don't move!", "Ei, não te mexas!", "Ei, não se mexa!"), Triple("DON'T DO IT", "NÃO FAÇAS ISSO", "NÃO FAÇA ISSO"), Triple("Don't just stand there.", "Não apenas fique aí.", "Não apenas fique aí."), Triple("I don't have more.", "Não as tenho mais.", "Não as tenho mais."),
            Triple("I love this song.", "Eu adoro esta canção.", "Eu adoro esta música."), Triple("Sad songs", "Canções tristes", "Músicas tristes"), Triple("The concert is sold out.", "O concerto está esgotado.", "O show está esgotado."),
            Triple("A piano concert", "Um concerto de piano", "Um concerto de piano"), Triple("Oh my god, this is so cute!", "Meu Deus, isso é tão giro!", "Meu Deus, isso é tão fofo!"),
            Triple("We're doomed.", "Estamos tramados.", "Estamos ferrados."), Triple("I caught him red-handed.", "Apanhei-o em flagrante.", "Peguei-o em flagrante."), Triple("I got beaten.", "Apanhei.", "Apanhei."),
            Triple("We escaped.", "Escapámos por pouco.", "Escapamos por pouco."), Triple("All attributes have increased.", "Todos os estatutos aumentaram.", "Todos os atributos aumentaram."),
            Triple("He is the GOAT of football.", "Ele é o BODE do futebol.", "Ele é o MELHOR DE TODOS do futebol."), Triple("The goat ran.", "O bode correu.", "O bode correu."), Triple("Come on, calm down!", "Vá lá, calma!", "Vamos, calma!"),
            Triple("Your Highness, run!", "Sua Alta, fuja!", "Alteza, fuja!"), Triple("Marry me, and I'll give you the north.", "Casa comigo e eu dou-vos o norte.", "Casa comigo e eu te dou o norte."),
            Triple("I owe you one.", "Devo-vos uma.", "Te devo uma."), Triple("I give all of you my word.", "Dou-vos a minha palavra.", "Dou-vos a minha palavra."),
            Triple("I've been reborn as a slime.", "Renascido como um lodo.", "Renasci como um slime."), Triple("If you sell drugs, you will be caught.", "Se vender drogas, será apanhado.", "Se vender drogas, será pego."), Triple("Season 2 is out", "A 2a temporada saiu", "A 2ª temporada saiu"), Triple("Third floor", "3o andar", "3º andar"), Triple("From 2 a day to 10", "De 2 a 10", "De 2 a 10"),
            Triple("The Weakest Hero", "O herói mais fraca", "O herói mais fraco"), Triple("THE RICHEST GIRL", "A GAROTA MAIS RICO", "A GAROTA MAIS RICA"), Triple("It was a good sandwich.", "Foi uma boa sanduíche.", "Foi um bom sanduíche."), Triple("Eat your sandwich", "Come a sua sanduíche", "Come o seu sanduíche"), Triple("At sunset", "Ao pôr-do-sol", "Ao pôr do sol"),
            Triple("[Hidden quest unlocked]", "[ Missão Secreta desbloqueada]", "[Missão Secreta desbloqueada]"),
            Triple("The gate is about to close!", "O portal está quase para fechar!", "O portal está prestes a fechar!"), Triple("The art in this chapter is insane.", "A arte neste capítulo é louca.", "A arte neste capítulo é incrível."),
            Triple("I feel sick.", "Sinto-me doente.", "Me sinto doente."), Triple("I'm leaving.", "Vou-me embora.", "Vou-me embora."), Triple("I'll handle this alone.", "Eu trato disso sozinho.", "Eu cuido disso sozinho."), Triple("Your HP is full.", "O seu CV está cheio.", "O seu HP está cheio."), Triple("Please choose your class.", "Escolha sua turma, por favor.", "Escolha sua classe, por favor."),
            Triple("I ain't going nowhere.", "Não vou a lado nenhum.", "Não vou a lugar nenhum."), Triple("That isn't right.", "Isso não é correto.", "Isso não está certo."), Triple("It is not correct.", "Não é correto.", "Não é correto."),
            Triple("But I don't think our friend is telling us the truth.", "Mas acho que o nosso amigo nos diz a verdade.", "Mas não acho que o nosso amigo nos diz a verdade."), Triple("I don't think he's coming.", "Acho que ele não vem.", "Acho que ele não vem."),
            Triple("I don't think that's a good idea.", "Não acho que seja uma boa ideia.", "Não acho que seja uma boa ideia."), Triple("I don't think running is an option.", "Acho que não correr é uma opção.", "Acho que correr não é uma opção."),
            Triple("Why ice skates?", "Porquê patins de gelo?", "Por que patins de gelo?"), Triple("Why, what's wrong?", "Porquê, o que há de errado?", "Por quê, o que há de errado?"), Triple("I'm still stuck on the why.", "Ainda estou preso no porquê.", "Ainda estou preso no porquê."), Triple("I don't know why he left.", "Não sei porque é que ele foi embora.", "Não sei por que ele foi embora."), Triple("Nobody gets hurt.", "Ninguém se magoa.", "Ninguém se machuca."), Triple("You hurt my feelings.", "Você me magoou.", "Você me magoou."), Triple("Did you get hurt?", "Você se magoou?", "Você se machucou?"), Triple("He shrugged.", "Ele encolheu as mãos.", "Ele deu de ombros."),
            Triple("The Whispering Forest", "A Floresta Sussurrando", "A Floresta Sussurrante"),
            Triple("Whispering winds", "Ventos sussurrando", "Ventos sussurrantes"),
            Triple("She is whispering something.", "Ela está sussurrando algo.", "Ela está sussurrando algo."),
            Triple("Hold to climb", "Segura para subir", "Segure para subir"),
            Triple("There were so many red flags.", "Havia tantas bandeiras vermelhas.", "Havia tantos sinais de alerta."),
            Triple("He is waving a red flag.", "Ele está acenando uma bandeira vermelha.", "Ele está acenando uma bandeira vermelha."),
            Triple("The burning house collapsed.", "A casa queimada desabou.", "A casa em chamas desabou."),
            Triple("She deserves better.", "Ela merece melhor.", "Ela merece coisa melhor."),
            Triple("She leaned against the wall, arms crossed.", "Ela se inclinou contra a parede, braços cruzados.", "Ela se encostou na parede, braços cruzados."),
            Triple("The old man looked up from his newspaper.", "O velho olhou para cima do jornal.", "O velho levantou os olhos do jornal."),
            Triple("She nodded slowly.", "Ela acenava devagar.", "Ela assentiu devagar."),
            Triple("She waved at me.", "Ela acenou para mim.", "Ela acenou para mim."),
            Triple("She smirked.", "Ela sorriu.", "Ela sorriu de lado."),
            Triple("My stomach rumbled.", "Meu estômago murmurou.", "Meu estômago roncou."),
            Triple("Nothing would ever be the same again.", "Nada seria o mesmo de novo.", "Nada mais seria como antes."),
            Triple("He ran a hand through his hair.", "Ele correu uma mão pelo cabelo.", "Ele passou a mão pelo cabelo."),
            Triple("They kidnapped my sister.", "Eles raptaram a minha irmã.", "Eles sequestraram a minha irmã."),
            Triple("I was reincarnated as a slime.", "Fui reencarnado como um lodo.", "Fui reencarnado como um slime."),
            Triple("The pond is full of slime.", "A lagoa está cheia de lodo.", "A lagoa está cheia de lodo."),
            Triple("It costs a lot of money.", "Custo muito dinheiro.", "Custa muito dinheiro."),
            Triple("It cost a fortune.", "Custou uma fortuna.", "Custou uma fortuna."),
            Triple("Edited 2 hours ago", "Edição de 2 horas atrás", "Editado há 2 horas"), Triple("Take my upvote and leave.", "Pegue meu voto ascendente e vá embora.", "Pegue meu voto positivo e vá embora."), Triple("I've been looking all over for you.", "Procurei você por todo o lado.", "Procurei você em toda parte."),
            Triple("I've got cameras everywhere.", "Tenho câmaras em todo o lado.", "Tenho câmeras em toda parte."), Triple("I'm sorry that I hurt you.", "Sinto muito por ter magoado você.", "Sinto muito por ter magoado você."),
            Triple("Nobody ever forgot that night.", "Ninguém jamais esqueceu naquela noite.", "Ninguém jamais esqueceu aquela noite."), Triple("Nobody forgot him that night.", "Ninguém o esqueceu naquela noite.", "Ninguém o esqueceu naquela noite."), Triple("The wheel turned slowly.", "A roda virou lentamente.", "A roda girou lentamente."), Triple("The bridge collapsed.", "A ponte desmaiou.", "A ponte desabou."), Triple("She collapsed.", "Ela desmaiou.", "Ela desmaiou."), Triple("Stir until smooth.", "Mexa até ficar suave.", "Mexa até ficar homogêneo."), Triple("The light always answered him.", "A luz sempre o respondeu.", "A luz sempre lhe respondeu."), Triple("It has its own way of preparing it.", "Tem a sua maneira de o preparar.", "Tem a sua maneira de prepará-lo."), Triple("The best way to build them.", "A melhor maneira de os construir.", "A melhor maneira de construí-los."), Triple("Although the sea is calm.", "Apesar de o mar estar calmo.", "Apesar de o mar estar calmo."),
            Triple("Call me Jin.", "Chama-me Jin.", "Me chame de Jin."), Triple("Call me tomorrow.", "Me ligue amanhã.", "Me ligue amanhã."), Triple("They call me the Shadow King.", "Chamam-me Rei das Sombras.", "Me chamam de Rei das Sombras."), Triple("Call me Ishmael.", "Chama Ishmael.", "Me chame de Ishmael."),
            Triple("Someone's been following us.", "Alguém nos tem seguido.", "Alguém tem nos seguido."),
            Triple("The king is over there.", "O rei chegou.", "O rei está ali."), Triple("It's over there!", "Chegou lá!", "Está ali!"), Triple("The king has arrived over there.", "O rei chegou lá.", "O rei chegou lá."), Triple("Ten thousand eyes opened at once.", "Dez mil olhos se abriram imediatamente.", "Dez mil olhos se abriram de uma vez."), Triple("Come at once.", "Venha imediatamente.", "Venha imediatamente."),
            Triple("You get cookies.", "Você obtém biscoitos.", "Você consegue biscoitos."), Triple("I'll get them.", "Vou obtê-los.", "Vou consegui-los."), Triple("They would get nothing.", "Eles não obteriam nada.", "Eles não conseguiriam nada."), Triple("Obtain and get power", "Obtenha poder", "Obtenha poder"),
            Triple("...What did you say?", "... O que você disse?", "...O que você disse?"), Triple("... What?", "... O quê?", "... O quê?"),
            Triple("Best movie ever.", "Melhor filme de sempre.", "Melhor filme de todos os tempos."), Triple("Best decision ever.", "Melhor decisão de sempre.", "Melhor decisão da vida."), Triple("The usual place.", "O lugar de sempre.", "O lugar de sempre."), Triple("You both had an idea.", "Vocês os dois tiveram uma idéia.", "Vocês dois tiveram uma ideia."),
        )) assertEquals(to, Brazilian.fix(from, english))
        for (word in listOf("comeste", "Carregas", "encontrarás", "achavas")) assertEquals(word, Fault.Person, Brazilian.judge(word, "não"))
        for (word in listOf("teste", "atrás", "aliás", "escravas", "travas", "palavras", "contas", "partes")) assertEquals(word, Fault.None, Brazilian.judge(word, "o"))
        assertEquals("Best day ever! No. Stop. Please.", English.whole("Best. Day. Ever! No. Stop. Please."))
        for ((read, whole) in listOf("Damn it.." to "Damn it...", ".I see." to "...I see.", "..And that" to "...And that", "...I see..." to "...I see...", ".NET 10" to ".NET 10", "../pasta" to "../pasta", "1..10" to "1..10")) assertEquals(whole, English.whole(read))
        assertEquals("Salvar jogo?", Brazilian.phrase("Save game?"))
        assertNull(Brazilian.phrase("Save the king"))
        for (gauge in listOf("HP: 120/500", "[LV. 45]", "ATK +12, DEF +5")) assertEquals(gauge, Brazilian.phrase(gauge))
        assertNull(Brazilian.phrase("120/500"))
        for ((english, answer) in listOf(
            "Max Rivera · 3.2M views · 2 days ago" to "Max Rivera · 3,2 mi de visualizações · há 2 dias", "Lost Places 890K views 1 year ago" to "Lost Places · 890 mil visualizações · há 1 ano",
            "Home Basics·45K views·3 weeks ago" to "Home Basics · 45 mil visualizações · há 3 semanas", "1,204 comments" to "1.204 comentários", "1 like" to "1 curtida", "an hour ago" to "há uma hora", "Ana · 3 months ago" to "Ana · há 3 meses", "12K views • 5 hours ago" to "12 mil visualizações • há 5 horas",
        )) assertEquals(answer, Brazilian.phrase(english))
        for (sentence in listOf("I have 3 comments", "I met him 2 days ago", "He left an hour ago", "Read 3 chapters", "Chapter 12", "2 days")) assertNull(sentence, Brazilian.phrase(sentence))
        assertTrue(Brazilian.appliesTo("pt-BR") && !Brazilian.appliesTo("es"))
    }

    @Test fun `o caminho entre as linguas passa pelo ingles`() {
        fun path(from: String, to: String) = LanguagePack.route(from, to)?.joinToString(" ") { it.id } ?: "?"
        assertEquals("en-pt", path("en", "pt-BR"))
        assertEquals("ja-en en-pt", path("ja", "pt-BR"))
        assertEquals("pt-en en-ja", path("pt", "ja"))
        assertEquals("", path("pt", "pt-BR"))
        assertEquals("?", path("ja", "xx"))
        val all = LanguagePack.all.flatMap { listOf(it.source, it.target) }.toSet()
        for (from in all) for (to in all) assertNotNull("$from para $to", LanguagePack.route(from, to))
        assertTrue(LanguagePack.all.all { p -> p.files.size in 3..4 && p.files.all { it.sha256.length == 64 && (if (p.own) it.bytes == it.packed else it.bytes > it.packed) } })
    }

    @Test fun `o que nao tem palavras nao vai ao tradutor`() {
        for (text in listOf("", "12:45", "…", "100%", "★★★", "—")) assertTrue(text, !Script.hasWords(text))
        for (text in listOf("Hi", "猫", "OK", "안녕", "Où ?")) assertTrue(text, Script.hasWords(text))
        assertEquals("Hello world", Script.join("Hello", "world"))
        assertEquals("今日は雨", Script.join("今日は", "雨"))
        assertEquals("rightful", Script.join("right-", "ful"))
    }
}
