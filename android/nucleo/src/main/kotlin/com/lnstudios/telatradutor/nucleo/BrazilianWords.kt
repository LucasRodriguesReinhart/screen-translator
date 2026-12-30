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

    /** O que acaba como o passado do "tu" e nao e. */
    val notPast = set("""
        deste neste leste oeste nordeste sudeste noroeste sudoeste faroeste teste peste veste agreste celeste budapeste triste existe coexiste insiste consiste resiste persiste
        desiste assiste subsiste reveste contraste desgaste haste traste campestre alpiste chiste riste despiste preste empreste conteste proteste ateste manifeste gaste afaste
        arraste baste desgaste deteste infeste moleste liste aliste conquiste reste destes nestes testes pestes vestes celestes tristes contrastes desgastes hastes trastes
        prestes registe visite agrestes cipreste ciprestes""")

    /** Outros tempos do "tu", das palavras mais usadas. */
    val present = set("""
        és estás tens podes queres vais sabes fazes deves vês dizes achas gostas pensas consegues lembras acreditas entendes percebes conheces vens dás ouves falas andas ficas
        chamas-te chegas vives moras olhas sentes esperas tentas morres comes bebes lês escreves trazes pões devias podias querias sabias tinhas estavas farias serias irias
        terias estarias gostarias deverias poderias ias serás terás irás farás poderás verás estarás dirás saberás morrerás deverás conseguirás fores tiveres quiseres puderes
        fizeres estiveres vieres disseres souberes vires sejas estejas tenhas possas queiras saibas faças vás digas deixes preocupes""")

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
        fazes=você faz""")

    /** Frases curtas de menus, que sozinhas nao dizem o sentido. */
    val phrases = table("""
        save=Salvar|save game=Salvar jogo|load=Carregar|load game=Carregar jogo|new game=Novo jogo|continue=Continuar|resume=Continuar|start=Começar|start game=Começar o jogo|
        restart=Recomeçar|retry=Tentar de novo|try again=Tentar de novo|quit=Sair|exit=Sair|quit game=Sair do jogo|back=Voltar|next=Próximo|previous=Anterior|skip=Pular|
        close=Fechar|cancel=Cancelar|confirm=Confirmar|yes=Sim|no=Não|ok=OK|settings=Configurações|options=Opções|help=Ajuda|about=Sobre|home=Início|search=Buscar|
        share=Compartilhar|delete=Excluir|edit=Editar|send=Enviar|sign in=Entrar|log in=Entrar|login=Entrar|sign up=Criar conta|log out=Sair|sign out=Sair|download=Baixar|
        read more=Leia mais|learn more=Saiba mais|loading=Carregando|level up=Subiu de nível|game over=Fim de jogo|you died=Você morreu|you win=Você venceu|you lose=Você perdeu|
        victory=Vitória|defeat=Derrota|paused=Pausado|pause=Pausa|inventory=Inventário|equipment=Equipamento|equip=Equipar|quest=Missão|quests=Missões|skills=Habilidades|
        items=Itens|map=Mapa|use=Usar|attack=Atacar|defend=Defender|buy=Comprar|sell=Vender|shop=Loja|do you want to save=Deseja salvar|would you like to save=Deseja salvar|
        save progress=Salvar progresso|press start=Aperte Start|press any key=Aperte qualquer tecla|press any key to continue=Aperte qualquer tecla para continuar|
        press any button=Aperte qualquer botão|the end=Fim|to be continued=Continua|chapter=Capítulo|contents=Sumário|table of contents=Sumário|foreword=Prefácio|
        acknowledgments=Agradecimentos|next chapter=Próximo capítulo|previous chapter=Capítulo anterior|shut up=Cale a boca|thank you=Obrigado|thanks=Obrigado|sorry=Desculpe|
        no entry=Entrada proibida|no smoking=Proibido fumar|keep out=Não entre|danger=Perigo|warning=Aviso|caution=Cuidado|watch out=Cuidado|look out=Cuidado|
        closed=Fechado|sold out=Esgotado|for sale=À venda|do not disturb=Não perturbe|prologue=Prólogo|epilogue=Epílogo|introduction=Introdução|
        oh my god=Meu Deus|leave me alone=Me deixe em paz|hurry up=Depressa|of course=Claro|no way=De jeito nenhum|
        hello=Olá|hi=Oi|goodbye=Adeus|bye=Tchau|good morning=Bom dia|good night=Boa noite|wait=Espere|stop=Pare|run=Corra|damn it=Droga|damn=Droga""")
}
