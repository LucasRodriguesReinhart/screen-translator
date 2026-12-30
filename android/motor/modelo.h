// Um par de linguas traduzido no proprio aparelho, com os modelos que a Mozilla treina para o Firefox: codificador
// transformer e decodificador SSRU. O arquivo fica mapeado: os pesos sao lidos do disco conforme o uso, sem copia, e o
// Android pode devolver essa memoria quando faltar.
#pragma once
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>
#include "matriz.h"

namespace motor {

// Arquivo inteiro em memoria mapeada, so leitura.
class Mapped {
public:
    explicit Mapped(const std::string& path);
    ~Mapped();
    Mapped(const Mapped&) = delete;
    const uint8_t* data = nullptr;
    size_t size = 0;
};

// Vocabulario do SentencePiece ("unigram"): parte o texto nos pedacos que o tradutor conhece.
class Vocabulary {
public:
    static constexpr int End = 0, Unknown = 1;
    explicit Vocabulary(const std::string& path);
    int count() const { return (int)pieces.size(); }
    // O texto ja vem limpo, com U+2581 no comeco de cada palavra.
    std::vector<int32_t> encode(std::string_view clean) const;
    // O texto do pedaco; os de um byte so trazem o byte puro.
    void append(int id, std::string& into) const { if (id > Unknown) into.append(pieces[id].text); }
    bool startsWord(int id) const;
    int find(std::string_view piece) const;
private:
    struct Piece { std::string_view text; float score; };
    Mapped file;
    std::vector<Piece> pieces;
    std::string single; // os 256 bytes, para os pedacos "<0xNN>"
    int32_t bytes[256];
    std::vector<int32_t> table; // enderecamento aberto pelo hash do texto
    uint32_t mask = 0;
    size_t longest = 0;
    float unknownScore = 0;
};

struct Correction { int32_t step, id, force; };

class Model {
public:
    Model(const std::string& model, const std::string& from, const std::string& to, const std::string& shortlist);
    ~Model();
    const Vocabulary& from() const { return *source; }
    const Vocabulary& to() const { return target ? *target : *source; }
    // Pontos que um pedaco perde na escolha. So antes da primeira traducao.
    void punish(int id, float points) { if (id >= 0 && id < (int)wordBias.size()) wordBias[id] -= points; }
    std::vector<int32_t> run(std::vector<int32_t> ids, const Correction* corrections, int corrected);
private:
    static constexpr int MaxSource = 192, MaxTarget = 400;
    struct Tensor { const uint8_t* data; int rows, cols; uint64_t bytes, type; };
    struct Attention { Matrix q, k, v, o; const float *bq, *bk, *bv, *bo, *scale, *shift; };
    struct Feed { Matrix in, out; const float *bin, *bout, *scale, *shift; };
    struct Recurrence { Matrix w, forget; const float *bias, *scale, *shift; };
    struct Decoder { Recurrence memory; Attention source; Feed feed; };
    struct Workspace;

    void parse();
    int number(const char* key) const;
    bool has(const std::string& name) const { return tensors.count(name) != 0; }
    const Tensor& get(const std::string& name, uint64_t type) const;
    const float* floats(const std::string& name, int length) const;
    Matrix matrix(const std::string& name, const std::string& alpha, bool turned = true) const;
    Attention attention(const std::string& at) const;
    Feed feed(const std::string& at) const;
    Recurrence recurrence(const std::string& at) const;

    std::vector<int32_t> candidates(const std::vector<int32_t>& ids) const;
    void addPosition(float* x, int position) const;
    void normalize(float* x, const float* scale, const float* shift) const;
    void addTo(float* x, const float* y) const;
    void attend(const Attention& a, float* x, int rows, const float* keys, const float* values, int n, Workspace& w) const;
    void head(const float* query, const float* keys, const float* values, int n, int size, float scale, float* weights, float* mixed) const;
    void feedForward(const Feed& f, float* x, int rows, Workspace& w) const;
    void remember(const Recurrence& r, float* x, float* memory, Workspace& w) const;

    Mapped file, list;
    std::string config;
    std::unordered_map<std::string, Tensor> tensors;
    std::unique_ptr<Vocabulary> source, target;
    int dim = 0, inner = 0, heads = 0;
    Matrix reads, writes;
    std::vector<float> wordBias, positions;
    std::vector<std::pair<Attention, Feed>> encoder;
    std::vector<Decoder> decoder;
    int always = 0;
    uint64_t words = 0, listed = 0;
    std::mutex gate;
    std::vector<std::unique_ptr<Workspace>> idle;
};

} // namespace motor
