#include "olho.h"
#include <cstring>

namespace olho {

// Diferenca, na soma dos tres canais, a partir da qual um ponto e tinta.
static constexpr int Inked = 90;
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

// Na soma dos tres canais: mais perto que Apart da cor das letras, o ponto e letra; mais longe que Step do vizinho, tambem.
static constexpr int Apart = 66, Step = 40;
static inline bool near(const uint8_t* p, int rgb) { return abs(p[0] - (rgb >> 16 & 255)) + abs(p[1] - (rgb >> 8 & 255)) + abs(p[2] - (rgb & 255)) < Apart; }
static inline bool differ(const uint8_t* a, const uint8_t* b) { return abs(a[0] - b[0]) + abs(a[1] - b[1]) + abs(a[2] - b[2]) > Step; }

namespace {
// Um lado do fundo: a tinta mais clara ou a mais escura que ele. Letra com contorno tem as duas.
struct Side {
    int levels[766] = {};
    int total = 0, strong = 0, solid = 0, top = 0, first = 1 << 30;
    // Quantos tracos, quantos deles tem a outra tinta colada, e quantos a tem dos dois lados.
    int strokes = 0, beside = 0, inside = 0;
    int64_t red = 0, green = 0, blue = 0;
    void count(int f) { levels[f]++; total++; }
    // A distancia da tinta cheia, sem contar meia duzia de pontos fora da curva.
    void close() {
        for (int level = 765, above = 0; level >= 0 && total > 0; level--)
            if ((above += levels[level]) >= std::max(3, total / 50)) { top = level; return; }
    }
    float share(int some) const { return (float)some / (float)std::max(1, strokes); }
    int color() const { return (int)(red / solid) << 16 | (int)(green / solid) << 8 | (int)(blue / solid); }
};

struct Stroke { bool lighter; int from, to; };

struct Sampled { Rect box; int back; };
} // namespace

// As alturas que se le de uma linha: o miolo dela, onde passam as hastes das letras.
template <class F> static void scan(const Rect& line, F row) {
    int rows = std::min(RowsPerLine, line.h);
    for (int i = 0; i < rows; i++) row(line.y + (int)((float)line.h * (0.22f + 0.56f * (float)i / RowsPerLine)));
}

// A largura das hastes, comparada com o tamanho da letra: diz o peso dela (ver Look.kt).
static float stems(const Image& image, const std::vector<Sampled>& lines, int color, int lineHeight, float letter) {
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
    if (strokes.size() < 6 || letter <= 0) return 0;
    auto middle = strokes.begin() + (long)(strokes.size() * 2 / 5);
    std::nth_element(strokes.begin(), middle, strokes.end());
    return *middle / letter;
}

// Quanto os tracos deitados medem em partes das hastes: perto de 0,5 na letra de livro, com serifa, e de 0,7 para cima nas outras; 0 = a
// letra e pequena demais para dizer.
static float contrast(const Image& image, const std::vector<Sampled>& lines, int color, int lineHeight, float letter, float stem) {
    if (letter < 16 || stem <= 0) return 0;
    std::vector<float> strokes;
    for (auto& [line, paper] : lines) {
        int pr = paper >> 16 & 255, pg = paper >> 8 & 255, pb = paper & 255;
        float r = (float)((color >> 16 & 255) - pr), g = (float)((color >> 8 & 255) - pg), b = (float)((color & 255) - pb);
        float length = r * r + g * g + b * b;
        if (length < 900) continue;
        for (int x = line.x; x < line.right(); x += std::max(1, line.w / 160)) {
            float run = 0;
            for (int y = line.y; y <= line.bottom(); y++) {
                float cover = 0;
                if (y < line.bottom()) {
                    const uint8_t* p = image.at(x, y);
                    cover = ((float)(p[0] - pr) * r + (float)(p[1] - pg) * g + (float)(p[2] - pb) * b) / length;
                }
                if (cover > 0.12f) { run += std::min(1.f, cover); continue; }
                if (run > 0.4f && run < (float)lineHeight * 0.5f) strokes.push_back(run);
                run = 0;
            }
        }
    }
    if (strokes.size() < 12) return 0;
    auto thin = strokes.begin() + (long)(strokes.size() * 3 / 10);
    std::nth_element(strokes.begin(), thin, strokes.end());
    return *thin / (stem * letter);
}

// Quanto o fundo liso continua para cada lado. Num balao, e o lugar que a traducao mais comprida pode usar.
static Rect freeRoom(const Image& image, Rect area, int back, int lineHeight) {
    int left = area.x, right = area.right(), top = area.y, bottom = area.bottom();
    int side = std::max(lineHeight * 3, area.w / 2), rise = std::max(4, lineHeight * 3 / 2);
    bool l = true, r = true, t = true, b = true;
    // Um titulo de uma linha cresce para o lado: a ponta de um texto la de baixo tira um pouco da altura, uma vez, e nao a largura.
    bool above = area.h < lineHeight * 3 / 2, below = above;
    auto upright = [&](int x) {
        int high = top, low = bottom;
        for (int y = top; y < low; y += 3) {
            if (far(image, x, y, back) <= 48) continue;
            if (above && y < area.y - 2) high = y + 3;
            else if (below && y > area.bottom() + 1) low = y - 2;
            else return false;
        }
        if (high != top) { top = std::min(high, area.y); above = t = false; }
        if (low != bottom) { bottom = std::max(low, area.bottom()); below = b = false; }
        return true;
    };
    auto level = [&](int y) { for (int x = left; x < right; x += 3) if (far(image, x, y, back) > 48) return false; return true; };
    for (int step = 1; step <= std::max(side, rise) && (l || r || t || b); step++) {
        // Encostada na caixa ainda pode haver a borda suave das letras: dois pontos nao contam.
        const bool soft = step <= 2;
        if (l) { int x = area.x - step; if (step <= side && x >= 0 && upright(x)) left = x; else l = soft; }
        if (r) { int x = area.right() + step - 1; if (step <= side && x < image.width && upright(x)) right = x + 1; else r = soft; }
        if (t) { int y = area.y - step; if (step <= rise && y >= 0 && level(y)) top = y; else t = soft; }
        if (b) { int y = area.bottom() + step - 1; if (step <= rise && y < image.height && level(y)) bottom = y + 1; else b = soft; }
    }
    return {left, top, right - left, bottom - top};
}

namespace {
// As cores das letras de algumas linhas. "sure": quanto as letras estao mesmo dentro do contorno.
struct Paint { int color = -1, outline = -1, first = 1 << 30; float sure = 0; bool empty = true; };
// A distancia de cada ponto de uma altura ate o papel, com sinal: negativa = mais escuro.
struct Row { std::vector<int16_t> off; Rect box; int y, paper; };
} // namespace

static bool alike(int a, int b) { return abs((a >> 16 & 255) - (b >> 16 & 255)) + abs((a >> 8 & 255) - (b >> 8 & 255)) + abs((a & 255) - (b & 255)) < Apart; }

// Se a cor e so uma mistura das outras duas.
static bool between(int rgb, int one, int two) {
    float along = 0, whole = 0;
    for (int shift = 0; shift <= 16; shift += 8) {
        const int from = one >> shift & 255, way = (two >> shift & 255) - from;
        along += (float)(((rgb >> shift & 255) - from) * way);
        whole += (float)(way * way);
    }
    const float part = std::min(1.f, std::max(0.f, along / std::max(1.f, whole)));
    int mixed = 0;
    for (int shift = 0; shift <= 16; shift += 8) mixed |= (int)((float)(one >> shift & 255) + part * (float)((two >> shift & 255) - (one >> shift & 255)) + .5f) << shift;
    return alike(rgb, mixed);
}

// Letra vermelha com contorno creme num fundo escuro: as duas tintas estao do mesmo lado do papel, e a mais forte e a do contorno. Ele tem
// a cor da letra sempre de um lado, e nas pontas de cada altura, do lado de fora, nao. Volta a cor da letra, ou -1.
static int inside(const Image& image, const std::vector<Row>& rows, int shell, int widest) {
    struct Gap { int rgb, touching; };
    std::vector<Gap> gaps;
    std::vector<int> outer;
    int strokes = 0, plain = 0;
    auto mean = [&](int from, int to, int y) {
        int r = 0, g = 0, b = 0, n = std::max(1, to - from);
        for (int x = from; x < to; x++) { const uint8_t* p = image.at(std::min(std::max(x, 0), image.width - 1), y); r += p[0]; g += p[1]; b += p[2]; }
        return (r / n) << 16 | (g / n) << 8 | (b / n);
    };
    for (auto& row : rows) {
        int last = -1, here = 0;
        for (int x = 0; x < row.box.w; x++) {
            if (!near(image.at(row.box.x + x, row.y), shell)) continue;
            int to = x;
            while (to + 1 < row.box.w && near(image.at(row.box.x + to + 1, row.y), shell)) to++;
            const int from = last + 1, wide = x - from, skip = wide > 8 ? 2 : wide > 4 ? 1 : 0;
            if (here++ == 0) outer.push_back(mean(row.box.x + x - 3, row.box.x + x - 1, row.y));
            else if (wide <= widest) {
                gaps.push_back({mean(row.box.x + from + skip, row.box.x + x - skip, row.y), strokes});
                // Entre dois tracos de letra miuda o papel e tao estreito que a borda suave deles o tinge.
                plain += alike(gaps.back().rgb, row.paper) || (wide <= 4 && between(gaps.back().rgb, row.paper, shell));
            }
            strokes++;
            last = x = to;
        }
        if (here > 0) outer.push_back(mean(row.box.x + last + 2, row.box.x + last + 4, row.y));
    }
    // Entre os tracos ha papel: e letra comum.
    if (strokes < 12 || plain * 3 > (int)gaps.size()) return -1;
    int most = 0, fill = -1;
    for (size_t i = 0; i < gaps.size(); i += 1 + gaps.size() / 100) {
        const Gap& one = gaps[i];
        int count = 0;
        for (auto& other : gaps) count += alike(one.rgb, other.rgb);
        if (count > most) { most = count; fill = one.rgb; }
    }
    int touched = 0, outside = 0, before = -1;
    for (auto& one : gaps) if (alike(one.rgb, fill)) { touched += before == one.touching - 1 ? 1 : 2; before = one.touching; }
    for (int rgb : outer) outside += !alike(rgb, fill);
    return fill >= 0 && !alike(fill, shell) && touched * 5 > strokes * 4 && outside * 5 > (int)outer.size() * 4 ? fill : -1;
}

static Paint paintOf(const Image& image, const std::vector<Sampled>& lines, int lineHeight) {
    // Cada lado do fundo por si: a tinta mais clara e a mais escura que ele. Letra com contorno tem as duas. So contam tracos estreitos,
    // como os das letras: o resto e o desenho que ha atras do texto.
    Side light, dark;
    const int widest = std::max(3, lineHeight / 2);
    std::vector<Row> rows;
    std::vector<Stroke> strokes;
    auto split = [&](const std::vector<int16_t>& off, float least, float most) {
        strokes.clear();
        int kind = 0, from = 0;
        for (int x = 0; x <= (int)off.size(); x++) {
            int value = x < (int)off.size() ? off[(size_t)x] : 0, now = (float)value >= least ? 1 : (float)-value >= most ? -1 : 0;
            if (now == kind) continue;
            if (kind != 0) strokes.push_back({kind > 0, from, x});
            kind = now;
            from = x;
        }
    };
    for (auto& one : lines) {
        const Rect line = one.box;
        const int paper = one.back;
        scan(line, [&](int y) {
            Row row{std::vector<int16_t>((size_t)line.w), line, y, paper};
            for (int x = 0; x < line.w; x++) {
                bool lighter;
                int f = far(image, line.x + x, y, paper, &lighter);
                row.off[(size_t)x] = (int16_t)(lighter ? f : -f);
            }
            split(row.off, Inked, Inked);
            for (auto& stroke : strokes) if (stroke.to - stroke.from <= widest)
                for (int x = stroke.from; x < stroke.to; x++) (stroke.lighter ? light : dark).count(abs(row.off[(size_t)x]));
            rows.push_back(std::move(row));
        });
    }
    light.close();
    dark.close();
    if (light.total + dark.total == 0) return {};
    for (auto& row : rows) {
        split(row.off, std::max((float)Inked, (float)light.top * .7f), std::max((float)Inked, (float)dark.top * .7f));
        for (size_t n = 0; n < strokes.size(); n++) {
            const Stroke& stroke = strokes[n];
            if (stroke.to - stroke.from > widest) continue;
            Side& side = stroke.lighter ? light : dark;
            side.first = std::min(side.first, row.box.x + stroke.from);
            side.strokes++;
            side.strong += stroke.to - stroke.from;
            // Colado na outra tinta, a nao ser pela borda suave entre as duas.
            bool before = n > 0 && strokes[n - 1].lighter != stroke.lighter && stroke.from - strokes[n - 1].to <= 3;
            bool after = n + 1 < strokes.size() && strokes[n + 1].lighter != stroke.lighter && strokes[n + 1].from - stroke.to <= 3;
            side.beside += before || after;
            side.inside += before && after;
            for (int x = stroke.from; x < stroke.to; x++) {
                if ((float)abs(row.off[(size_t)x]) < (float)side.top * .9f) continue;
                const uint8_t* p = image.at(row.box.x + x, row.y);
                side.red += p[0]; side.green += p[1]; side.blue += p[2];
                side.solid++;
            }
        }
    }
    Side* main = light.strong >= dark.strong ? &light : &dark;
    Side* other = main == &light ? &dark : &light;
    int outline = -1;
    if (other->solid > 0 && main->solid > 0 && (float)std::min(light.top, dark.top) > Inked * 1.4f) {
        // A letra esta entre dois pedacos do contorno, e nenhum pedaco dele esta longe de uma letra. Uma sombra tambem esta sempre ao lado
        // de uma letra; o desenho que aparece entre as letras, so em parte delas.
        Side* inner = light.share(light.inside) >= dark.share(dark.inside) ? &light : &dark;
        Side* outer = inner == &light ? &dark : &light;
        // Com desenho atras, parte do contorno se perde nele: vale entao quem esta bem mais vezes dentro do outro.
        const bool within = inner->share(inner->inside) > .8f && outer->share(outer->beside) > .8f;
        const bool mostly = inner->share(inner->inside) > .65f && inner->share(inner->beside) > .85f && outer->share(outer->inside) < inner->share(inner->inside) * .75f && outer->share(outer->beside) > .72f;
        if (within || mostly) { main = inner; other = outer; }
        if (mostly && (float)other->strong > (float)main->strong * .25f) outline = other->color();
        else if (main->share(main->beside) > .62f && other->share(other->beside) > .8f && (float)other->strong > (float)main->strong * .25f) {
            // Num traco fino ha mais contorno que letra: quem esta sempre no meio do outro, sem ter o outro no meio, e a letra.
            if (other->share(other->inside) > .8f && main->share(main->inside) < .35f) std::swap(main, other);
            outline = other->color();
        }
    }
    if (outline < 0 && main->solid > 0) {
        const int shell = main->color(), fill = inside(image, rows, shell, widest);
        if (fill >= 0) return {fill, shell, main->first, 1, false};
    }
    Paint paint;
    paint.empty = false;
    paint.color = main->solid > 0 ? main->color() : -1;
    paint.outline = outline;
    paint.first = std::min(main->solid > 0 ? main->first : 1 << 30, outline >= 0 ? other->first : 1 << 30);
    paint.sure = main->share(main->inside);
    return paint;
}

// A que distancia de um ponto marcado com 0 esta cada um dos outros.
static void measure(std::vector<uint8_t>& off, int w, int h) {
    auto step = [&](int x, int y, int side) {
        uint8_t& own = off[(size_t)y * (size_t)w + (size_t)x];
        if (own == 0) return;
        int least = own;
        auto take = [&](int tx, int ty) { if (tx >= 0 && tx < w && ty >= 0 && ty < h) least = std::min(least, off[(size_t)ty * (size_t)w + (size_t)tx] + 1); };
        take(x + side, y);
        for (int dx = -1; dx <= 1; dx++) take(x + dx, y + side);
        own = (uint8_t)least;
    };
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) step(x, y, -1);
    for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--) step(x, y, 1);
}

// Se a caixa tem tamanho para ser olhada ponto por ponto.
static bool fits(Rect box) { return box.w >= 8 && box.h >= 8 && box.w * box.h <= 400000; }

// A que distancia de um ponto com a cor das letras esta cada um dos outros. Num desenho pode haver manchas dessa cor, como o ceu claro
// atras de uma letra branca: o que e largo demais para ser letra nao conta, e uma letra encostada nele continua letra. "closed": as letras
// tem contorno, e entao tudo o que esta ligado a uma mancha dessas e ela, tambem nos vaos entre as letras.
static std::vector<uint8_t> coreOf(const Image& image, Rect box, int lineHeight, int ink, bool closed = false) {
    std::vector<uint8_t> off((size_t)box.w * (size_t)box.h), fat(off.size());
    for (int y = 0; y < box.h; y++) for (int x = 0; x < box.w; x++) {
        const size_t i = (size_t)y * (size_t)box.w + (size_t)x;
        const bool is = near(image.at(box.x + x, box.y + y), ink);
        off[i] = is ? 0 : 255;
        fat[i] = is ? 255 : 0;
    }
    const int wide = std::max(4, (int)((float)lineHeight * .2f));
    measure(fat, box.w, box.h);
    std::vector<int> spill;
    for (size_t i = 0; i < fat.size(); i++) if (fat[i] > wide) spill.push_back((int)i);
    if (!spill.empty()) {
        std::vector<uint8_t> patch(off.size(), 255);
        for (int i : spill) patch[(size_t)i] = 0;
        // Uma falha fina no contorno nao liga a letra a mancha.
        if (closed) for (size_t n = 0; n < spill.size(); n++) {
            const int i = spill[n], x = i % box.w, y = i / box.w;
            auto visit = [&](int to) { if (fat[(size_t)to] > 1 && patch[(size_t)to]) { patch[(size_t)to] = 0; spill.push_back(to); } };
            if (x > 0) visit(i - 1);
            if (x < box.w - 1) visit(i + 1);
            if (y > 0) visit(i - box.w);
            if (y < box.h - 1) visit(i + box.w);
        }
        measure(patch, box.w, box.h);
        for (size_t i = 0; i < off.size(); i++) if (patch[i] <= (closed ? 2 : wide + 2)) off[i] = 255;
    }
    measure(off, box.w, box.h);
    return off;
}

// O contorno das letras, por onde ele esta: colado nelas a cor e quase sempre a mesma, e um pouco mais longe ja e outra.
// off = a que distancia de uma letra esta cada ponto. edge = a cor dele, se ja se sabe, ou -1. Volta ate onde ele vai; 0 = nao tem.
// blended = o desenho em volta tem quase a cor dele.
static int rim(const Image& image, Rect box, int lineHeight, const std::vector<uint8_t>& off, int& edge, float* beside = nullptr, bool* blended = nullptr) {
    int close = lineHeight < 40 ? 2 : 3;
    const int w = box.w, h = box.h, away = std::max(close + 4, lineHeight * 3 / 10);
    std::vector<std::vector<int>> rings((size_t)away + 1);
    for (int i = 0; i < w * h; i++) if (int d = off[(size_t)i]; d > 0 && d <= away) rings[(size_t)d].push_back(i);
    auto point = [&](int i) { return image.at(box.x + i % w, box.y + i / w); };
    const auto& first = rings[(size_t)close];
    const bool known = edge >= 0;
    if (first.size() < 60) return 0;
    if (edge < 0) {
        std::vector<int> bins(4096);
        auto bin = [&](int i) { const uint8_t* p = point(i); return p[0] >> 4 << 8 | p[1] >> 4 << 4 | p[2] >> 4; };
        for (int i : first) bins[(size_t)bin(i)]++;
        const int most = (int)(std::max_element(bins.begin(), bins.end()) - bins.begin());
        int64_t red = 0, green = 0, blue = 0, n = bins[(size_t)most];
        for (int i : first) if (bin(i) == most) { const uint8_t* p = point(i); red += p[0]; green += p[1]; blue += p[2]; }
        edge = (int)(red / n) << 16 | (int)(green / n) << 8 | (int)(blue / n);
    }
    auto share = [&](int d) {
        int same = 0;
        for (int i : rings[(size_t)d]) same += near(point(i), edge);
        return rings[(size_t)d].empty() ? 0.f : (float)same / (float)rings[(size_t)d].size();
    };
    // Um contorno fino acaba antes de onde se olha numa letra grande.
    if (known && close > 2 && share(close - 1) > share(close)) close--;
    const float full = share(close);
    if (beside) *beside = full;
    float least = full;
    for (int d = close + 1; d <= away; d++) least = std::min(least, share(d));
    // Num desenho quase da cor do contorno, a conta nao cai para fora dele. Quem ja o achou sabe que ele existe.
    const bool blends = least > full * .7f;
    if (full < .62f || (blends && !known)) return 0;
    if (blended) *blended = blends;
    // O contorno acaba onde a cor dele deixa de ser a de quase todo ponto; a borda suave vai um pouco alem.
    int thick = close;
    while (thick < away && share(thick + 1) > full - (full - least) * .2f) thick++;
    if (blends) thick = std::min(thick, std::max(close, (int)((float)lineHeight * .09f)));
    return thick + 2;
}

// O contorno de uma linha em cima de um desenho, quando os tracos sozinhos nao o mostram: ele se confunde com o que ha atras. Acerta
// tambem a cor da letra: num traco fino a tinta que mais aparece pode ser a do contorno.
static int rimOf(const Image& image, const Sampled& line, int lineHeight, int& ink) {
    int all = 0, odd = 0;
    const Rect ring = line.box.grown(2).cut(image);
    auto add = [&](int x, int y) { all++; odd += far(image, x, y, line.back) > Step; };
    for (int x = ring.x; x < ring.right(); x += 3) { add(x, ring.y); add(x, ring.bottom() - 1); }
    for (int y = ring.y; y < ring.bottom(); y += 3) { add(ring.x, y); add(ring.right() - 1, y); }
    const Rect box = line.box.grown(lineHeight / 10).cut(image);
    if (odd * 8 < all || !fits(box)) return -1;
    int edge = -1;
    float share = 0, other = 0;
    const int thick = rim(image, box, lineHeight, coreOf(image, box, lineHeight, ink), edge, &share);
    const int apart = abs((edge >> 16 & 255) - (ink >> 16 & 255)) + abs((edge >> 8 & 255) - (ink >> 8 & 255)) + abs((edge & 255) - (ink & 255));
    // Fino como um contorno, e bem diferente da letra: senao e o papel de uma etiqueta, ou a borda suave dela.
    if (thick == 0 || (float)(thick - 2) > std::max(3.f, (float)lineHeight * .09f) || apart <= Inked * 2) return -1;
    // Em volta da letra ha so contorno; em volta do contorno ha a letra de um lado e o desenho do outro.
    rim(image, box, lineHeight, coreOf(image, box, lineHeight, edge), ink, &other);
    if (other > share) std::swap(ink, edge);
    return edge;
}

Look look(const Image& image, const std::vector<Rect>& all, int lineHeight, float letter) {
    Rect bounds = all[0];
    for (auto& l : all) {
        int right = std::max(bounds.right(), l.right()), bottom = std::max(bounds.bottom(), l.bottom());
        bounds.x = std::min(bounds.x, l.x); bounds.y = std::min(bounds.y, l.y);
        bounds.w = right - bounds.x; bounds.h = bottom - bounds.y;
    }
    Rect area = bounds.cut(image);
    if (area.empty()) return {0x101214, 0xFFFFFF, -1, 0, bounds, 0, 0};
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
    Rect room = freeRoom(image, area, back, lineHeight);
    Paint paint = paintOf(image, picked, lineHeight);
    if (paint.empty) return {back, plainOn(back), -1, 0, room, 0, 0};
    if (paint.outline < 0 && picked.size() > 1) {
        // Letra com contorno em cima de um desenho: juntas, as linhas tem tons demais atras delas, e cada uma sozinha diz melhor.
        Paint best;
        int with = 0;
        for (auto& line : picked) {
            Paint one = paintOf(image, {line}, lineHeight);
            if (one.outline < 0) continue;
            with++;
            if (one.sure > best.sure) best = one;
        }
        if (with * 2 >= (int)picked.size()) { best.first = std::min(best.first, paint.first); paint = best; }
    }
    if (paint.outline < 0 && paint.color >= 0) paint.outline = rimOf(image, picked[0], lineHeight, paint.color);
    int color = paint.color >= 0 ? paint.color : plainOn(back);
    // Letra apagada demais no fundo lido: a traducao precisa ser lida sem esforco.
    if (paint.outline < 0 && abs(lumaOf(color) - lumaOf(back)) < 48) color = plainOn(back);
    float stem = paint.outline >= 0 ? 0 : stems(image, picked, color, lineHeight, letter);
    return {back, color, paint.outline, stem, room, std::max(0, std::min(paint.first, bounds.right()) - bounds.x), contrast(image, picked, color, lineHeight, letter, stem)};
}

Ink ink(const Image& image, Rect line, const Said& said) {
    const Ink same{line, 0};
    Rect box = line.cut(image);
    if (box.w < 4 || box.h < 7 || said.up <= 0) return same;
    float size = (float)box.h / (said.up + said.down);
    const int paper = around(image, box.grown(2).cut(image));
    // A partir de quanto um ponto e tinta, nesta linha: letra cinza em papel branco tem menos diferenca que preta.
    int levels[766] = {}, seen = 0;
    for (int y = box.y; y < box.bottom(); y += 2) for (int x = box.x; x < box.right(); x += 2) { levels[far(image, x, y, paper)]++; seen++; }
    int top = 765;
    for (int above = 0; top > 0; top--) if ((above += levels[top]) >= std::max(3, seen / 50)) break;
    if (top < 60) return same;
    const int least = std::max(36, top * 2 / 5);
    int full = 0;
    for (int f = least; f < 766; f++) full += levels[f];
    // Mais tinta que papel: o fundo e um desenho, e nao da para saber onde a letra acaba.
    if (full * 2 > seen) return same;
    auto inked = [&](int x, int y) { return far(image, x, y, paper) >= least; };
    auto part = [&](float f) { return (int)lroundf(size * f); };

    // Para os lados: um pedaco encostado que ficou de fora, ou a letra fina que o texto diz que esta ali.
    // A borda de uma placa justa nao e tinta: a procura vai so ate ela.
    auto border = [&](int y) { int count = 0; for (int x = box.x; x < box.right(); x += 2) count += inked(x, y); return count * 2 * 10 > box.w * 8; };
    int roof = box.y, floor = box.bottom();
    for (int n = part(.35f); n > 0 && roof > 0 && !border(roof - 1); n--) roof--;
    for (int n = part(.35f); n > 0 && floor < image.height && !border(floor); n--) floor++;
    auto reach = [&](int from, int step, bool thin) {
        int edge = from, gap = 0;
        for (int x = from + step; x >= 0 && x < image.width && abs(x - from) <= part(1); x += step) {
            int high = floor, low = roof - 1, wide = 0;
            for (; x >= 0 && x < image.width && wide <= part(1); x += step, wide++) {
                int count = 0;
                for (int y = roof; y < floor; y++) if (inked(x, y)) { high = std::min(high, y); low = std::max(low, y); count++; }
                if (count == 0) break;
            }
            if (wide == 0) { if (++gap > part(.42f)) break; continue; }
            int tall = low - high + 1;
            // Mais alto que a linha: uma borda, um desenho, a letra grande que abre um capitulo.
            if (high == roof || low == floor - 1 || tall > part(1.1f) || wide > part(1)) break;
            bool stroke = thin && tall >= part(.45f) && wide <= part(.45f);
            if (!stroke && gap > part(.16f)) break;
            edge = x - step;
            if (gap > part(.16f)) thin = false;
            gap = 1;
        }
        return edge;
    };
    int left = reach(box.x, -1, said.thinStart), right = reach(box.right() - 1, 1, said.thinEnd) + 1;

    // Para cima e para baixo, enquanto a tinta continua; se ela nao acaba logo, e outra coisa e a caixa fica como estava.
    auto row = [&](int y) { int count = 0; for (int x = left; x < right; x++) count += inked(x, y); return count; };
    auto stretch = [&](int from, int step, int limit) {
        for (int n = 0, y = from + step; ; n++, y += step) {
            if (y < 0 || y >= image.height) return y - step;
            int count = row(y);
            // Um sublinhado fica: a traducao tambem pode ter o seu.
            if (count == 0 || count * 5 > (right - left) * 3) return y - step;
            if (n >= limit) return from;
        }
    };
    int high = stretch(box.y, -1, part(.25f)), low = stretch(box.bottom() - 1, 1, part(.3f));
    // E o que sobrou de papel dentro da caixa sai dela.
    const int most = part(.3f);
    for (int n = 0; n < most && high < low && row(high) == 0; n++) high++;
    for (int n = 0; n < most && low > high && row(low) == 0; n++) low--;
    auto column = [&](int x) { for (int y = high; y <= low; y++) if (inked(x, y)) return true; return false; };
    for (int n = 0; n < most && left < right - 1 && !column(left); n++) left++;
    for (int n = 0; n < most && right > left + 1 && !column(right - 1); n++) right--;
    Rect tight{left, high, right - left, low - high + 1};
    if ((float)tight.h < (float)box.h * .7f || (float)tight.h > (float)box.h * 1.4f) return same;

    // A altura das minusculas: dali para baixo a tinta e muita, dali para cima so as hastes altas.
    size = (float)tight.h / (said.up + said.down);
    float small = 0;
    if (said.small && size >= 10) {
        std::vector<float> ink((size_t)tight.h);
        for (int y = 0; y < tight.h; y++) {
            int total = 0;
            for (int x = left; x < right; x++) { int f = far(image, x, high + y, paper); if (f * 8 > top) total += std::min(f, top); }
            ink[(size_t)y] = (float)total / (float)top;
        }
        float baseline = (float)tight.h - said.down * size;
        int from = (int)(baseline - size * .36f), to = std::min(tight.h, (int)(baseline - size * .1f));
        if (from > 0 && to > from) {
            float usual = 0;
            for (int y = from; y < to; y++) usual += ink[(size_t)y];
            usual /= (float)(to - from);
            int edge = from, foot = to;
            while (edge > 0 && ink[(size_t)edge - 1] > usual * .62f) edge--;
            while (foot < tight.h && ink[(size_t)foot] > usual * .62f) foot++;
            // A parte da linha de pontos da borda que a letra cobre.
            auto cover = [&](int y) { return y >= 0 && y < tight.h ? std::min(1.f, std::max(0.f, (ink[(size_t)y] / usual - .3f) / .5f)) : 0; };
            small = (float)(foot - edge) + cover(edge - 1) + cover(foot);
        }
    }
    // As palavras que ele pulou: tinta na mesma altura, a um espaco de distancia.
    auto rest = [&](int from, int step) {
        int edge = from, gap = 0;
        for (int x = from + step; x >= 0 && x < image.width && gap <= part(.6f); ) {
            int high = floor, low = roof - 1, wide = 0;
            for (; x >= 0 && x < image.width && wide <= part(1.6f); x += step, wide++) {
                int count = 0;
                for (int y = roof; y < floor; y++) if (inked(x, y)) { high = std::min(high, y); low = std::max(low, y); count++; }
                if (count == 0) break;
            }
            if (wide == 0) { gap++; x += step; continue; }
            if (high == roof || low == floor - 1 || low - high + 1 > part(1.1f) || wide > part(1.6f)) break;
            if (low - high + 1 >= part(.35f)) edge = x - step;
            gap = 0;
        }
        return abs(edge - from);
    };
    return {tight, small, rest(left, -1), rest(right - 1, 1)};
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

// Preenche os pontos sem cor (w = 0) com as cores mais perto deles: junta de dois em dois ate todos terem uma, e volta.
static void spread(std::vector<Color>& points, int w, int h) {
    struct Level { std::vector<Color> points; int w, h; };
    std::vector<Level> levels;
    levels.push_back({std::move(points), w, h});
    for (bool holes = true; holes && (w > 1 || h > 1);) {
        const Level& from = levels.back();
        w = (from.w + 1) / 2;
        h = (from.h + 1) / 2;
        std::vector<Color> next((size_t)w * (size_t)h);
        for (int y = 0; y < from.h; y++) for (int x = 0; x < from.w; x++) {
            Color& to = next[(size_t)(y / 2) * (size_t)w + (size_t)(x / 2)];
            to = to + from.points[(size_t)y * (size_t)from.w + (size_t)x];
        }
        holes = false;
        for (Color& c : next) {
            if (c.w > 1) c = c * (1 / c.w);
            holes |= c.w < .999f;
        }
        levels.push_back({std::move(next), w, h});
    }
    for (Color& c : levels.back().points) if (c.w > 0) c = c * (1 / c.w);
    for (size_t k = levels.size() - 1; k-- > 0;) {
        Level& into = levels[k];
        const Level& from = levels[k + 1];
        for (int y = 0; y < into.h; y++) {
            float v = std::min(std::max(((float)y + .5f) / 2 - .5f, 0.f), (float)(from.h - 1));
            int up = (int)v, down = std::min(from.h - 1, up + 1);
            v -= (float)up;
            for (int x = 0; x < into.w; x++) {
                Color& point = into.points[(size_t)y * (size_t)into.w + (size_t)x];
                if (point.w >= 1) continue;
                float u = std::min(std::max(((float)x + .5f) / 2 - .5f, 0.f), (float)(from.w - 1));
                int left = (int)u, right = std::min(from.w - 1, left + 1);
                u -= (float)left;
                auto at = [&](int cx, int cy) -> const Color& { return from.points[(size_t)cy * (size_t)from.w + (size_t)cx]; };
                Color filled = at(left, up) * ((1 - u) * (1 - v)) + at(right, up) * (u * (1 - v)) + at(left, down) * ((1 - u) * v) + at(right, down) * (u * v);
                point = point + filled * (1 - point.w);
            }
        }
    }
    points = std::move(levels.front().points);
}

// O fundo quando o texto esta por cima de um desenho com contornos (o sol atras de um titulo, a cena de um jogo): os pontos da propria
// tela, e nas letras as cores que estao em volta delas. Vazio se a malha ja mostra o que ha ali, ou se nao da para separar as letras do
// desenho. text = onde o original esta: fora dali nao ha o que apagar.
static std::vector<int32_t> drawing(const Image& image, Rect box, Rect text, int lineHeight, int ink, int edge, const std::vector<int32_t>& mesh, std::vector<uint8_t>& core, int thick) {
    const int w = box.w, h = box.h;
    const size_t count = (size_t)w * (size_t)h;
    if (!fits(box)) return {};
    // Com contorno se sabe onde a letra acaba, por mais riscado que seja o desenho: e o que tem a cor dela, e a do contorno ali perto.
    if (core.empty()) {
        const bool known = edge >= 0;
        core = coreOf(image, box, lineHeight, ink, known);
        thick = rim(image, box, lineHeight, core, edge);
        // Mais largo que um contorno: e so o fundo em volta delas.
        if (!known && thick > 2 + std::max(3, (int)((float)lineHeight * .09f))) thick = 0;
    }
    const bool rimmed = thick > 0;
    // Um traco da cor das letras que vem de fora e so passa pela folga em volta delas: a linha do balao, um risco do desenho.
    const Rect heart = {text.x + lineHeight * 3 / 5, text.y + lineHeight / 6, text.w - lineHeight * 6 / 5, text.h - lineHeight / 3};
    auto within = [&](const Rect& r, int i) { const int x = box.x + i % w, y = box.y + i / w; return x >= r.x && x < r.right() && y >= r.y && y < r.bottom(); };
    std::vector<uint8_t> met(count), aside;
    std::vector<int> piece;
    bool passing = false;
    for (size_t start = 0; start < count; start++) {
        if (core[start] != 0 || met[start] || within(text, (int)start)) continue;
        piece.assign(1, (int)start);
        met[start] = 1;
        bool letters = false;
        for (size_t n = 0; n < piece.size(); n++) {
            const int i = piece[n], x = i % w, y = i / w;
            letters |= within(heart, i);
            auto visit = [&](int to) { if (core[(size_t)to] == 0 && !met[(size_t)to]) { met[(size_t)to] = 1; piece.push_back(to); } };
            if (x > 0) visit(i - 1);
            if (x < w - 1) visit(i + 1);
            if (y > 0) visit(i - w);
            if (y < h - 1) visit(i + w);
        }
        if (letters) continue;
        passing = true;
        for (int i : piece) met[(size_t)i] = 2;
    }
    if (passing) {
        aside.resize(count);
        for (size_t i = 0; i < count; i++) {
            aside[i] = met[i] == 2 ? 0 : 255;
            core[i] = core[i] == 0 && met[i] != 2 ? 0 : 255;
        }
        measure(core, w, h);
        measure(aside, w, h);
    }
    auto letter = [&](const uint8_t* p) { return near(p, ink); };
    auto light = [](const uint8_t* p) { return luma(p[0], p[1], p[2]); };
    auto alone = [&](const uint8_t* p, ptrdiff_t away) {
        const uint8_t *a = p - away, *b = p + away;
        if (!differ(p, a) || !differ(p, b)) return false;
        bool before = letter(a), after = letter(b);
        if (before == after) return !before && !differ(a, b);
        // Uma sombra escurece as tres cores; o azul do ceu ao lado de um sol amarelo, nao.
        const uint8_t* open = before ? b : a;
        return p[0] <= open[0] + 4 && p[1] <= open[1] + 4 && p[2] <= open[2] + 4;
    };

    // A que distancia de uma letra esta cada ponto. Letra e o que tem a cor delas, ou do contorno, e o que e fino como elas com o mesmo
    // fundo dos dois lados (uma palavra de outra cor no meio da frase) ou escuro entre uma letra e o fundo: a sombra dela.
    std::vector<uint8_t> off(count);
    std::vector<int> stray;
    const int reaches[] = {std::max(1, (int)((float)lineHeight * .07f)), std::max(2, (int)((float)lineHeight * .11f)), std::max(3, (int)ceilf((float)lineHeight * .16f))};
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
        int fx = box.x + x, fy = box.y + y;
        const uint8_t* p = image.at(fx, fy);
        const int from = core[(size_t)y * (size_t)w + (size_t)x];
        bool is = from == 0 || (rimmed && from <= thick && near(p, edge));
        const bool own = is;
        for (int reach : reaches) {
            if (is || rimmed) break;
            is = (fx >= reach && fx + reach < image.width && alone(p, (ptrdiff_t)reach * 4)) || (fy >= reach && fy + reach < image.height && alone(p, (ptrdiff_t)reach * image.stride));
        }
        // A borda suave desse traco e dele, e nao a sombra de uma letra.
        if (is && !own && passing && aside[(size_t)y * (size_t)w + (size_t)x] <= reaches[1]) is = false;
        is = is && fx >= text.x && fx < text.right() && fy >= text.y && fy < text.bottom();
        // A sombra escurece, e pode ir um pouco mais longe.
        const bool dark = is && from <= reaches[2] * 3 / 2 && light(p) + 10 < lumaOf(mesh[(size_t)(2 + y * (mesh[1] - 1) / (h - 1) * mesh[0] + x * (mesh[0] - 1) / (w - 1))]);
        if (is && !own && !dark && from > reaches[2]) stray.push_back(y * w + x);
        off[(size_t)y * (size_t)w + (size_t)x] = is ? 0 : 255;
    }
    // Longe das letras, uma palavra de outra cor tem uma cor so, que quase nao aparece fora dos tracos dela. Os riscos do desenho tem
    // muitas cores, e a do fundo, visto por um vao entre duas letras, aparece em todo lugar.
    auto point = [&](int i) { return image.at(box.x + i % w, box.y + i / w); };
    for (const size_t all = stray.size(); !stray.empty();) {
        std::vector<int> bins(4096);
        for (int i : stray) { const uint8_t* p = point(i); bins[(size_t)(p[0] >> 4 << 8 | p[1] >> 4 << 4 | p[2] >> 4)]++; }
        const int top = (int)(std::max_element(bins.begin(), bins.end()) - bins.begin()), usual = (top >> 8) * 17 << 16 | (top >> 4 & 15) * 17 << 8 | (top & 15) * 17;
        const auto cut = std::stable_partition(stray.begin(), stray.end(), [&](int i) { return !near(point(i), usual); });
        const std::vector<int> word(cut, stray.end());
        if (word.size() * 4 < all) break;
        stray.erase(cut, stray.end());
        std::vector<int> more;
        for (int i = 0; i < w * h && more.size() <= word.size() * 6; i++) if (off[(size_t)i] && within(text, i) && near(point(i), usual)) more.push_back(i);
        if (more.size() > word.size() * 6) {
            for (int i : word) off[(size_t)i] = 255;
            continue;
        }
        // Hastes muito juntas, como as de um "h", nao mostram o fundo dos dois lados: o que tem a cor da palavra, ao lado dela, tambem e letra.
        std::vector<uint8_t> beside(count, 255);
        for (int i : word) beside[(size_t)i] = 0;
        measure(beside, w, h);
        for (int i : more) if (beside[(size_t)i] <= lineHeight * 2 / 5) off[(size_t)i] = 0;
        break;
    }
    for (int i : stray) off[(size_t)i] = 255;
    measure(off, w, h);

    // A borda suave e a sombra das letras tambem saem: o alcance cresce enquanto o tom em volta delas muda quase sempre para o mesmo lado.
    auto shadow = [&](int reach, int away) {
        int found = 0, darker = 0, lighter = 0;
        const int from = reach + 1, to = from + away;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
            if (off[(size_t)y * (size_t)w + (size_t)x] != from) continue;
            const int places[4][2] = {{x - away, y}, {x + away, y}, {x, y - away}, {x, y + away}};
            for (auto& at : places) {
                if (at[0] < 0 || at[0] >= w || at[1] < 0 || at[1] >= h || off[(size_t)at[1] * (size_t)w + (size_t)at[0]] != to) continue;
                int change = light(image.at(box.x + x, box.y + y)) - light(image.at(box.x + at[0], box.y + at[1]));
                found++;
                darker += change < -5;
                lighter += change > 5;
            }
        }
        return found >= 30 && abs(darker - lighter) * 4 > found;
    };
    int reach = std::max(2, (int)((float)lineHeight * (rimmed ? .02f : .05f)));
    const int most = std::max(6, (int)((float)lineHeight * (rimmed ? .1f : .2f)));
    while (shadow(reach, reach + 1) || shadow(reach, most)) if (++reach > most) { if (rimmed) break; return {}; }

    // Pedacos fechados pelas letras, como o meio de um "o" ou o de uma letra de duas cores. 0 = letra, 1 = desenho, 2 = desenho ja visto.
    std::vector<uint8_t> kept(count);
    for (size_t i = 0; i < count; i++) kept[i] = off[i] > reach;
    for (size_t start = 0; start < count; start++) {
        if (kept[start] != 1) continue;
        piece.assign(1, (int)start);
        kept[start] = 2;
        bool open = false;
        for (size_t n = 0; n < piece.size(); n++) {
            int i = piece[n], x = i % w, y = i / w;
            open |= x == 0 || x == w - 1 || y == 0 || y == h - 1;
            auto visit = [&](int to) { if (kept[(size_t)to] == 1) { kept[(size_t)to] = 2; piece.push_back(to); } };
            if (x > 0) visit(i - 1);
            if (x < w - 1) visit(i + 1);
            if (y > 0) visit(i - w);
            if (y < h - 1) visit(i + w);
        }
        if (!open && (int)piece.size() < lineHeight * lineHeight) for (int i : piece) kept[(size_t)i] = 0;
    }

    // So vale a pena se ha desenho que a malha nao mostra, e se sobra desenho entre as letras.
    const int columns = mesh[0], rows = mesh[1];
    size_t left = 0, odd = 0;
    std::vector<Color> points(count);
    for (int y = 0; y < h; y++) {
        float v = (float)y / (float)(h - 1) * (float)(rows - 1);
        int row = std::min((int)v, rows - 2);
        v -= (float)row;
        for (int x = 0; x < w; x++) {
            size_t i = (size_t)y * (size_t)w + (size_t)x;
            if (!kept[i]) continue;
            float u = (float)x / (float)(w - 1) * (float)(columns - 1);
            int column = std::min((int)u, columns - 2);
            u -= (float)column;
            const int32_t* node = mesh.data() + 2 + row * columns + column;
            auto level = [&](int shift) {
                auto one = [&](int32_t rgb) { return (float)(rgb >> shift & 255); };
                return (one(node[0]) * (1 - u) + one(node[1]) * u) * (1 - v) + (one(node[columns]) * (1 - u) + one(node[columns + 1]) * u) * v;
            };
            const uint8_t* p = image.at(box.x + x, box.y + y);
            left++;
            odd += fabsf(p[0] - level(16)) + fabsf(p[1] - level(8)) + fabsf(p[2] - level(0)) > (float)Step;
            points[i] = {(float)p[0], (float)p[1], (float)p[2], 1};
        }
    }
    if (odd < count / 250 || left < count / (rimmed ? 14 : 7)) return {};
    spread(points, w, h);
    std::vector<int32_t> out(count + 2);
    out[0] = w;
    out[1] = h;
    for (size_t i = 0; i < count; i++) out[i + 2] = packed(points[i]);
    return out;
}

std::vector<int32_t> behind(const Image& image, Rect box, Rect text, const std::vector<Rect>& paper, int lineHeight, int ink, int edge) {
    // Diferenca por canal que o olho nao ve num fundo liso: vira uma cor so.
    constexpr float Even = 3;
    box = box.cut(image);
    if (box.empty()) return {1, 1, 0};
    float cell = std::min(18.f, std::max(8.f, (float)lineHeight * 0.25f));
    int columns = std::min(63, std::max(1, (int)lroundf((float)box.w / cell))) + 1, rows = std::min(63, std::max(1, (int)lroundf((float)box.h / cell))) + 1;
    float stepX = (float)box.w / (float)(columns - 1), stepY = (float)box.h / (float)(rows - 1);
    int reach = std::max(2, (int)ceilf((float)lineHeight * 0.1f)), skip = std::max(1, (int)(std::min(stepX, stepY) / 6));

    // De um desenho da mesma cor, o contorno so se separa por estar colado nas letras.
    std::vector<uint8_t> core;
    int thick = 0;
    bool blends = false;
    if (ink >= 0 && edge >= 0 && paper.empty() && fits(box)) {
        core = coreOf(image, box, lineHeight, ink, true);
        thick = rim(image, box, lineHeight, core, edge, nullptr, &blends);
    }

    // De onde a onde vai o papel do balao em cada altura: o contorno dele e o desenho em volta ficam de fora da conta.
    std::vector<std::pair<int, int>> spans((size_t)box.h, paper.empty() ? std::pair{box.x, box.right()} : std::pair{0, 0});
    for (const Rect& band : paper) for (int y = std::max(box.y, band.y); y < std::min(box.bottom(), band.bottom()); y++) spans[(size_t)(y - box.y)] = {band.x + 1, band.right() - 1};

    // Cor de cada no, com uma borda em volta, e quanto se confia nela (0 = so ha letra ali).
    const int wide = columns + 2;
    std::vector<Color> seen((size_t)wide * (size_t)(rows + 2));
    Color sum;
    for (int r = 0; r < rows; r++)
        for (int c = 0; c < columns; c++) {
            // So dentro da caixa: logo fora dela pode acabar o botao, ou o balao.
            int left = std::max(box.x, (int)((float)box.x + ((float)c - 0.5f) * stepX)), right = std::min(box.right(), (int)((float)box.x + ((float)c + 0.5f) * stepX) + 1);
            int top = std::max(box.y, (int)((float)box.y + ((float)r - 0.5f) * stepY)), bottom = std::min(box.bottom(), (int)((float)box.y + ((float)r + 0.5f) * stepY) + 1);
            int red = 0, green = 0, blue = 0, hits = 0, all = 0;
            for (int y = top; y < bottom; y += skip) {
                const auto& span = spans[(size_t)(y - box.y)];
                for (int x = std::max(left, span.first); x < std::min(right, span.second); x += skip) {
                    all++;
                    const uint8_t* p = image.at(x, y);
                    if ((ink >= 0 && near(p, ink)) || (edge >= 0 && near(p, edge) && !(blends && core[(size_t)(y - box.y) * (size_t)box.w + (size_t)(x - box.x)] > thick))) continue;
                    // Fundo e o ponto que combina com os que estao a uma haste de letra dele, para os quatro lados.
                    if (differ(p, image.at(std::max(0, x - reach), y)) || differ(p, image.at(std::min(image.width - 1, x + reach), y))
                        || differ(p, image.at(x, std::max(0, y - reach))) || differ(p, image.at(x, std::min(image.height - 1, y + reach)))) continue;
                    red += p[0]; green += p[1]; blue += p[2]; hits++;
                }
            }
            if (hits * 12 < all || hits == 0) continue;
            float each = 1.f / (float)hits;
            Color color{(float)red * each, (float)green * each, (float)blue * each, 0};
            sum = sum + color + Color{0, 0, 0, 1};
            color.w = 12.f * (float)hits / (float)all;
            seen[(size_t)((r + 1) * wide + c + 1)] = color;
        }
    // Nada alem de letras e de desenho miudo: o tom do meio da volta da caixa.
    if (sum.w == 0) return paper.empty() ? std::vector<int32_t>{1, 1, around(image, box)} : behind(image, box, text, {}, lineHeight, ink, edge);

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
    // Longe das letras, o que nao tem a cor da malha e desenho, e tem de ficar: as pontas de um balao de grito que entram no papel, ou
    // uma faixa da cor da letra, que parecia letra.
    int odd = 0;
    for (size_t row = 0; row < spans.size(); row++) for (int x = std::max(box.x, spans[row].first); x < std::min(box.right(), spans[row].second); x++) {
        const int y = box.y + (int)row;
        if (x >= text.x && x < text.right() && y >= text.y && y < text.bottom()) continue;
        const int32_t node = out[(size_t)(2 + (int)lroundf((float)row / stepY) * columns + (int)lroundf((float)(x - box.x) / stepX))];
        const uint8_t* p = image.at(x, y);
        odd += abs(p[0] - (node >> 16 & 255)) + abs(p[1] - (node >> 8 & 255)) + abs(p[2] - (node & 255)) > Step;
    }
    const bool even = high.r - low.r <= Even && high.g - low.g <= Even && high.b - low.b <= Even;
    if (ink >= 0 && (odd > lineHeight * 2 || (paper.empty() && !even))) {
        auto exact = drawing(image, box, text, lineHeight, ink, edge, out, core, thick);
        if (!exact.empty()) return exact;
    }
    if (!even) return out;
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

void tone(uint8_t* data, int width, int height, int stride, Shade was, Shade is) {
    if (was.times == is.times && was.plus == is.plus) return;
    uint8_t become[256];
    for (int v = 0; v < 256; v++) become[v] = (uint8_t)std::clamp(((float)v - was.plus) / was.times * is.times + is.plus + .5f, 0.f, 255.f);
    for (int y = 0; y < height; y++) {
        uint8_t* p = data + (size_t)y * (size_t)stride;
        for (int x = 0; x < width; x++, p += 4) for (int c = 0; c < 3; c++) p[c] = become[p[c]];
    }
}

void lay(uint8_t* data, int width, int height, int stride, const uint8_t* paint, int x, int y, int wide, int tall, float factor, float opacity, Shade is) {
    if (wide <= 0 || tall <= 0 || factor <= 0) return;
    int left = std::max(0, (int)floorf((float)x / factor)), right = std::min(width, (int)ceilf((float)(x + wide) / factor));
    int top = std::max(0, (int)floorf((float)y / factor)), bottom = std::min(height, (int)ceilf((float)(y + tall) / factor));
    bool same = factor == 1;
    for (int py = top; py < bottom; py++) {
        float v = ((float)py + .5f) * factor - .5f - (float)y;
        if (v < -.5f || v > (float)tall - .5f) continue;
        v = std::clamp(v, 0.f, (float)tall - 1);
        int y0 = (int)v, y1 = std::min(y0 + 1, tall - 1);
        float fy = v - (float)y0;
        const uint8_t *above = paint + (size_t)y0 * (size_t)wide * 4, *below = paint + (size_t)y1 * (size_t)wide * 4;
        uint8_t* out = data + (size_t)py * (size_t)stride + (size_t)left * 4;
        for (int px = left; px < right; px++, out += 4) {
            float u = ((float)px + .5f) * factor - .5f - (float)x;
            if (u < -.5f || u > (float)wide - .5f) continue;
            u = std::clamp(u, 0.f, (float)wide - 1);
            int x0 = (int)u;
            float over[4];
            if (same) for (int c = 0; c < 4; c++) over[c] = above[(size_t)x0 * 4 + (size_t)c];
            else {
                int x1 = std::min(x0 + 1, wide - 1);
                float fx = u - (float)x0;
                for (size_t c = 0; c < 4; c++) over[c] = ((float)above[(size_t)x0 * 4 + c] * (1 - fx) + (float)above[(size_t)x1 * 4 + c] * fx) * (1 - fy) + ((float)below[(size_t)x0 * 4 + c] * (1 - fx) + (float)below[(size_t)x1 * 4 + c] * fx) * fy;
            }
            float a = over[3] / 255, through = 1 - opacity * a - (1 - a) * (1 - is.times);
            for (int c = 0; c < 3; c++) {
                float real = std::clamp(((float)out[c] - is.plus) / is.times, 0.f, 255.f);
                out[c] = (uint8_t)std::clamp(opacity * over[c] + (1 - a) * is.plus + through * real + .5f, 0.f, 255.f);
            }
        }
    }
}

} // namespace olho
