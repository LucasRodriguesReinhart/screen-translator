# Tela Tradutor

Lê o que está na tela, traduz e põe a tradução **no lugar do texto original**, como se a página já tivesse sido escrita em português. Para quem lê livros, quadrinhos, artigos e jogos em outra língua. Funciona sem internet, sem cadastro e sem custo.

Há duas versões: para **computador** (Windows) e para **celular** (Android).

| A página original | Com o Tela Tradutor |
|---|---|
| ![Página de livro em inglês](docs/evidencias/leitura-antes.png) | ![A mesma página em português, com o mesmo papel e a mesma letra](docs/evidencias/leitura-depois.png) |

| O manhwa original | Com o Tela Tradutor |
|---|---|
| ![Página com balões rosa, azul e branco e um grito vermelho, em inglês](docs/evidencias/manhwa-antes.jpg) | ![A mesma página em português, com as cores e o tipo de letra de cada balão](docs/evidencias/manhwa-depois.jpg) |

| Os posts originais | Com o Tela Tradutor |
|---|---|
| ![Lista de posts com títulos em inglês](docs/evidencias/post-antes.jpg) | ![A mesma lista em português](docs/evidencias/post-depois.jpg) |

As páginas destas imagens foram feitas para testar o programa, com textos inventados.

**O que ainda não foi testado:** a versão de celular foi usada em um celular de verdade, por uma pessoa, e aprovada; as outras provas dela são em aparelhos virtuais (Android 8, 12 e 16). A de computador foi usada em um PC com placa de vídeo na 9.1, e estava lenta: a 9.2 foi feita para isso, mas ainda não foi medida em um PC assim. Nada foi medido em um jogo. Detalhes no [relatório de testes](docs/RELATORIO_DE_TESTES.md).

## O que as duas versões fazem

- **Tradução na hora, no próprio aparelho.** Nenhum texto sai dele. O tradutor do inglês para o português é nosso: parte do modelo do Firefox, da Mozilla, e seguiu treinando em falas de quadrinhos, manchetes e português do Brasil. Os outros idiomas usam os modelos da Mozilla.
- **No lugar do original.** A tradução copia o fundo, a cor, o contorno, o peso, o alinhamento e o tamanho da letra do texto que substitui.
- **Leitor.** Abre livros (EPUB), textos, páginas da web salvas e fotos de página, e mostra tudo traduzido como um livro: letra e folha ajustáveis, capítulos, voz, o original ao tocar no parágrafo, e continua de onde você parou.
- **Português do Brasil.** "Você" e não "tu", "tela" e não "ecrã".
- **Aprende com você.** Corrija uma tradução ruim, e o mesmo texto passa a sair do seu jeito. Se você permitir, o aparelho guarda também um caderno de treino, que só sai dele se você mesmo enviar o arquivo.
- **18 idiomas:** português, inglês, espanhol, francês, alemão, italiano, holandês, polonês, turco, vietnamita, indonésio, russo, ucraniano, árabe, híndi, japonês, chinês e coreano. O inglês já vem junto. Cada um dos outros é baixado uma vez, na primeira vez que aparece (de 13 a 60 MB).
- **Tema claro e escuro.**

O que ler na tela depende da escrita: a versão de computador não lê híndi na tela, e a de celular lê as letras latinas, o japonês, o chinês e o coreano. No Leitor, textos e livros funcionam em todos.

## No celular

![Traduzir, Leitor, um livro aberto e o menu do botão](docs/evidencias/celular.png)

1. Abra a última execução aprovada de [Android](../../actions/workflows/android.yml), já conectado à sua conta do GitHub, e baixe `TelaTradutor-celular.apk` no fim da página (45 MB). Abra o arquivo no aparelho e permita a instalação quando o Android perguntar. Precisa do Android 8 ou mais novo. Se o aparelho recusar, use `TelaTradutor-qualquer-aparelho.apk`. Para atualizar, instale por cima. Se o Android disser que há um conflito, desinstale a versão antiga antes: isso apaga o histórico e as leituras guardadas.
2. Em **Traduzir**, toque em **Ligar**. Na primeira vez ele explica as duas permissões que o Android pede: aparecer sobre os outros aplicativos e ler a tela.
3. Abra o que quiser ler. Quando a tela para, a tradução entra no lugar do texto. Ao rolar, ela sai na hora e volta no lugar novo.

- **O botão flutuante:** um toque mostra o original e, no seguinte, volta a tradução. Segure para abrir o menu. Arraste para mudar de lugar.
- **Ao tocar:** se preferir, ele só traduz quando você toca no botão.
- **Outras formas:** tirar ou escolher uma foto, escrever, compartilhar um texto ou livro com o aplicativo, ou selecionar um trecho em qualquer aplicativo e tocar em **Traduzir**.
- **Corrigir:** no Histórico, toque na tradução e em **Corrigir**; no Leitor, segure o parágrafo.
- **Atalho:** dá para pôr o botão **Tradução da tela** na barra que desce do alto.

**A página escurece um pouco.** Do Android 12 em diante, uma janela que deixa o toque passar não pode ser opaca. Por isso o aplicativo iguala o tom da página inteira, e a tradução não aparece como uma mancha. Para ter a cor exata, ligue **Cores exatas** nos Ajustes: é um serviço de acessibilidade que só desenha a tradução e percebe quando algo rola.

**Não há versão para iPhone.** O iOS não deixa um aplicativo desenhar sobre os outros.

## No computador

1. Abra a última execução aprovada de [Windows](../../actions/workflows/windows.yml), já conectado à sua conta do GitHub, e baixe `TelaTradutor-computador` no fim da página. Descompacte e abra `TelaTradutor.exe`: não precisa instalar. O programa ainda não tem assinatura digital, então o Windows avisa na primeira vez: clique em **Mais informações** e em **Executar assim mesmo**. Ele grava os modelos em `%LOCALAPPDATA%\TelaTradutor`.
2. Em **Traduzir**, escolha o que ler: a **Tela** inteira, uma **Janela** ou uma **Região** marcada com o mouse.
3. Clique em **Ligar** ou aperte `Ctrl+Alt+T`.

![Página Traduzir](docs/evidencias/interface-traduzir.png)

| Atalho | O que faz |
|---|---|
| `Ctrl+Alt+T` | Liga ou desliga a tradução |
| `Ctrl+Alt+H` | Esconde ou mostra as legendas, para conferir o original |
| `Ctrl+Alt+M` | Troca a janela pela barra compacta e volta |

A barra compacta fica por cima e não tira o foco do que você está usando. Em jogos, use **janela sem bordas**: tela cheia exclusiva e vídeos protegidos podem aparecer pretos para o programa.

![Barra compacta](docs/evidencias/interface-compacta.png)

O **Leitor** tem uma página própria:

![Um livro aberto no Leitor](docs/evidencias/interface-leitor.png)

### O que há de novo na 9.2

Uma versão de velocidade. O tradutor é o mesmo da 9.1.

- **Rolar a página não começa tudo de novo.** A tradução anda junto com o texto, e o programa lê só a parte que acabou de entrar na tela.
- **A tradução aparece aos poucos,** do meio da tela para fora, em vez de esperar a página inteira ser lida.
- **Um leitor de texto mais leve** no modo **Automático**, cerca de quatro vezes mais rápido no processador. O anterior continua em **Ajustes**, no modo **Precisão**, para imagem borrada e letra muito miúda.
- **Não espera a placa de vídeo.** Quando ela está ocupada com o navegador ou com um jogo, o processador faz a leitura.
- **Lê melhor o que é curto:** uma palavra sozinha numa tela de cor lisa, um nome japonês de duas letras, um balão cortado na beira da página.

### O que há de novo na 9.1

- **Tradução melhor do inglês**, com um tradutor treinado para fala de quadrinho, manchete e título de post.
- **Balões inteiros e no lugar certo:** as linhas de um balão viram uma fala só, os gritos inclinados saem inteiros, e a letra imita a de quadrinho.
- **Títulos, botões e textos curtos** em outra língua não ficam mais de fora.
- **Corrigir ensina o programa**, e o caderno de treino é opcional.
- **Termos de uso e política de privacidade**, curtos e em português comum.
- **Ícone novo.**
- **Aviso** quando o programa da frente proíbe a captura.

### O que há de novo na 9.0

- **Tradutor no próprio computador**, ligado de fábrica. Uma página de livro de 10 parágrafos leva cerca de 0,1 segundo. Google e DeepL continuam disponíveis, só se você escolher.
- **No lugar do original:** antes, a tradução era uma legenda por cima.
- **Leitor** de livros, textos e fotos.
- **Visual novo**, em azul, branco e laranja, com tema claro e escuro, e animações com mola.
- **Menos memória** na leitura da tela.

![Tema escuro](docs/evidencias/interface-noite.png)

### Nomes e contexto

![Página Nomes e contexto](docs/evidencias/interface-nomes.png)

- **No original / Na tradução:** o nome como aparece na tela e como você quer ler.
- **Quem é:** ele ou ela. Pode mudar, por exemplo, "obrigado" e "obrigada".
- **Também é palavra comum:** marque nomes como Hikari, que também quer dizer luz.
- **Sugestões:** nomes que apareceram várias vezes. Guarde ou dispense.

O programa tenta manter os nomes iguais, mas o tradutor às vezes perde um deles. Dentro de uma frase, os nomes valem com o tradutor do computador e com o Google. Com DeepL e MyMemory, o programa só acerta o nome quando ele é o texto inteiro ou quando reconhece a grafia na resposta.

### IA local, experimental

É outra coisa: um modelo de conversa, opcional, que você instala à parte. O tradutor que vem ligado não precisa dela. As medidas desta seção são da versão 8, com o Google como tradutor; com o do computador, que responde quase na hora, a IA só entra depois, para corrigir falas que dependem da conversa.

**O que faz.** A IA lê a fala junto com as duas anteriores para acertar quem fala, ele ou ela, você ou vocês, palavras de dois sentidos. Se responde antes do serviço de tradução, a legenda já aparece com o texto dela. Se responde até 1,5 segundo depois e há uma fala anterior ou "ele" ou "ela" marcado, entra no lugar da que estava, uma vez só. Se demorar mais, falhar ou faltar memória, fica a do serviço.

**Legenda rápida.** Com ela ligada, a IA traduz também as falas que não dependem da conversa, e quem responder primeiro mostra a legenda. A da IA fica: a do serviço não a troca depois. Menus, botões, perguntas como "Deseja sair?" e parte dos avisos continuam só com o serviço quando ninguém os diz. Vem ligada junto com a IA local e precisa da placa de vídeo livre. Com servidor próprio, começa desligada. A chave fica em **Nomes e contexto**.

- **Tempo:** em 32 falas inventadas, com a IA e o Google de verdade e a tela simulada, a primeira legenda levou de 0,4 a 0,5 segundo. A resposta do Google levou cerca de 1,7 segundo em japonês e 0,6 em inglês. São medianas de duas rodadas, com falas diferentes. Com um jogo ocupando a placa de vídeo, a IA demora mais; quanto, não foi medido.
- **Por que a do serviço não corrige:** em 94 falas comuns, trocar sempre deixava o mesmo número de legendas boas (80) e mudava 81 delas na tela. Nas que dependem da conversa, as boas caíam de 64 para 22 em 78.
- **O preço:** palavra errada da IA continua na tela mesmo quando o serviço acertaria. Foi assim em 8 das 72 falas da prova mais nova: uma chave inglesa virou "chave de fenda". Nas 16 falas da última medida, foram 3, todas em japonês: um poço virou "fonte", um farol virou "lanterna" e um sótão virou "porão". Se a palavra certa importa mais que a pressa, desligue a chave. No **Histórico**, **Traduzir de novo** mostra primeiro a do serviço, que a da IA escondeu; você também pode corrigir a legenda ali.
- **Falas que ainda esperam o serviço:** as sem ponto final e sem o nome de quem fala, quando parecem menu; muitas com números; as muito curtas ("Corra!"); e a primeira da sessão em letras latinas, se não for inglês certo.
- **Aviso, dica ou descrição de item escritos como frase** ("Novo golpe aprendido!") passam por fala em cerca de metade das vezes. Aí a legenda é a da IA, que não foi feita para isso.

**Como ligar.** Em **Nomes e contexto**, ligue **Usar o contexto da conversa** e clique em **Baixar e instalar**. Para apagar tudo, clique em **Remover**.

![A chave da IA e o botão de instalar](docs/evidencias/interface-ia.png)

**O que custa**

- Nada em dinheiro.
- Um download de 1,4 GB.
- Cerca de 1,6 GB da memória da placa de vídeo enquanto está em uso. Ela só carrega com 2,4 GB livres, sai se a placa encher e descansa depois de 10 minutos sem falas.
- Pode reduzir os quadros por segundo do jogo. Isso não foi medido.
- Com a **Legenda rápida**, ela trabalha em quase toda fala. Em um jogo sem ponto final e sem nome de quem fala, vai de nenhum pedido a quase um por fala.
- Precisa de placa de vídeo com Vulkan. Só foi testada na RX 6600, onde cada fala levou de 0,2 a 0,5 segundo na maioria das vezes; com a placa ocupada, demora mais.

**O que esperar**

- Funciona só de japonês, inglês, chinês e coreano para português do Brasil.
- Ela ajuda quando a frase depende da conversa. Em falas comuns, erra tanto quanto o Google, em falas diferentes: em 72, cada um acertou 61.
- Ela também erra. Em um teste com 120 falas inventadas, a maioria escrita de propósito para depender do contexto, 59 legendas serviam antes da IA e 99 depois. De 3 a 4 ficaram piores: "Você gosta de doces?" virou "Você gosta de chuva?", e um nome da lista foi trocado por outro. Sem saber quem fala, foram de 59 para cerca de 90.
- Quem julgou esses testes foram **agentes de IA, não pessoas**, e nenhum falante nativo conferiu. O ganho em um jogo de verdade deve ser menor e ainda não foi medido.

**Servidor próprio (avançado).** Em **Ajustes > Tradução** você pode indicar um servidor seu, compatível com a API da OpenAI, no lugar da IA local. Esse caminho só foi testado com um servidor de mentira.

### Serviços de tradução

| Serviço | Chave | Observação |
|---|---|---|
| **Neste computador** (padrão) | não | Sem internet e sem limite. Ligando **Melhorar com a internet**, a tradução aparece na hora e logo depois é trocada pela do Google. |
| Google gratuito | não | Não é uma API oficial: pode limitar ou falhar. Costuma acertar mais em japonês, chinês e coreano. |
| MyMemory (reserva do Google) | não | Gratuito, com limite diário. Entra quando o Google falha ou em **Traduzir de novo**. |
| DeepL API Free | sim, do plano Free | Só aceita chaves gratuitas (terminam em `:fx`). Se falhar, se a cota acabar ou em **Traduzir de novo**, os textos vão para o Google. |

O celular usa só o tradutor do próprio aparelho.

## Privacidade

Na primeira vez, as duas versões mostram os [termos de uso](dados/termos.md) e a [política de privacidade](dados/privacidade.md), e perguntam se podem guardar o caderno de treino. Dizer não não muda nada no uso, e a resposta pode ser trocada em **Ajustes > Aprender com você**.

As imagens da tela são lidas no seu aparelho. Elas não são salvas nem enviadas. De fábrica, o texto também não sai.

**O que sai do celular**

| Para onde | O que recebe | Quando |
|---|---|---|
| Servidor de modelos da Mozilla, no Google Cloud | Só o pedido de download | Na primeira vez de cada idioma. O inglês já vem junto |
| Google, pelo leitor de imagens (ML Kit) | Modelo do aparelho, tempos e erros da leitura. Nunca a imagem nem o texto | O próprio ML Kit envia, e não há como desligar |

**O que sai do computador**

| Para onde | O que recebe | Quando |
|---|---|---|
| Servidor de modelos da Mozilla, no Google Cloud | Só o pedido de download | Na primeira vez de cada idioma. O inglês já vem junto |
| Google gratuito | O texto lido. Os nomes que você fixou, e os aprendidos na sessão, vão dentro da frase em que aparecem | Só se você escolher o Google ou o DeepL, ou ligar **Melhorar com a internet** |
| MyMemory ou DeepL | Só o texto lido | Só se você escolher o Google ou o DeepL |
| Servidor próprio de IA | A fala, as duas anteriores com as legendas, quem fala, os nomes da sua lista que aparecem na conversa e o que você escreveu em **Sobre a obra** | Só se você indicar um. Com a **Legenda rápida**, que ali começa desligada, vão quase todas as falas; sem ela, só as que têm fala anterior ou quem fala com "ele" ou "ela" marcado |
| GitHub e Hugging Face | Só o pedido de download | Só ao instalar a IA local |

O programa pergunta antes de enviar qualquer texto pela primeira vez. A IA local não envia nada: ela roda no seu computador e só o próprio programa fala com ela.

Programas da lista **Programas que nunca são traduzidos** ficam de fora, e a tradução pausa quando o título da janela da frente tem palavras como "senha" ou "banco". As duas listas ficam em **Ajustes > Privacidade**.

**O que fica no computador**

| Onde | O que é |
|---|---|
| `%APPDATA%\TelaTradutor\settings.json` | Suas preferências. As chaves ficam criptografadas para o seu usuário do Windows. O nome da última janela escolhida só entra se você ligar o registro (veja abaixo) |
| `%APPDATA%\TelaTradutor\perfis` | Um arquivo de texto por jogo: nomes, correções, sugestões dispensadas e **Sobre o jogo**. Não é criptografado. Uma correção guarda também a fala original |
| `%LOCALAPPDATA%\TelaTradutor\traducoes.dat` | Traduções guardadas, criptografadas. Só existe se você ligar **Lembrar traduções entre sessões**. **Apagar traduções guardadas** remove |
| `%LOCALAPPDATA%\TelaTradutor\logs` | Registro de erros e horários, sem os textos lidos, e `ia-servidor.log`, da IA local. **Desligado de fábrica**: só existe se você ligar **Guardar um registro neste computador** em **Ajustes > Privacidade** |
| `%LOCALAPPDATA%\TelaTradutor\models-6.0.0` | Modelos de leitura |
| `%LOCALAPPDATA%\TelaTradutor\idiomas-do-programa` | O tradutor do inglês, que vem com o programa |
| `%LOCALAPPDATA%\TelaTradutor\idiomas` | Os outros idiomas baixados |
| `%LOCALAPPDATA%\TelaTradutor\leituras.json` | Os livros abertos no Leitor e onde você parou em cada um |
| `%LOCALAPPDATA%\TelaTradutor\ia` | A IA local, se você instalar. **Remover** apaga |

O Histórico, os nomes aprendidos sozinhos, as últimas falas e, com o registro desligado, a lista de erros do Diagnóstico ficam só na memória e somem ao fechar o programa. Desligar o registro não apaga o que já estava gravado, e no modo **Janela** você escolhe o jogo de novo a cada vez que abre o programa.

No celular, os livros abertos, o ponto de leitura, o histórico e os idiomas ficam na área do aplicativo, que nenhum outro lê, e somem se você o desinstalar. O histórico pode ser apagado ou desligado.

## Requisitos e limites

- **Celular:** Android 8 ou mais novo. Alguns aplicativos proíbem que a tela deles seja lida: os de banco, os de vídeo e vários dos oficiais de manhwa. O Tela Tradutor avisa quando é o caso; abrir a mesma página no navegador costuma resolver.
- **Computador:** Windows 10 versão 2004 ou mais novo, 64 bits. Internet só para baixar outros idiomas além do inglês.
- No computador, uma placa de vídeo com DirectX 12 é recomendada. Sem ela, a leitura usa o processador e um modelo menor.
- Na tela, o computador lê japonês, chinês, coreano, alfabeto latino, russo, ucraniano e árabe. O celular lê japonês, chinês, coreano e alfabeto latino.
- O tradutor do aparelho é bom entre línguas europeias. Em japonês, chinês e coreano ele erra mais, porque passa pelo inglês.
- Alguns programas proíbem a captura da janela deles, como certos leitores de livro com proteção. A página **Traduzir** avisa quando é o caso.
- Letras muito estilizadas, borradas ou pequenas ainda saem erradas.
- Na primeira caixa de fala, um nome desconhecido e sem aspas ou colchetes pode sair colado na frase.
- No computador, jogos dentro do mesmo emulador dividem a mesma lista de nomes.

## Se algo não funcionar no computador

- **Diagnóstico** mostra cada texto lido, a tradução ou o motivo de não aparecer, e quanto tempo cada etapa leva.

  ![Diagnóstico](docs/evidencias/interface-diagnostico.png)

- Tela preta: use janela sem bordas ou ligue **Usar a captura alternativa** em **Ajustes > Captura**.
- Atalho que não responde: outro programa está usando. **Ajustes** mostra qual deles está ocupado.
- Legenda errada: corrija ou peça **Traduzir de novo** no **Histórico**.

![Histórico](docs/evidencias/interface-historico.png)

---

# Para quem programa

- **Computador:** C# / .NET 10, WPF, PaddleOCR em ONNX Runtime com DirectML, e um motor próprio em C# para os modelos de tradução.
- **Celular** (`android/`): Kotlin com as peças do próprio Android, ML Kit para ler imagens e um motor próprio em C++ para os mesmos modelos.

- [Arquitetura e decisões](docs/ARQUITETURA.md)
- [Relatório de testes](docs/RELATORIO_DE_TESTES.md)
- [Como o tradutor do inglês foi treinado, e como treinar de novo](tools/tradutor/LEIA.md)
- [Componentes de terceiros](docs/AVISOS_DE_TERCEIROS.md)

## Compilar

### Computador

Precisa do SDK do .NET 10 (usado aqui: 10.0.404) e de acesso ao nuget.org. Baixe antes os modelos de leitura, cerca de 200 MB:

```powershell
.\tools\baixar-modelos.ps1
```

O tradutor do inglês já está no repositório, em `dados/idiomas`. O script confere a soma SHA-256 de cada arquivo e recusa os que forem diferentes dos testados. Depois:

```powershell
.\build.ps1 -Publish
```

O resultado fica em `dist`: o `TelaTradutor.exe`, com os modelos dentro, e a pasta `licencas`, que precisa ir junto se você passar o programa adiante.

### Celular

Precisa do JDK 21 e do SDK do Android com o NDK 27.3. Na pasta `android`:

```
./gradlew :app:assembleRelease
```

Os aplicativos ficam em `app/build/outputs/apk/release`, um por tipo de processador e um que serve para todos. Sem uma chave própria eles saem com a de testes, que serve para instalar à mão, mas não para uma loja. Para usar a sua, defina `CHAVE_ANDROID` (o caminho do arquivo), `CHAVE_ANDROID_SENHA` e `CHAVE_ANDROID_NOME`.

## Testar

### Computador

| Comando | O que faz |
|---|---|
| `.\testar.ps1` | Testes de lógica. Não abre janelas nem usa a internet |
| `.\testar.ps1 -Simulado` | O ciclo inteiro com telas desenhadas na memória e um tradutor de mentira |
| `.\testar.ps1 -Tela` | Cenários em uma janela de teste no monitor. **Abre janelas e usa o Google** |

O programa de testes, `TelaTradutor.Tests.exe`, aceita também:

| Opção | O que faz |
|---|---|
| `--janelas` | Abre as janelas fora da área visível e confere cada uma |
| `--render pasta` | Desenha todas as telas em imagens, sem mostrar nada |
| `--jogo` | Abre um jogo de mentira, para testar à mão |

`tools\MotorBench` compara a velocidade de duas versões do motor, e `tools\OcrBench` compara modelos de leitura.

### Celular

| Comando, em `android` | O que faz |
|---|---|
| `./gradlew :nucleo:test` | Tradutor, montagem das frases, livros e histórico, sem Android |
| `./gradlew :app:testDebugUnitTest` | Todas as telas, claras e escuras, e fotos de cada uma em `app/build/telas` |
| `python3 prova/aparelho.py PASTA_DOS_APKS PASTA_DAS_FOTOS` | Em um aparelho ligado: traduz por cima de outro aplicativo, mede o tempo e fotografa |

O GitHub roda tudo isso a cada envio: os testes do computador em Windows, e os do celular também em aparelhos virtuais com Android 8, 12 e 16.

## Licenças e marca

O código **ainda não tem uma licença definida**. Enquanto não houver um arquivo `LICENSE`, valem os direitos autorais comuns: publicar aqui não autoriza copiar nem redistribuir.

O nome e o símbolo da LN STUDIOS e o ícone do programa são reservados. Eles não entram na licença do código, qualquer que ela venha a ser.

Os componentes de terceiros têm as próprias licenças: veja os [avisos](docs/AVISOS_DE_TERCEIROS.md) e os textos completos em [`licencas`](licencas).
