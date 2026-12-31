# O site do Tela Tradutor

Páginas simples, sem biblioteca nenhuma: `index.html`, `estilo.css`, `site.js`. O que está entre `{{ }}` (versão, tamanho, links de baixar) é preenchido na montagem, e as páginas de termos e privacidade saem de `dados/termos.md` e `dados/privacidade.md`, os mesmos textos dos aplicativos.

```
node site/ferramentas/montar.mjs PASTA      monta o site em PASTA
node site/ferramentas/conferir.mjs PASTA    procura link quebrado, imagem faltando e valor esquecido
```

## Trocar a versão para baixar

Não precisa mexer no site. Os botões apontam para `releases/latest/download/NOME-DO-ARQUIVO`, que é sempre a publicação mais nova.

1. Aumente a versão (`Directory.Build.props` no computador, `versionName` e `versionCode` em `android/app/build.gradle.kts` no celular) e espere os fluxos Windows e Android passarem na `main`.
2. Em Actions, rode **Publicar versao** na `main`. Sem marcar a caixa, ele deixa um rascunho para olhar. Marcada, publica e atualiza o site. Se publicar um rascunho pela página de Releases, rode depois o fluxo **Site** na `main`.

O número da versão, o tamanho e as somas SHA-256 que o site mostra vêm do `versao.json` dessa publicação. O `site/versao.json` daqui só vale enquanto não existe nenhuma.

## Pôr no ar

Em Settings > Pages, escolha **GitHub Actions** em Source. Rode o fluxo **Site** na `main` uma vez. Daí em diante ele publica a cada mudança do site na `main` e a cada **Publicar versao**. Enquanto não houver uma versão publicada, ele monta e confere, mas não põe no ar.

## As páginas de exemplo

O quadrinho, o livro, a notícia, os posts e a receita foram inventados para o site. As ilustrações e as fotos, em `ferramentas/artes/`, foram geradas por inteligência artificial; `ferramentas/arte.mjs` monta os quadros, os balões e os textos em inglês em volta delas. O português deles é o que o aplicativo de computador escreveu, sem retoque. Para refazer:

1. Ponha as fontes em `site/ferramentas/fontes/` (arquivos woff2 dos pacotes `@fontsource` Bangers, Comic Neue, Inter, Libre Franklin, Merriweather e Noto Serif) e rode `node site/ferramentas/arte.mjs`, com o Playwright instalado.
2. Passe cada imagem pelo aplicativo: `TelaTradutor.Tests.exe --preview ORIGINAL.png PORTUGUES.png`, com os modelos de leitura em `models/`.
3. Converta as duas para WebP e guarde em `site/img` com os nomes `-original` e `-portugues`.

As telas do aplicativo saem de `TelaTradutor.Tests.exe --render PASTA AREA` (computador) e dos testes de tela do Android. O cartão que aparece quando alguém manda o link sai de `ferramentas/cartao.mjs`.
