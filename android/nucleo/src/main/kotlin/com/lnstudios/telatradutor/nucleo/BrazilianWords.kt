package com.lnstudios.telatradutor.nucleo

/** As palavras de [Brazilian]. As mesmas do programa de PC (Brazilian.cs). */
internal object BrazilianWords {
    private fun set(text: String) = text.split(Regex("\\s+")).filter { it.isNotEmpty() }.toHashSet()
    private fun table(text: String) = text.trim().split('|').associate { it.substringBefore('=').trim() to it.substringAfter('=').trim() }

    /** Formas de "tu" e palavras de Portugal que o vocabulario tem inteiras. */
    val avoided = set("""
        tu ti teu tua teus tuas contigo és tens estás podes queres vais sabes fazes deves vês dizes achas precisas gostas pensas consegues foste fizeste disseste viste tiveste
        estiveste eras tinhas estavas vós vosso vossa vossos vossas convosco connosco facto factos equipa equipas telemóvel telemóveis autocarro comboio comboios ecrã ecrãs
        ficheiro ficheiros utilizador utilizadores registo registos registar rapariga raparigas miúdo miúdos miúda controlo planear partilhar partilha contacto contactos acção
        actual projecto direcção óptimo eléctrico""")

    /** O que acaba como um verbo do "tu" e nao e. */
    val notPast = set("""
        deste neste leste oeste nordeste sudeste noroeste sudoeste faroeste teste peste veste agreste celeste budapeste triste existe coexiste insiste consiste resiste persiste
        desiste assiste subsiste reveste contraste desgaste haste traste campestre alpiste chiste riste despiste preste empreste conteste proteste ateste manifeste gaste afaste
        arraste baste desgaste deteste infeste moleste liste aliste conquiste reste destes nestes testes pestes vestes celestes tristes contrastes desgastes hastes trastes
        prestes registe visite agrestes cipreste ciprestes oitavas escravas eslavas iugoslavas moldavas escandinavas côncavas balaclavas conclavas""")

    /** Outros tempos do "tu", das palavras mais usadas. */
    val present = set("""
        és estás tens podes queres vais sabes fazes deves vês dizes achas gostas pensas consegues lembras acreditas entendes percebes conheces vens dás ouves falas andas ficas
        chamas-te chegas vives moras olhas sentes esperas tentas morres comes bebes lês escreves trazes pões devias podias querias sabias tinhas estavas farias serias irias
        terias estarias gostarias deverias poderias ias serás terás irás farás poderás verás estarás dirás saberás morrerás deverás conseguirás fores tiveres quiseres puderes
        fizeres estiveres vieres disseres souberes vires sejas estejas tenhas possas queiras saibas faças vás digas deixes preocupes
        carregas ganhas pareces mereces perdes encontras recebes procuras trabalhas jogas usas deixas sofres choras cheiras amas odeias finges
        confias duvidas atreves aguentas pedes vendes acabas começas continuas paras corres dormes acordas entras estudas pretendes prometes desejas
        escolhes possuis brincas convences sonhas vences enganas importas suportas resolves mandas cuidas aprendes apareces desapareces esqueces ofereces segues
        escondes mexes insistes existes respondes explicas proteges amavas ficavas davas usavas dirias verias ficarias dizias fazias sentias pareças
        percas penses esqueças sintas ficares fazeres saíres morreres venceres perderes ajudares falares voltares""")

    /** Palavras que ficam entre o sujeito e o verbo. */
    val between = set("""
        já não nunca ainda sempre também só me te se nos o a os as lhe lhes lo la mal quase realmente nem""")

    /** Depois destas a frase recomeca, e o pronome fica onde esta. */
    val restart = set("""
        e ou mas então depois agora hoje portanto assim por favor""")

    val words = table("""
        connosco=conosco|facto=fato|factos=fatos|equipa=equipe|equipas=equipes|telemóvel=celular|telemóveis=celulares|autocarro=ônibus|autocarros=ônibus|comboio=trem|
        comboios=trens|ecrã=tela|ecrãs=telas|ficheiro=arquivo|ficheiros=arquivos|utilizador=usuário|utilizadores=usuários|registo=registro|registos=registros|registar=registrar|
        registado=registrado|registada=registrada|rapariga=garota|raparigas=garotas|miúdo=garoto|miúdos=garotos|miúda=garota|miúdas=garotas|controlo=controle|controlos=controles|
        planear=planejar|planeado=planejado|planeada=planejada|planeamento=planejamento|partilhar=compartilhar|partilhe=compartilhe|partilhado=compartilhado|
        partilhada=compartilhada|contacto=contato|contactos=contatos|contactar=contatar|contacte=contate|descarregar=baixar|pequeno-almoço=café da manhã|frigorífico=geladeira|
        autoclismo=descarga|chávena=xícara|desporto=esporte|desportos=esportes|desportivo=esportivo|desportiva=esportiva|ténis=tênis|bebé=bebê|bebés=bebês|dezasseis=dezesseis|
        dezassete=dezessete|dezanove=dezenove|catorze=quatorze|quilómetro=quilômetro|quilómetros=quilômetros|quotidiano=cotidiano|electrónico=eletrônico|acção=ação|acções=ações|
        actual=atual|projecto=projeto|direcção=direção|óptimo=ótimo|óptima=ótima|eléctrico=elétrico|subtil=sutil|húmido=úmido|maquilhagem=maquiagem|camião=caminhão|
        camiões=caminhões|gelado de=sorvete de|casa de banho=banheiro|portagem=pedágio|ementa=cardápio|gajo=cara|gajos=caras|prémio=prêmio|prémios=prêmios|fenómeno=fenômeno|
        fenómenos=fenômenos|abdómen=abdômen|matrimónio=matrimônio|património=patrimônio|demónio=demônio|demónios=demônios|polícia judiciária=polícia federal|bónus=bônus|
        sénior=sênior|júnior=júnior|cala-te=cale a boca|lembra-te=lembre-se|senta-te=sente-se|levanta-te=levante-se|acalma-te=acalme-se|despacha-te=ande logo|
        apressa-te=apresse-se|prepara-te=prepare-se|mexe-te=mexa-se|diverte-te=divirta-se|afasta-te=afaste-se|rende-te=renda-se|cuida-te=cuide-se|estás=está|fizeste=você fez|
        foste=você foi|disseste=você disse|tiveste=você teve|estiveste=você esteve|és=você é|tens=você tem|podes=você pode|queres=você quer|vais=você vai|sabes=você sabe|
        fazes=você faz|
        idéia=ideia|idéias=ideias|jóia=joia|jóias=joias|platéia=plateia|assembléia=assembleia|européia=europeia|coréia=coreia|
        geléia=geleia|paranóia=paranoia|heróico=heroico|heróica=heroica|vôo=voo|vôos=voos|enjôo=enjoo|tranqüilo=tranquilo|
        tranqüila=tranquila|freqüência=frequência|freqüente=frequente|freqüentemente=frequentemente|conseqüência=consequência|conseqüências=consequências|agüentar=aguentar|agüenta=aguenta|
        agüento=aguento|cinqüenta=cinquenta|seqüestro=sequestro|seqüestrado=sequestrado|seqüência=sequência|vêem=veem|lêem=leem|crêem=creem|
        vocês os dois=vocês dois|vocês as duas=vocês duas|
        traz-me=me traga|dá-me=me dê|diz-me=me diga|deixa-me=me deixe|ajuda-me=me ajude|perdoa-me=me perdoe|mostra-me=me mostre|
        conta-me=me conte|segue-me=me siga|espera-me=me espere|ouve-me=me ouça|escuta-me=me escute|solta-me=me solte|larga-me=me largue|
        responde-me=me responda|desculpa-me=me desculpe|salva-me=me salve|mata-me=me mate|beija-me=me beije|leva-me=me leve|abraça-me=me abrace|
        promete-me=me prometa|empresta-me=me empreste|deixa-nos=nos deixe|ajuda-nos=nos ajude|diz-nos=nos diga|dá-nos=nos dê|
        segura-te=segure-se|concentra-te=concentre-se|esconde-te=esconda-se|controla-te=controle-se|esforça-te=esforce-se|deita-te=deite-se|veste-te=vista-se|
        casa-te=case-se|mantém-te=mantenha-se|junta-te=junte-se|aproxima-te=aproxime-se|vira-te=vire-se|defende-te=defenda-se|põe-te=ponha-se|
        comporta-te=comporte-se|decide-te=decida-se|acostuma-te=acostume-se|liberta-te=liberte-se|livra-te=livre-se|recompõe-te=recomponha-se|aguenta-te=aguente firme|
        ajoelha-te=ajoelhe-se|curva-te=curve-se|entrega-te=entregue-se|arrepende-te=arrependa-se|alegra-te=alegre-se|baixa-te=abaixe-se|abaixa-te=abaixe-se|
        agacha-te=agache-se|desculpa-te=peça desculpas|agarra-te=segure-se|vai-te embora=vá embora|vai-te=vá|o que raio se passa=que diabos está acontecendo|o que raio=que diabos|
        que raio=que diabos|o que se passa=o que está acontecendo|
        falhado=fracassado|falhada=fracassada|falhados=fracassados|falhadas=fracassadas|inicia sessão=faça login|inicie sessão=faça login|iniciar sessão=fazer login|pára=para|
        o ecrã=a tela|no ecrã=na tela|do ecrã=da tela|ao ecrã=à tela|um ecrã=uma tela|
        num ecrã=numa tela|pelo ecrã=pela tela|este ecrã=esta tela|esse ecrã=essa tela|deste ecrã=desta tela|
        neste ecrã=nesta tela|meu ecrã=minha tela|seu ecrã=sua tela|o frigorífico=a geladeira|no frigorífico=na geladeira|
        do frigorífico=da geladeira|ao frigorífico=à geladeira|um frigorífico=uma geladeira|num frigorífico=numa geladeira|pelo frigorífico=pela geladeira|
        este frigorífico=esta geladeira|esse frigorífico=essa geladeira|deste frigorífico=desta geladeira|neste frigorífico=nesta geladeira|meu frigorífico=minha geladeira|
        seu frigorífico=sua geladeira|o autoclismo=a descarga|no autoclismo=na descarga|do autoclismo=da descarga|ao autoclismo=à descarga|
        um autoclismo=uma descarga|num autoclismo=numa descarga|pelo autoclismo=pela descarga|este autoclismo=esta descarga|esse autoclismo=essa descarga|
        deste autoclismo=desta descarga|neste autoclismo=nesta descarga|meu autoclismo=minha descarga|seu autoclismo=sua descarga|a casa de banho=o banheiro|
        na casa de banho=no banheiro|da casa de banho=do banheiro|à casa de banho=ao banheiro|uma casa de banho=um banheiro|numa casa de banho=num banheiro|
        pela casa de banho=pelo banheiro|esta casa de banho=este banheiro|essa casa de banho=esse banheiro|desta casa de banho=deste banheiro|nesta casa de banho=neste banheiro|
        minha casa de banho=meu banheiro|sua casa de banho=seu banheiro|a portagem=o pedágio|na portagem=no pedágio|da portagem=do pedágio|
        à portagem=ao pedágio|uma portagem=um pedágio|numa portagem=num pedágio|pela portagem=pelo pedágio|esta portagem=este pedágio|
        essa portagem=esse pedágio|desta portagem=deste pedágio|nesta portagem=neste pedágio|minha portagem=meu pedágio|sua portagem=seu pedágio|
        a ementa=o cardápio|na ementa=no cardápio|da ementa=do cardápio|à ementa=ao cardápio|uma ementa=um cardápio|
        numa ementa=num cardápio|pela ementa=pelo cardápio|esta ementa=este cardápio|essa ementa=esse cardápio|desta ementa=deste cardápio|
        nesta ementa=neste cardápio|minha ementa=meu cardápio|sua ementa=seu cardápio|casas de banho=banheiros|as casas de banho=os banheiros|
        nas casas de banho=nos banheiros|os ecrãs=as telas|nos ecrãs=nas telas|dos ecrãs=das telas""")

    /** Frases curtas de menus, que sozinhas nao dizem o sentido. */
    /** Frases curtas que sozinhas nao dizem o que querem dizer; o arquivo e o mesmo do programa de PC. */
    val phrases: Map<String, String> by lazy {
        BrazilianWords::class.java.getResourceAsStream("/frases.txt")!!.bufferedReader().useLines { lines ->
            lines.filter { '=' in it && !it.startsWith("#") }.associate { it.substringBefore('=') to it.substringAfter('=') }
        }
    }
}
