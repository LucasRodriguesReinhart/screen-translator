# Relatório de testes

## Versão 9.2 (computador) — 31/12/2026

Feita porque a 9.1, usada em um PC de verdade com placa de vídeo, lia certo e estava lenta demais. A versão de celular foi usada em um celular de verdade pela mesma pessoa, foi aprovada, e não mudou.

### O que o PC de verdade mostrou na 9.1

Números do relatório de diagnóstico do próprio programa, em milissegundos:

| | Média | Metade das vezes até | 95% das vezes até |
|---|---|---|---|
| Achar o texto na tela | 425 | 145 | 3475 |
| Ler o texto | 1016 | 415 | 4076 |
| Traduzir | 138 | 67 | 457 |
| **Da mudança na tela até a tradução** | **1531** | **911** | **3803** |

O tempo ia quase todo para achar e ler o texto, e os piores casos eram a placa de vídeo ocupada com outra coisa. As causas e o que mudou estão em [Velocidade](ARQUITETURA.md#velocidade-92).

### Antes e depois

As duas versões no mesmo computador, um Linux na nuvem com 4 núcleos, sem placa de vídeo, rodando o programa pelo Wine. O cenário `rolagem` abre duas páginas de prova compridas e rola. O tempo é do último movimento até tudo estar traduzido, em milissegundos.

| | Notícia e fórum, 9.1 | Notícia e fórum, 9.2 | Quadrinho, 9.1 | Quadrinho, 9.2 |
|---|---|---|---|---|
| Abrir a página | 3502 | 3253 | 1136 | 930 |
| Rolar um pouco (120 pontos) | 1136 | 31 | 896 | 9 |
| Rolar mais (400) | 1252 | 825 | 911 | 393 |
| Rolar devagar (900, em 1,5 s) | 2193 | 530 | 1053 | 858 |
| Rolar depressa (1500, em 0,5 s) | 2068 | 1021 | 1352 | 705 |
| Voltar (700) | 1308 | 731 | 998 | 653 |

- Sem placa de vídeo, a 9.1 já usava o leitor leve. Por isso abrir a página quase não mudou aqui: o ganho desta tabela é o da rolagem. No PC com placa, soma-se o do leitor, que não foi medido.
- O leitor leve contra o anterior, os dois no processador, em uma tela cheia: achar o texto, 594 contra 3032 ms; ler, 562 contra 2225 ms.
- Em um **Windows de verdade** (o servidor de provas do GitHub, sem placa de vídeo), a 9.2 mostrou a tradução em 6 ms ao rolar 120 pontos no quadrinho, e em 0,8 s ao abrir a página.
- São uma ou duas rodadas de cada. De uma para outra, o mesmo cenário variou até um terço.

### O leitor leve erra mais?

| | Leve | Anterior |
|---|---|---|
| Páginas de prova certas | 26 de 26 | 26 de 26 |
| Textos em letras latinas, limpos | 22 de 22 | 22 de 22 |
| Textos em japonês, limpos | 23 de 27 | 25 de 27 |
| Textos em japonês, letra muito pequena | 16 de 29 | 22 de 29 |
| Palavras japonesas curtas, como nomes e botões | 1470 de 1512 | 1437 de 1512 |

As palavras curtas são 36, em 7 tipos de letra, 3 tamanhos e 2 cores; antes das correções abaixo, o leve acertava 1378. "Certo", nas outras linhas de textos, é idêntico em cada sinal. Nos textos japoneses limpos, a diferença é o tipo do ponto de interrogação e um "ズ". Para letra muito pequena ou borrada, o anterior continua em **Ajustes**, no modo **Precisão**.

### Erros que as provas acharam pelo caminho

| O que acontecia | Agora |
|---|---|
| Uma caixa de fala vazia era tida como uma linha de texto gigante, e a fala que aparecia dentro dela nunca era lida | Uma caixa dessa altura não é linha, e o que não tem letra não esconde o que vem depois |
| Um pedaço da fala aparecia traduzido depois de ela já ter continuado | O programa olha a tela antes de mostrar o que chegou |
| O nome "ミカ" era lido como "三力", ou recusado por falta de certeza | Volta a ser katakana, e a certeza dos dois desenhos iguais é somada |
| Uma letra "え" sozinha, um susto, era recusada em 13 de 14 vezes | É aceita |
| Numa tela quase vazia, de fundo liso colorido ou cinza, o leitor leve não via uma palavra sozinha: 154 perdidas em 432 | 2 perdidas em 432. Fundo branco, preto, foto e desenho são lidos como antes, e nenhuma frase perdeu o ponto final |
| Uma linha curta lida um pouco torta era separada do resto da fala | Fica junto |
| Um balão cortado pela barra do site virava duas falas | É uma só |
| Reticências, parênteses e o ponto do meio saíam trocados | São desfeitos antes de traduzir |
| Num título em cima de uma foto, a cor da letra saía apagada se a caixa do leitor mudasse 2 pontos | É a cor mais comum entre as letras. Conferido com 81 caixas em volta de cada título das páginas de prova |
| O total de curtidas se juntava ao texto do post de cima | Fica à parte |
| A primeira tradução esperava mais de meio segundo só para o Windows abrir as letras | Elas abrem junto com o programa |

A palavra recusada, a letra sozinha, a tela quase vazia e a linha torta só apareceram com as letras do Windows de verdade e com outras sete letras japonesas: na primeira rodada, com uma letra só, as provas passavam.

### Não testado na 9.2

- **O PC com placa de vídeo que mostrou o problema.** O que acontece com a placa ocupada foi testado com uma placa de mentira, que demora de propósito.
- Jogos, e páginas de manhwa de verdade.
- Coreano, russo e árabe com o leitor novo só rodam nas provas do GitHub.

## Versão 9.1 — 30/12/2026

Feita a partir do que se viu ao usar a 9.0: balões sem tradução ou fora do lugar, títulos de post ignorados, manhwa em inglês mal lido no celular e tradução fraca. As máquinas são as mesmas da 9.0: um **Windows Server** e **aparelhos virtuais** com Android 8, 12 e 16. **Nenhum celular de verdade e nenhuma pessoa** participaram destas provas.

### Páginas de prova

São 26 páginas inventadas, com 287 textos: manhwa, mangá, tirinha, posts, fórum, vídeos, livro, conversa, notícia, jogo e história de rede social. De cada texto se sabe o que está escrito, onde e em que tipo de letra. A prova passa quando o texto foi lido inteiro, traduzido, não se misturou com outro e a tradução ficou em cima do original.

Elas foram feitas em três levas (12, 8 e 6). As duas últimas foram desenhadas depois de os erros da anterior estarem corrigidos, para o programa ver cada uma pela primeira vez.

| | Computador (PaddleOCR) | Celular (ML Kit) |
|---|---|---|
| Páginas certas, com o leitor de verdade | 26 de 26 | 26 de 26 |

Um texto que o leitor lê com uma letra trocada conta como certo se ainda dá para reconhecer a frase. É o que acontece no celular com alguns gritos por cima de desenho. "NO REGRETS", por exemplo, chega como "NO RERETS", e os aplicativos corrigem a palavra antes de traduzir.

### Tradução do inglês

O modelo parte do da Mozilla e treinou mais quatro horas em falas de legenda do Brasil, manchetes e 1.700 pares escritos à mão. A nota (chrF, de 0 a 100) mede quanto a resposta se parece com a de uma pessoa, em frases que não entraram no treino.

| | Mozilla | 9.1 |
|---|---|---|
| Fala de filme e série, como se diz no Brasil | 64,0 | 81,8 |
| Texto geral: notícia, manual, página | 84,4 | 82,4 |

A nota não diz tudo, então mais de 1.000 frases de quadrinho, post, jogo, notícia e romance também foram lidas uma a uma, por um agente de IA.

| Original | Antes | Agora |
|---|---|---|
| I'VE GOT YOUR BACK. | EU TE TENHO DE VOLTA. | EU VOU PROTEGER VOCÊ. |
| Breaking: Strong earthquake hits northern Japan | Quebra: Forte terremoto atinge o norte do Japão | Urgente: Terremoto forte atinge norte do Japão |
| EVERYONE, GET DOWN! THE WHOLE BUILDING IS COMING APART! | TODOS, DESÇAM! TODO O EDIFÍCIO ESTÁ SE DESFAZENDO! | PESSOAL, NO CHÃO! TODO O PRÉDIO ESTÁ DESMORONANDO! |
| LONG TIME NO SEE, OLD FRIEND. | MUITO TEMPO SEM VER, VELHO AMIGO. | QUANTO TEMPO, VELHO AMIGO. |
| WHAT THE HELL ARE YOU DOING? | O QUE RAIO VOCÊ ESTÁ FAZENDO? | QUE DIABOS VOCÊ ESTÁ FAZENDO? |
| [Hidden quest unlocked: Survive for ten minutes.] | [Hidden quest desbloqueado: Sobreviva por dez minutos.] | [Missão Secreta desbloqueada: Sobreviva por dez minutos.] |
| I made you a sandwich. | Fiz-te uma sanduíche. | Fiz um sanduíche para você. |

Muitas frases comuns já saíam iguais na 9.0 e continuam iguais. A nota do texto geral caiu um pouco: foi o preço de falar como no Brasil.

### Erros que as páginas novas acharam

| O que acontecia | Agora |
|---|---|
| Cada linha de um balão virava uma fala, e a tradução saía em pedaços | As linhas do mesmo papel são uma fala só |
| Um texto curto em maiúsculas, como um título ou um botão, era tido como nome e ficava sem tradução | Só fica de fora o que é mesmo nome, endereço ou número |
| Balão de borda macia, transparente ou preta não era visto como balão | É achado pela mudança de tom até a borda |
| Grito inclinado saía cortado, e parte do original aparecia por baixo | É medido endireitado, e coberto por inteiro |
| Narração com contorno por cima do desenho voltava num borrão | Só as letras somem, e o desenho atrás volta |
| Título de várias linhas saía fino, como texto comum | A letra maior ou mais grossa que a da página fica com o peso dela |
| "Nora Bell @norabell · 2h" se misturava com o post | O nome fica, o resto é traduzido |
| "SSS-RANK" virava "S-RANK", e "World War III", "World War I" | Só letra esticada de grito é encurtada |
| "GOOD MORNING" lido "GOOD MOMING" ou "6OOD MORNING" ficava sem sentido | As trocas comuns do leitor são desfeitas |
| "kinq" virava "parentes", e "tomorro", "ao Morro": uma letra lida errado mudava a frase | A palavra volta a ser a comum mais parecida, antes de traduzir |
| O leitor do celular grudava palavras ("LAYA HAND", "earlytonight") e elas saíam sem sentido | São separadas antes de traduzir |
| "It's been a year since we started dating" saía ao contrário: "Faz um ano que não começamos a namorar" | "Um ano se passou desde que começamos a namorar" |
| "No. The village has been cursed" perdia o "Não", como se fosse abreviação de número | O "Não." volta, e só "No. 5" é número |
| Um parágrafo de artigo se partia quando a linha acabava em "a" ou "que" | A frase que para no meio segue na linha de baixo |
| Parágrafos do mesmo artigo saíam com letras de tamanhos diferentes | Texto corrido da mesma página tem uma letra só |
| Tradução branca sumia na parte clara do desenho | Ganha contorno onde o fundo tem o tom dela |
| Num desenho escuro, um borrão cobria tudo atrás do grito | Só as letras somem, e o desenho volta |
| A tradução cortava as pontas dos balões de grito e deixava sujeira na borda dos redondos | Nada fora do lugar do original é apagado, e no balão só conta o papel |
| Um pedaço claro da foto atrás de uma letra branca era apagado junto com ela | O que é largo demais para ser letra fica |
| "Melhor decisão de todos os tempos" e "Enviar / mensagem" não cabiam no lugar do original | "Melhor decisão da vida", e duas palavras curtas ficam numa linha só |
| Numa tirinha sem balão, a fala saía encostada de um lado | Fica no meio, como a original |
| O leitor via só parte das reticências, e "...I see." virava ".Entendi." | Voltam a ser três pontos |
| No celular, o leitor pulou a última palavra de uma linha ("…the window, and"), e um pedaço dela ficou solto na tela ao lado da tradução | Se sobra escrita na ponta de uma linha, o app olha de novo só para ela, no máximo quatro por tela |
| Uma palavra de outra cor no meio de um título, por cima de um desenho, deixava restos em alguns tamanhos de letra | A cor dela é reconhecida, e ela sai inteira. Conferido em 60 tamanhos, de 14 a 44 px |
| Num Android lento, a tradução podia piscar logo depois de aparecer | O último passo dela não conta mais como a página mudando |
| Tradução mais comprida que o original invadia a margem da página | A letra diminui um pouco antes de sair da margem |

### Testes

| | Resultado |
|---|---|
| Computador, lógica | 432 de 432 |
| Computador, janelas | 126 de 126 |
| Celular, sem aparelho | 145 de 145 |
| Celular, nos três aparelhos virtuais | 4 de 4 em cada um |
| Tamanho do aplicativo de celular | 45 MB |

### Não testado na 9.1

- Celular de verdade e PC com placa de vídeo, como na 9.0.
- Páginas de manhwa de verdade: as de prova imitam o estilo, com fotos no lugar dos desenhos, porque as de verdade têm dono.
- Inglês escrito à mão com letra muito enfeitada, e texto que faz curva.
- Os termos de uso e a política de privacidade foram escritos por um agente de IA. Precisam de um advogado antes de o aplicativo ir para uma loja.

## Versão 9.0 — 30/12/2026

A primeira com celular, com o tradutor no próprio aparelho e com a tradução no lugar do original. Tudo abaixo foi medido em máquinas do GitHub: um **Windows Server de verdade**, com 4 threads e sem placa de vídeo, e **aparelhos virtuais** com Android 8, 12 e 16. **Nenhum celular de verdade, nenhum jogo, nenhuma placa de vídeo e nenhuma pessoa** participaram. Os textos são inventados, e quem leu as traduções foi um agente de IA.

As provas se repetem sozinhas a cada envio, nas páginas de [Windows](../../../actions/workflows/windows.yml) e de [Android](../../../actions/workflows/android.yml).

### Computador

| | Resultado |
|---|---|
| Testes de lógica | **409 de 409** |
| Testes de janelas | **123 de 123** |
| Cenários com a tela de verdade | **todos aprovados**: captura, camada das legendas, navegador, livro e quadrinho, vídeo, trocas rápidas de página, ligar e desligar |

O programa publicado foi aberto e usado de fora, como uma pessoa usa: abriu todas as páginas, ligou pelo atalho, traduziu uma página do Edge e fechou.

| Medida | Tempo |
|---|---|
| Do clique no programa até a primeira janela | 1,2 s |
| Cinco frases novas numa página do navegador, da mudança na tela até a tradução | 1,0 s |
| Página de livro com sete parágrafos | 1,2 s |
| A mesma, de noite | 0,9 s |
| Página de quadrinho com cinco textos | 0,6 s |
| Legenda sobre um vídeo em movimento, mediana e maior | 0,55 / 0,59 s |
| A primeira tradução depois de ligar, com o navegador ainda abrindo na mesma máquina | 3,3 s |
| Só traduzir uma página de dez parágrafos | 0,08 s |

- **Legenda velha na tela durante o vídeo:** nenhuma, em 454 olhadas.
- **Processador durante o vídeo:** 27% da máquina inteira.
- **Memória:** 374 MB durante o vídeo, 351 MB depois de abrir todas as páginas e traduzir o navegador.
- **Ligar e desligar 25 vezes:** de 243 para 245 MB. Nada vaza.
- O clique atravessa as legendas, e elas não aparecem na captura: a diferença entre a tela com e sem elas foi de nenhum ponto. Por isso uma foto tirada com o Print Screen também não mostra a tradução.

Quase todo esse tempo é da leitura, que ali roda no processador. Com placa de vídeo ela deve cair, mas isso não foi medido nesta versão. As máquinas do GitHub mudam de uma rodada para outra: em três rodadas seguidas, os mesmos tempos variaram até 65%. A tabela é da última.

**Tamanho da letra.** A letra da tradução foi comparada com a do original em 10 fontes, de 12 a 40 px. Na Inter ela fica a no máximo 5% do tamanho certo, e na Arial a 6%. Nas fontes de minúsculas menores ela sai menor em número de propósito, porque o que se iguala é a altura das minúsculas, e é ela que faz as duas parecerem do mesmo tamanho: de 10 a 15% na Segoe UI, na Georgia, na Consolas e na Comic Sans, e até 21% na Times, na Calibri e na Cambria.

### Celular

| | Android 8 | Android 12 | Android 16 |
|---|---|---|---|
| Testes no aparelho e uso do aplicativo de publicar | **aprovados** | **aprovados** | **aprovados** |
| Traduzir, encaixar e desenhar uma página, mediana | 0,19 s | 0,10 s | 0,21 s |
| Ler a página (ML Kit), do menor ao maior tempo | 1,5 a 14 s | 0,5 a 11 s | 1,2 a 24 s |
| A tradução saiu da tela com a página parada | nenhuma vez | nenhuma vez | 1 vez, logo depois de rolar, e voltou |
| Memória com tudo ligado | 299 MB | 287 MB | 284 MB |

- **A leitura dos aparelhos virtuais não serve de medida.** Eles dividem quatro núcleos com o próprio desenho da tela, feito sem placa de vídeo. No modo de tocar para traduzir, em que a tela não é acompanhada, um quadrinho foi lido em 0,8 a 1,5 s. Quanto leva em um celular de verdade ainda não foi medido.
- **Sem aparelho:** 73 testes do tradutor, das frases e dos livros, e 28 das telas, que também são fotografadas no claro e no escuro.
- **Tamanho:** 16 MB para baixar.
- **Abertura:** a prova grava a tela quadro a quadro, do toque no ícone até a tela inicial, e falha se aparecer preto antes da marca.
- **O dedo passa pela tradução:** a prova rola a página embaixo das legendas com um toque de verdade, e a tradução volta no lugar novo.
- **O limite do Android 12:** a página escurece um pouco, e do original fica uma marca muito leve embaixo da tradução. Com **Cores exatas**, quase nada.

### Erros que as provas acharam

| O que acontecia | Agora |
|---|---|
| Uma frase em outra língua, com o idioma ainda por baixar, segurava a tradução da página inteira | Só ela espera, e entra quando o idioma chega |
| Internet que caía no meio de um download aparecia como "o disco está cheio" | Tenta de novo e fala da internet |
| "THE LAST TRAIN" depois de um texto em português ficava sem tradução | Uma palavra que só existe no inglês já decide |
| Texto todo em maiúsculas voltava em minúsculas | Volta em maiúsculas |
| Texto por cima de um desenho apagava o desenho | Só as letras somem |
| "We" lido no lugar de "we" encolhia a linha inteira | O tamanho sai da tinta, e não do que o leitor disse |
| Virar a página no celular bem na hora em que a tradução aparecia deixava a tradução velha em cima da página nova | A tela é comparada com a conta de como ela devia ficar, e a tradução velha sai |
| Essa comparação, num celular lento, fazia a tradução sumir e voltar com a página parada | Espera a tradução terminar de aparecer, no ritmo do aparelho |
| Num celular lento a leitura começava no meio da troca de página e tinha de ser refeita | A espera antes de ler acompanha o ritmo do aparelho |
| No Android 16 a tela ficava preta por 2 a 3 segundos antes da marca da empresa | Até a marca estar inteira, a tela inicial não é desenhada atrás dela |
| O sinal de espera do botão do celular redesenhava a tela a cada quadro, bem na hora de ler | Doze passos por segundo, como no iOS |

### Não testado na 9.0

- Celular de verdade, de qualquer marca. Os que fecham programas em segundo plano por conta própria podem desligar a tradução.
- O PC em que as versões anteriores foram medidas, e qualquer placa de vídeo.
- Jogos, vídeos de sites, tela cheia exclusiva e mais de um monitor.
- A **IA local** com o tradutor deste computador: as medidas dela, mais abaixo, foram feitas com o Google.
- Uma pessoa lendo um livro inteiro.

As seções seguintes são das versões anteriores e ficam como foram escritas. O que elas dizem sobre falta de tradução sem internet e de download de idiomas não vale mais.

## Versão 8.1.0, Legenda rápida — 29/12/2026

Mesmo PC da 8.0. **Nada foi visto em um jogo de verdade.** A lógica passou em 367 de 367 e o ciclo simulado em 27 de 27 cenários, duas vezes, com os três suites ao mesmo tempo. As janelas passaram em 113 de 113 em cinco de sete rodadas; nas outras duas, um teste que depende do foco do teclado falhou, um diferente em cada. O código de antes desta revisão também falhou assim em duas de cinco. A causa provável é o computador em uso durante o teste; não foi confirmada.

**Tempo.** 16 falas inventadas (10 em japonês, 6 em inglês), sem contexto, uma vez cada, com o ciclo inteiro, a IA local e o Google de verdade; só a tela era desenhada na memória. Uma rodada, sem medir quanto a placa de vídeo estava ocupada. Contado da mudança na tela.

| | Primeira legenda: mediana / maior | Resposta do Google: mediana / maior |
|---|---|---|
| Todas | **0,40 / 0,67 s** | 0,98 / 3,2 s |
| Japonês | **0,41 / 0,67 s** | 1,56 / 3,2 s |
| Inglês | **0,38 / 0,43 s** | 0,59 / 0,66 s |

As 16 legendas nasceram da IA e nenhuma mudou depois.

**De novo, no código final,** com outras 16 falas inventadas (10 em japonês, 6 em inglês) e 1,6 GB livres na placa depois de carregar a IA:

| | Primeira legenda: mediana / maior | Resposta do Google: mediana / maior |
|---|---|---|
| Todas | **0,42 / 0,70 s** | 1,31 / 2,1 s |
| Japonês | **0,48 / 0,70 s** | 1,76 / 2,1 s |
| Inglês | **0,42 / 0,45 s** | 0,57 / 0,85 s |

As 16 também nasceram da IA e nenhuma mudou. **Em 3 das 10 em japonês a IA errou uma palavra que o Google acertou:** 井戸 (poço) virou "fonte", 灯台 (farol) virou "lanterna" e 屋根裏 (sótão) virou "porão". Nas seis em inglês, nenhuma. Lidas por um agente só, sem ser às cegas.

Na simulação (tradutor de 1.500 ms, IA de 300 ms), IA fora do ar, com defeito ou muda não atrasou a legenda; sem tradutor, a da IA fica.

**A mesma comparação na simulação**, com o tradutor em 1.700 ms e a IA em 440 ms (perto das medianas em japonês): 12 falas novas por linha, da mudança na tela até a legenda. Medianas; a maior entre parênteses. Em três rodadas as medianas variaram menos de 10 ms. A primeira legenda foi sempre a que ficou.

| | Primeira legenda | Legenda que fica |
|---|---|---|
| Falas soltas, desligada | 1.845 (2.098) ms | 1.845 (2.098) ms |
| Falas soltas, **ligada** | 564 (625) ms | 564 (625) ms |
| Em conversa, desligada | 574 (1.821) ms | 574 (1.821) ms |
| Em conversa, **ligada** | 566 (592) ms | 566 (592) ms |

Em conversa com ponto final a opção quase não muda o tempo: ali a IA já era perguntada junto com o tradutor. O ganho está na primeira fala da cena, na fala sem contexto e na fala sem ponto final.

**Quanto a IA trabalha.** Pedidos em 20 falas seguidas na mesma caixa: com ponto final, 19 com a opção desligada e 20 com ela ligada; sem ponto final nem nome, 0 e 20. Em 8 textos de menu escritos como frase, 0 e 3. O efeito nos quadros por segundo não foi medido.

**Depois da revisão.** Dois revisores acharam casos em que a legenda piscava ou mudava com a opção ligada. Cada um virou teste: registro que rola com a linha nova em cima ou embaixo, fala que para no meio, o mesmo texto em dois lugares, nome de quem fala lido com outra letra, tradutor preso, resposta atrasada que apagava a conversa.

**Segunda revisão (29/12).** Outra leitura, das correções da primeira, achou mais casos. Também viraram teste:

- a legenda de um texto curto ficava em cima do texto que tomava o lugar dele (ミカ → ユウタ, On → Off), e o cabeçalho de menu trocado assim ia para a IA;
- a legenda do começo da fala piscava com o tradutor fora do ar, e não tinha limite de tempo;
- a mesma fala mudava de legenda ao rolar, quando a IA e o tradutor tinham respondido juntos;
- duas falas de texto igual trocavam de legenda entre si;
- a conversa perdia o contexto quando o registro rolava uma página;
- a legenda na língua antiga voltava depois de trocar a língua de destino.

Fica um defeito conhecido: se o registro rola exatamente a distância entre duas falas de texto igual, as duas legendas se trocam. Com a opção desligada, uma das duas já ficava errada. E, em registro com a linha nova em cima, uma fala nova igual a outra que já estava na tela fica com a legenda da antiga (visto em teste da peça, não no ciclo inteiro).

**Mudou também para quem não usa a opção:** "Traduzir de novo" sobre uma legenda da IA mostra primeiro a do serviço; o idioma da linha do Histórico se atualiza enquanto o texto está na tela; uma legenda posta de novo sem mudar não recomeça a conversa; e o resumo da IA no Diagnóstico separa as legendas que nasceram dela das trocas.

**Qual legenda fica.** Duas provas de falas inventadas, a de 120 da 8.0 e uma nova, às cegas, com 72 falas comuns. "Serve" quer dizer que nenhum dos dois juízes a considerou errada.

| Regra | Nova, 72 | Antiga, 120 | Legendas que mudam na tela |
|---|---|---|---|
| **Fica a da IA (a do programa)** | **61** | **102** | 0 |
| O tradutor troca sempre | 61 | 58 | 66 e 93 |
| O tradutor troca só sem contexto | 60 | 99 | 12 e 12 |
| Troca quando muda um substantivo | 64 | 99 | 16 e 8 |

- As 192 falas passaram também pelo código do programa, com as travas de verdade: 61 e 101. A diferença na antiga é "Deseja mesmo sair?", que agora fica com o tradutor.
- A última regra pode ser melhor nas falas comuns (83 contra 80 em 94), mas foi escrita depois de ler a prova nova e perdeu na antiga. As três palavras erradas da medida final são do tipo que ela corrigiria. Precisa de outra prova às cegas, de umas 200 falas comuns.
- **Os juízes são agentes de IA, não pessoas**, e as falas são inventadas. Quantas falas de um jogo dependem da conversa não foi medido. Chinês e coreano têm só 10 falas cada na prova nova.

**O que é fala.** Nas mesmas provas, sem dizer quem fala: 160 de 172 falas foram reconhecidas, e 1 de 20 textos de menu foi tomado por fala. Tirando a pontuação do fim, 108 de 172 e nenhum de 20. O resto espera o tradutor. Essa amostra de menu é quase toda de botões e rótulos. Em outra, de 120 textos de interface nas quatro línguas, 43 passaram por fala: 1 dos 40 botões e rótulos e 42 dos 80 avisos, dicas e perguntas que terminam em pontuação (medido antes do último ajuste nas perguntas em inglês e coreano). Se a IA traduz bem esses textos não foi medido. As listas de finais de frase não foram conferidas por falantes nativos.

**Não testado:** jogo de verdade, placa ocupada pelo jogo, servidor próprio de verdade.

## Versão 8.0 — 28/12/2026

**Nada desta versão foi visto em um jogo de verdade nem na tela real.** Tudo abaixo usa telas desenhadas na memória, janelas fora da área visível e, quase sempre, um tradutor de mentira. Um PC só: Windows 10, Ryzen 5 5500, 16 GB, Radeon RX 6600 de 8 GB.

| Verificação | Resultado |
|---|---|
| Lógica (`.\testar.ps1`) | 334 de 334 |
| Ciclo simulado (`.\testar.ps1 -Simulado`) | 25 de 25 cenários |
| Janelas abertas fora da área visível (`--janelas`) | 112 de 112 |
| Todas as telas desenhadas nos temas Dia e Noite (`--render`) | geradas; nem todas as do tema Noite foram olhadas uma a uma |
| Texto lido, 7.0 contra 8.0 | igual: 542 cenas, 5.842 linhas, 0 diferenças (perfil preciso) |

### Velocidade

A 8.0 e a 7.0 rodaram alternadas, na mesma máquina e no mesmo período, com outros programas abertos. Valores: mediana / p95. **Não incluem a internet:** o tradutor de mentira responde em 0 ms, ou em 250 ms onde indicado. Também não incluem a captura da tela real.

| O que | 7.0 | 8.0 |
|---|---|---|
| Fala nova em tela parada, até a legenda | 178 / 396 ms | **52 / 116 ms** |
| Menu de 6 itens abre, até todos terem legenda (1) | 419 / 558 ms | **177 / 274 ms** |
| Fala nova com fundo em movimento, tradutor de 250 ms | 647 / 803 ms | **504 / 708 ms** |
| Fala digitada: da última letra até a legenda completa, tradutor de 250 ms | 515 ms (maior 561) | 456 ms (maior 529) |
| Fala digitada: pedidos de fala pela metade, por rodada de 3 falas | 2 a 3 | **0** |
| Leitura por passada, fala digitada, cena já vista | 101 / 155 ms | **51 / 92 ms** |
| Leitura por passada, fala digitada, primeira vez da cena | 101 / 158 ms | 95 / 148 ms |
| Legenda trocando, cena já vista | 31 / 272 ms | 30 / 141 ms |
| Troca de páginas, primeira vez | 117 / 1.489 ms | 112 / 1.535 ms |
| Carga dos modelos ao abrir | 1.764 ms | 1.475 ms |

(1) Medido com uma parte da bancada que não está neste repositório.

- Na fala digitada, as faixas das duas versões se cruzam: leia como "igual ou um pouco menor". O ganho claro é não traduzir a fala pela metade.
- Na primeira vez que uma cena aparece, a leitura quase não melhorou.
- Desenho das legendas, só na 8.0, uma rodada: 20 legendas novas em tela cheia em 7,4 ms; trocar 1 de 20 em 0,8 ms.

### Processador

Em % de um núcleo, mediana / p95, tela de 1920x1080.

| Cenário | 7.0 | 8.0 |
|---|---|---|
| Tela parada | 0,5 / 1,0 | 0,0 / 1,6 |
| Fundo em movimento, idioma fixo em inglês, depois dos 6 s iniciais | 12,7 / 15,4 | **7,0 / 9,2** |
| Fundo em movimento, idioma automático, depois dos 6 s iniciais | 12,4 / 14,0 | **7,7 / 10,9** |
| Fundo em movimento, idioma automático, **6 s iniciais** | 15,1 | **20,2, pior** |

### Memória

Processo de teste, tela de 1280x720.

| Momento | 7.0 | 8.0 |
|---|---|---|
| Memória comum, depois da carga | 1.940 MB | 1.609 MB (-17%) |
| Memória comum, no fim do teste | 1.912 MB | **2.134 MB (+12%), pior** |
| Memória comum, maior pico | 3.861 MB | 2.827 MB (-27%) |
| Placa de vídeo, depois da carga | 1.080 MB | 850 MB (-21%) |
| Placa de vídeo, no fim do teste | 1.089 MB | **1.276 MB (+17%), pior** |
| Com a tradução desligada há mais de 5 minutos | 1.907 MB; vídeo 1.089 MB | 1.515 MB; vídeo 491 MB |

Em uma rodada com mais 15 s de calma no fim, a memória comum da 8.0 chegou a 2.266 MB (+19%).

As tabelas são do código de pouco antes do último acerto de memória do motor. Duas rodadas repetidas no código final deram o mesmo quadro: fala digitada em cena já vista, 102 para 57 ms; memória comum no fim, 1.912 para 2.141 MB; vídeo no fim, 1.089 para 1.276 MB. A última linha da tabela vem de uma rodada só, da equipe do motor.

### O que piorou

1. **Memória no fim do uso.** É o preço da leitura rápida: até 3 cópias do reconhecedor ficam prontas na placa de vídeo.
2. **Processador nos primeiros 6 s de fundo em movimento, com o idioma automático.** A causa não foi provada. A suspeita são os modelos das outras escritas. Depois desse começo, a 8.0 gasta menos.
3. **As detecções mais lentas da fala digitada:** p95 de 38 a 54 ms para 83 a 108 ms. Não atrasou a legenda completa.

### IA com contexto

**A primeira legenda não muda** (na 8.0; a legenda rápida, de depois, mudou isso). No ciclo simulado, com a IA desligada, fora do ar, com defeito, muda ou recusada, as legendas saíram idênticas e no mesmo tempo, dentro da variação do teste.

**Prova de qualidade.** 120 falas inventadas em japonês, inglês, chinês e coreano, passadas pelo mesmo código do programa, com o modelo padrão (Hy-MT3 1.8B). 78 delas foram escritas para depender do contexto. "Serve" quer dizer que o juiz não a considerou errada.

| Rodada | Servem antes | Servem depois | Melhores / iguais / piores |
|---|---|---|---|
| Falas anteriores com a tradução certa | 59 | 100 | 48 a 50 / 67 a 68 / 3 a 4 |
| Falas anteriores com a legenda que o programa mostrou | 59 | 99 | 47 a 50 / 67 a 70 / 3 a 4 |
| Sem saber quem fala | 59 | 89 a 90 | 37 a 40 / 77 a 79 / 3 a 4 |

Como ler:

- **Os juízes são agentes de IA, não pessoas.** Foram duas leituras separadas: o sentido no contexto e a de um jogador brasileiro. As faixas mostram a diferença entre elas e o que não deu para fixar. Nenhum falante nativo de japonês, chinês ou coreano conferiu.
- O julgamento não foi totalmente às cegas: na última rodada, os juízes viam qual texto era o da IA. Até 5 casos por rodada estavam no limite e poderiam ir para o outro lado.
- Na bancada que escolheu o modelo, com outra rodada de julgamento, as 42 falas comuns quase não mudaram: serviam 36 antes e 37 depois. **Em um jogo de verdade o ganho deve ser menor.** Isso não foi medido.
- Na segunda rodada, quase todas as legendas anteriores vieram do próprio modelo, e não do Google.
- As regras de quando pedir e quando trocar foram escolhidas olhando estas mesmas 120 falas.

O que piorou, com exemplos:

| Antes | Depois | |
|---|---|---|
| Você gosta de doces? | Você gosta de chuva? | errada, nas três rodadas |
| Arashi partiu antes do amanhecer. | O Rai foi embora antes do amanhecer. | errada: trocou um nome da lista |
| Para onde devemos levar você? | Para onde vamos recebê-la? | errada |
| Por favor, vá em frente e eu lhe mostrarei o caminho. | Por favor, entre primeiro, eu vou te guiar. | leve |

**Tempo e custo, na RX 6600:**

| Medida | Hy-MT3 1.8B (padrão) | Index-Translate 2B |
|---|---|---|
| Por fala, na prova: mediana / p95 | 208 a 230 / 266 a 316 ms | não medido nesse caminho |
| Por fala, uma sessão curta com o servidor de verdade (6 falas) | 185 ms, maior 296 ms | 221 ms, maior 312 ms |
| Memória da placa de vídeo | 1,58 GB | 1,39 GB |

Com a placa ocupada por outros programas, falas longas passaram de 1 segundo, e aí a primeira legenda fica. Até ficar pronto, o servidor levou de 6 a 38 s nas partidas medidas.

### Não testado na 8.0

- Jogo de verdade, tela real e uso por horas. A captura nova, que espera o quadro do Windows, só rodou com uma tela de mentira.
- Cenários na tela (`.\testar.ps1 -Tela`): não foram rodados nesta versão. Os resultados de `evidencias/` com janela de teste são de versões anteriores.
- O `.exe` publicado da 8.0.
- O download da IA pela internet dentro do programa: só com um site de mentira e pela opção **Já tenho os arquivos**.
- Um servidor próprio de verdade.
- Quanto a IA tira de quadros por segundo do jogo.
- Windows 11, placas NVIDIA e Intel, mais de um monitor, escala real de 125% e 150%.
- DeepL (não há chave).
- Dicas, listas abertas, mouse e teclado de verdade na interface nova.

## Versão 7.0 — 17/12/2026

Medido com quadros simulados na memória, na mesma máquina da 6.1, com o Roblox Studio aberto. **O programa publicado ainda não foi usado num jogo real nesta versão.**

| Medida | Antes | 7.0 |
|---|---|---|
| CPU com a tela parada | 11,6% de um núcleo | 0 a 0,3% |
| CPU com fundo animado, idioma automático | 274,8% | 50 a 70% |
| CPU com fundo animado, idioma fixo em inglês | não medido | 29 a 33% |
| 3 falas digitadas: pedidos ao tradutor | 22 | 5 a 7 |
| Da última letra até a legenda completa (mediana) | 652 ms | 530 a 670 ms na maioria; 785 e 1049 ms em duas rodadas |
| Legenda trocando (mediana) | 245 ms | 120 a 230 ms |

As faixas são de rodadas diferentes: o tempo oscila com o que mais estiver usando a placa de vídeo.

A precisão da leitura não mudou: páginas limpas 89,4% (modelo médio) e 89,3% (pequeno).

| Verificação | Resultado |
|---|---|
| Lógica (`.\testar.ps1`) | 53 de 53 |
| Ciclo simulado (`.\testar.ps1 -Simulado`) | 7 de 7 cenários |
| Janelas abertas fora da área visível (`--janelas`) | 5 de 5 |
| Todas as janelas desenhadas em claro e escuro (`--render`) | conferidas por imagem |

Defeito encontrado nos próprios testes: criar `App.App` num teste faz o WPF chamar `OnStartup` sozinho, o que abria a janela real na tela. Os testes agora usam `QuietApp`, que só carrega os estilos e interrompe tudo se uma janela aparecer.

### Na tela, com o programa publicado — 17/12/2026

Feito com autorização, no monitor do usuário, com `dist\TelaTradutor.exe` e um jogo de mentira (`TelaTradutor.Tests.exe --jogo`: cena com movimento e falas em japonês escritas letra a letra).

| O que foi feito | Resultado |
|---|---|
| Ligar e desligar pelo botão, pela barra compacta e por Ctrl+Alt+T | funciona |
| Ctrl+Alt+H e Ctrl+Alt+M com o jogo em primeiro plano | funciona, o jogo continua com o foco |
| Barra compacta: os três botões, arrastar por cima do jogo, lembrar a posição, fechar pela barra de tarefas | funciona, o jogo continua com o foco |
| Modos Janela e Região (marcar arrastando) | funciona; na região, só a fala de dentro foi traduzida |
| Histórico com busca, as seis páginas de configurações, tema escuro salvo entre aberturas | funciona |

Corrigido depois desse teste:

- A lista de janelas abertas ficava mais larga que a caixa e ganhava uma barra de rolagem horizontal. Agora tem a mesma largura, e títulos longos terminam em reticências.
- Com a barra compacta cobrindo metade de uma palavra, o programa traduzia só o pedaço visível ("する" de "セーブする"). Agora ele espera a palavra ficar inteira. Frases compridas continuam sendo traduzidas com o que dá para ver.
- As animações da barra compacta contavam como mudança na tela.
- O título dizia "Traduzindo a tela" também nos modos Janela e Região.

Não testado: jogo de verdade (só o de mentira) e a aparência das legendas na tela, porque elas ficam fora de qualquer captura; o programa informou que foram exibidas.

## Teste na tela com o programa publicado — 02/12/2026

Feito com autorização, no monitor do usuário, com `dist\TelaTradutor.exe`.

- **Cenários de integração** (`.\testar.ps1 -Tela`): 13 aprovados, 0 reprovados. Resultado completo em `docs/evidencias/resultado-integracao.txt`. Da mudança na tela até a legenda: mediana 129 ms, p95 1,1 s. A primeira tradução completa das imagens em japonês levou 2,4 a 3,5 s; na execução anterior foi 1,1 a 1,9 s. A diferença vem do tradutor on-line, não da leitura.
- **Programa aberto de verdade**: o botão ligar/desligar responde ao clique do mouse, inclusive com outra janela na frente. O botão Diagnóstico abre a janela. Um texto em inglês no Bloco de Notas foi traduzido certo e posicionado.
- **Linhas não exibidas no Diagnóstico**: 23 de 68 foram rejeitadas, todas com motivo correto. São títulos de janela e nomes da barra de tarefas, em que a tradução sai igual ao original, e um "20" lido com 46% de confiança.
- Um falso alarme: os cliques da ferramenta de automação usada no teste não chegavam à janela. Com cliques reais do sistema o botão funciona, então não houve mudança no código.

## Otimização — 01/12/2026

Tudo medido fora da tela (imagens e quadros simulados); nenhuma janela foi aberta no monitor. Mesma máquina da versão 6.0.

| Medida | Antes | Agora |
|---|---|---|
| Ler 45 linhas (página de teste, placa de vídeo) | 1,72 s | **cerca de 0,9 s** |
| Detecção na tela cheia limpa | 484 ms | **200 ms** |
| Detecção numa faixa de 256 px (legenda) | 98 ms | **43 ms** |
| Páginas degradadas: tempo por página | 880 ms | **608 ms** |
| Páginas degradadas: acerto médio | 80,2% | **80,0%** (uma linha de JPEG extremo a menos; japonês borrado melhorou) |
| Grade da tela de nome (gabarito de 87) | 82 certas, 2 erradas | **83 certas, 0 erradas** |
| Atraso até a nova legenda (ciclo ao vivo simulado) | — | mediana **201 ms**, máximo 387 ms |
| Do "Ligar" até as primeiras legendas (motor novo) | cerca de 2,4 s | **cerca de 0,4 a 0,6 s**: a carga (1,5 a 1,7 s) agora roda ao abrir a janela |
| Primeira leitura da tela de nome, já ligado | 2,9 s | **1,8 s** (outras escritas aquecidas; 3 recortes só nas casas duvidosas) |
| Tela de nome: cada passo do cursor, da mudança até exibir (p50) | 1,65 s | **cerca de 0,15 s** |
| Tela de nome: leitura por passo do cursor (p50, contando a grade) | 1,5 s | **cerca de 0,1 s** (1 ou 2 casas lidas em vez de 88) |
| Testes de lógica | 43 | **45 de 45** |

O que mudou:

- **Lotes de leitura** por faixa de largura com orçamento de pixels; na placa de vídeo o lote é completado só até a próxima potência de 2.
- **Passada suavizada da detecção** só quando a imagem tem granulado de verdade (medida de ruído: imagens limpas ficam abaixo de 1,5; com granulado, perto de 19). Em tela limpa essa passada dobrava o tempo sem ganho.
- **Colunas verticais** lidas no mesmo lote das linhas.
- **Grade de kana**: correção pela tabela (consoante pela linha, vogal pela coluna) corrigiu "ご" e "ず".
- **Corte de confiança 0,70** em vez de 0,55, escolhido com o gabarito (`OcrBench --conf`): abaixo de 0,70 nenhuma das 47 linhas lidas estava certa, em nenhuma escrita. Na foto de placas sumiram traduções de lixo como "rotuubkilot" e "HCH". Preferências antigas com o padrão 0,55 migram sozinhas; um valor escolhido pelo usuário fica.
- **Japonês lido com ideogramas chineses** (勉強 → 勉强, 冒険 → 冒换, 東京都 → 東京邮): quando a linha tem kana e algum ideograma fora do Shift-JIS, a mesma saída do modelo é decodificada de novo só com caracteres japoneses, sem rodar o modelo outra vez.
- **Texto limpo antes de traduzir**: letras de largura dupla, espaços entre letras japonesas e parênteses sem par.
- **Carga ao abrir o programa**: os modelos são carregados e aquecidos em segundo plano assim que a janela aparece (tudo local; nada vai para a internet). Se o usuário ligar antes de terminar, a sessão espera essa carga em vez de repeti-la. O aquecimento agora inclui os modelos coreano, eslavo e árabe, que antes carregavam na primeira linha duvidosa (cerca de 430 ms a mais na primeira leitura).
- **Cursor andando numa grade**: uma mudança de 1% da tela fazia reler a tela inteira. As casas da grade se tocam por 1 px, e a faixa de releitura crescia de vizinha em vizinha até cobrir tudo. Agora a faixa só cresce quando a mudança chega à metade central da altura da linha. Além disso, uma casa de grade com os mesmos pixels do quadro anterior continua valendo, mesmo dentro da faixa; só a casa que o cursor deixou e a que ele alcançou são lidas de novo. Também há um cache das leituras de cada casa pelos pixels do desenho da letra. O tempo da grade também passou a contar em "Reconhecimento" no diagnóstico (antes ficava de fora).
- **Grade lida em duas etapas**: primeiro a casa inteira; os dois recortes centrados na letra só nas casas com leitura abaixo de 0,95 (17 de 88 na tela de nome). Mesmo acerto (83/87, nenhuma errada).
- **Testes do ciclo ao vivo sem tela** (`.\testar.ps1 -Simulado`): legenda trocando com textos fixos, cursor andando na tela de nome e troca rápida de páginas, com tradutor falso.

Testado e descartado (piorou ou não ganhou): votar com a imagem invertida, modelo de leitura pequeno, faixas de largura mais finas, juntar larguras diferentes no mesmo lote, 2 recortes na grade, lotes acima de 16, reler linhas fracas de uma cópia suavizada.

Ainda faltam na grade: "ぃ", "ー", "・" e "ゔ". Por quê: "ゔ" não existe no dicionário do modelo; o ponto "・" é pequeno demais para o detector; "ー" e "ぃ" isolados são lidos com confiança baixa (0,1 a 0,3) mesmo em recortes nítidos. Testado e descartado: recortes mais justos para letras pequenas (nenhuma casa a mais). Imagens em JPEG muito comprimido continuam ruins (41%).

## Tela de digitar nome — 30/11/2026

Captura enviada pelo usuário: grade de 89 letras e o nome "キミ".

| Medida | Antes | Agora |
|---|---|---|
| Casas lidas certas (gabarito de 87) | nenhuma: colunas lidas como frases ("あかさたなはまやら") | **82** |
| Nome | "キ三" | **"キミ" → "Você (kimi)"** |
| Letras com selo de leitura na tela | — | 81, nenhuma fora da casa |

Erros que restam: "ご" lido como "で" e "ず" como "す" (o sinal ゛ some), e "ー", "・" e "ゔ" não lidos. O ícone de voltar, antes lido como "つ", agora é recusado como possível ícone.

Etapas medidas no gabarito: dividir colunas em partes iguais deu 71/87; malha comum à grade inteira e confiança medida só entre kana, 71/87 com mais casas encontradas; votação em 3 recortes e tamanho da letra para achar as pequenas (っ, ゃ), 80; aceitar a melhor leitura confiável, 82.

Cenários na tela: os 14 aprovados, incluindo o novo "tela de digitar nome" (ao vivo, com tradução real). Nesta rodada outro TelaTradutor do usuário estava aberto e dividindo a placa de vídeo; por isso a troca de legenda de vídeo mediu 1,2 s (0,6 s na rodada anterior, sem o outro programa).

Testes de lógica: **43 de 43**.

## Versão 6.1 — 30/11/2026 (noite)

Mudanças: leitura mais forte em imagens ruins, frases de várias linhas traduzidas juntas, somente tradutores gratuitos (com reserva automática), interface nova creme e laranja com mascote animado.

| Teste | Situação |
|---|---|
| Testes de lógica | **38 de 38 aprovados** |
| Comparação de leitura em páginas degradadas | 73,4% → **80,1%** (tabela em [ARQUITETURA.md](ARQUITETURA.md)) |
| Cenários na tela (os 13 da 6.0 + reserva gratuita) | **13 de 14 aprovados** |
| Tela densa com fotos reais de placas | **Abaixo da meta**: 51 de 54 traduções exibidas (94%; a meta é 95%) |
| Reserva MyMemory com o principal fora do ar | Aprovado: traduziu as 5 frases de verdade |
| `.exe` final: abrir, permissão, ligar, legendas, configurações, desligar, fechar | Aprovado sobre a janela de teste |
| Interface desenhada fora da tela (estados e abas) | Conferida em imagens daquela versão, já substituídas |

**Tela densa:** o detector novo acha mais texto na mesma imagem (104 linhas contra 69). Por isso há mais legendas no total (51 contra 47), mas 3 frases de uma placa pequena e lotada não cabem perto do original. Elas aparecem no diagnóstico como "Sem espaço".

**Custo da leitura melhor:** a troca de legenda de vídeo passou de cerca de 0,3 s para cerca de 0,6 s (mediana 625 ms, máximo 891 ms). A memória reservada foi de cerca de 1,4 GB para cerca de 1,9 GB; a memória em uso fica entre 500 e 600 MB. CPU entre 5% e 9%.

**Não testado nesta versão:** DeepL Free (não há chave), escala real de 125%/150%, vários monitores, Windows 11, computador sem placa de vídeo.

---

## Versão 6.0 — 30/11/2026

Máquina: Windows 10 Pro 19045, Ryzen 5 5500, Radeon RX 6600, 16 GB, um monitor 1920x1080 a 100%.

Os resultados abaixo são do código final. A execução completa está em [resultado-integracao.txt](evidencias/resultado-integracao.txt).

## Resultado

| Teste | Situação |
|---|---|
| Testes de lógica | **31 de 31 aprovados** |
| Captura DXGI x GDI | Aprovado (0% de amostras diferentes) |
| Camada fora da captura e transparente ao clique | Aprovado |
| A. Textos em inglês (tradução real) | Aprovado |
| B. Imagens japonesas e outras escritas (tradução real) | Aprovado |
| B. Fotos reais de placas japonesas, tela densa | Aprovado: 47 de 48 traduções exibidas |
| C. Legendas que mudam sobre fundo em movimento | Aprovado |
| D. Aplicativo gráfico animado | Aprovado |
| E. Conteúdo ampliado 125% e 150% | Aprovado (ampliação simulada) |
| F. 100 textos na tela | Aprovado: 100 de 100 exibidos |
| G. Mudanças rápidas de página | Aprovado |
| H. Ligar e desligar 25 vezes | Aprovado: memória e handles estáveis |
| Texto coberto pela metade por outra janela | Aprovado |
| Tela inteira (tradutor falso, nada enviado) | Aprovado |
| `.exe`: abrir, permissão, ligar, desligar, atalho, configurações, diagnóstico, região, fechar | Aprovado sobre a janela de teste |

Os cenários com janela de teste usam conteúdo desenhado pelo próprio teste. Os cenários C, D, F, G e tela inteira usam um tradutor falso, para medir o programa sem depender da rede.

## Cobertura (cenário B)

| Página | Textos localizados | Com legenda | Primeira tradução completa |
|---|---|---|---|
| Interface japonesa (12 a 40 px, claro e escuro) | 16/16 | 16/16 | 964 ms |
| Japonês sobre arte, com contorno e balão | 6/6 | 6/6 | 436 ms |
| Japonês vertical | 5/5 | 5/5 | 840 ms |
| Latim (11 a 26 px) | 22/22 | 21/22 | 1088 ms |
| Chinês, coreano, russo, árabe | 8/8 | 8/8 | 2638 ms |

O texto sem legenda foi "GAME OVER": o serviço devolveu a mesma expressão, e o diagnóstico registra isso.

**Tela densa com fotos reais:** 69 linhas lidas, 48 traduções, 47 exibidas. Em placas com letras estilizadas, desenhadas ou muito pequenas, a leitura erra e a tradução sai estranha. Os 100% das páginas de teste não valem para fotos.

**Tela inteira:** 55 trechos, 45 exibidos, 10 rejeitados com motivo; nenhuma legenda relida pelo OCR, nenhuma sobreposta, nenhuma longe do original.

## Latência (todos os cenários)

| Etapa | Mediana | p95 |
|---|---|---|
| Captura | 4 ms | 62 ms |
| Detecção | 56 ms | 63 ms |
| Reconhecimento | quase zero (cache) | 444 ms |
| Tradução (por lote) | quase zero (tradutor falso) | 611 ms |
| Posicionamento | menos de 1 ms | 5 ms |
| Da mudança até exibir | 61 ms | 523 ms |

As medianas de reconhecimento e tradução são baixas porque boa parte vem de cache ou do tradutor falso. Para a experiência com texto novo e tradução real, use os tempos da tabela de cobertura: de 0,4 a 2,6 s.

## Consumo

| Medida | Valor |
|---|---|
| CPU durante legendas de vídeo | 4,5% (12 threads) |
| CPU com a tela inteira | 5,7% |
| Memória residente em uso | cerca de 500 MB |
| Memória comprometida com GPU | cerca de 1,4 GB |
| Memória comprometida só com CPU | cerca de 340 MB (OCR isolado) |
| Atualização da legenda de vídeo | mediana 312 ms, máximo 407 ms |

A memória comprometida com GPU é alta: o DirectML reserva espaço para cada formato de imagem. Começou em 2,5 GB e foi reduzida.

## Erros encontrados e corrigidos

| Problema | Correção |
|---|---|
| DirectML falhava e o OCR caía para CPU | Carregar a DLL empacotada, não a do Windows |
| Coreano e russo saíam vazios; árabe invertido | Confiança sem contar espaços; reordenação do árabe |
| WPF transparente não podia ser excluído da captura | Camada Win32 com cor-chave |
| Primeiro quadro do DXGI podia vir preto | GDI até chegar um quadro real |
| Frases independentes fundidas numa legenda enorme | Agrupamento mais restrito |
| 2,5 GB de memória | Detector menor, aquecimento enxuto, modelos extras na CPU |
| 19% das traduções sem espaço em tela densa | Mais posições candidatas e segunda tentativa (2% agora) |
| Original transparecia atrás da legenda | Opacidade padrão 100% |
| Textos cortados na interface | Larguras e quebra de linha |
| Janelas do próprio programa contavam como "sem exibir" | Deixam de contar |
| Modo janela podia passar a ler outra janela do mesmo aplicativo | Só troca quando há uma única janela candidata |
| Duas traduções vazias sem motivo (visto uma vez) | Pede de novo; na terceira, mostra o motivo |
| Janela de teste não desenhava fundo nem animação | Defeito do teste, corrigido |

Sobre as traduções vazias: o caso não se repetiu. A causa provável é o serviço gratuito ter devolvido resposta vazia; isso não foi comprovado.

## Não testado

- Escala real do Windows em 125% e 150%.
- Mais de um monitor.
- Windows 11.
- Jogos comerciais, vídeos de sites e tela cheia exclusiva.
- DeepL, Azure e Google Cloud (não havia chaves).
- Uso contínuo por horas.
- Computador sem placa de vídeo (apenas o OCR em CPU foi medido).

## Limitações conhecidas

- Frases curtas em linhas seguidas, sem pontuação, ainda podem ser unidas numa legenda.
- Texto muito denso fica legível, mas apertado.
- Em modo janela, mover a janela para outro monitor exige desligar e ligar.
- Tela cheia exclusiva e conteúdo protegido não são capturados; HDR usa a captura GDI.
- Um caractere isolado é traduzido sem contexto e marcado com "(?)".
- Sem tradução offline e sem download de modelos de outros idiomas pelo programa.

## Repetir os testes

```powershell
.\testar.ps1
```

```powershell
.\testar.ps1 -Simulado
```

```powershell
.\testar.ps1 -Tela
```

```powershell
.\testar.ps1 -Tela -Cenarios telainteira
```

O cenário `telainteira` lê a sua tela localmente e não envia nada. O cenário `grade` precisa de uma imagem em `.tools\imagens\grade-japonesa.png`.
