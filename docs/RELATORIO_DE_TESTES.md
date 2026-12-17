# Relatório de testes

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
| Interface desenhada fora da tela (estados e abas) | Conferida nas imagens em `docs/evidencias/interface-*.png` |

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
