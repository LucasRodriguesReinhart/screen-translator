# O tradutor do inglês para o português

O modelo que vai dentro dos dois aplicativos (`dados/idiomas/en-pt`) parte do modelo pequeno que a Mozilla publica para o Firefox e segue treinando em três coisas que ele não sabia: fala de quadrinho, manchete e título de post, e português do Brasil.

É um arquivo derivado do da Mozilla e fica sob a mesma licença, a [Mozilla Public License 2.0](../../licencas/MPL-2.0.txt). Estes scripts são a receita da mudança.

## De onde vem cada coisa

Tudo do servidor público da Mozilla, `https://storage.googleapis.com/moz-fx-translations-data--303e-prod-translations-data/`:

| Arquivo nesta pasta de trabalho | O que é |
|---|---|
| `aluno.npz` | O modelo pequeno antes de virar 8 bits (`models/en-pt/…/student-finetuned/`) |
| `molde.bin` | O mesmo, em 8 bits (`models/en-pt/…/exported/`) |
| `lista.bin` | A lista de atalhos dele (`lex.50.50.enpt.s2t.bin`, na mesma pasta) |
| `vocab.spm` | O vocabulário, que não muda |
| `professor-ct2` | O modelo grande, convertido com `ct2-marian-converter` |
| legendas e textos | O corpus com que ela treinou, baixado por `falas.py` |

E dois arquivos nossos: `maos.txt`, com 1.700 falas escritas à mão, e `prova.txt`, com as frases que só servem para conferir e nunca entram no treino. `moldes.py` junta construções que faltavam ("I told you to…", "Don't you dare…") com ações de história, e manchetes com nomes de série.

## Passo a passo

Numa pasta de trabalho com os arquivos acima, com Python 3.12 e `torch`, `sentencepiece`, `ctranslate2`, `numpy`:

```
python falas.py                                  # 1. legendas e textos gerais
python prof.py 0                                 # 2. o modelo grande traduz falas curtas
python dados.py                                  # 3. os pares: à mão, do professor e gerais
python mar.py                                    #    aprende a separar Brasil de Portugal
python gente.py 280000                           # 4. legendas de brasileiros que o modelo acha possíveis
python junta.py                                  # 5. o que fica, e o que se guarda para medir
python treino.py aluno.npz 2 1 a.npz             # 6. duas horas em 4 processadores
python mistura.py aluno.npz a.npz 0.6 meio.npz   #    volta parte do caminho, para não esquecer o resto
python treino.py meio.npz 2 2 b.npz 1.2e-4       #    segunda rodada, a partir da mistura
python mistura.py aluno.npz b.npz 0.72 fim.npz   #    e a mistura final
python mede.py aluno.npz b.npz fim.npz           # 7. antes e depois
python modelo.py fim.npz prova.txt               #    e ler as respostas: a nota sozinha engana
python exporta.py fim.npz molde.bin novo.bin frases.tsv         # 8. 8 bits
for i in 0 1 2 3; do python dita.py fim.npz dita$i.tsv $i 4 8 & done; wait   # 9. o que ele diria sem a lista de atalhos
python lista.py lista.bin nova.bin treino2.tsv gente2.tsv -- dita?.tsv     #    e a lista, com as palavras que faltavam
python coloca.py NUMERO novo.bin nova.bin vocab.spm             # 10. dentro dos aplicativos
```

`frases.tsv` são umas 300 linhas de `val.tsv`, só com o inglês e o português.

## A lista de palavras lidas errado

`dados/palavras.txt` não é do modelo: é com ela que os dois aplicativos corrigem, antes de traduzir, a palavra que o leitor de texto leu com uma letra trocada ("kinq" → "king"). Tem as 10 mil palavras mais comuns das mesmas legendas e textos, e as raras, nomes e gírias que a regra trocaria por engano. Para refazer, com um dicionário de uma palavra por linha (o do pacote [`word-list`](https://github.com/sindresorhus/word-list)):

```
python palavras.py dicionario.txt en.txt falas:legendas.tsv > ../../dados/palavras.txt
```

Uma gíria ou um nome que ela estraga entra em `OWN`, no começo do script.

## O caderno de treino das pessoas

Quem permite o treino nos aplicativos guarda no próprio aparelho um `caderno-de-treino.txt`, e pode mandar esse arquivo se quiser. Nada chega sozinho. Para usar um: ponha na pasta de trabalho, com um nome que comece por `caderno-de-treino`, leia o que está nele, e refaça do passo 3 em diante. Só entra no treino o que a pessoa corrigiu.
