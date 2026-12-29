# TelaTradutor 8

Tradutor de tela para jogos no Windows. Ele lê o texto que aparece na tela, traduz e desenha a tradução por cima, na mesma hora. Gratuito, sem cadastro.

| O jogo | Com o TelaTradutor |
|---|---|
| ![Cena de jogo com menu e fala em japonês](docs/evidencias/legendas-antes.png) | ![A mesma cena com as legendas em português](docs/evidencias/legendas-depois.png) |

As imagens deste documento são desenhos do próprio programa com um jogo e textos inventados.

**O que ainda não foi testado:** a 8.0 foi testada com telas simuladas, em um PC só (Windows 10, Radeon RX 6600). Nada dela foi medido em um jogo de verdade. Também não foram testados Windows 11, placas NVIDIA ou Intel, mais de um monitor e escala do Windows acima de 100%. Detalhes no [relatório de testes](docs/RELATORIO_DE_TESTES.md).

## Usar

1. Feche a versão anterior. A 7.0 e as versões 8 não funcionam ao mesmo tempo. Suas preferências continuam valendo.
2. Abra `TelaTradutor.exe`. Não precisa instalar. O arquivo não fica neste repositório, porque passa do limite de tamanho do GitHub: veja [Compilar](#compilar). Na primeira vez ele grava os modelos de leitura (cerca de 190 MB) em `%LOCALAPPDATA%\TelaTradutor`.
3. Em **Traduzir**, escolha o que ler: a **Tela** inteira, uma **Janela** ou uma **Região** marcada com o mouse.
4. Escolha os idiomas. O destino padrão é português do Brasil.
5. Clique em **Ligar** ou aperte `Ctrl+Alt+T`. Na primeira vez ele pede permissão para enviar os textos ao tradutor.

![Página Traduzir](docs/evidencias/interface-traduzir.png)

### Durante o jogo

| Atalho | O que faz |
|---|---|
| `Ctrl+Alt+T` | Liga ou desliga a tradução |
| `Ctrl+Alt+H` | Esconde ou mostra as legendas, para conferir o original |
| `Ctrl+Alt+M` | Troca a janela pela barra compacta e volta |

A barra compacta fica por cima do jogo e não tira o foco dele.

![Barra compacta](docs/evidencias/interface-compacta.png)

Use o jogo em **janela sem bordas**. Tela cheia exclusiva e vídeos protegidos podem aparecer pretos para o programa.

## O que há de novo na 8.1

**Legenda rápida**, para quem usa a [IA local](#ia-local-experimental): na maioria das falas, a legenda aparece sem esperar a internet. Sem a IA, o tempo é o da 8.0.

## O que há de novo na 8.0

- **Legenda mais rápida.** Veja a tabela abaixo.
- **Fala digitada letra a letra** não é mais traduzida pela metade: nos testes, os pedidos de fala incompleta caíram de 2 a 3 por rodada para zero.
- **Nomes e contexto.** Você diz como cada nome deve ficar e se é ele ou ela. O programa guarda isso por jogo e também sugere nomes que viu várias vezes.
- **Quem fala.** O nome acima da fala é separado dela e, se você marcar "ela", o programa ajusta frases como "Estou cansado" para "Estou cansada".
- **Corrigir no Histórico.** A correção passa a valer sempre que a mesma fala aparecer naquele jogo.
- **IA local, experimental.** Desligada por padrão. Veja [abaixo](#ia-local-experimental).
- **Interface nova**, com os temas Dia e Noite.

![Tema Noite](docs/evidencias/interface-noite.png)

| Medida (mediana) | 7.0 | 8.0 |
|---|---|---|
| Fala nova com a tela parada, até a legenda | 178 ms | 52 ms |
| Fala nova com o fundo em movimento, até a legenda | 647 ms | 504 ms |
| Processador com o fundo em movimento, idioma fixo em inglês | 12,7% de um núcleo | 7,0% |

Medido em telas simuladas, com um tradutor de mentira que responde em 0 ms na primeira linha e em 250 ms na segunda. **No uso real, some o tempo da internet.** Ryzen 5 5500 e Radeon RX 6600.

**O que piorou:** no fim do teste, a 8.0 ocupava mais memória que a 7.0: 2,1 GB de memória comum (+12%) e 1,3 GB da placa de vídeo (+17%). Com a tradução desligada há mais de 5 minutos, devolve parte: fica em cerca de 1,5 GB e 0,5 GB.

## Nomes e contexto

![Página Nomes e contexto](docs/evidencias/interface-nomes.png)

- **No jogo / Na tradução:** o nome como aparece na tela e como você quer ler.
- **Quem é:** ele ou ela. Pode mudar, por exemplo, "obrigado" e "obrigada".
- **Também é palavra comum:** marque nomes como Hikari, que também quer dizer luz.
- **Sugestões:** nomes que apareceram várias vezes. Guarde ou dispense.

O programa tenta manter os nomes iguais, mas o tradutor às vezes perde um deles. Dentro de uma frase, os nomes valem com o Google. Com DeepL e MyMemory, o programa só acerta o nome quando ele é o texto inteiro ou quando reconhece a grafia na resposta.

## IA local, experimental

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

## Serviços de tradução

| Serviço | Chave | Observação |
|---|---|---|
| Google gratuito (padrão) | não | Não é uma API oficial: pode limitar ou falhar. |
| MyMemory (reserva do Google) | não | Gratuito, com limite diário. Entra quando o Google falha ou em **Traduzir de novo**. |
| DeepL API Free (opcional) | sim, do plano Free | Só aceita chaves gratuitas (terminam em `:fx`). Se falhar, se a cota acabar ou em **Traduzir de novo**, os textos vão para o Google. |

## Privacidade

As imagens da tela são lidas no seu computador. Elas não são salvas nem enviadas.

**O que sai do computador**

| Para onde | O que recebe | Quando |
|---|---|---|
| Google gratuito | O texto lido. Os nomes que você fixou, e os aprendidos na sessão, vão dentro da frase em que aparecem | É o serviço padrão, ou a reserva do DeepL |
| MyMemory ou DeepL | Só o texto lido | Quando está em uso |
| Servidor próprio de IA | A fala, as duas anteriores com as legendas, quem fala, os nomes da sua lista que aparecem na conversa e o que você escreveu em **Sobre o jogo** | Só se você indicar um. Com a **Legenda rápida**, que ali começa desligada, vão quase todas as falas; sem ela, só as que têm fala anterior ou quem fala com "ele" ou "ela" marcado |
| GitHub e Hugging Face | Só o pedido de download | Só ao instalar a IA local |

A IA local não envia nada: ela roda no seu computador e só o próprio programa fala com ela. O texto continua indo também ao serviço de tradução, mesmo quando a legenda que aparece é a da IA.

Programas da lista **Programas que nunca são traduzidos** ficam de fora, e a tradução pausa quando o título da janela da frente tem palavras como "senha" ou "banco". As duas listas ficam em **Ajustes > Privacidade**.

**O que fica no computador**

| Onde | O que é |
|---|---|
| `%APPDATA%\TelaTradutor\settings.json` | Suas preferências. As chaves ficam criptografadas para o seu usuário do Windows. O nome da última janela escolhida só entra se você ligar o registro (veja abaixo) |
| `%APPDATA%\TelaTradutor\perfis` | Um arquivo de texto por jogo: nomes, correções, sugestões dispensadas e **Sobre o jogo**. Não é criptografado. Uma correção guarda também a fala original |
| `%LOCALAPPDATA%\TelaTradutor\traducoes.dat` | Traduções guardadas, criptografadas. Só existe se você ligar **Lembrar traduções entre sessões**. **Apagar traduções guardadas** remove |
| `%LOCALAPPDATA%\TelaTradutor\logs` | Registro de erros e horários, sem os textos lidos, e `ia-servidor.log`, da IA local. **Desligado de fábrica**: só existe se você ligar **Guardar um registro neste computador** em **Ajustes > Privacidade** |
| `%LOCALAPPDATA%\TelaTradutor\models-6.0.0` | Modelos de leitura |
| `%LOCALAPPDATA%\TelaTradutor\ia` | A IA local, se você instalar. **Remover** apaga |

O Histórico, os nomes aprendidos sozinhos, as últimas falas e, com o registro desligado, a lista de erros do Diagnóstico ficam só na memória e somem ao fechar o programa. Desligar o registro não apaga o que já estava gravado, e no modo **Janela** você escolhe o jogo de novo a cada vez que abre o programa.

## Requisitos e limites

- Windows 10 versão 2004 ou mais novo, 64 bits, e internet para traduzir.
- Placa de vídeo com DirectX 12 é recomendada. Sem ela, a leitura usa o processador e um modelo menor.
- Lê japonês, chinês, coreano, inglês e outras línguas de alfabeto latino, russo, ucraniano e árabe. Não lê híndi, tailandês e outras escritas.
- Letras muito estilizadas, borradas ou pequenas ainda saem erradas.
- Na primeira caixa de fala, um nome desconhecido e sem aspas ou colchetes pode sair colado na frase.
- Jogos dentro do mesmo emulador dividem a mesma lista de nomes.

## Se algo não funcionar

- **Diagnóstico** mostra cada texto lido, a tradução ou o motivo de não aparecer, e quanto tempo cada etapa leva.

  ![Diagnóstico](docs/evidencias/interface-diagnostico.png)

- Tela preta: use janela sem bordas ou ligue **Usar a captura alternativa** em **Ajustes > Captura**.
- Atalho que não responde: outro programa está usando. **Ajustes** mostra qual deles está ocupado.
- Legenda errada: corrija ou peça **Traduzir de novo** no **Histórico**.

![Histórico](docs/evidencias/interface-historico.png)

---

# Para quem programa

C# / .NET 10, WPF, PaddleOCR em ONNX Runtime com DirectML.

- [Arquitetura e decisões](docs/ARQUITETURA.md)
- [Relatório de testes](docs/RELATORIO_DE_TESTES.md)
- [Componentes de terceiros](docs/AVISOS_DE_TERCEIROS.md)

## Compilar

Precisa do SDK do .NET 10 (usado aqui: 10.0.404) e de acesso ao nuget.org. Baixe antes os modelos de leitura, cerca de 200 MB:

```powershell
.\tools\baixar-modelos.ps1
```

O script confere a soma SHA-256 de cada arquivo e recusa os que forem diferentes dos testados. Depois:

```powershell
.\build.ps1 -Publish
```

O resultado fica em `dist`: o `TelaTradutor.exe`, com os modelos dentro, e a pasta `licencas`, que precisa ir junto se você passar o programa adiante.

## Testar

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

## Licenças e marca

O código **ainda não tem uma licença definida**. Enquanto não houver um arquivo `LICENSE`, valem os direitos autorais comuns: publicar aqui não autoriza copiar nem redistribuir.

O nome, o símbolo e o ícone da LN STUDIOS e a letra LN Caminho (`src/TelaTradutor.App/Fonts/LNCaminho-Titulo.ttf`) são reservados. Eles não entram na licença do código, qualquer que ela venha a ser.

Os componentes de terceiros têm as próprias licenças: veja os [avisos](docs/AVISOS_DE_TERCEIROS.md) e os textos completos em [`licencas`](licencas).
