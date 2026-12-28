# TelaTradutor 7

Tradutor visual para Windows: lê os pixels da tela (inclusive texto dentro de imagens, jogos e vídeos), traduz e desenha a tradução junto do original.

![Ligar, traduzir e desligar](docs/evidencias/interface-animada.gif)

**Estado desta entrega:** o `.exe` e o motor foram testados em um PC com Windows 10, um monitor a 100% e placa Radeon. Escala real de 125% e 150%, vários monitores, Windows 11 e as APIs pagas não foram testados. Veja [o relatório de testes](docs/RELATORIO_DE_TESTES.md).

## Usar

1. Feche o TelaTradutorV5 e outras versões anteriores.
2. Abra `dist\TelaTradutor.exe`. Não precisa instalar nada. Na primeira vez que ligar, ele extrai os modelos (cerca de 190 MB) para `%LOCALAPPDATA%\TelaTradutor`.
3. Escolha o idioma de destino (Português do Brasil é o padrão).
4. Clique em **LIGAR** (ou `Ctrl+Alt+T`). Na primeira vez ele pede permissão para enviar os textos ao tradutor.
5. **DESLIGAR** remove as legendas na hora.

Em **Tela / Janela / Região** você escolhe o que será lido: um monitor, uma janela específica ou uma área marcada com o mouse.

### Durante o jogo

| Atalho | O que faz |
|---|---|
| `Ctrl+Alt+T` | Liga ou desliga a tradução |
| `Ctrl+Alt+H` | Esconde ou mostra as legendas, para conferir o original |
| `Ctrl+Alt+M` | Troca a janela pela **barra compacta** e vice-versa |

A barra compacta fica por cima do jogo, não rouba o foco, lembra onde você a deixou e fica translúcida quando ninguém mexe nela.

![Barra compacta](docs/evidencias/interface-compacta.png)

**Histórico** guarda tudo o que foi traduzido desde que o programa abriu, com busca e cópia. Fica só na memória: fechar o programa apaga.

Em jogos que escrevem a fala letra a letra, o programa espera a frase ficar pronta antes de traduzir. Dá para desligar em Configurações > Tradução.

### Aparência

Tema claro, escuro ou igual ao do Windows, legendas claras ou escuras e animações que podem ser reduzidas. A página **Legendas** mostra uma prévia com o mesmo desenho usado na tela.

![Configurações](docs/evidencias/interface-configuracoes.png)

## Requisitos

- Windows 10 versão 2004 (build 19041) ou mais novo, 64 bits.
- Internet para a tradução. O reconhecimento é local.
- Placa de vídeo com DirectX 12 é recomendada. Sem ela, o programa usa a CPU com o modelo menor.

## Serviços de tradução (todos gratuitos)

| Serviço | Chave | Observação |
|---|---|---|
| Google gratuito (padrão) | não | Não é uma API oficial: pode limitar ou falhar. |
| MyMemory (reserva automática) | não | API pública gratuita, com limite diário. Assume sozinha quando o Google falha, e “Traduzir de novo” também a consulta. |
| DeepL API Free (opcional) | sim, do plano Free | Só chaves gratuitas (terminam em `:fx`) são aceitas. Se o DeepL falhar ou a cota acabar, o Google assume; “Traduzir de novo”, no Histórico, também consulta o Google. |

Nenhuma opção cobra. As APIs pagas (Azure, Google Cloud) foram removidas; preferências antigas que as usavam voltam para o Google gratuito.

## Letras soltas e telas de digitar nome

Em jogos japoneses, a tela de escolher nome mostra uma grade de letras. Traduzir "あ" ou "き" sozinhos não faz sentido, então o programa reconhece a grade, lê cada casa separadamente (aceitando só kana) e mostra a **leitura** num selo laranja no canto de cada letra: "gi", "ji", "(tsu)" para a letra pequena. Nada disso vai para o tradutor.

Palavras curtas só em kana (nomes, botões) mostram a tradução e a leitura: "キミ" vira "Você (kimi)". Dá para desligar em Configurações > Legendas.

## Idiomas reconhecidos

Japonês, chinês (simplificado e tradicional), inglês e línguas de alfabeto latino; coreano, russo/ucraniano (cirílico) e árabe por modelos extras. Híndi, tailandês e outras escritas não são lidos. Ainda não há opção de baixar modelos de outros idiomas pelo programa.

## Privacidade

- Capturas de tela não são salvas nem enviadas.
- Vão para a internet só o texto reconhecido e os nomes que você fixou: para o serviço escolhido e, quando ele falha ou em “Traduzir de novo”, para a reserva dele (veja a tabela acima). Se você indicar um servidor próprio de IA, ele recebe também as duas falas anteriores e o que você escreveu em Sobre o jogo.
- Há lista de aplicativos nunca traduzidos e pausa quando o título da janela em foco contém palavras como "senha" ou "banco". O texto de uma janela dessas ao lado do jogo também não é enviado.
- "Lembrar traduções entre sessões" vem desligado. Ligado, guarda os textos num arquivo criptografado para o seu usuário do Windows; desligar ou clicar em "Apagar traduções guardadas" remove o arquivo.
- Nomes, correções e sugestões dispensadas de cada jogo ficam em `%APPDATA%\TelaTradutor\perfis`, um arquivo de texto por jogo, só com o que você escreveu, aceitou ou dispensou. Corrigir uma fala guarda também o texto original dela, porque é por ele que a correção volta a valer; esse arquivo não é criptografado. Remover a correção tira o texto de lá, e apagar o arquivo apaga tudo daquele jogo.
- Nomes aprendidos da tela e as últimas falas não vão para o perfil: ficam na memória até você fechar o programa. Se "Lembrar traduções entre sessões" estiver ligado, um nome traduzido sozinho pode estar entre as traduções guardadas, no arquivo criptografado.
- O registro de erros não contém os textos lidos. As chaves de API ficam criptografadas para o seu usuário do Windows.

## Se algo não funcionar

- **Diagnóstico** (clique no rodapé da janela principal) mostra cada texto: reconhecido, traduzido, exibido ou rejeitado, com o motivo, além dos tempos e do registro de erros.
- O Diagnóstico também diz se a leitura usa **GPU (DirectML)** ou **CPU**. No rodapé, cada ponto colorido é uma etapa: captura, leitura e tradutor.
- Tela preta em um jogo: use o modo "janela sem bordas". Tela cheia exclusiva e conteúdo com DRM não podem ser capturados.
- Configurações: `%APPDATA%\TelaTradutor\settings.json`. Registro: `%LOCALAPPDATA%\TelaTradutor\logs`.

## Compilar

Requer o SDK do .NET 10 (usado aqui: 10.0.404) e acesso ao nuget.org. Baixe antes os modelos de OCR:

```powershell
.\tools\baixar-modelos.ps1
```

O `.exe` compilado (cerca de 375 MB) não fica no repositório: passa do limite do GitHub.

```powershell
.\build.ps1 -Publish
```

Os modelos ficam em `models\<nome>\inference.onnx` e `inference.yml`, baixados de `https://huggingface.co/PaddlePaddle/<nome>_onnx`: `PP-OCRv6_small_det`, `PP-OCRv6_small_rec`, `PP-OCRv6_medium_det`, `PP-OCRv6_medium_rec`, `korean_PP-OCRv5_mobile_rec`, `eslav_PP-OCRv5_mobile_rec` e `arabic_PP-OCRv5_mobile_rec`.

O ícone é gerado por `tools\make-icon.ps1`.

Pacotes: Microsoft.ML.OnnxRuntime.DirectML 1.24.4 (com Microsoft.AI.DirectML 1.15.4), Vortice.Direct3D11 e Vortice.DXGI 3.x.

## Testar

```powershell
.\testar.ps1
```

```powershell
.\testar.ps1 -Simulado
```

```powershell
.\testar.ps1 -Tela
```

Os dois primeiros não mostram nada na tela: `-Simulado` roda o ciclo ao vivo com quadros desenhados na memória e um tradutor falso. O programa de testes aceita ainda `--janelas` (abre as janelas fora da área visível) e `--render pasta` (desenha todas em imagens). `-Tela` mostra uma janela de teste no monitor, e `--jogo` abre um jogo de mentira com falas em japonês para testar à mão.

## Documentos

- [Arquitetura e decisões](docs/ARQUITETURA.md)
- [Relatório de testes](docs/RELATORIO_DE_TESTES.md)
- [Componentes de terceiros](docs/AVISOS_DE_TERCEIROS.md)
