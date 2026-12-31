// O que os pontos da imagem dizem do texto original: cores, contorno, peso das letras, fundo liso em volta e o fundo sem as
// letras. As mesmas contas do programa de PC (TextLook.cs e Backdrop.cs). Imagem em RGBA, como a captura do Android entrega.
#pragma once
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <vector>

namespace olho {

struct Image {
    const uint8_t* data;
    int width, height, stride;
    const uint8_t* at(int x, int y) const { return data + (size_t)y * stride + (size_t)x * 4; }
};

struct Rect {
    int x, y, w, h;
    int right() const { return x + w; }
    int bottom() const { return y + h; }
    bool empty() const { return w <= 0 || h <= 0; }
    Rect grown(int by) const { return {x - by, y - by, w + 2 * by, h + 2 * by}; }
    Rect cut(const Image& i) const {
        int l = std::max(x, 0), t = std::max(y, 0), r = std::min(right(), i.width), b = std::min(bottom(), i.height);
        return {l, t, std::max(0, r - l), std::max(0, b - t)};
    }
};

// "stem": a largura das hastes das letras, em partes do tamanho delas; 0 = nao deu para medir. "contrast": os tracos deitados em partes delas.
struct Look { int background, foreground, outline; float stem; Rect room; int inset; float contrast; };

// "letter": o tamanho da letra, em pixels.
Look look(const Image& image, const std::vector<Rect>& lines, int lineHeight, float letter);
// O que se sabe de uma linha pelo que esta escrito nela: quanto as letras sobem e descem da linha de base, em partes do tamanho
// delas, se ha minusculas bastantes para medir, e se comeca ou acaba com um traco fino ("I", "!"), que o leitor de texto as vezes
// deixa fora da caixa.
struct Said { float up, down; bool small, thinStart, thinEnd; };
struct Ink { Rect box; float small; int before = 0, after = 0; };
// A caixa justa na tinta de verdade, e a altura das minusculas em pixels (0 = nao se sabe). A do leitor de texto e quase isso: corta
// a perna de um "p" ou esquece o "I" do comeco. "before", "after": ate onde vai, antes e depois dela, o que parece ser mais palavras da
// mesma linha, que o leitor pulou.
Ink ink(const Image& image, Rect line, const Said& said);
// Um balao, um quadro de texto, uma placa: papel liso com um fim. "spans": a cada "step" pontos desde "top", de onde a onde ele vai em
// volta do texto. "fill": quanto do retangulo em volta ele ocupa (1 = e um retangulo).
struct Balloon { int top = 0; float fill = 0; std::vector<int32_t> spans; };
// "of": o balao de cada linha (-1 = nenhum: papel sem fim, ou desenho).
struct Balloons { int step = 1; std::vector<int> of; std::vector<Balloon> list; };
Balloons balloons(const Image& image, const std::vector<Rect>& lines);
// Colunas, linhas e as cores da malha, 0xRRGGBB. Num desenho que a malha nao segue, um no para cada ponto da caixa. "text": onde o
// original esta; "paper": as faixas do balao que vao ser pintadas, uma por altura (vazio = a caixa toda), e so elas contam.
std::vector<int32_t> behind(const Image& image, Rect box, Rect text, const std::vector<Rect>& paper, int lineHeight, int ink, int edge);
void sign(const Image& image, int cell, uint8_t* into);
// Acerta uma legenda para uma janela que deixa passar parte do que ha embaixo (o Android limita a opacidade de quem fica por cima dos
// outros): "paint" sai de um jeito que, somado ao original, da a cor pedida. "box" e o lugar dela na imagem.
// "was" e "is": o que a propria janela faz com o resto da tela (cor x times + plus) na imagem e quando a legenda aparecer.
struct Shade { float times = 1, plus = 0; };
void veil(const Image& image, Rect box, uint8_t* paint, int width, int height, float opacity, Shade was, Shade is);
// A tela como vai ficar. "tone" passa a imagem inteira de um tom para o outro; "lay" poe nela, ja com o tom "is", a legenda "paint",
// que fica em (x, y) na tela do aparelho, onde cada ponto da imagem vale "factor".
void tone(uint8_t* data, int width, int height, int stride, Shade was, Shade is);
void lay(uint8_t* data, int width, int height, int stride, const uint8_t* paint, int x, int y, int wide, int tall, float factor, float opacity, Shade is);

} // namespace olho
