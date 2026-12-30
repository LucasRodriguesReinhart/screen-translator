// Prova de bancada: le frases da entrada e escreve a traducao, para comparar processadores (com qemu) e medir.
// g++ -O3 -std=c++17 prova.cpp modelo.cpp -o prova && ./prova modelo vocabulario lista < frases
#include <chrono>
#include <cstdio>
#include <iostream>
#include "modelo.h"

int main(int argc, char** argv) {
    if (argc < 4) return 2;
    motor::Model model(argv[1], argv[2], "", argv[3]);
    int rounds = argc > 4 ? atoi(argv[4]) : 1;
    std::string line;
    double total = 0;
    int count = 0;
    while (std::getline(std::cin, line)) {
        std::string clean = "\xE2\x96\x81";
        for (char c : line) if (c == ' ') clean += "\xE2\x96\x81"; else clean += c;
        auto ids = model.from().encode(clean);
        std::vector<int32_t> out;
        auto start = std::chrono::steady_clock::now();
        for (int r = 0; r < rounds; r++) out = model.run(ids, nullptr, 0);
        total += std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count() / rounds;
        count++;
        std::string text;
        for (int id : out) model.to().append(id, text);
        std::cout << text << "\n";
    }
    fprintf(stderr, "%d frases, %.2f ms por frase\n", count, total / count);
}
