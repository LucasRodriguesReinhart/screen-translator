#include "olho.h"
#include <cstring>

namespace olho {

// Diferenca, na soma dos tres canais, a partir da qual um ponto e tinta.
static constexpr int Ink = 90;
static constexpr int RowsPerLine = 9, MaxLines = 4, MaxWidth = 700;

static int luma(int r, int g, int b) { return (r * 77 + g * 150 + b * 29) >> 8; }
static int lumaOf(int rgb) { return luma(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255); }
static int plainOn(int back) { return lumaOf(back) > 128 ? 0x101214 : 0xFFFFFF; }

// A cor do meio (pela luz) da volta de um retangulo: quase toda ela e papel.
static int around(const Image& image, Rect r) {
    int step = std::max(1, (r.w + r.h) / 100), count = 0;
    uint32_t found[520];
    auto add = [&](int x, int y) {
        if (count == 512) return;
        const uint8_t* p = image.at(x, y);
        found[count++] = (uint32_t)luma(p[0], p[1], p[2]) << 24 | p[0] << 16 | p[1] << 8 | p[2];
    };
    for (int x = r.x; x < r.right(); x += step) { add(x, r.y); add(x, r.bottom() - 1); }
    for (int y = r.y; y < r.bottom(); y += step) { add(r.x, y); add(r.right() - 1, y); }
    if (count == 0) return 0xFFFFFF;
    std::nth_element(found, found + count / 2, found + count);
    return (int)(found[count / 2] & 0xFFFFFF);
}

static inline int far(const Image& image, int x, int y, int back, bool* lighter = nullptr) {
    const uint8_t* p = image.at(std::min(std::max(x, 0), image.width - 1), y);
    int r = p[0] - (back >> 16 & 255), g = p[1] - (back >> 8 & 255), b = p[2] - (back & 255);
    if (lighter) *lighter = b * 29 + g * 150 + r * 77 > 0;
    return abs(r) + abs(g) + abs(b);
}

namespace {
// Um lado do fundo: a tinta mais clara ou a mais escura que ele. Letra com contorno tem as duas.
struct Side {
    int levels[766] = {};
    int total = 0, strong = 0, solid = 0, touching = 0, top = 0;
    int64_t red = 0, green = 0, blue = 0;
    void count(int f) { levels[f]++; total++; }
    // A distancia da tinta cheia, sem contar meia duzia de pontos fora da curva.
    void close() {
        for (int level = 765, above = 0; level >= 0 && total > 0; level--)
            if ((above += levels[level]) >= std::max(3, total / 50)) { top = level; return; }
    }
    int color() const { return (int)(red / solid) << 16 | (int)(green / solid) << 8 | (int)(blue / solid); }
};

struct Sampled { Rect box; int back; };
} // namespace

// As alturas que se le de uma linha: o miolo dela, onde passam as hastes das letras.
template <class F> static void scan(const Rect& line, F row) {
    int rows = std::min(RowsPerLine, line.h);
    for (int i = 0; i < rows; i++) row(line.y + (int)((float)line.h * (0.22f + 0.56f * (float)i / RowsPerLine)));
}

// O peso das letras, pela largura das hastes comparada com a altura da linha.
static int heft(const Image& image, const std::vector<Sampled>& lines, int color, int lineHeight, float letter) {
    std::vector<float> strokes;
    for (auto& [box, paper] : lines) {
        int pr = paper >> 16 & 255, pg = paper >> 8 & 255, pb = paper & 255;
        float r = (float)((color >> 16 & 255) - pr), g = (float)((color >> 8 & 255) - pg), b = (float)((color & 255) - pb);
        float length = r * r + g * g + b * b;
        if (length < 900) continue;
        const Rect& line = box;
        scan(line, [&](int y) {
            float run = 0;
            for (int x = line.x; x <= line.right(); x++) {
                float cover = 0;
                if (x < line.right()) {
                    const uint8_t* p = image.at(x, y);
                    cover = ((float)(p[0] - pr) * r + (float)(p[1] - pg) * g + (float)(p[2] - pb) * b) / length;
                }
                if (cover > 0.12f) { run += std::min(1.f, cover); continue; }
                if (run > 0.4f && run < (float)lineHeight * 0.5f) strokes.push_back(run);
                run = 0;
            }
        });
    }
    if (strokes.size() < 6) return 600;
    auto middle = strokes.begin() + (long)(strokes.size() * 2 / 5);
    std::nth_element(strokes.begin(), middle, strokes.end());
    float stem = *middle / letter;
    // Na Inter: 0,088 na letra comum, 0,126 na 600 e 0,146 na 700. As outras fontes comuns ficam perto disso.
    return stem < 0.107f ? 400 : stem < 0.1365f ? 600 : 700;
}

// Quanto o fundo liso continua para cada lado. Num balao, e o lugar que a traducao mais comprida pode usar.
static Rect freeRoom(const Image& image, Rect area, int back, int lineHeight) {
    int left = area.x, right = area.right(), top = area.y, bottom = area.bottom();
    int side = std::max(lineHeight * 3, area.w / 2), rise = std::max(4, lineHeight * 3 / 2);
    auto upright = [&](int x) { for (int y = top; y < bottom; y += 3) if (far(image, x, y, back) > 48) return false; return true; };
    auto level = [&](int y) { for (int x = left; x < right; x += 3) if (far(image, x, y, back) > 48) return false; return true; };
    bool l = true, r = true, t = true, b = true;
    for (int step = 1; step <= std::max(side, rise) && (l || r || t || b); step++) {
        if (l && (l = step <= side && left > 0 && upright(left - 1))) left--;
        if (r && (r = step <= side && right < image.width && upright(right))) right++;
        if (t && (t = step <= rise && top > 0 && level(top - 1))) top--;
        if (b && (b = step <= rise && bottom < image.height && level(bottom))) bottom++;
    }
    return {left, top, right - left, bottom - top};
}

Look look(const Image& image, const std::vector<Rect>& all, int lineHeight, float letter) {
    Rect bounds = all[0];
    for (auto& l : all) {
        int right = std::max(bounds.right(), l.right()), bottom = std::max(bounds.bottom(), l.bottom());
        bounds.x = std::min(bounds.x, l.x); bounds.y = std::min(bounds.y, l.y);
        bounds.w = right - bounds.x; bounds.h = bottom - bounds.y;
    }
    Rect area = bounds.cut(image);
    if (area.empty()) return {0x101214, 0xFFFFFF, -1, 600, bounds, 0};
    int back = around(image, area.grown(2).cut(image));
    // De um texto comprido bastam algumas linhas, do comeco ao fim.
    std::vector<Sampled> picked;
    int count = std::min(MaxLines, (int)all.size());
    for (int i = 0; i < count; i++) {
        Rect line = all[(size_t)i * all.size() / (size_t)count].cut(image);
        if (line.w <= 1 || line.h <= 3) continue;
        int paper = around(image, line.grown(2).cut(image));
        line.w = std::min(line.w, MaxWidth);
        picked.push_back({line, paper});
    }
    Side light, dark;
    for (auto& [box, paper] : picked) {
        const Rect& line = box;
        int own = paper;
        scan(line, [&](int y) {
            for (int x = line.x; x < line.right(); x++) {
                bool lighter;
                int f = far(image, x, y, own, &lighter);
                if (f >= Ink) (lighter ? light : dark).count(f);
            }
        });
    }
    light.close();
    dark.close();
    Rect room = freeRoom(image, area, back, lineHeight);
    if (light.total + dark.total == 0) return {back, plainOn(back), -1, 600, room, 0};
    int first = bounds.right();
    for (auto& [box, paper] : picked) {
        const Rect& line = box;
        int own = paper;
        scan(line, [&](int y) {
            for (int x = line.x; x < line.right(); x++) {
                bool lighter;
                int f = far(image, x, y, own, &lighter);
                Side& side = lighter ? light : dark;
                if (f < Ink || (float)f < (float)side.top * 0.7f) continue;
                first = std::min(first, x);
                side.strong++;
                if ((float)f >= (float)side.top * 0.9f) {
                    const uint8_t* p = image.at(x, y);
                    side.red += p[0]; side.green += p[1]; side.blue += p[2];
                    side.solid++;
                }
                // Vizinho do papel, e nao da outra tinta.
                auto near = [&](int at) { return at >= line.x && at < line.right() && far(image, at, y, own) < Ink / 2 && far(image, at + (at > x ? 1 : -1), y, own) < Ink / 2; };
                if (near(x - 1) || near(x + 1) || near(x - 2) || near(x + 2)) side.touching++;
            }
        });
    }
    Side* main = light.strong >= dark.strong ? &light : &dark;
    Side* other = main == &light ? &dark : &light;
    int outline = -1;
    if (other->solid > 0 && main->solid > 0 && other->strong * 4 > main->strong && (float)std::min(light.top, dark.top) > Ink * 1.6f) {
        // Quem encosta no papel e o contorno; a letra esta dentro dele.
        if ((float)main->touching / (float)main->strong > (float)other->touching / (float)other->strong) std::swap(main, other);
        outline = other->color();
    }
    int color = main->solid > 0 ? main->color() : plainOn(back);
    // Letra apagada demais no fundo lido: a traducao precisa ser lida sem esforco.
    if (outline < 0 && abs(lumaOf(color) - lumaOf(back)) < 48) color = plainOn(back);
    int weight = outline >= 0 ? 700 : heft(image, picked, color, lineHeight, letter);
    return {back, color, outline, weight, room, std::max(0, first - bounds.x)};
}

// ---- o fundo sem as letras ----

namespace {
struct Color {
    float r = 0, g = 0, b = 0, w = 0;
    Color operator+(const Color& o) const { return {r + o.r, g + o.g, b + o.b, w + o.w}; }
    Color operator*(float f) const { return {r * f, g * f, b * f, w * f}; }
};
}

static int packed(const Color& c) {
    auto level = [](float v) { return std::min(255, std::max(0, (int)(v + 0.5f))); };
    return level(c.r) << 16 | level(c.g) << 8 | level(c.b);
}

std::vector<int32_t> behind(const Image& image, Rect box, int lineHeight, int ink, int edge) {
    // Diferenca por canal que o olho nao ve num fundo liso: vira uma cor so.
    constexpr float Even = 3;
    // Na soma dos tres canais: mais perto que isto da cor das letras, o ponto e letra; mais longe que Step do vizinho, tambem.
    constexpr int Apart = 66, Step = 40;
    box = box.cut(image);
    if (box.empty()) return {1, 1, 0};
    float cell = std::min(18.f, std::max(8.f, (float)lineHeight * 0.25f));
    int columns = std::min(63, std::max(1, (int)lroundf((float)box.w / cell))) + 1, rows = std::min(63, std::max(1, (int)lroundf((float)box.h / cell))) + 1;
    float stepX = (float)box.w / (float)(columns - 1), stepY = (float)box.h / (float)(rows - 1);
    int reach = std::max(2, (int)ceilf((float)lineHeight * 0.1f)), skip = std::max(1, (int)(std::min(stepX, stepY) / 6));
    auto near = [](const uint8_t* p, int rgb) { return abs(p[0] - (rgb >> 16 & 255)) + abs(p[1] - (rgb >> 8 & 255)) + abs(p[2] - (rgb & 255)) < Apart; };
    auto differ = [](const uint8_t* a, const uint8_t* b) { return abs(a[0] - b[0]) + abs(a[1] - b[1]) + abs(a[2] - b[2]) > Step; };

    // Cor de cada no, com uma borda em volta, e quanto se confia nela (0 = so ha letra ali).
    const int wide = columns + 2;
    std::vector<Color> seen((size_t)wide * (size_t)(rows + 2));
    Color sum;
    for (int r = 0; r < rows; r++)
        for (int c = 0; c < columns; c++) {
            int left = std::max(0, (int)((float)box.x + ((float)c - 0.5f) * stepX)), right = std::min(image.width, (int)((float)box.x + ((float)c + 0.5f) * stepX) + 1);
            int top = std::max(0, (int)((float)box.y + ((float)r - 0.5f) * stepY)), bottom = std::min(image.height, (int)((float)box.y + ((float)r + 0.5f) * stepY) + 1);
            int red = 0, green = 0, blue = 0, hits = 0, all = 0;
            for (int y = top; y < bottom; y += skip)
                for (int x = left; x < right; x += skip) {
                    all++;
                    const uint8_t* p = image.at(x, y);
                    if ((ink >= 0 && near(p, ink)) || (edge >= 0 && near(p, edge))) continue;
                    // Fundo e o ponto que combina com os que estao a uma haste de letra dele, para os quatro lados.
                    if (differ(p, image.at(std::max(0, x - reach), y)) || differ(p, image.at(std::min(image.width - 1, x + reach), y))
                        || differ(p, image.at(x, std::max(0, y - reach))) || differ(p, image.at(x, std::min(image.height - 1, y + reach)))) continue;
                    red += p[0]; green += p[1]; blue += p[2]; hits++;
                }
            if (hits * 12 < all || hits == 0) continue;
            float each = 1.f / (float)hits;
            Color color{(float)red * each, (float)green * each, (float)blue * each, 0};
            sum = sum + color + Color{0, 0, 0, 1};
            color.w = 12.f * (float)hits / (float)all;
            seen[(size_t)((r + 1) * wide + c + 1)] = color;
        }
    // Nada alem de letras e de desenho miudo: o tom do meio da volta da caixa.
    if (sum.w == 0) return {1, 1, around(image, box)};

    // Cada no fica entre o que se viu nele e a media dos vizinhos; sem ter visto nada, so a media. Ate assentar.
    std::vector<Color> nodes(seen.size());
    const Color middle = sum * (1.f / sum.w);
    for (size_t i = 0; i < seen.size(); i++) nodes[i] = seen[i].w > 0 ? seen[i] : middle;
    for (int turn = 0; turn < 48; turn++) {
        float moved = 0;
        for (int step = 0; step < rows * columns; step++) {
            int i = turn % 2 == 0 ? step : rows * columns - 1 - step, r = i / columns + 1, c = i % columns + 1, at = r * wide + c;
            Color total;
            float count = 0;
            auto take = [&](int from) { total = total + nodes[(size_t)from]; count++; };
            if (r > 1) take(at - wide);
            if (r < rows) take(at + wide);
            if (c > 1) take(at - 1);
            if (c < columns) take(at + 1);
            const Color& own = seen[(size_t)at];
            Color& node = nodes[(size_t)at];
            Color next = (total + own * own.w) * (1.f / (count + own.w));
            // Um passo a mais na mesma direcao: chega ao lugar em muito menos voltas.
            if (own.w == 0) next = next + (next + node * -1.f) * 0.6f;
            moved = std::max(moved, std::max(fabsf(next.r - node.r), std::max(fabsf(next.g - node.g), fabsf(next.b - node.b))));
            node = next;
        }
        if (moved < 0.25f) break;
    }
    std::vector<int32_t> out{columns, rows};
    out.reserve((size_t)(columns * rows + 2));
    Color low{255, 255, 255, 0}, high;
    for (int r = 1; r <= rows; r++)
        for (int c = 1; c <= columns; c++) {
            const Color& n = nodes[(size_t)(r * wide + c)];
            low = {std::min(low.r, n.r), std::min(low.g, n.g), std::min(low.b, n.b), 0};
            high = {std::max(high.r, n.r), std::max(high.g, n.g), std::max(high.b, n.b), 0};
            out.push_back(packed(n));
        }
    if (high.r - low.r > Even || high.g - low.g > Even || high.b - low.b > Even) return out;
    std::nth_element(out.begin() + 2, out.begin() + 2 + (long)(out.size() - 2) / 2, out.end());
    return {1, 1, out[2 + (out.size() - 2) / 2]};
}

// ---- o que mudou ----

// Brilho medio e textura (soma das diferencas entre vizinhos) de cada quadradinho, lendo um ponto a cada quatro.
void sign(const Image& image, int cell, uint8_t* into) {
    int columns = (image.width + cell - 1) / cell;
    std::vector<int> light((size_t)columns), rough((size_t)columns), points((size_t)columns);
    for (int top = 0; top < image.height; top += cell) {
        std::fill(light.begin(), light.end(), 0);
        std::fill(rough.begin(), rough.end(), 0);
        std::fill(points.begin(), points.end(), 0);
        for (int y = top; y < std::min(image.height, top + cell); y += 4) {
            const uint8_t* row = image.at(0, y);
            for (int c = 0; c < columns; c++) {
                int last = -1;
                for (int x = c * cell; x < std::min(image.width, (c + 1) * cell); x += 2) {
                    const uint8_t* p = row + (size_t)x * 4;
                    int l = (p[0] + 2 * p[1] + p[2]) >> 2;
                    light[(size_t)c] += l;
                    if (last >= 0) rough[(size_t)c] += abs(l - last);
                    last = l;
                    points[(size_t)c]++;
                }
            }
        }
        for (int c = 0; c < columns; c++) {
            int n = std::max(1, points[(size_t)c]);
            *into++ = (uint8_t)(light[(size_t)c] / n);
            *into++ = (uint8_t)std::min(255, rough[(size_t)c] * 4 / n);
        }
    }
}

// ---- a legenda que nao pode ser opaca ----

// Quanto do original se aceita ver atraves da legenda, em troca de um fundo mais perto do dele (de 0 a 255). O mesmo de Shade.kt.
static constexpr float Ghost = 5;

void veil(const Image& image, Rect box, uint8_t* paint, int width, int height, float opacity, Shade was, Shade is) {
    Rect area = box.cut(image);
    if (area.empty() || width <= 0 || height <= 0 || opacity >= 1) return;
    float through = 1 - opacity;
    // O claro e o escuro do original em cada cor, sem contar um ponto perdido.
    int counts[3][256] = {};
    for (int y = area.y; y < area.bottom(); y++) {
        const uint8_t* p = image.at(area.x, y);
        for (int x = 0; x < area.w; x++, p += 4) for (int c = 0; c < 3; c++) counts[c][p[c]]++;
    }
    int few = area.w * area.h / 200;
    float low[3], high[3];
    for (int c = 0; c < 3; c++) {
        int darkest = 0, lightest = 255;
        for (int n = counts[c][0]; n <= few && darkest < 255; n += counts[c][darkest]) darkest++;
        for (int n = counts[c][255]; n <= few && lightest > 0; n += counts[c][lightest]) lightest--;
        // O mais claro que da para mostrar por igual em cima do ponto mais escuro, e o mais escuro em cima do mais claro.
        high[c] = std::min(255.f, 255 * opacity + through * ((float)darkest - was.plus) / was.times + Ghost);
        low[c] = std::max(0.f, through * ((float)lightest - was.plus) / was.times - Ghost);
        if (low[c] > high[c]) low[c] = high[c] = (low[c] + high[c]) / 2;
    }
    bool same = width == box.w && height == box.h;
    float sx = (float)box.w / (float)width, sy = (float)box.h / (float)height;
    for (int y = 0; y < height; y++) {
        uint8_t* out = paint + (size_t)y * (size_t)width * 4;
        float v = std::clamp(((float)y + .5f) * sy - .5f + (float)box.y, 0.f, (float)image.height - 1);
        int y0 = (int)v, y1 = std::min(y0 + 1, image.height - 1);
        float fy = v - (float)y0;
        for (int x = 0; x < width; x++, out += 4) {
            int a = out[3];
            if (a == 0) continue;
            float under[3];
            if (same) {
                const uint8_t* p = image.at(std::clamp(box.x + x, 0, image.width - 1), y0);
                for (int c = 0; c < 3; c++) under[c] = p[c];
            } else {
                float u = std::clamp(((float)x + .5f) * sx - .5f + (float)box.x, 0.f, (float)image.width - 1);
                int x0 = (int)u, x1 = std::min(x0 + 1, image.width - 1);
                float fx = u - (float)x0;
                const uint8_t *p = image.at(x0, y0), *q = image.at(x1, y0), *r = image.at(x0, y1), *s = image.at(x1, y1);
                for (int c = 0; c < 3; c++) under[c] = ((float)p[c] * (1 - fx) + (float)q[c] * fx) * (1 - fy) + ((float)r[c] * (1 - fx) + (float)s[c] * fx) * fy;
            }
            for (int c = 0; c < 3; c++) {
                // As cores vem multiplicadas pela transparencia, como o Android as guarda.
                float color = ((float)out[c] * 255 / (float)a - was.plus) / was.times * is.times + is.plus;
                float below = (under[c] - was.plus) / was.times;
                float shown = std::clamp((std::clamp(color, low[c], high[c]) - through * below) / opacity, 0.f, 255.f);
                out[c] = (uint8_t)(shown * (float)a / 255 + .5f);
            }
        }
    }
}

} // namespace olho
