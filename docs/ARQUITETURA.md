# Arquitetura

Dois programas com as mesmas regras e a mesma aparência, cada um escrito para o seu sistema:

- **Computador** (`src/`): C# / .NET 10, interface WPF, OCR em ONNX Runtime com DirectML.
- **Celular** (`android/`): Kotlin com as peças do próprio Android, ML Kit para ler imagens e um motor em C++. Ver [Celular](#celular-90).

As regras que valem para os dois (juntar linhas em frases, português do Brasil, achar a língua, encaixar a tradução, ler livros) existem duas vezes, em C# e em Kotlin, com os mesmos testes. Quem mudar uma precisa mudar a outra.

## Computador

```
src/TelaTradutor.Core   motor, sem interface
  Capture/              DxgiCapturer, GdiCapturer, ScreenCaptureService, monitores e janelas
  ChangeDetector.cs     blocos de 48 px; devolve as faixas que mudaram
  ScrollMap.cs          percebe que a página rolou, quanto, e o que falta ler dela
  Ocr/                  detector, reconhecedor, grades de kana, as sessões na placa (OnnxModel, ShapePlan) e a escolha entre placa e processador (SparePace)
  Text/                 agrupamento em frases, filtros com motivo, palpite de idioma
  Translation/          serviços, fila com lotes, cache, moldes de número, termos do jogo, traduções guardadas
  Translation/Local/    o tradutor deste computador: modelos da Mozilla, idiomas baixados, português do Brasil
  Reading/              o que o Leitor abre: EPUB, texto, página da web, foto; e a lista de leituras
  Context/              perfil do jogo, nomes aprendidos, quem fala, últimas falas
  Context/Ai/           a segunda etapa com IA: instalar, servidor local, pedidos, travas, servidor próprio
  Layout/               a aparência do original (TextLook), o fundo sem as letras (Backdrop), posição e colisões
  Pipeline/             LiveTranslator (ciclo ao vivo), a leitura de cada quadro (LiveTranslator.Reading, ReadingPlan), OcrHost, espera de fala digitada, Snapshot
  VideoMemory.cs        quanto sobra na placa de vídeo
  Settings.cs, UserFolders.cs, Diagnostics.cs
src/TelaTradutor.App    MainWindow, barra compacta, seletor de região, SessionController
  Pages/                Traduzir, Leitor, Histórico, Nomes e contexto, Ajustes, Diagnóstico
  Brand/                cores, ícones e movimento do programa, e a logo da LN STUDIOS
  Controls/             peças que as páginas dividem
  Intro/                a abertura
  Overlay/              LayeredWindow (Win32) e o desenho das legendas
tests/                  lógica, ciclo simulado, janelas fora da tela, imagens das telas, cenários na tela
tools/MotorBench        compara a velocidade de duas versões do motor
tools/OcrBench          compara modelos de leitura
licencas/               textos das licenças de terceiros
```

### Ciclo

1. Captura o monitor. Com a tela quieta, espera o próximo quadro do Windows em vez de olhar de tempos em tempos.
2. Compara com o quadro anterior. Sem mudança, não faz OCR.
3. Se a página rolou, as linhas, as frases e as legendas andam junto com ela, e só o pedaço que entrou na tela fica por ler (`ScrollMap`).
4. Retira as legendas cujo original mudou.
5. Detecta texto no que mudou (ou no quadro todo) e reconhece em levas, do meio da tela para fora (`ReadingPlan`). Recorte idêntico sai do cache.
6. Depois de cada leva, captura de novo, descarta o que mudou enquanto lia, e as frases prontas seguem para os passos 7 a 9 sem esperar o resto. Se a página rolou no meio da leitura, o que já foi lido vai para o lugar novo e a leitura para ali.
7. Agrupa linhas em frases; frase igual no mesmo lugar mantém o identificador e a tradução.
8. Envia à tradução só o que não está no cache; o que saiu da tela é cancelado antes do envio.
9. Posiciona e desenha. Tradução que chega durante uma leitura ou entre duas aparece logo, se os pixels do trecho não mudaram.
10. Com a IA ligada, pede a fala também a ela: a legenda pode nascer da IA ou ser trocada pela dela uma vez (ver "IA com contexto").

Todo o estado das regiões pertence a uma única thread, o que evita condições de corrida.

### Decisões

| Tema | Escolha | Motivo |
|---|---|---|
| Linguagem | C#/.NET + WPF | Acesso direto às APIs do Windows e um único `.exe` sem Python. |
| OCR | PaddleOCR PP-OCRv6 small: detecção na GPU, com o processador de reserva, e leitura no processador. No modo **Precisão**, medium na GPU. Segunda detecção numa cópia suavizada só quando a imagem tem granulado | Num PC de verdade, o medium na GPU deixava a tradução para 1,5 s depois da mudança. O small lê igual nas páginas limpas e perde nas degradadas (ver [Velocidade](#velocidade-92)). Apache-2.0. |
| Outras escritas | PP-OCRv5 coreano, eslavo e árabe, na CPU | O v6 não lê essas escritas; os extras só rodam em linhas duvidosas. |
| Captura | DXGI Desktop Duplication, com retorno para GDI | No Windows 10, a Windows Graphics Capture desenha uma borda amarela que não pode ser desligada. |
| Camada | Janela Win32 com cor-chave | Ver abaixo. |
| Pós-processamento do detector | Código próprio | Evita distribuir o OpenCV. |
| Tradução | Modelos do Firefox Translations, executados aqui; Google gratuito (com reserva MyMemory) e DeepL Free opcionais | Na hora, sem internet, sem limite e sem mandar o texto a ninguém. A reserva cobre as falhas do endpoint não oficial do Google. |
| Coerência | Frases quebradas em várias linhas são unidas antes de traduzir | Testado: o Google traduz cada linha isolada mesmo enviadas juntas; unir a frase é o que dá sentido. |
| Descarte por confiança | Linhas abaixo de 0,70 não são traduzidas (ajustável) | `OcrBench --conf`: nas páginas com gabarito nenhuma linha abaixo de 0,70 saiu certa; entre 0,70 e 0,80 metade erra e a legenda leva "(?)". |
| Japonês x chinês | Linha com kana e ideograma fora do Shift-JIS é decodificada de novo só com caracteres japoneses | O modelo lê os dois idiomas e, em imagem borrada, troca 勉強 por 勉强. A nova decodificação usa a mesma saída do modelo (sem custo de tempo). |
| Grades de letras | `Ocr/KanaGrid.cs`: acha colunas/linhas de kana com passo regular, encaixa numa malha e relê cada casa em 3 recortes, só com kana permitido | Tela de nome de jogo: antes, colunas como "あかさたなはまやら" eram traduzidas como frases. Proteção: só vira grade se as vizinhas compartilham vogal ou consoante (tabela de kana), o que frases reais não fazem. |
| Interface | Aparência de iOS em azul, branco e laranja, temas claro e escuro | Pedido de quem encomendou. A marca da LN STUDIOS fica só na abertura e no fim dos Ajustes. |

### Por que a camada não é uma janela WPF transparente

`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` impede o programa de ler as próprias legendas. Em experimento nesta máquina:

- WPF `AllowsTransparency`: a exclusão foi recusada (erro 8).
- Janela com "vidro" do DWM: a exclusão funcionou, mas os cliques não atravessavam.
- Janela Win32 layered com cor-chave: exclusão e passagem de cliques funcionaram, no DXGI e no GDI.

Consequência: a opacidade vale para a legenda inteira (texto incluído), e uma borda suave precisa ser misturada antes com o que está embaixo.

### DirectML

O Windows 10 traz um `DirectML.dll` antigo. Se ele for carregado, a GPU falha com `887A0004`. O programa carrega a versão empacotada pelo caminho completo antes de criar a sessão.

**Sessões próprias (8.0).** No DirectML, uma sessão só guarda compilado o primeiro formato de entrada que rodou. Qualquer outro é compilado de novo a cada execução: ler uma linha de 320 px levava de 61 a 77 ms, contra 10 a 17 ms no formato guardado. Por isso:

- cada modelo tem a sessão geral, que aceita qualquer formato, e o reconhecedor ganha até 3 sessões que só rodam um formato, os mais usados;
- `ShapePlan` decide e `OnnxModel` executa, em segundo plano e com a tela calma, nunca durante uma leitura;
- só cria sessão com folga de memória de vídeo, e devolve quando a folga acaba ou quando a tradução fica desligada por 5 minutos;
- o preço é memória: cada sessão guarda a sua cópia dos pesos.

`VideoMemory` usa a menor de duas medidas: o orçamento que o Windows dá ao processo e o que sobra na placa contando todos os programas.

### Tradutor deste computador (9.0)

`Translation/Local/` executa os modelos que a Mozilla treina para o Firefox (transformer pequeno, com SSRU no decodificador, em inteiros de 8 bits). O código que os executa é deste projeto: o do Firefox é C++ com dependências grandes, e aqui só se usa um tipo de modelo.

- **Conta.** `Int8Matrix` usa VNNI ou AVX2 quando o processador tem, e uma versão portátil nos demais; as três dão o mesmo número. `Shortlist` limita as palavras candidatas às que o arquivo do modelo indica para cada frase, mais as 8 mil mais usadas. O arquivo manda deixar só as 50 mais usadas; com tão poucas, a certa às vezes ficava de fora e saía uma palavra que não existe ("a lâmpada aaatou"). Em 80 frases de livro, com as 8 mil, 79 saem iguais às do vocabulário inteiro (com as 50, 71), e cada frase leva 19,5 ms em vez de 29,9 ms (com as 50, 15,8 ms), num núcleo do computador de teste.
- **Quanto usa.** Metade dos núcleos, no máximo 4, e nunca a placa de vídeo. Os modelos abrem quando são precisos e fecham com o descanso.
- **Caminho.** Quase todos os modelos têm o inglês em uma das pontas: do japonês para o português são dois passos (`LanguagePack.Route`). É por isso que o japonês, o chinês e o coreano saem piores do que no Google.
- **O inglês para o português é nosso.** O modelo da Mozilla traduzia fala de quadrinho ao pé da letra e em português de Portugal. O nosso parte dele e treinou mais, em falas de legenda escritas no Brasil, manchetes e 1.700 pares escritos à mão; o caminho todo está em [`tools/tradutor`](../tools/tradutor/LEIA.md). Ele vem dentro dos dois aplicativos (`dados/idiomas/en-pt`), e o número no nome do arquivo é o que faz um aparelho com a versão anterior trocar.
- **Expressões.** "Out of your league" ao pé da letra não quer dizer nada, e um modelo deste tamanho não guarda todas. `dados/expressoes.txt` tem mais de 500, cada uma com o mesmo sentido em inglês simples, e `Idioms` troca uma pela outra antes de traduzir. Ele também desfaz "It's been ten years since…", que o modelo traduzia ao contrário ("Faz dez anos que não…"). É a mesma lista nas duas versões; a primeira linha dela explica como acrescentar.
- **Tropeços do leitor.** `English` desfaz o que o leitor de texto costuma errar em letra de quadrinho ("To0", "6OOD", "moming", "IALWAYS"), os gritos esticados e a gagueira, que volta no português ("E-espera!"). As aspas chegam ao modelo sempre retas e duplas, como no treino (com as curvas dos livros, 81 de 400 frases voltavam com uma aspa a menos; retas, 7), e na resposta voltam a ser curvas. `Spelling` corrige a palavra lida com uma letra errada ("kinq", "tomorro", "RERETS"), que o modelo traduziria por outra coisa, separa as que chegam grudadas ("ofcourse", "earlytonight") e devolve o "g" que a fala come ("mornin'"). Só mexe quando existe uma única saída comum, e nunca em nome no meio da frase, sigla, endereço, gíria ou palavra rara de verdade. A lista é `dados/palavras.txt`; em 19 mil frases de jornal, livro e legenda, 96 mudaram, quase todas com erro de digitação ou fala de gíria.
- **Idiomas.** O inglês vem junto. Os outros vêm da Mozilla na primeira vez que aparecem, com tamanho e SHA-256 conferidos (`LanguagePackStore`). Baixar não envia nenhum texto.
- **Língua do texto.** `LanguageGuess` decide pela escrita e pelas palavras pequenas. Texto curto vale a língua do que veio antes. Se todas as palavras dele são comuns em inglês, é inglês: sozinho num balão, "Liar." parecia português e ficava sem traduzir.
- **Português do Brasil.** O modelo é treinado com português dos dois lados do Atlântico. `Brazilian` troca o que denuncia o europeu: palavras ("ecrã"), "tu" por "você", "estou a ler" por "estou lendo", a posição do pronome.
- **Segunda opinião.** Com **Melhorar com a internet**, a do computador aparece na hora e a do Google toma o lugar dela quando chega.

### Tradução no lugar do original (9.0)

A legenda precisa parecer o texto da página, não uma etiqueta colada nela.

- **`TextLook`** mede no original a cor da letra, a do contorno, a do fundo e o peso. Só conta como letra o que é traço: estreito, com outra cor dos dois lados. Por isso um sol, uma sombra ou uma mancha atrás do texto não viram a cor dele. Quando um pedaço claro de uma foto aparece entre as letras de um título, vale a cor mais comum entre os traços, e não a média, que não seria a cor de nada. **`LetterSize`** tira o tamanho da letra da altura da tinta, e não da caixa do leitor, que tem uma folga variável: a letra da tradução sai com as minúsculas da mesma altura. Quando o leitor troca "we" por "We", a tinta mostra que não havia maiúscula, e a linha não encolhe.
- **`Backdrop`** refaz o fundo sem as letras: uma malha pequena de cores que o desenho liga por igual. Papel, balão, degradê e foto continuam por baixo da tradução. Quando o texto está por cima de um desenho com bordas, a malha borraria tudo: aí só os pontos das letras, do contorno e da sombra delas são refeitos com as cores em volta, e o resto continua sendo a própria tela. Longe de onde o original está, nada é apagado, e uma mancha da cor da letra, larga demais para ser letra, também fica. Num balão só conta o papel dele, a não ser que pontas do desenho entrem nele, como num balão de grito. No computador, esses pontos que continuam ficam transparentes na legenda, e uma cena em movimento segue viva entre as letras.
- **`LayoutEngine`** copia alinhamento, altura da primeira linha e passo entre linhas. A letra tem o tamanho da original; só diminui quando a tradução não cabe nem usando o espaço vazio em volta. Um parágrafo que precisa de mais uma linha cresce para baixo, com o mesmo passo. Num botão ou numa placa, a letra diminui antes de o texto passar da borda. Textos do mesmo tamanho na página diminuem juntos, e um texto curto fica com o peso do texto corrido parecido, para um parágrafo não ficar diferente do outro.
- **Movimento.** Uma troca de tradução é uma mistura suave de 170 ms.

### Quadrinhos e posts (9.1)

- **Balão.** `Balloon` acha o papel de cada fala a partir da linha lida, até a borda dele, redonda, reta, pontuda ou macia. As linhas do mesmo papel são uma fala só, e `Lettering` escreve a tradução na forma dele, como um letrista: linhas curtas em cima e embaixo, compridas no meio.
- **Letra.** Numa página que tem balões, a fala sai em Comic Neue e o grito em Bangers, com a cor, o contorno e o tamanho do original. Um grito inclinado é medido endireitado. Fora dos quadrinhos, a letra de livro (com serifa) tem os traços deitados bem mais finos que as hastes: onde o original é assim, a tradução sai em Noto Serif, e o texto corrido da página decide pelos trechos em dúvida. No PC isso vale a partir de uns 22 px, porque em letra menor o Windows arredonda os traços.
- **Título e texto corrido.** O peso de um texto curto segue o do texto corrido parecido, menos quando a letra é maior ou bem mais grossa: aí é título ou destaque.
- **Quem escreveu.** Em "Nora Bell @norabell · 2h", o nome e o endereço ficam como estão. "45K views · 3 weeks ago" é traduzido por regra, sem passar pelo modelo.
- **Legível em qualquer fundo.** Se o desenho atrás tem, em algum ponto, o tom da letra, ela ganha um contorno, mesmo que o original não tivesse (`Backdrop.Rim`, `Mesh.rim`).
- **Provas.** `android/app/src/androidTest/assets/paginas` tem 26 páginas inventadas com o texto, o lugar e o tipo de cada fala. No GitHub, os dois leitores de verdade leem todas; fora dele, os testes usam o que eles leram da última vez (`linhas.txt`, `leituras.txt`).

### Velocidade (9.2)

A 9.1 foi usada em um PC com placa de vídeo, e estava lenta. O relatório de diagnóstico mostrou 1,5 s em média da mudança na tela até a tradução, com picos de 3 a 4 s para uma única detecção: a placa estava ocupada com outra coisa, e o DirectML espera a vez dele. Mostrou também a leitura recomeçando do zero a cada rolagem, e nada na tela até a última linha ser lida.

- **Rolagem.** `ScrollMap` resume a tela em tiras de 32 pontos, linha por linha, e procura o deslocamento em que a maioria delas combina com o quadro anterior. Um menu parado do lado ou um cabeçalho fixo não atrapalham. O que rolou muda de lugar com a tradução; o que apareceu fica anotado como falta ler (`Owed`), e continua anotado se a página rolar de novo antes de ser lido.
- **Leituras em levas.** `ReadingPlan` junta as linhas que podem ser o mesmo parágrafo ou balão, para nenhum aparecer pela metade, e lê primeiro o texto do meio da tela. A primeira leva é a menor: é a que a pessoa está esperando. Um texto que mudou, ou que ganhou letras ao lado, não recebe tradução nova até ser relido (`TextBlock.Rereading`): ela seria a de um pedaço da fala.
- **Placa ocupada.** O detector existe na placa e no processador. `SparePace` mede os dois: a placa tem um prazo, e, se passa dele, o processador lê no lugar. Quando ela fica mais lenta que ele, só é testada de novo a cada 4 s. O reconhecedor roda só no processador, com várias linhas ao mesmo tempo: cada linha tem uma largura, e o DirectML recompila a cada formato novo.
- **O modelo leve.** Em páginas limpas o small lê tão bem quanto o medium. Nas degradadas ele erra mais: em 29 textos japoneses de letra pequena, acertou 16, e o medium, 22. Por isso o medium continua no modo **Precisão**.
- **Tropeços do modelo leve.** `Tidy` desfaz os que se repetem: reticências misturadas com outros pontos, o ponto do meio grudado nas palavras, "Che's" onde está escrito "(he's". `Kana` devolve ao katakana um nome curto lido como ideogramas ("三力", que é "ミカ"). Uma caixa de texto com altura de mais de dois quintos da tela não é uma linha, e é descartada: uma caixa de fala vazia era tida como uma linha gigante, e a fala dentro dela nunca era lida.
- **Tela lisa.** O modelo leve aprendeu com fotos e com papel. Numa tela quase vazia, de fundo liso colorido ou cinza, ele não via uma palavra sozinha. `TextDetector.Speckle` põe nesses pedaços, só na cópia que o modelo lê, um granulado de 3 níveis em 255, sempre o mesmo. Fundo branco, preto, foto e desenho ficam como são: neles o modelo já lê bem, e mexer só tiraria as caixas do lugar.
- **Katakana e ideogramas iguais.** "ミ" e "三", "カ" e "力", "ロ" e "口" têm o mesmo desenho, e o modelo divide a certeza entre os dois: uma palavra certa saía com 56% e era recusada. `TextRecognizer.AsKatakana` soma as duas certezas, e escolhe o katakana quando o modelo pensou nele. O mesmo vale para "?" e "？".
- **Balão cortado.** Quem rola a página vê balões cortados pela barra do site. `Balloon` não toma a barra por papel do balão, nem deixa que ela fique com as letras em que encosta, e a fala não se parte em duas.
- **A primeira legenda.** As letras e o compositor de texto do WPF abrem junto com os modelos, antes de ligar (`OverlayText.WarmUp`).

### Leitor (9.0)

`Reading/` transforma cada formato em um `Book`: capítulos com parágrafos e títulos. `ReadingFeed` traduz em volta de onde a pessoa está e um pouco adiante, nunca o livro inteiro. Página fotografada passa pelo OCR e por `PageText`, que descobre colunas, títulos e parágrafos partidos. `Shelf` guarda só o caminho do arquivo e onde a leitura parou.

### Interface (9.0)


- **Uma janela, seis páginas.** Cada página é um controle em `Pages/`; `MainWindow` tem o menu, o pé com Ligar e Legendas e a permissão de envio.
- **Paletas.** `Palette.Dia.xaml` e `Palette.Noite.xaml` têm as mesmas chaves. `ThemeManager` troca o tema e a cor de destaque com o programa aberto. Nenhuma cor de tema fica escrita nas páginas.
- **Movimento.** As curvas são molas, como no iOS. Tudo passa por `Motion`, que respeita "Reduzir animações" e a opção do Windows. Com o jogo na frente, a interface fica parada.
- **A interface não custa leitura.** As janelas do programa, com as listas e dicas que elas abrem, são registradas por `OwnWindows` e não contam como mudança de tela.
- **Legendas.** `CaptionPainter` desenha sobre a tela e também na prévia dos Ajustes: o desenho é o mesmo.
- **Letra certa por idioma.** Japonês, chinês e coreano dividem códigos de ideograma com desenhos diferentes; `Letters` escolhe a letra pelo idioma do texto.
- **Barra compacta.** `WS_EX_NOACTIVATE`: clicar nela não tira o foco do jogo.
- **Uma cópia só.** `SingleInstance` também reserva o nome que as versões 6 e 7 usam, para as duas não abrirem juntas.

### Diálogo digitado letra a letra

`TypingGate` percebe que o texto cresceu no mesmo lugar e segura o envio até ele parar por 320 ms (140 ms se a frase terminou com pontuação), por no máximo 6 s.

Na 8.0, `TypingCorners` lembra os cantos da tela em que já houve fala digitada. Ali, um trecho novo, curto e sem ponto final também espera, porque pode ser o primeiro pedaço de uma fala.

### Nomes e contexto do jogo (8.0)

`GameContext` existe uma vez só e continua vivo quando a tradução desliga.

- **Perfil.** Um arquivo JSON legível por jogo, em `%APPDATA%\TelaTradutor\perfis`. `GameWatcher` escolhe o perfil pela janela em primeiro plano; um Alt+Tab rápido não troca. Só entra no arquivo o que a pessoa escreveu, aceitou, corrigiu ou dispensou.
- **Termos.** Em japonês, chinês e coreano, o nome vai ao Google já escrito em letras latinas dentro da frase. A resposta é conferida. Se o nome se perdeu, a frase vai de novo com um marcador; se nem assim, fica a tradução simples. DeepL e MyMemory recebem o texto como está.
- **Nomes aprendidos.** `NameLearner` percebe palavras em katakana que são nomes. Ficam só na memória da sessão e aparecem como sugestão.
- **Quem fala.** `SpeakerLabels` separa a plaquinha com o nome da fala. Com o gênero informado, `SpeakerGender` ajusta em português só a palavra que descreve quem fala, na hora de mostrar.
- **Números.** `NumberTemplate` guarda a tradução com o lugar dos números: "HP 120 / 300" não pede outra tradução a cada valor.

### IA com contexto (8.0, experimental)

Desligada por padrão. A regra que manda em tudo: **a IA nunca atrasa nem derruba a primeira legenda.**

- **Quando pede.** `ContextRefiner` pede só de japonês, inglês, chinês e coreano para português do Brasil, em textos que parecem fala, com fala anterior na cena ou com o gênero de quem fala conhecido, e com até 150 letras. Com a legenda rápida, também sem esse contexto.
- **Quando troca.** A legenda do tradutor pela da IA, só em fala com contexto: uma vez, no lugar, até 1,5 s depois da primeira legenda, e só se a resposta passar pelas travas de `OutputChecks` (vazia, escrita errada, número ou nome perdido, artigo do gênero errado). Diferença só de maiúscula ou pontuação não troca.
- **Legenda rápida** (`FastCaption`; se a pessoa não mexeu, ligada com a IA local e desligada com servidor próprio, que passaria a receber mais falas; voltar à escolha que já viria é como não mexer). O tradutor leva de 1 a 3 s em uma fala nova em japonês; a IA local, menos de meio segundo. Então a IA é perguntada também pelas falas sem contexto, e quem responde primeiro mostra. O pedido ao tradutor sai do mesmo jeito (`TextBlock.AwaitsTranslator`): dele vêm a língua, a tradução guardada e a legenda quando a IA falha ou é recusada.
- **Qual das duas fica** (`CaptionChoice`). A da IA, com ou sem contexto; a do tradutor nunca a troca. Se ele chega primeiro, a IA só entra em fala com contexto, e o pedido sem contexto é cancelado. A escolha saiu de medida, não de gosto: nenhuma das 18 regras de troca testadas ficou acima de "fica a da IA" fora da margem de erro (ver o [relatório](RELATORIO_DE_TESTES.md)). Correção da pessoa, "Traduzir de novo" e nomes fixados valem mais que as duas. "Traduzir de novo" mostra primeiro a do tradutor, que a da IA escondia (`RevealAsync`), e só na vez seguinte pergunta ao outro serviço.
- **A mesma fala em outro lugar.** Registro que rola, menu que passa por cima: o trecho é novo, a fala não. `ContextRefiner.Follow` passa a legenda e o pedido para ele se o mesmo texto volta em até 2 s. Fala que para no meio e continua mantém a legenda do começo (`TextBlock.Held`) até sair a da fala inteira, por no máximo 5 s depois da última letra. Só se o texto novo começa mesmo pelo antigo (`TypingGate.Continues`): um nome de duas letras que dá lugar a outro não é fala que continua.
- **O que é fala.** `SpokenLine` separa fala de menu sem depender do ponto final: quem fala, letras que chegaram depois do começo (`TextBlock.Typed`), pontuação ou o jeito de terminar a frase em cada idioma, longe de lista. `GameNotice` tira as confirmações, os avisos e os efeitos de item de forma conhecida; os escritos de outro jeito passam por fala. Na dúvida é menu, e só o tradutor é perguntado.
- **Fila.** Falas com contexto na frente, depois a mais nova. No máximo três falas sem contexto em aberto, sem contar as que o tradutor deixou esperando mais de 3 s; uma delas em andamento dá a vez à fala com contexto.
- **Limite.** 1 s por pedido, um pedido por vez. Três estouros seguidos pausam a IA.
- **Servidor local.** `LocalAiServer` roda o `llama-server` do llama.cpp como processo escondido, só em `127.0.0.1`, em uma porta livre e com uma chave nova a cada partida. O Windows encerra o processo junto com o programa, mesmo em uma queda.
- **Memória de vídeo.** Sobe com 2,4 GB livres, desce abaixo de 0,5 GB e dorme depois de 10 minutos sem fala.
- **Instalação.** `LocalAiInstaller` baixa de endereços com versão fixa e confere tamanho e SHA-256 de cada arquivo (`LocalAiCatalog`). Arquivo diferente é apagado. Um download interrompido continua depois.
- **Registro.** Só grava com `KeepLog` ligado, e ele vem desligado (`DiagnosticsService.ToDisk`, `AiServerLog`). Depois que o servidor fica pronto, só passam para `ia-servidor.log` as linhas da camada da placa, para nenhuma fala chegar ao disco.
- **Servidor próprio.** Qualquer servidor compatível com `/v1/chat/completions`. Exige `https`; `http` só vale neste computador ou na rede local, e nunca passa pelo proxy do Windows.

O modelo padrão é o Hy-MT3 1.8B. O Index-Translate 2B está no catálogo e quase empatou com ele na prova (ver o [relatório](RELATORIO_DE_TESTES.md)); o programa não tem uma tela para escolher.

## Celular (9.0)

```
android/motor     C++: executa os modelos de tradução e olha os pontos da imagem (cores, fundo, o que mudou)
android/nucleo    Kotlin sem Android: frases, encaixe, português do Brasil, idiomas, livros, o vigia da tela
android/app       o aplicativo
  pages/          Traduzir, Leitor, Histórico, Ajustes e as folhas que sobem
  screen/         captura, janela das legendas, botão flutuante, menu
  ui/             as peças com aparência de iOS, a pilha de páginas e a abertura
android/prova     usa o aplicativo em um aparelho ligado, mede e fotografa
```

O núcleo fica fora do Android para os testes dele rodarem em segundos, com o motor e o idioma de verdade.

### Decisões do celular

| Tema | Escolha | Motivo |
|---|---|---|
| Sistema | Android 8 ou mais novo; sem iPhone | O iOS não deixa um aplicativo desenhar sobre os outros nem ler a tela deles. |
| Telas | As peças do próprio Android (`View`), sem Compose nem androidx | A aparência é toda própria, então a biblioteca só somaria peso. O aplicativo tem 45 MB: o tradutor do inglês e o leitor de texto. |
| Leitura | ML Kit, dentro do aparelho | Funciona sem internet e em qualquer aparelho com Android 8. O preço: ele não lê russo, ucraniano, árabe nem híndi, e manda ao Google estatísticas de uso, sem texto nem imagem. |
| Tradução | Os mesmos modelos do computador, com o motor em C++ (NEON) | A conta de inteiros de 8 bits precisa das instruções próprias do processador, que o Kotlin não alcança. |
| Tela dos outros aplicativos | `MediaProjection` | É o caminho oficial. O Android avisa e pede permissão a cada vez que se liga. |

### O ciclo no celular

1. `Capture` recebe um quadro só quando algo muda na tela.
2. `Eye.sign` resume o quadro em quadradinhos de 24 pontos: claridade e aspereza de cada um.
3. `Watcher` decide pelos resumos: ler quando a tela para, tirar as legendas quando ela muda, ler só em volta delas quando aparece algo longe.
4. O nosso botão é apagado da cópia (`Pixels.erase`), e o ML Kit lê.
5. `Ink.fit` confere a caixa de cada linha nos pontos da imagem, porque a do ML Kit às vezes corta a perna de um "p" ou deixa de fora o "I" do começo, e tira dela o tamanho da letra: a caixa é justa na tinta, e "come" sairia mais baixa que "boy". Se sobra tinta de letra na ponta de uma linha, ele pulou uma palavra: o app recorta a linha e a lê de novo (`Reader.read`, no máximo quatro por tela).
6. Daí em diante, as mesmas regras do computador: frases, tradução, aparência, encaixe.

As legendas aparecem na própria captura. O `Watcher` guarda como a tela ficou com elas e compara com isso. Em um aparelho lento a janela demora a aparecer, então ele só guarda depois que ela avisou que terminou e que a captura já a mostra. Sem essa espera, o próprio aparecer das legendas parecia a página mudando, e elas piscavam sem parar. Foi assim na primeira prova em aparelho virtual.

### Por que a página escurece um pouco

Do Android 12 em diante, o toque só atravessa uma janela de outro aplicativo se ela tiver até 80% de opacidade. Um quinto da letra original sempre passa, e em cima de uma letra preta o branco mais claro possível é um cinza.

- `Eye.veil` desconta o que passa: escurece ou clareia cada ponto da legenda para a soma dar a cor certa, até onde dá.
- `Shade` escolhe um tom para a página inteira, o mínimo para a legenda poder ficar da mesma cor. O papel fica cinza-claro por igual, e a tradução não vira uma mancha.
- **Cores exatas** (`ExactService`) é um serviço de acessibilidade, opcional. A janela dele não tem esse limite. Ele não lê o conteúdo das telas: só desenha e percebe quando algo rola.
- No modo **Ao tocar**, a janela recebe o toque, e por isso pode ser opaca.

## Comparação de OCR no computador

Páginas sintéticas com gabarito (57 textos), Ryzen 5 5500 e Radeon RX 6600. Tempos médios por página. Saída completa em [comparacao-ocr.txt](evidencias/comparacao-ocr.txt).

| Modelo | Textos detectados | Japonês | Latim | Detecção GPU / CPU | Reconhecimento GPU / CPU |
|---|---|---|---|---|---|
| PP-OCRv6 small | 57/57 | 98 a 100% | 100% | 44 / 215 ms | 312 / 319 ms |
| PP-OCRv6 medium | 57/57 | 100% | 99,6 a 100% | 76 / 948 ms | 394 / 1537 ms |
| PP-OCRv5 mobile | 57/57 | 97 a 100% | 99% | 37 / 221 ms | 268 / 472 ms |
| Windows OCR (pt-BR) | 26/57 | 0 a 5% | 97% | — | — |

- Combinação adotada na GPU até a 6.0, detector small com reconhecedor medium: 57/57 detectados, 98 a 100% por categoria, detecção em 38 ms por página.
- Memória do OCR em tela cheia: com detector medium, cerca de 2,5 GB comprometidos; com o detector small e aquecimento reduzido, cerca de 1,35 GB.
- Com o motor completo (modelos extras), chinês, coreano, russo e árabe foram lidos sem erro.
- Vertical: girar a coluna 90° foi tão bom ou melhor que remontar os caracteres; o motor testa os dois e fica com o mais confiável.
- Windows OCR só tinha os idiomas pt-BR e en-US instalados.
- O Tesseract da V5 não foi executado nesta comparação.
- Imagens sintéticas são mais fáceis que fotos, manuscritos e fontes muito estilizadas: os percentuais não valem para esses casos.

## Páginas degradadas (6.1)

As páginas de teste foram pioradas de quatro formas: borradas, JPEG forte, ruído com contraste de 22% e reduzidas a 45% (letras de 5 a 18 px). Saída completa em [comparacao-ocr-degradado.txt](evidencias/comparacao-ocr-degradado.txt).

| Método | Média | Borrado | JPEG | Ruído | Pequeno | Limpa |
|---|---|---|---|---|---|---|
| Detector small (6.0) | 73,4% | 68% | 36% | 66% | 98% | 100% |
| Detector medium | 79,3% | 87% | 41% | 70% | 98% | 100% |
| Medium + cópia suavizada (adotado até a 9.1; hoje, modo Precisão) | 80,1% | 87% | 42% | 73% | 98% | 100% |

Testados e descartados por não melhorarem: segunda detecção ampliada 2x para letras pequenas, releitura das linhas duvidosas com variações da imagem, segundo modelo de leitura e limiares de detecção menores. O custo da escolha: a detecção passou de cerca de 55 ms para 200 ms e a memória reservada para cerca de 1,8 GB.

JPEG muito forte continua difícil (42%): a compressão destrói os traços dos caracteres.

### Otimização de 01/12/2026

| Método | Média | Borrado | JPEG | Ruído | Pequeno | Limpa | Tempo/página |
|---|---|---|---|---|---|---|---|
| 6.1 | 80,2% | 87% | 42% | 73% | 98% | 100% | 880 ms |
| Lotes por largura + suavização só com granulado + japonês sem chinês | 80,0% | 88% | 41% | 73% | 98% | 100% | **608 ms** |

Na tela limpa a detecção caiu de 484 ms para 200 ms (a passada suavizada não roda mais) e ler 45 linhas, de 1,72 s para cerca de 0,9 s. Também testados e descartados: modelo de leitura small (77,3%, só 25 ms mais rápido por página com a placa de vídeo livre; na 9.2 ele voltou, no processador, porque a placa nem sempre está livre), reler linhas fracas de uma cópia suavizada (igual, +34 ms) e votar com a imagem invertida.

## Problemas da V5 e o que mudou

| V5 | Agora |
|---|---|
| Tesseract, confiança < 37 descartada em silêncio | PaddleOCR; todo descarte tem motivo no diagnóstico |
| Escondia a camada para capturar (piscava) | Camada excluída da captura |
| Um hash do quadro inteiro | Faixas alteradas e cache por recorte |
| Uma frase por pedido | Lotes, cache, cancelamento |
| Balões podiam se sobrepor | Layout sem sobreposição entre legendas; o que não cabe é relatado |
| Só o monitor principal | Monitor, janela ou região |
