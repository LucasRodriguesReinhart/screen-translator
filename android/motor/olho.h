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

struct Look { int background, foreground, outline, weight; Rect room; int inset; };

// "letter": o tamanho da letra, em pixels, tirado da altura da linha.
Look look(const Image& image, const std::vector<Rect>& lines, int lineHeight, float letter);
// Colunas, linhas e as cores da malha, 0xRRGGBB.
std::vector<int32_t> behind(const Image& image, Rect box, int lineHeight, int ink, int edge);
void sign(const Image& image, int cell, uint8_t* into);
// Acerta uma legenda para uma janela que deixa passar parte do que ha embaixo (o Android limita a opacidade de quem fica por cima dos
// outros): "paint" sai de um jeito que, somado ao original, da a cor pedida. "box" e o lugar dela na imagem.
// "was" e "is": o que a propria janela faz com o resto da tela (cor x times + plus) na imagem e quando a legenda aparecer.
struct Shade { float times = 1, plus = 0; };
void veil(const Image& image, Rect box, uint8_t* paint, int width, int height, float opacity, Shade was, Shade is);

} // namespace olho
