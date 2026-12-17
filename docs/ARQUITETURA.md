# Arquitetura

C# / .NET 10, interface WPF, OCR em ONNX Runtime com DirectML.

```
src/TelaTradutor.Core   motor, sem interface
  Capture/              DxgiCapturer, GdiCapturer, ScreenCaptureService, monitores e janelas
  ChangeDetector.cs     blocos de 48 px; devolve as faixas que mudaram
  Ocr/                  TextDetector, DbPostProcessor, TextRecognizer, OcrEngine
  Text/                 agrupamento em frases, filtros com motivo, palpite de idioma
  Translation/          provedores, fila com lotes, cache e espera após falhas
  Layout/               LayoutEngine (posição e colisões)
  Pipeline/             LiveTranslator (ciclo ao vivo), OcrHost, Snapshot
  Settings.cs, Diagnostics.cs
src/TelaTradutor.App    MainWindow, configurações, diagnóstico, seletor de região
  Overlay/              LayeredWindow (Win32) e OverlayWindow (desenho)
tests/                  testes de lógica e cenários na tela
tools/OcrBench          comparação de modelos
```

## Ciclo

1. Captura o monitor.
2. Compara com o quadro anterior. Sem mudança, não faz OCR.
3. Retira as legendas cujo original mudou.
4. Detecta texto nas faixas alteradas (ou no quadro todo) e reconhece. Recorte idêntico sai do cache.
5. Captura de novo e descarta o que mudou enquanto lia.
6. Agrupa linhas em frases; frase igual no mesmo lugar mantém o identificador e a tradução.
7. Envia à tradução só o que não está no cache; o que saiu da tela é cancelado antes do envio.
8. Posiciona e desenha.

Todo o estado das regiões pertence a uma única thread, o que evita condições de corrida.

## Decisões

| Tema | Escolha | Motivo |
|---|---|---|
| Linguagem | C#/.NET + WPF | Acesso direto às APIs do Windows e um único `.exe` sem Python. |
| OCR | PaddleOCR PP-OCRv6 medium (detecção e leitura) na GPU, com segunda detecção numa cópia suavizada só quando a imagem tem granulado; small na CPU | Medido em páginas degradadas: 73,4% com o detector small, 80,1% com medium + suavização. Apache-2.0. |
| Outras escritas | PP-OCRv5 coreano, eslavo e árabe, na CPU | O v6 não lê essas escritas; os extras só rodam em linhas duvidosas. |
| Captura | DXGI Desktop Duplication, com retorno para GDI | No Windows 10, a Windows Graphics Capture desenha uma borda amarela que não pode ser desligada. |
| Camada | Janela Win32 com cor-chave | Ver abaixo. |
| Pós-processamento do detector | Código próprio | Evita distribuir o OpenCV. |
| Tradução | Google gratuito, com reserva automática MyMemory; DeepL Free opcional | Nada pode custar dinheiro. A reserva cobre as falhas do endpoint não oficial. |
| Coerência | Frases quebradas em várias linhas são unidas antes de traduzir | Testado: o Google traduz cada linha isolada mesmo enviadas juntas; unir a frase é o que dá sentido. |
| Descarte por confiança | Linhas abaixo de 0,70 não são traduzidas (ajustável) | `OcrBench --conf`: nas páginas com gabarito nenhuma linha abaixo de 0,70 saiu certa; entre 0,70 e 0,80 metade erra e a legenda leva "(?)". |
| Japonês x chinês | Linha com kana e ideograma fora do Shift-JIS é decodificada de novo só com caracteres japoneses | O modelo lê os dois idiomas e, em imagem borrada, troca 勉強 por 勉强. A nova decodificação usa a mesma saída do modelo (sem custo de tempo). |
| Grades de letras | `Ocr/KanaGrid.cs`: acha colunas/linhas de kana com passo regular, encaixa numa malha e relê cada casa em 3 recortes, só com kana permitido | Tela de nome de jogo: antes, colunas como "あかさたなはまやら" eram traduzidas como frases. Proteção: só vira grade se as vizinhas compartilham vogal ou consoante (tabela de kana), o que frases reais não fazem. |
| Interface | Tema claro creme/laranja, janela sem moldura padrão, mascote em pixel-art | Mascote desenhado em código (`Mascot.cs`); o corpo é uma forma única para não abrir frestas ao animar. |

### Por que a camada não é uma janela WPF transparente

`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` impede o programa de ler as próprias legendas. Em experimento nesta máquina:

- WPF `AllowsTransparency`: a exclusão foi recusada (erro 8).
- Janela com "vidro" do DWM: a exclusão funcionou, mas os cliques não atravessavam.
- Janela Win32 layered com cor-chave: exclusão e passagem de cliques funcionaram, no DXGI e no GDI.

Consequência: a opacidade vale para a legenda inteira (texto incluído) e os cantos são retos.

### DirectML

O Windows 10 traz um `DirectML.dll` antigo. Se ele for carregado, a GPU falha com `887A0004`. O programa carrega a versão empacotada pelo caminho completo antes de criar a sessão.

### Interface (7.0)

- **Paletas.** `Palette.Light.xaml` e `Palette.Dark.xaml` têm as mesmas chaves; `ThemeManager` troca a primeira da lista com o programa aberto. Nenhuma cor de tema fica escrita nas janelas.
- **Movimento.** Todas as animações passam por `Motion`, que tem poucas curvas e respeita "Reduzir animações" e a opção do Windows. Enfeites contínuos só rodam com a janela em uso e a 30 quadros por segundo: durante o jogo, o programa fica parado.
- **As animações não custam leitura.** As janelas do próprio programa são registradas em `DesktopInfo.RegisterOwn` e deixam de contar como mudança de tela.
- **Legendas novas** se abrem em 150 ms, no sentido da leitura. Texto que só mudou no mesmo lugar troca direto, e uma página inteira nova aparece de uma vez.
- **Barra compacta.** `WS_EX_NOACTIVATE`: clicar nela não tira o foco do jogo.

### Diálogo digitado letra a letra (7.0)

`TypingGate` percebe que o texto cresceu no mesmo lugar e segura o envio até ele parar por 320 ms (140 ms se a frase terminou com pontuação), por no máximo 6 s.

## Comparação de OCR

Páginas sintéticas com gabarito (57 textos), Ryzen 5 5500 e Radeon RX 6600. Tempos médios por página. Saída completa em [comparacao-ocr.txt](evidencias/comparacao-ocr.txt).

| Modelo | Textos detectados | Japonês | Latim | Detecção GPU / CPU | Reconhecimento GPU / CPU |
|---|---|---|---|---|---|
| PP-OCRv6 small | 57/57 | 98 a 100% | 100% | 44 / 215 ms | 312 / 319 ms |
| PP-OCRv6 medium | 57/57 | 100% | 99,6 a 100% | 76 / 948 ms | 394 / 1537 ms |
| PP-OCRv5 mobile | 57/57 | 97 a 100% | 99% | 37 / 221 ms | 268 / 472 ms |
| Windows OCR (pt-BR) | 26/57 | 0 a 5% | 97% | — | — |

- Combinação adotada na GPU, detector small com reconhecedor medium: 57/57 detectados, 98 a 100% por categoria, detecção em 38 ms por página.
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
| Medium + cópia suavizada (adotado) | 80,1% | 87% | 42% | 73% | 98% | 100% |

Testados e descartados por não melhorarem: segunda detecção ampliada 2x para letras pequenas, releitura das linhas duvidosas com variações da imagem, segundo modelo de leitura e limiares de detecção menores. O custo da escolha: a detecção passou de cerca de 55 ms para 200 ms e a memória reservada para cerca de 1,8 GB.

JPEG muito forte continua difícil (42%): a compressão destrói os traços dos caracteres.

### Otimização de 01/12/2026

| Método | Média | Borrado | JPEG | Ruído | Pequeno | Limpa | Tempo/página |
|---|---|---|---|---|---|---|---|
| 6.1 | 80,2% | 87% | 42% | 73% | 98% | 100% | 880 ms |
| Lotes por largura + suavização só com granulado + japonês sem chinês | 80,0% | 88% | 41% | 73% | 98% | 100% | **608 ms** |

Na tela limpa a detecção caiu de 484 ms para 200 ms (a passada suavizada não roda mais) e ler 45 linhas, de 1,72 s para cerca de 0,9 s. Também testados e descartados: modelo de leitura small (77,3%, só 25 ms mais rápido por página), reler linhas fracas de uma cópia suavizada (igual, +34 ms) e votar com a imagem invertida.

## Problemas da V5 e o que mudou

| V5 | Agora |
|---|---|
| Tesseract, confiança < 37 descartada em silêncio | PaddleOCR; todo descarte tem motivo no diagnóstico |
| Escondia a camada para capturar (piscava) | Camada excluída da captura |
| Um hash do quadro inteiro | Faixas alteradas e cache por recorte |
| Uma frase por pedido | Lotes, cache, cancelamento |
| Balões podiam se sobrepor | Layout sem sobreposição entre legendas; o que não cabe é relatado |
| Só o monitor principal | Monitor, janela ou região |
