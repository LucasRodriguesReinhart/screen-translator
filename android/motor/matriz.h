// Matriz de pesos em inteiros de 8 bits e a conta que o tradutor mais faz: entrada x pesos + desvio. E a mesma conta do
// programa de PC (Int8Matrix.cs), com os caminhos dos processadores de celular.
#pragma once
#include <cmath>
#include <cstdint>
#include <cstring>
#include <stdexcept>

#if defined(__aarch64__) || defined(__ARM_NEON)
#include <arm_neon.h>
#if defined(__aarch64__)
#include <sys/auxv.h>
#endif
#elif defined(__SSE2__)
#include <immintrin.h>
#endif

namespace motor {

// Oito fracionarios por vez: o compilador reparte em registradores de 4 no celular.
typedef float V8 __attribute__((vector_size(32), aligned(4)));
typedef int32_t I8x __attribute__((vector_size(32), aligned(4)));

static inline V8 load(const float* p) { V8 v; memcpy(&v, p, 32); return v; }
static inline void store(float* p, V8 v) { memcpy(p, &v, 32); }
static inline V8 all(float f) { return V8{f, f, f, f, f, f, f, f}; }
static inline float sum(V8 v) { return ((v[0] + v[4]) + (v[1] + v[5])) + ((v[2] + v[6]) + (v[3] + v[7])); }
static inline V8 larger(V8 a, V8 b) { return a > b ? a : b; }
static inline V8 smaller(V8 a, V8 b) { return a < b ? a : b; }

// e^x, com erro na setima casa.
static inline V8 expo(V8 x) {
    x = smaller(larger(x, all(-87.3f)), all(88.3f));
    V8 turns = x * all(1.44269504088896341f);
    I8x n = __builtin_convertvector(turns + (turns < 0 ? all(-0.5f) : all(0.5f)), I8x);
    V8 whole = __builtin_convertvector(n, V8);
    x -= whole * all(0.693359375f);
    x -= whole * all(-2.12194440e-4f);
    V8 y = all(1.9875691500e-4f);
    y = y * x + all(1.3981999507e-3f);
    y = y * x + all(8.3334519073e-3f);
    y = y * x + all(4.1665795894e-2f);
    y = y * x + all(1.6666665459e-1f);
    y = y * x + all(5.0000001201e-1f);
    y = y * x * x + x + all(1.0f);
    I8x power = (n + 127) << 23;
    V8 scale;
    memcpy(&scale, &power, 32);
    return y * scale;
}

// ---- quatro saidas de uma vez ----

typedef void (*Four)(const int8_t* q, const int8_t* a, const int8_t* b, const int8_t* c, const int8_t* d, int n, int32_t* out);

[[maybe_unused]] static void fourPlain(const int8_t* q, const int8_t* a, const int8_t* b, const int8_t* c, const int8_t* d, int n, int32_t* out) {
    int32_t s0 = 0, s1 = 0, s2 = 0, s3 = 0;
    for (int i = 0; i < n; i++) { s0 += q[i] * a[i]; s1 += q[i] * b[i]; s2 += q[i] * c[i]; s3 += q[i] * d[i]; }
    out[0] = s0; out[1] = s1; out[2] = s2; out[3] = s3;
}

#if defined(__ARM_NEON) || defined(__aarch64__)
static inline int32x4_t joined(int32x4_t a, int32x4_t b, int32x4_t c, int32x4_t d) {
#if defined(__aarch64__)
    return vpaddq_s32(vpaddq_s32(a, b), vpaddq_s32(c, d));
#else
    int32x2_t ab = vpadd_s32(vadd_s32(vget_low_s32(a), vget_high_s32(a)), vadd_s32(vget_low_s32(b), vget_high_s32(b)));
    int32x2_t cd = vpadd_s32(vadd_s32(vget_low_s32(c), vget_high_s32(c)), vadd_s32(vget_low_s32(d), vget_high_s32(d)));
    return vcombine_s32(ab, cd);
#endif
}

static void fourNeon(const int8_t* q, const int8_t* a, const int8_t* b, const int8_t* c, const int8_t* d, int n, int32_t* out) {
    int32x4_t s0 = vdupq_n_s32(0), s1 = s0, s2 = s0, s3 = s0;
    for (int i = 0; i < n; i += 16) {
        int8x16_t x = vld1q_s8(q + i);
        int8x8_t low = vget_low_s8(x), high = vget_high_s8(x);
        // Dois produtos cabem em 16 bits porque a entrada nunca passa de 127: 2 x 127 x 128 < 32768.
        int8x16_t w = vld1q_s8(a + i);
        s0 = vpadalq_s16(s0, vmlal_s8(vmull_s8(low, vget_low_s8(w)), high, vget_high_s8(w)));
        w = vld1q_s8(b + i);
        s1 = vpadalq_s16(s1, vmlal_s8(vmull_s8(low, vget_low_s8(w)), high, vget_high_s8(w)));
        w = vld1q_s8(c + i);
        s2 = vpadalq_s16(s2, vmlal_s8(vmull_s8(low, vget_low_s8(w)), high, vget_high_s8(w)));
        w = vld1q_s8(d + i);
        s3 = vpadalq_s16(s3, vmlal_s8(vmull_s8(low, vget_low_s8(w)), high, vget_high_s8(w)));
    }
    vst1q_s32(out, joined(s0, s1, s2, s3));
}
#endif

#if defined(__aarch64__)
#if defined(__clang__)
#define COM_DOTPROD __attribute__((target("dotprod")))
#else
#define COM_DOTPROD __attribute__((target("+dotprod")))
#endif
// Processadores de 2018 para ca: quatro produtos somados por instrucao.
COM_DOTPROD static void fourDot(const int8_t* q, const int8_t* a, const int8_t* b, const int8_t* c, const int8_t* d, int n, int32_t* out) {
    int32x4_t s0 = vdupq_n_s32(0), s1 = s0, s2 = s0, s3 = s0, t0 = s0, t1 = s0, t2 = s0, t3 = s0;
    for (int i = 0; i < n; i += 32) {
        int8x16_t x = vld1q_s8(q + i), y = vld1q_s8(q + i + 16);
        s0 = vdotq_s32(s0, x, vld1q_s8(a + i)); t0 = vdotq_s32(t0, y, vld1q_s8(a + i + 16));
        s1 = vdotq_s32(s1, x, vld1q_s8(b + i)); t1 = vdotq_s32(t1, y, vld1q_s8(b + i + 16));
        s2 = vdotq_s32(s2, x, vld1q_s8(c + i)); t2 = vdotq_s32(t2, y, vld1q_s8(c + i + 16));
        s3 = vdotq_s32(s3, x, vld1q_s8(d + i)); t3 = vdotq_s32(t3, y, vld1q_s8(d + i + 16));
    }
    vst1q_s32(out, joined(vaddq_s32(s0, t0), vaddq_s32(s1, t1), vaddq_s32(s2, t2), vaddq_s32(s3, t3)));
}
#endif

#if defined(__x86_64__) || defined(__i386__)
__attribute__((target("ssse3"))) static void fourSsse3(const int8_t* q, const int8_t* a, const int8_t* b, const int8_t* c, const int8_t* d, int n, int32_t* out) {
    const int8_t* w[4] = {a, b, c, d};
    __m128i s[4] = {_mm_setzero_si128(), _mm_setzero_si128(), _mm_setzero_si128(), _mm_setzero_si128()};
    const __m128i ones = _mm_set1_epi16(1);
    for (int i = 0; i < n; i += 16) {
        __m128i x = _mm_loadu_si128((const __m128i*)(q + i)), size = _mm_abs_epi8(x);
        for (int k = 0; k < 4; k++)
            s[k] = _mm_add_epi32(s[k], _mm_madd_epi16(_mm_maddubs_epi16(size, _mm_sign_epi8(_mm_loadu_si128((const __m128i*)(w[k] + i)), x)), ones));
    }
    _mm_storeu_si128((__m128i*)out, _mm_hadd_epi32(_mm_hadd_epi32(s[0], s[1]), _mm_hadd_epi32(s[2], s[3])));
}
#endif

static inline Four pick() {
#if defined(__aarch64__)
    return getauxval(AT_HWCAP) & (1UL << 20) ? fourDot : fourNeon; // HWCAP_ASIMDDP
#elif defined(__ARM_NEON)
    return fourNeon;
#elif defined(__x86_64__) || defined(__i386__)
    return __builtin_cpu_supports("ssse3") ? fourSsse3 : fourPlain;
#else
    return fourPlain;
#endif
}

static const Four four = pick();

struct Matrix {
    // Palavras por vez: os pesos passam uma vez pela memoria para o grupo todo, e nao uma vez por palavra.
    static constexpr int Group = 16;

    const int8_t* weights = nullptr;
    int inputs = 0, outputs = 0;
    float quantize = 0, weightScale = 1;

    Matrix() = default;
    // inputScale: a escala da entrada que o treino mediu; 0 = o arquivo nao diz, e cada entrada usa a sua (so em best).
    Matrix(const int8_t* w, int in, int out, float inputScale, float scale) : weights(w), inputs(in), outputs(out), quantize(inputScale), weightScale(scale) {
        if (in % 32 != 0) throw std::runtime_error("medida desconhecida");
    }

    const int8_t* row(int o) const { return weights + (size_t)o * inputs; }

    void bytes(const float* x, int8_t* q, float by) const {
        int i = 0;
#if defined(__ARM_NEON) || defined(__aarch64__)
        const int8x16_t lowest = vdupq_n_s8(-127);
        auto whole = [&](const float* p) {
            float32x4_t v = vmulq_n_f32(vld1q_f32(p), by);
#if defined(__aarch64__)
            return vcvtnq_s32_f32(v);
#else
            return vcvtq_s32_f32(vaddq_f32(v, vbslq_f32(vdupq_n_u32(0x80000000u), v, vdupq_n_f32(0.5f))));
#endif
        };
        for (; i <= inputs - 16; i += 16) {
            int16x8_t a = vcombine_s16(vqmovn_s32(whole(x + i)), vqmovn_s32(whole(x + i + 4)));
            int16x8_t b = vcombine_s16(vqmovn_s32(whole(x + i + 8)), vqmovn_s32(whole(x + i + 12)));
            vst1q_s8(q + i, vmaxq_s8(vcombine_s8(vqmovn_s16(a), vqmovn_s16(b)), lowest));
        }
#elif defined(__SSE2__)
        const __m128 scale = _mm_set1_ps(by);
        const __m128i lowest = _mm_set1_epi16(-127);
        auto whole = [&](const float* p) { return _mm_cvtps_epi32(_mm_mul_ps(_mm_loadu_ps(p), scale)); };
        for (; i <= inputs - 16; i += 16) {
            __m128i a = _mm_max_epi16(_mm_packs_epi32(whole(x + i), whole(x + i + 4)), lowest);
            __m128i b = _mm_max_epi16(_mm_packs_epi32(whole(x + i + 8), whole(x + i + 12)), lowest);
            _mm_storeu_si128((__m128i*)(q + i), _mm_packs_epi16(a, b));
        }
#endif
        for (; i < inputs; i++) {
            float v = nearbyintf(x[i] * by);
            q[i] = (int8_t)(v < -127 ? -127 : v > 127 ? 127 : v);
        }
    }

    // y = x * pesos + desvio, para varias palavras. scratch guarda a entrada em bytes: espaco para Group palavras.
    void apply(const float* x, int rows, const float* bias, float* y, int8_t* scratch, bool relu = false) const {
        const float back = 1.f / (quantize * weightScale);
        for (; rows > 0; rows -= Group, x += (size_t)Group * inputs, y += (size_t)Group * outputs) {
            int group = rows < Group ? rows : Group;
            for (int r = 0; r < group; r++) bytes(x + (size_t)r * inputs, scratch + (size_t)r * inputs, quantize);
            for (int o = 0; o < outputs; o += 4) {
                // A ultima volta pode repetir saidas: a conta sai igual.
                int at = o <= outputs - 4 ? o : outputs - 4;
                const int8_t* w = row(at);
                for (int r = 0; r < group; r++) {
                    int32_t sums[4];
                    four(scratch + (size_t)r * inputs, w, w + inputs, w + 2 * (size_t)inputs, w + 3 * (size_t)inputs, inputs, sums);
                    float* into = y + (size_t)r * outputs + at;
                    for (int k = 0; k < 4; k++) {
                        float value = sums[k] * back + (bias ? bias[at + k] : 0.f);
                        into[k] = relu && value < 0 ? 0 : value;
                    }
                }
            }
        }
    }

    // A saida de maior valor entre as candidatas: a proxima palavra.
    int best(const float* x, const int32_t* candidates, int count, const float* bias, int8_t* scratch, int never) const {
        float by = quantize;
        if (by == 0) {
            float most = 1e-6f;
            for (int i = 0; i < inputs; i++) most = fmaxf(most, fabsf(x[i]));
            by = 127.f / most;
        }
        const float back = 1.f / (by * weightScale);
        bytes(x, scratch, by);
        int best = -1;
        float top = -INFINITY;
        for (int k = 0; k < count; k += 4) {
            int32_t ids[4], sums[4];
            for (int j = 0; j < 4; j++) ids[j] = candidates[k + j < count ? k + j : count - 1];
            four(scratch, row(ids[0]), row(ids[1]), row(ids[2]), row(ids[3]), inputs, sums);
            for (int j = 0; j < 4; j++) {
                float value = sums[j] * back + bias[ids[j]];
                if (value > top && ids[j] != never) { top = value; best = ids[j]; }
            }
        }
        return best;
    }

    // Os pesos de uma palavra como fracionarios: a mesma matriz serve de entrada.
    void embedding(int id, float by, float* into) const {
        const int8_t* w = row(id);
        const float scale = by / weightScale;
        for (int i = 0; i < inputs; i++) into[i] = w[i] * scale;
    }
};

} // namespace motor
