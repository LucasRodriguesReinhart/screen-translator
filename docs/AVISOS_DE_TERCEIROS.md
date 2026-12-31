# Componentes de terceiros

Os textos completos das licenças estão na pasta `licencas`, na raiz do projeto. `build.ps1 -Publish` copia essa pasta e este arquivo para junto do `.exe`. **Quem passar o programa adiante precisa levar a pasta junto.**

## Dentro do programa de computador

| Componente | Uso | Licença | Texto | Origem |
|---|---|---|---|---|
| Modelos PP-OCRv6 e PP-OCRv5 (PaddleOCR, PaddlePaddle Authors) | leitura do texto | Apache 2.0 | `Apache-2.0.txt` | https://huggingface.co/PaddlePaddle |
| ONNX Runtime 1.24.4 | execução dos modelos | MIT | `ONNX-Runtime.txt`, `ONNX-Runtime-terceiros.txt` | https://github.com/microsoft/onnxruntime |
| Microsoft.AI.DirectML 1.15.4 | uso da placa de vídeo | termos da Microsoft | `DirectML.txt`, `DirectML-terceiros.txt` | https://www.nuget.org/packages/Microsoft.AI.DirectML |
| Vortice.Direct3D11, Vortice.DirectX e Vortice.DXGI 3.9.0 | captura da tela | MIT | `Vortice.txt` | https://github.com/amerkoleci/Vortice.Windows |
| Vortice.Mathematics 2.1.0 | usado pelo Vortice | MIT | `Vortice.txt` | https://github.com/amerkoleci/Vortice.Mathematics |
| SharpGen.Runtime e SharpGen.Runtime.COM 2.4.2-beta | usados pelo Vortice | MIT | `SharpGen.txt` | https://github.com/SharpGenTools/SharpGenTools |
| System.Numerics.Tensors 9.0.0 | usado pelo ONNX Runtime | MIT | `dotNET.txt`, `System.Numerics.Tensors-terceiros.txt` | https://github.com/dotnet/runtime |
| .NET 10 e WPF | plataforma, embutida no `.exe` | MIT | `dotNET.txt`, `dotNET-terceiros.txt` | https://github.com/dotnet |
| Modelo de tradução do inglês para o português, **modificado** a partir do Firefox Translations (Mozilla) | tradução neste computador | MPL 2.0 | `MPL-2.0.txt` | https://github.com/mozilla/firefox-translations-models |
| Frequência das palavras em 12 línguas, do wordfreq 3.1 (Robyn Speer), resumida em `dados/linguas.bin` | saber em que língua está o texto | CC BY-SA 4.0 | [texto](https://creativecommons.org/licenses/by-sa/4.0/deed.pt-br) | https://github.com/rspeer/wordfreq |
| Lista word-list 4.0.0 (Sindre Sorhus), usada para montar `dados/palavras.txt` | corrigir palavra lida errado | MIT | `word-list.txt` | https://github.com/sindresorhus/word-list |
| Letra Inter | textos da interface e legendas | SIL Open Font License 1.1 | `Inter-OFL.txt` | https://github.com/rsms/inter |
| Letra Comic Neue | legendas dos quadrinhos | SIL Open Font License 1.1 | `ComicNeue-OFL.txt` | https://github.com/crozynski/comicneue |
| Letra Bangers | legendas dos quadrinhos | SIL Open Font License 1.1 | `Bangers-OFL.txt` | https://github.com/googlefonts/bangers |
| Letra Noto Serif (só as letras latinas) | legendas de livros e notícias | SIL Open Font License 1.1 | `NotoSerif-OFL.txt` | https://github.com/notofonts/latin-greek-cyrillic |

## Dentro do aplicativo de celular

| Componente | Uso | Licença | Origem |
|---|---|---|---|
| ML Kit, reconhecimento de texto 16.0.1 (Google) | leitura do texto | [termos do ML Kit](https://developers.google.com/ml-kit/terms) | https://developers.google.com/ml-kit |
| Biblioteca padrão do Kotlin 2.2.21 (JetBrains) | linguagem | Apache 2.0 | https://github.com/JetBrains/kotlin |
| Modelo de tradução do inglês para o português, **modificado** a partir do Firefox Translations (Mozilla) | tradução no aparelho | MPL 2.0 | https://github.com/mozilla/firefox-translations-models |
| Modelos do Firefox Translations (Mozilla), baixados a cada idioma | tradução no aparelho | MPL 2.0 | https://github.com/mozilla/firefox-translations-models |
| Frequência das palavras em 12 línguas, do wordfreq 3.1 (Robyn Speer), resumida em `dados/linguas.bin` | saber em que língua está o texto | CC BY-SA 4.0 | https://github.com/rspeer/wordfreq |
| Lista word-list 4.0.0 (Sindre Sorhus), usada para montar `dados/palavras.txt` | corrigir palavra lida errado | MIT | https://github.com/sindresorhus/word-list |
| Letra Inter | textos da interface e legendas | SIL Open Font License 1.1 | https://github.com/rsms/inter |
| Letra Comic Neue | legendas dos quadrinhos | SIL Open Font License 1.1 | https://github.com/crozynski/comicneue |
| Letra Bangers | legendas dos quadrinhos | SIL Open Font License 1.1 | https://github.com/googlefonts/bangers |

O ML Kit lê as imagens no aparelho e envia ao Google estatísticas de uso (modelo do aparelho, tempos, erros), sem as imagens nem o texto. Os termos dele pedem que o aplicativo avise isso: está em **Ajustes > Privacidade**.

## Baixados quando a pessoa usa outro idioma

| Componente | Uso | Licença | Origem |
|---|---|---|---|
| Modelos do Firefox Translations (Mozilla) para os outros idiomas | tradução neste computador | MPL 2.0 | https://github.com/mozilla/firefox-translations-models |

Esses são usados como a Mozilla os publica, sem mudança. O código que os executa é deste projeto.

## O modelo que modificamos

O tradutor do inglês para o português (`dados/idiomas/en-pt`) é um arquivo derivado do modelo da Mozilla. Ele continua sob a [Mozilla Public License 2.0](../licencas/MPL-2.0.txt), e qualquer pessoa pode usá-lo, mudá-lo e passá-lo adiante nos termos dela. O arquivo está neste repositório, e o que foi feito com ele, com os scripts e as frases escritas por nós, está em [`tools/tradutor`](../tools/tradutor/LEIA.md). O vocabulário (`vocab.enpt.spm`) é o da Mozilla, sem mudança. A Mozilla não participa deste projeto nem o endossa.

## Baixados só por quem instala a IA local

Não estão no repositório nem no `.exe`. O programa baixa direto da origem, quando a pessoa pede.

| Componente | Uso | Licença | Origem |
|---|---|---|---|
| llama.cpp b13741, versão Windows com Vulkan | executa o modelo | MIT | https://github.com/ggml-org/llama.cpp |
| Hy-MT3 1.8B, arquivo Q4_K_M (Tencent) | modelo padrão | Apache 2.0 | https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF |
| Index-Translate 2B, arquivo Q4_K_M (IndexTeam) | modelo alternativo | Apache 2.0 | https://huggingface.co/IndexTeam/Index-Translate-2B-GGUF |

As licenças dos dois modelos são as declaradas nas páginas deles em 28/12/2026.

## Fotos das páginas de prova

As páginas usadas nos testes e nas imagens do README levam quatro fotos de uso livre, que não vão dentro dos aplicativos: a xícara de café (Rachel Michetti, CC0), o gato (Stefan van der Walt, CC0), a astronauta (NASA, domínio público) e o foguete (SpaceX, domínio público). Elas vêm do pacote scikit-image. Os textos são nossos e inventados.

## Serviços pela internet

O Google Tradutor (acesso gratuito, não oficial), o [MyMemory](https://mymemory.translated.net) e o DeepL não fazem parte do programa. Cada um tem os seus termos de uso.

## O que não é de terceiros e não é livre

O nome e o símbolo da LN STUDIOS (`Brand/Logo.cs`), que aparecem na abertura e no fim de Ajustes, e o ícone do programa (`app.ico`, desenhado em `tools/icone`) são reservados. As licenças OFL que estão na pasta `Fonts` valem só para as letras.
