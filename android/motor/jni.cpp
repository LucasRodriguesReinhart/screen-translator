// A ponte com o Kotlin (classe Marian). Erro vira IOException com a mensagem; nenhum texto passa daqui para fora.
#include <jni.h>
#include "modelo.h"
#include "olho.h"

using motor::Model;

static Model& at(jlong handle) { return *reinterpret_cast<Model*>(handle); }

static std::string bytesOf(JNIEnv* env, jbyteArray array) {
    std::string text;
    if (array) {
        text.resize((size_t)env->GetArrayLength(array));
        env->GetByteArrayRegion(array, 0, (jsize)text.size(), (jbyte*)text.data());
    }
    return text;
}

static std::vector<int32_t> intsOf(JNIEnv* env, jintArray array) {
    std::vector<int32_t> ids(array ? (size_t)env->GetArrayLength(array) : 0);
    if (!ids.empty()) env->GetIntArrayRegion(array, 0, (jsize)ids.size(), (jint*)ids.data());
    return ids;
}

static jintArray toInts(JNIEnv* env, const std::vector<int32_t>& ids) {
    jintArray array = env->NewIntArray((jsize)ids.size());
    if (array) env->SetIntArrayRegion(array, 0, (jsize)ids.size(), (const jint*)ids.data());
    return array;
}

template <class T, class F> static T guarded(JNIEnv* env, T otherwise, F work) {
    try { return work(); }
    catch (const std::exception& e) {
        if (jclass type = env->FindClass("java/io/IOException")) env->ThrowNew(type, e.what());
        return otherwise;
    }
}

#define PONTE(tipo, nome) extern "C" JNIEXPORT tipo JNICALL Java_com_lnstudios_telatradutor_nucleo_Marian_##nome

PONTE(jlong, open)(JNIEnv* env, jclass, jbyteArray model, jbyteArray from, jbyteArray to, jbyteArray shortlist) {
    return guarded<jlong>(env, 0, [&] { return reinterpret_cast<jlong>(new Model(bytesOf(env, model), bytesOf(env, from), bytesOf(env, to), bytesOf(env, shortlist))); });
}

PONTE(void, close)(JNIEnv*, jclass, jlong handle) { delete reinterpret_cast<Model*>(handle); }

PONTE(jintArray, encode)(JNIEnv* env, jclass, jlong handle, jbyteArray clean) {
    return guarded<jintArray>(env, nullptr, [&] { return toInts(env, at(handle).from().encode(bytesOf(env, clean))); });
}

PONTE(jintArray, run)(JNIEnv* env, jclass, jlong handle, jintArray ids, jintArray corrections) {
    return guarded<jintArray>(env, nullptr, [&] {
        auto fixes = intsOf(env, corrections);
        return toInts(env, at(handle).run(intsOf(env, ids), (const motor::Correction*)fixes.data(), (int)fixes.size() / 3));
    });
}

// O texto dos pedacos, em UTF-8, com 0 antes de cada pedaco que comeca palavra: o Kotlin sabe onde partir.
PONTE(jbyteArray, words)(JNIEnv* env, jclass, jlong handle, jintArray ids) {
    return guarded<jbyteArray>(env, nullptr, [&] {
        auto& vocabulary = at(handle).to();
        std::string text;
        for (int32_t id : intsOf(env, ids)) {
            if (id < 0 || id >= vocabulary.count()) continue;
            if (vocabulary.startsWord(id)) text.push_back('\0');
            text.push_back('\1');
            vocabulary.append(id, text);
        }
        jbyteArray array = env->NewByteArray((jsize)text.size());
        if (array) env->SetByteArrayRegion(array, 0, (jsize)text.size(), (const jbyte*)text.data());
        return array;
    });
}

PONTE(jint, find)(JNIEnv* env, jclass, jlong handle, jbyteArray piece) { return at(handle).to().find(bytesOf(env, piece)); }

PONTE(void, punish)(JNIEnv*, jclass, jlong handle, jint id, jfloat points) { at(handle).punish(id, points); }

// ---- olho ----

#define OLHO(tipo, nome) extern "C" JNIEXPORT tipo JNICALL Java_com_lnstudios_telatradutor_nucleo_Eye_##nome

static olho::Image imageOf(JNIEnv* env, jobject data, jint width, jint height, jint stride) {
    return {(const uint8_t*)env->GetDirectBufferAddress(data), width, height, stride};
}

static std::vector<olho::Rect> rectsOf(JNIEnv* env, jintArray lines) {
    auto numbers = intsOf(env, lines);
    std::vector<olho::Rect> rects(numbers.size() / 4);
    for (size_t i = 0; i < rects.size(); i++) rects[i] = {numbers[i * 4], numbers[i * 4 + 1], numbers[i * 4 + 2], numbers[i * 4 + 3]};
    return rects;
}

OLHO(void, look)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jintArray lines, jint lineHeight, jfloat letter, jintArray out) {
    auto image = imageOf(env, data, width, height, stride);
    auto rects = rectsOf(env, lines);
    if (!image.data || rects.empty()) return;
    auto l = olho::look(image, rects, lineHeight, letter);
    const jint found[10] = {l.background, l.foreground, l.outline, (jint)lroundf(l.stem * 10000), l.room.x, l.room.y, l.room.w, l.room.h, l.inset, (jint)lroundf(l.contrast * 1000)};
    env->SetIntArrayRegion(out, 0, 10, found);
}

// Cada linha: x, y, largura, altura, quanto sobe e desce (em milesimos) e os sinais (1 minusculas, 2 comeco fino, 4 fim fino). Volta com a
// caixa certa nos quatro primeiros e a altura das minusculas, em centesimos de ponto, no quinto.
OLHO(void, ink)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jintArray lines) {
    auto image = imageOf(env, data, width, height, stride);
    auto numbers = intsOf(env, lines);
    if (!image.data) return;
    for (size_t i = 0; i + 7 <= numbers.size(); i += 7) {
        int32_t* n = &numbers[i];
        auto found = olho::ink(image, {n[0], n[1], n[2], n[3]}, {(float)n[4] / 1000, (float)n[5] / 1000, (n[6] & 1) != 0, (n[6] & 2) != 0, (n[6] & 4) != 0});
        n[0] = found.box.x; n[1] = found.box.y; n[2] = found.box.w; n[3] = found.box.h;
        n[4] = (int32_t)lroundf(found.small * 100);
        n[5] = found.before; n[6] = found.after;
    }
    env->SetIntArrayRegion(lines, 0, (jsize)numbers.size(), (const jint*)numbers.data());
}

// Volta: o passo, o balao de cada linha e, de cada balao, o alto, o preenchimento em milesimos, quantas alturas e os dois lados de cada.
OLHO(jintArray, balloons)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jintArray lines) {
    auto image = imageOf(env, data, width, height, stride);
    if (!image.data) return nullptr;
    auto found = olho::balloons(image, rectsOf(env, lines));
    std::vector<int32_t> out{found.step};
    out.insert(out.end(), found.of.begin(), found.of.end());
    for (auto& b : found.list) {
        out.push_back(b.top);
        out.push_back((int32_t)(b.fill * 1000));
        out.push_back((int32_t)b.spans.size() / 2);
        out.insert(out.end(), b.spans.begin(), b.spans.end());
    }
    return toInts(env, out);
}

OLHO(jintArray, behind)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jintArray places, jint lineHeight, jint ink, jint edge) {
    auto image = imageOf(env, data, width, height, stride);
    if (!image.data) return toInts(env, {1, 1, 0});
    // A caixa, onde o original esta, e as faixas do papel.
    const auto all = rectsOf(env, places);
    return toInts(env, olho::behind(image, all.at(0), all.at(1), {all.begin() + 2, all.end()}, lineHeight, ink, edge));
}

OLHO(void, sign)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jint cell, jbyteArray into) {
    auto image = imageOf(env, data, width, height, stride);
    size_t need = (size_t)((width + cell - 1) / cell) * (size_t)((height + cell - 1) / cell) * 2;
    if (!image.data || (size_t)env->GetArrayLength(into) < need) return;
    std::vector<uint8_t> cells(need);
    olho::sign(image, cell, cells.data());
    env->SetByteArrayRegion(into, 0, (jsize)need, (const jbyte*)cells.data());
}

OLHO(void, veil)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jint x, jint y, jint w, jint h, jobject paint, jint wide, jint tall, jfloat opacity, jfloat wasTimes, jfloat wasPlus, jfloat isTimes, jfloat isPlus) {
    auto* points = (uint8_t*)env->GetDirectBufferAddress(paint);
    if (!points || !env->GetDirectBufferAddress(data)) return;
    olho::veil(imageOf(env, data, width, height, stride), {x, y, w, h}, points, wide, tall, opacity, {wasTimes, wasPlus}, {isTimes, isPlus});
}

OLHO(void, tone)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jfloat wasTimes, jfloat wasPlus, jfloat isTimes, jfloat isPlus) {
    auto image = imageOf(env, data, width, height, stride);
    if (image.data) olho::tone(const_cast<uint8_t*>(image.data), width, height, stride, {wasTimes, wasPlus}, {isTimes, isPlus});
}

OLHO(void, lay)(JNIEnv* env, jclass, jobject data, jint width, jint height, jint stride, jobject paint, jint x, jint y, jint wide, jint tall, jfloat factor, jfloat opacity, jfloat isTimes, jfloat isPlus) {
    auto image = imageOf(env, data, width, height, stride);
    auto* points = (const uint8_t*)env->GetDirectBufferAddress(paint);
    if (image.data && points) olho::lay(const_cast<uint8_t*>(image.data), width, height, stride, points, x, y, wide, tall, factor, opacity, {isTimes, isPlus});
}
