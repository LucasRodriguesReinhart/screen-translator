#include "modelo.h"
#include <algorithm>
#include <cstdlib>
#include <fcntl.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <unistd.h>

namespace motor {

static std::runtime_error broken(const std::string& what) { return std::runtime_error("Arquivo de tradução " + what + "."); }

Mapped::Mapped(const std::string& path) {
    int fd = open(path.c_str(), O_RDONLY | O_CLOEXEC);
    if (fd < 0) throw broken("que não abre");
    struct stat info {};
    void* at = fstat(fd, &info) == 0 && info.st_size > 0 ? mmap(nullptr, (size_t)info.st_size, PROT_READ, MAP_SHARED, fd, 0) : MAP_FAILED;
    close(fd);
    if (at == MAP_FAILED) throw broken("que não abre");
    data = (const uint8_t*)at;
    size = (size_t)info.st_size;
}

Mapped::~Mapped() { if (data) munmap((void*)data, size); }

// ---- vocabulario ----

namespace {
struct Reader {
    const uint8_t *at, *end;
    uint64_t varint() {
        uint64_t value = 0;
        for (int shift = 0; shift < 64 && at < end; shift += 7) {
            uint8_t b = *at++;
            value |= (uint64_t)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }
        throw broken("incompleto");
    }
    Reader block() {
        uint64_t length = varint();
        if (length > (uint64_t)(end - at)) throw broken("incompleto");
        Reader inside{at, at + length};
        at += length;
        return inside;
    }
    void skip(int wire) {
        if (wire == 0) varint();
        else if (wire == 2) block();
        else {
            int bytes = wire == 1 ? 8 : wire == 5 ? 4 : 0;
            if (bytes == 0 || bytes > end - at) throw broken("incompleto");
            at += bytes;
        }
    }
};

constexpr uint32_t Seed = 2166136261u;
inline uint32_t mix(uint32_t h, uint8_t b) { return (h ^ b) * 16777619u; }
inline uint32_t spread(uint32_t h) { return h ^ (h >> 15); }
} // namespace

Vocabulary::Vocabulary(const std::string& path) : file(path) {
    single.resize(256);
    for (int i = 0; i < 256; i++) { single[i] = (char)i; bytes[i] = Unknown; }
    pieces.reserve(33000);
    std::vector<uint8_t> normal;
    normal.reserve(33000);
    float lowest = 0;
    for (Reader all{file.data, file.data + file.size}; all.at < all.end;) {
        uint64_t tag = all.varint();
        if (tag != (1 << 3 | 2)) { all.skip((int)(tag & 7)); continue; }
        Reader one = all.block();
        Piece piece{{}, 0};
        int kind = 1;
        while (one.at < one.end) {
            uint64_t inside = one.varint();
            if (inside == (1 << 3 | 2)) { Reader text = one.block(); piece.text = {(const char*)text.at, (size_t)(text.end - text.at)}; }
            else if (inside == (2 << 3 | 5) && one.end - one.at >= 4) { memcpy(&piece.score, one.at, 4); one.at += 4; }
            else if (inside == (3 << 3 | 0)) kind = (int)one.varint();
            else one.skip((int)(inside & 7));
        }
        int id = (int)pieces.size();
        if (kind == 6 && piece.text.size() == 6) {
            int value = (int)strtol(std::string(piece.text.substr(3, 2)).c_str(), nullptr, 16);
            bytes[value & 255] = id;
            piece.text = {single.data() + (value & 255), 1};
        } else if (kind == 1) {
            longest = std::max(longest, piece.text.size());
            lowest = std::min(lowest, piece.score);
        }
        pieces.push_back(piece);
        normal.push_back(kind == 1);
    }
    if (pieces.size() < 260) throw broken("com o vocabulário vazio");
    unknownScore = lowest - 10;

    uint32_t slots = 1;
    while (slots < pieces.size() * 2) slots <<= 1;
    mask = slots - 1;
    table.assign(slots, -1);
    for (int id = 0; id < count(); id++) {
        if (!normal[id]) continue;
        uint32_t h = Seed;
        for (char c : pieces[id].text) h = mix(h, (uint8_t)c);
        uint32_t slot = spread(h) & mask;
        while (table[slot] >= 0) slot = (slot + 1) & mask;
        table[slot] = id;
    }
}

int Vocabulary::find(std::string_view piece) const {
    uint32_t h = Seed;
    for (char c : piece) h = mix(h, (uint8_t)c);
    for (uint32_t slot = spread(h) & mask; table[slot] >= 0; slot = (slot + 1) & mask)
        if (pieces[table[slot]].text == piece) return table[slot];
    return Unknown;
}

bool Vocabulary::startsWord(int id) const { return pieces[id].text.substr(0, 3) == "\xE2\x96\x81"; }

std::vector<int32_t> Vocabulary::encode(std::string_view clean) const {
    const size_t n = clean.size();
    std::vector<float> best(n + 1, -INFINITY);
    std::vector<int32_t> from(n + 1), piece(n + 1);
    best[0] = 0;
    for (size_t i = 0; i < n; i++) {
        if (best[i] == -INFINITY) continue;
        auto offer = [&](size_t end, float score, int id) {
            if (score > best[end]) { best[end] = score; from[end] = (int32_t)i; piece[end] = id; }
        };
        uint8_t lead = (uint8_t)clean[i];
        size_t one = std::min<size_t>(n - i, lead < 0x80 ? 1 : lead < 0xE0 ? 2 : lead < 0xF0 ? 3 : 4);
        bool known = false;
        uint32_t h = Seed;
        const size_t most = std::min(longest, n - i);
        for (size_t length = 1; length <= most; length++) {
            h = mix(h, (uint8_t)clean[i + length - 1]);
            // No meio de uma letra nenhum pedaco acaba.
            if (i + length < n && ((uint8_t)clean[i + length] & 0xC0) == 0x80) continue;
            for (uint32_t slot = spread(h) & mask; table[slot] >= 0; slot = (slot + 1) & mask) {
                int id = table[slot];
                if (pieces[id].text != clean.substr(i, length)) continue;
                known |= length == one;
                offer(i + length, best[i] + pieces[id].score, id);
                break;
            }
        }
        if (!known) offer(i + one, best[i] + unknownScore, Unknown);
    }
    std::vector<int32_t> ids;
    ids.reserve(n / 3 + 4);
    for (size_t at = n; at > 0; at = (size_t)from[at]) {
        if (piece[at] != Unknown) { ids.push_back(piece[at]); continue; }
        for (size_t b = at; b > (size_t)from[at]; b--) ids.push_back(bytes[(uint8_t)clean[b - 1]]);
    }
    std::reverse(ids.begin(), ids.end());
    ids.push_back(End);
    return ids;
}

// ---- arquivo de pesos ----

static constexpr uint64_t Int8 = 0x4101, Float32 = 0x404;

void Model::parse() {
    uint64_t at = 0;
    auto take = [&](uint64_t bytes) {
        if (bytes > file.size - at) throw broken("incompleto");
        const uint8_t* here = file.data + at;
        at += bytes;
        return here;
    };
    auto number = [&] { uint64_t v; memcpy(&v, take(8), 8); return v; };
    if (number() != 1) throw broken("em formato desconhecido");
    uint64_t count = number();
    if (count == 0 || count > 4096) throw broken("em formato desconhecido");
    struct Header { uint64_t name, type, dims, bytes; };
    std::vector<Header> headers(count);
    for (auto& h : headers) { h.name = number(); h.type = number(); h.dims = number(); h.bytes = number(); }
    std::vector<std::string> names(count);
    for (size_t i = 0; i < count; i++) {
        auto text = (const char*)take(headers[i].name);
        names[i].assign(text, headers[i].name > 0 ? headers[i].name - 1 : 0);
    }
    std::vector<std::pair<int, int>> shapes(count);
    for (size_t i = 0; i < count; i++) {
        if (headers[i].dims > 2) throw broken("em formato desconhecido");
        int32_t shape[2] = {1, 1};
        memcpy(shape + (2 - headers[i].dims), take(headers[i].dims * 4), headers[i].dims * 4);
        shapes[i] = {shape[0], shape[1]};
    }
    take(number());
    for (size_t i = 0; i < count; i++) {
        const uint8_t* data = take(headers[i].bytes);
        if (names[i].rfind("special:", 0) == 0) config.assign((const char*)data, headers[i].bytes);
        else tensors[names[i]] = {data, shapes[i].first, shapes[i].second, headers[i].bytes, headers[i].type};
    }
}

int Model::number(const char* key) const {
    const std::string line = std::string(key) + ":";
    size_t at = config.rfind(line, 0) == 0 ? 0 : config.find("\n" + line);
    int value = at == std::string::npos ? 0 : atoi(config.c_str() + at + line.size() + (at == 0 ? 0 : 1));
    if (value <= 0 || value >= 65536) throw broken("sem a medida " + std::string(key));
    return value;
}

const Model::Tensor& Model::get(const std::string& name, uint64_t type) const {
    auto found = tensors.find(name);
    if (found == tensors.end() || found->second.type != type) throw broken("sem a parte " + name);
    return found->second;
}

const float* Model::floats(const std::string& name, int length) const {
    auto& t = get(name, Float32);
    if ((int64_t)t.rows * t.cols != length || t.bytes < (uint64_t)length * 4) throw broken("com medida errada em " + name);
    return (const float*)t.data;
}

// O arquivo guarda a matriz ja virada, com os pesos de cada saida em sequencia, e a escala logo depois do ultimo peso.
Matrix Model::matrix(const std::string& name, const std::string& alpha, bool turned) const {
    auto& t = get(name, Int8);
    uint64_t weights = (uint64_t)t.rows * t.cols;
    if (t.bytes < weights + 4) throw broken("com medida errada em " + name);
    float scale;
    memcpy(&scale, t.data + weights, 4);
    return Matrix((const int8_t*)t.data, turned ? t.rows : t.cols, turned ? t.cols : t.rows, alpha.empty() ? 0 : *floats(alpha, 1), scale);
}

Model::Attention Model::attention(const std::string& at) const {
    auto m = [&](const char* part) { return matrix(at + part, at + part + "_QuantMultA"); };
    auto f = [&](const char* part) { return floats(at + part, dim); };
    return {m("_Wq"), m("_Wk"), m("_Wv"), m("_Wo"), f("_bq"), f("_bk"), f("_bv"), f("_bo"), f("_Wo_ln_scale"), f("_Wo_ln_bias")};
}

Model::Feed Model::feed(const std::string& at) const {
    return {matrix(at + "_W1", at + "_W1_QuantMultA"), matrix(at + "_W2", at + "_W2_QuantMultA"), floats(at + "_b1", inner), floats(at + "_b2", dim),
            floats(at + "_ffn_ln_scale", dim), floats(at + "_ffn_ln_bias", dim)};
}

Model::Recurrence Model::recurrence(const std::string& at) const {
    return {matrix(at + "_W", at + "_W_QuantMultA"), matrix(at + "_Wf", at + "_Wf_QuantMultA"), floats(at + "_bf", dim),
            floats(at + "_ffn_ln_scale", dim), floats(at + "_ffn_ln_bias", dim)};
}

// ---- memoria de uma traducao em andamento, reaproveitada pela seguinte ----

struct Model::Workspace {
    float *states, *queries, *keys, *values, *context, *current, *memory, *inner, *mixed, *weights;
    int8_t* bytes;
    size_t source;
    void* block = nullptr;

    Workspace(int dim, int innerDim, int layers) {
        source = (size_t)MaxSource * dim;
        size_t wide = (size_t)Matrix::Group * std::max(innerDim, 2 * dim);
        size_t sizes[] = {source, source, source, source, 2 * layers * source, (size_t)dim, (size_t)layers * dim, wide, (size_t)Matrix::Group * dim, MaxSource + 8, wide / 4};
        float** places[] = {&states, &queries, &keys, &values, &context, &current, &memory, &inner, &mixed, &weights, (float**)&bytes};
        size_t total = 0;
        for (size_t s : sizes) total += (s + 15) & ~(size_t)15;
        if (posix_memalign(&block, 64, total * sizeof(float)) != 0) throw std::bad_alloc();
        float* at = (float*)block;
        for (size_t i = 0; i < std::size(sizes); i++) { *places[i] = at; at += (sizes[i] + 15) & ~(size_t)15; }
    }
    ~Workspace() { free(block); }
    float* sourceKeys(int layer) const { return context + 2 * layer * source; }
    float* sourceValues(int layer) const { return context + (2 * layer + 1) * source; }
};

// ---- modelo ----

Model::Model(const std::string& model, const std::string& from, const std::string& to, const std::string& shortlist) : file(model), list(shortlist) {
    source = std::make_unique<Vocabulary>(from);
    if (!to.empty()) target = std::make_unique<Vocabulary>(to);
    parse();
    dim = number("dim-emb");
    inner = number("transformer-dim-ffn");
    heads = number("transformer-heads");
    if (dim % (heads * 8) != 0 || config.find("dec-cell: ssru") == std::string::npos) throw broken("de um tipo desconhecido");
    const bool shared = has("Wemb");
    const std::string scale = has("none_QuantMultA") ? "none_QuantMultA" : "";
    reads = matrix(shared ? "Wemb" : "encoder_Wemb", scale, false);
    writes = shared ? reads : matrix("decoder_Wemb", scale, false);
    if (reads.outputs != source->count() || writes.outputs != this->to().count()) throw broken("com outro vocabulário");
    const float* bias = floats("decoder_ff_logit_out_b", writes.outputs);
    wordBias.assign(bias, bias + writes.outputs);
    for (int l = 1, n = number("enc-depth"); l <= n; l++) {
        auto at = "encoder_l" + std::to_string(l);
        encoder.emplace_back(attention(at + "_self"), feed(at + "_ffn"));
    }
    for (int l = 1, n = number("dec-depth"); l <= n; l++) {
        auto at = "decoder_l" + std::to_string(l);
        decoder.push_back({recurrence(at + "_rnn"), attention(at + "_context"), feed(at + "_ffn")});
    }
    // As posicoes sao sempre as mesmas: contadas uma vez.
    positions.resize((size_t)MaxTarget * dim);
    const int half = dim / 2;
    const float step = logf(10000.f) / (float)(half - 1);
    for (int i = 0; i < half; i++) {
        const float turn = expf(-step * (float)i);
        for (int p = 0; p < MaxTarget; p++) {
            positions[(size_t)p * dim + i] = sinf((float)p * turn);
            positions[(size_t)p * dim + half + i] = cosf((float)p * turn);
        }
    }
    uint64_t head[6];
    if (list.size < 48) throw broken("sem a lista de palavras");
    memcpy(head, list.data, 48);
    // O arquivo diz 50 palavras que podem sair sempre. Com tao poucas a certa as vezes fica de fora, e o tradutor monta uma que
    // nao existe com os pedacos que sobraram ("a lampada aaatou"). Com 8 mil, quase toda frase sai igual a do vocabulario inteiro.
    always = std::max(8000, (int)std::min<uint64_t>(head[2], 1u << 24));
    words = head[4];
    listed = head[5];
    if (head[0] != 0xF11A48D5013417F5ull || words < 2 || words > 1u << 24 || listed > 1u << 28 || list.size < 48 + words * 8 + listed * 4) throw broken("com a lista de palavras incompleta");
}

Model::~Model() = default;

// Que palavras do destino podem sair desta frase: as mais usadas e as que costumam sair das dela, e nao o vocabulario inteiro.
std::vector<int32_t> Model::candidates(const std::vector<int32_t>& ids) const {
    const int count = to().count();
    std::vector<uint64_t> chosen((size_t)count / 64 + 1);
    auto add = [&](int64_t id) { if (id >= 0 && id < count) chosen[id >> 6] |= 1ull << (id & 63); };
    for (int id = 0; id < always; id++) add(id);
    const uint8_t* starts = list.data + 48;
    const uint8_t* lists = starts + words * 8;
    for (int32_t word : ids) {
        // O proprio pedaco sempre pode sair igual: nomes, numeros e siglas.
        if (!target) add(word);
        if ((uint64_t)word >= words - 1) continue;
        uint64_t range[2];
        memcpy(range, starts + (size_t)word * 8, 16);
        for (uint64_t i = range[0], end = std::min(range[1], listed); i < end; i++) {
            int32_t id;
            memcpy(&id, lists + i * 4, 4);
            add(id);
        }
    }
    std::vector<int32_t> result;
    result.reserve(9000);
    for (size_t block = 0; block < chosen.size(); block++)
        for (uint64_t left = chosen[block]; left; left &= left - 1) result.push_back((int32_t)(block * 64 + __builtin_ctzll(left)));
    return result;
}

void Model::addPosition(float* x, int position) const { addTo(x, positions.data() + (size_t)position * dim); }

void Model::addTo(float* x, const float* y) const { for (int i = 0; i < dim; i += 8) store(x + i, load(x + i) + load(y + i)); }

void Model::normalize(float* x, const float* scale, const float* shift) const {
    V8 total = all(0);
    for (int i = 0; i < dim; i += 8) total += load(x + i);
    const V8 mean = all(sum(total) / (float)dim);
    V8 squares = all(0);
    for (int i = 0; i < dim; i += 8) { V8 off = load(x + i) - mean; squares += off * off; }
    const V8 inverse = all(1.f / sqrtf(sum(squares) / (float)dim + 1e-9f));
    for (int i = 0; i < dim; i += 8) store(x + i, (load(x + i) - mean) * inverse * load(scale + i) + load(shift + i));
}

void Model::head(const float* query, const float* keys, const float* values, int n, int size, float scale, float* weights, float* mixed) const {
    float top = -INFINITY;
    for (int j = 0; j < n; j++) {
        const float* key = keys + (size_t)j * dim;
        V8 total = all(0);
        for (int i = 0; i < size; i += 8) total += load(query + i) * load(key + i);
        weights[j] = sum(total) * scale;
        top = fmaxf(top, weights[j]);
    }
    // O espaco dos pesos tem folga para a ultima volta passar de n.
    for (int j = 0; j < n; j += 8) store(weights + j, expo(load(weights + j) - all(top)));
    float total = 0;
    for (int j = 0; j < n; j++) total += weights[j];
    const float inverse = 1.f / total;
    memset(mixed, 0, (size_t)size * sizeof(float));
    for (int j = 0; j < n; j++) {
        const float share = weights[j] * inverse;
        // Palavra que nao pesa nada nesta consulta: a soma sairia igual.
        if (share < 1e-7f) continue;
        const float* value = values + (size_t)j * dim;
        const V8 weight = all(share);
        for (int i = 0; i < size; i += 8) store(mixed + i, load(mixed + i) + weight * load(value + i));
    }
}

void Model::attend(const Attention& a, float* x, int rows, const float* keys, const float* values, int n, Workspace& w) const {
    const int size = dim / heads;
    const float scale = 1.f / sqrtf((float)size);
    // As consultas de todas as palavras saem antes de x comecar a mudar.
    a.q.apply(x, rows, a.bq, w.queries, w.bytes);
    for (int first = 0; first < rows; first += Matrix::Group) {
        const int group = std::min(rows - first, Matrix::Group);
        for (int r = 0; r < group; r++)
            for (int h = 0; h < dim; h += size)
                head(w.queries + (size_t)(first + r) * dim + h, keys + h, values + h, n, size, scale, w.weights, w.mixed + (size_t)r * dim + h);
        a.o.apply(w.mixed, group, a.bo, w.inner, w.bytes);
        for (int r = 0; r < group; r++, x += dim) {
            addTo(x, w.inner + (size_t)r * dim);
            normalize(x, a.scale, a.shift);
        }
    }
}

void Model::feedForward(const Feed& f, float* x, int rows, Workspace& w) const {
    for (int first = 0; first < rows; first += Matrix::Group) {
        const int group = std::min(rows - first, Matrix::Group);
        f.in.apply(x, group, f.bin, w.inner, w.bytes, true);
        f.out.apply(w.inner, group, f.bout, w.mixed, w.bytes);
        for (int r = 0; r < group; r++, x += dim) {
            addTo(x, w.mixed + (size_t)r * dim);
            normalize(x, f.scale, f.shift);
        }
    }
}

// A memoria do decodificador (SSRU): uma recorrencia leve no lugar da atencao sobre o que ja saiu.
void Model::remember(const Recurrence& r, float* x, float* memory, Workspace& w) const {
    r.w.apply(x, 1, nullptr, w.inner, w.bytes);
    r.forget.apply(x, 1, r.bias, w.inner + dim, w.bytes);
    for (int i = 0; i < dim; i += 8) {
        const V8 gate = all(1) / (all(1) + expo(-load(w.inner + dim + i)));
        const V8 kept = gate * load(memory + i) + (all(1) - gate) * load(w.inner + i);
        store(memory + i, kept);
        store(x + i, load(x + i) + larger(kept, all(0)));
    }
    normalize(x, r.scale, r.shift);
}

// Frase muito estranha pode prender o modelo repetindo a mesma coisa: para na quarta volta.
static bool looping(const std::vector<int32_t>& output, int next) {
    const int count = (int)output.size();
    for (int size = 1; size <= 6; size++) {
        const int need = size * 4 - 1;
        if (count < need) return false;
        bool same = output[count - size] == next;
        for (int i = 1; same && i <= need - size; i++) same = output[count - i] == output[count - i - size];
        if (same) return true;
    }
    return false;
}

std::vector<int32_t> Model::run(std::vector<int32_t> ids, const Correction* corrections, int corrected) {
    if (ids.empty()) return {};
    if (ids.size() > MaxSource) { ids.resize(MaxSource); ids.back() = Vocabulary::End; }
    for (int32_t id : ids) if (id < 0 || id >= reads.outputs) return {};
    std::unique_ptr<Workspace> own;
    {
        std::lock_guard<std::mutex> lock(gate);
        if (!idle.empty()) { own = std::move(idle.back()); idle.pop_back(); }
    }
    if (!own) own = std::make_unique<Workspace>(dim, inner, (int)decoder.size());
    Workspace& w = *own;

    const int n = (int)ids.size(), layers = (int)decoder.size();
    const float root = sqrtf((float)dim);
    for (int i = 0; i < n; i++) {
        reads.embedding(ids[i], root, w.states + (size_t)i * dim);
        addPosition(w.states + (size_t)i * dim, i);
    }
    for (auto& [self, feed] : encoder) {
        self.k.apply(w.states, n, self.bk, w.keys, w.bytes);
        self.v.apply(w.states, n, self.bv, w.values, w.bytes);
        attend(self, w.states, n, w.keys, w.values, n, w);
        feedForward(feed, w.states, n, w);
    }
    for (int l = 0; l < layers; l++) {
        auto& a = decoder[l].source;
        a.k.apply(w.states, n, a.bk, w.sourceKeys(l), w.bytes);
        a.v.apply(w.states, n, a.bv, w.sourceValues(l), w.bytes);
    }

    auto possible = candidates(ids);
    const int limit = std::min(2 * n + 12, MaxTarget);
    std::vector<int32_t> output, fewer;
    output.reserve(limit);
    float* x = w.current;
    memset(w.memory, 0, (size_t)layers * dim * sizeof(float));
    for (int step = 0; step < limit; step++) {
        if (step == 0) memset(x, 0, (size_t)dim * sizeof(float));
        else writes.embedding(output.back(), root, x);
        addPosition(x, step);
        for (int l = 0; l < layers; l++) {
            remember(decoder[l].memory, x, w.memory + (size_t)l * dim, w);
            attend(decoder[l].source, x, 1, w.sourceKeys(l), w.sourceValues(l), n, w);
            feedForward(decoder[l].feed, x, 1, w);
        }
        int next = -1;
        const std::vector<int32_t>* from = &possible;
        for (int c = 0; c < corrected; c++) {
            if (corrections[c].step != step) continue;
            if (corrections[c].force) { next = corrections[c].id; break; }
            if (from == &possible) { fewer = possible; from = &fewer; }
            fewer.erase(std::remove(fewer.begin(), fewer.end(), corrections[c].id), fewer.end());
        }
        if (next < 0) next = writes.best(x, from->data(), (int)from->size(), wordBias.data(), w.bytes, Vocabulary::Unknown);
        if (next <= Vocabulary::End || looping(output, next)) break;
        output.push_back(next);
    }
    std::lock_guard<std::mutex> lock(gate);
    idle.push_back(std::move(own));
    return output;
}

} // namespace motor
