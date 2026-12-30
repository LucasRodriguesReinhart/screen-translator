#include "olho.h"
#include <cstring>

namespace olho {

// Um quadradinho liso tem no maximo esta diferenca de luz dentro dele; de um para o vizinho, a cor muda no maximo "Slope"; e do papel
// junto do texto, no maximo "Drift" (um balao em degrade).
static constexpr int Flat = 44, Slope = 16, Drift = 96;

namespace {
struct Cell { uint8_t r, g, b, state; };      // state: 0 = nao olhado, 1 = liso, 2 = parede

struct Grid {
    const Image& image;
    const int step, columns, rows;
    std::vector<Cell> cells;
    // De que linha de texto e o quadradinho (-1 = nenhuma), e de que balao (-1 = nenhum).
    std::vector<int16_t> text, owner;

    Grid(const Image& i, int s) : image(i), step(s), columns((i.width + s - 1) / s), rows((i.height + s - 1) / s), cells((size_t)columns * rows), text(cells.size(), -1), owner(cells.size(), -1) {}

    const Cell& at(int c, int r) {
        Cell& cell = cells[(size_t)r * columns + c];
        if (cell.state) return cell;
        int right = std::min((c + 1) * step, image.width), bottom = std::min((r + 1) * step, image.height), n = 0, low = 255, high = 0, sum[3] = {};
        for (int y = r * step; y < bottom; y++) {
            const uint8_t* p = image.at(c * step, y);
            for (int x = c * step; x < right; x++, p += 4) {
                int light = (p[0] * 77 + p[1] * 150 + p[2] * 29) >> 8;
                low = std::min(low, light); high = std::max(high, light);
                sum[0] += p[0]; sum[1] += p[1]; sum[2] += p[2]; n++;
            }
        }
        cell = {(uint8_t)(sum[0] / n), (uint8_t)(sum[1] / n), (uint8_t)(sum[2] / n), (uint8_t)(high - low <= Flat ? 1 : 2)};
        return cell;
    }
};

int apart(const Cell& a, const Cell& b) { return std::max({abs(a.r - b.r), abs(a.g - b.g), abs(a.b - b.b)}); }

using Spots = std::vector<std::pair<int, int>>;

// Se passando da borda o que ha e mesmo outra coisa, e nao o mesmo desenho um pouco mais claro ou mais escuro.
bool leaves(Grid& grid, const std::vector<int32_t>& spans, int from, const Cell& paper) {
    const int s = grid.step, out = 24 / s + 1;
    int asked = 0, other = 0;
    for (size_t i = 0; i + 1 < spans.size(); i += 2) for (int c : {spans[i] / s - out, spans[i + 1] / s - 1 + out}) {
        if (spans[i] >= spans[i + 1] || c < 0 || c >= grid.columns) continue;
        asked++;
        other += apart(grid.at(c, from + (int)i / 2), paper) > 40;
    }
    return other * 5 >= asked * 4;
}

// Se este lado (0 = esquerdo, 1 = direito) abre uma vez e fecha uma vez, como o de um balao; o de uma mancha vai e volta.
bool swells(const std::vector<int32_t>& spans, size_t side) {
    int low = 1 << 30, high = -(1 << 30), path = 0;
    for (size_t i = side; i < spans.size(); i += 2) {
        low = std::min(low, spans[i]);
        high = std::max(high, spans[i]);
        if (i >= 2) path += abs(spans[i] - spans[i - 2]);
    }
    return (float)path <= (float)(high - low) * 2.5f + 12;
}

// Enche a partir de "ring". Volta se o papel tem um fim; "queue" fica com tudo o que encheu.
bool fill(Grid& grid, const Spots& ring, const Cell& paper, const Rect& line, const Rect& window, int me, int slope, int drift, bool shapely, const Balloons& all, Spots& queue, Balloon& balloon) {
    const int C = grid.columns, R = grid.rows, s = grid.step;
    auto take = [&](int c, int r) { grid.owner[(size_t)r * C + c] = (int16_t)me; queue.push_back({c, r}); };
    for (auto [c, r] : ring) if (const Cell& cell = grid.at(c, r); cell.state == 1 && grid.owner[(size_t)r * C + c] < 0 && apart(cell, paper) <= 24) take(c, r);
    bool left = false, right = false, top = false, bottom = false;
    for (size_t next = 0; next < queue.size(); next++) {
        auto [c, r] = queue[next];
        left |= c == 0; right |= c == C - 1; top |= r == 0; bottom |= r == R - 1;
        if ((left && right) || (top && bottom) || (c == window.x && c > 0) || (c == window.right() - 1 && c < C - 1) || (r == window.y && r > 0) || (r == window.bottom() - 1 && r < R - 1)) return false;
        const bool written = grid.text[(size_t)r * C + c] >= 0;
        const Cell here = grid.at(c, r);
        static constexpr int Around[4][2] = {{1, 0}, {-1, 0}, {0, 1}, {0, -1}};
        for (auto& d : Around) {
            int x = c + d[0], y = r + d[1];
            if (x < 0 || y < 0 || x >= C || y >= R) continue;
            const size_t at = (size_t)y * C + x;
            if (int o = grid.owner[at]; o >= 0) {
                // Encostou no papel sem fim que outra linha ja encheu ate a beira: e o mesmo.
                if (o != me && all.list[o].spans.empty() && grid.cells[at].state == 1 && apart(grid.cells[at], here) <= slope) return false;
                continue;
            }
            // As letras nao param a tinta: o papel continua do outro lado delas.
            if (grid.text[at] >= 0) { take(x, y); continue; }
            const Cell& cell = grid.at(x, y);
            if (cell.state == 1 && apart(cell, paper) <= drift && (written ? apart(cell, paper) <= 40 : apart(cell, here) <= slope)) take(x, y);
        }
    }
    if (queue.empty()) return false;
    int from = R, to = -1, first = C, last = -1;
    for (auto [c, r] : queue) { from = std::min(from, r); to = std::max(to, r); first = std::min(first, c); last = std::max(last, c); }
    // Em cada altura, de onde a onde vai o papel em volta do meio do texto. Uma letra que o leitor nao viu nao o interrompe.
    const int middle = std::min(last, std::max(first, (line.x + line.w / 2) / s)), gap = std::max(2, line.h * 9 / 10 / s);
    balloon = {from * s, 0, {}};
    size_t inside = 0, widest = 1;
    for (int r = from; r <= to; r++) {
        auto mine = [&](int c) { return grid.owner[(size_t)r * C + c] == me; };
        int l = middle + 1, e = middle;
        for (int c = middle, hole = 0; c >= first && hole <= gap; c--) { if (mine(c)) { l = c; hole = 0; } else hole++; }
        for (int c = middle, hole = 0; c <= last && hole <= gap; c++) { if (mine(c)) { e = c; hole = 0; if (l > c) l = c; } else hole++; }
        for (int c = l; c <= e; c++) inside += mine(c);
        const int width = std::max(0, e - l + 1);
        widest = std::max(widest, (size_t)width);
        balloon.fill += (float)width;
        balloon.spans.push_back(l * s);
        balloon.spans.push_back((l + width) * s);
    }
    balloon.fill /= (float)widest * (float)(to - from + 1);
    // A tinta que foi longe por um caminho torto e do desenho, e nao de um balao.
    return inside * 4 >= queue.size() * 3 && balloon.fill > .4f && (!shapely || (swells(balloon.spans, 0) && swells(balloon.spans, 1) && leaves(grid, balloon.spans, from, paper)));
}
} // namespace

// Enche o fundo liso a partir da volta de cada linha de texto, como tinta num desenho: num balao ela para no contorno, e o que ficou
// cheio e o balao, com a forma dele. Numa pagina lisa ela chega na beira da tela, e ali nao ha balao nenhum.
Balloons balloons(const Image& image, const std::vector<Rect>& lines) {
    Balloons result;
    result.of.assign(lines.size(), -1);
    if (lines.empty() || image.width < 16 || image.height < 16) return result;
    std::vector<int> tall;
    for (auto& l : lines) tall.push_back(l.h);
    std::nth_element(tall.begin(), tall.begin() + (long)tall.size() / 2, tall.end());
    Grid grid(image, std::min(6, std::max(2, tall[tall.size() / 2] / 9)));
    result.step = grid.step;
    const int C = grid.columns, R = grid.rows, s = grid.step;
    auto cut = [&](const Rect& box) {
        Rect b = box.cut(image);
        return b.empty() ? Rect{0, 0, 0, 0} : Rect{b.x / s, b.y / s, (b.right() - 1) / s - b.x / s + 1, (b.bottom() - 1) / s - b.y / s + 1};
    };
    for (size_t i = 0; i < lines.size(); i++) {
        Rect b = cut(lines[i]);
        for (int r = b.y; r < b.bottom(); r++) for (int c = b.x; c < b.right(); c++) grid.text[(size_t)r * C + c] = (int16_t)i;
    }
    std::vector<std::pair<int, int>> queue;
    // Primeiro os textos em papel todo liso. Os que estao em cima de um desenho enchem o desenho, ate a borda macia dos baloes.
    std::vector<char> seen(lines.size(), 0);
    for (size_t turn = 0; turn < lines.size() * 2; turn++) {
        const size_t i = turn % lines.size();
        Rect b = cut(lines[i]);
        if (b.empty() || seen[i]) continue;
        // A volta da linha: um quadradinho para fora, sem contar os de outra linha.
        std::vector<std::pair<int, int>> ring;
        auto seat = [&](int c, int r) { if (c >= 0 && r >= 0 && c < C && r < R && grid.text[(size_t)r * C + c] < 0) ring.push_back({c, r}); };
        for (int c = b.x - 1; c <= b.right(); c++) { seat(c, b.y - 1); seat(c, b.bottom()); }
        for (int r = b.y; r < b.bottom(); r++) { seat(b.x - 1, r); seat(b.right(), r); }
        // O papel e a cor do meio, pela luz, dos quadradinhos lisos dela.
        std::vector<std::pair<int, Cell>> smooth;
        int known = 0, old = -1;
        for (auto [c, r] : ring) {
            const Cell& cell = grid.at(c, r);
            if (cell.state == 1) smooth.push_back({cell.r * 77 + cell.g * 150 + cell.b * 29, cell});
            if (int o = grid.owner[(size_t)r * C + c]; o >= 0) { known++; old = o; }
        }
        queue.clear();
        if (known * 2 > (int)ring.size()) { result.of[i] = old; seen[i] = 1; continue; }
        if (turn < lines.size() && smooth.size() * 20 < ring.size() * 19) continue;
        seen[i] = 1;
        if (ring.empty() || smooth.size() * 5 < ring.size() * 3) continue;
        std::nth_element(smooth.begin(), smooth.begin() + (long)smooth.size() / 2, smooth.end(), [](auto& x, auto& y) { return x.first < y.first; });
        const Cell paper = smooth[smooth.size() / 2].second;
        const int me = (int)result.list.size(), wide = std::max(lines[i].h * 18, lines[i].w), high = lines[i].h * 18;
        const Rect window = cut({lines[i].x - wide, lines[i].y - high, lines[i].w + 2 * wide, lines[i].h + 2 * high});
        // Um balao em degrade pede folga na cor; se com ela a tinta escapa pela borda macia dele, tenta de novo com menos. Com quase
        // nenhuma, um pedaco liso de foto tambem para em algum lugar: ai so vale se tiver a forma de um balao.
        Balloon balloon;
        bool found = false;
        for (int attempt = 0; attempt < 3 && !found; attempt++) {
            for (auto [c, r] : queue) grid.owner[(size_t)r * C + c] = -1;
            queue.clear();
            found = fill(grid, ring, paper, lines[i], window, me, Slope >> attempt, Drift >> attempt, attempt == 2, result, queue, balloon);
        }
        // Sem fim, continua marcado: as outras linhas da mesma pagina nao precisam encher tudo de novo.
        result.list.push_back(found ? std::move(balloon) : Balloon{});
        result.of[i] = me;
    }
    // As linhas de uma pagina aberta nao tem balao; e um que mal cabe a linha nao e um balao, e o vao entre as letras.
    std::vector<int> renamed(result.list.size(), -1);
    std::vector<Balloon> kept;
    for (size_t i = 0; i < result.list.size(); i++) if (!result.list[i].spans.empty()) { renamed[i] = (int)kept.size(); kept.push_back(std::move(result.list[i])); }
    result.list = std::move(kept);
    for (size_t i = 0; i < lines.size(); i++) {
        int& of = result.of[i];
        of = of < 0 ? -1 : renamed[of];
        if (of < 0) continue;
        const Balloon& balloon = result.list[of];
        const int row = (lines[i].y + lines[i].h / 2 - balloon.top) / s;
        const bool holds = row >= 0 && row * 2 + 1 < (int)balloon.spans.size() && balloon.spans[row * 2] <= lines[i].x + lines[i].h / 3 && balloon.spans[row * 2 + 1] >= lines[i].right() - lines[i].h / 3;
        if (!holds) of = -1;
    }
    return result;
}

} // namespace olho
