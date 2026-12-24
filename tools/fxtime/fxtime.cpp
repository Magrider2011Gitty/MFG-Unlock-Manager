// fxtime – misst, wie lange ReShade für jeden Teilschritt (Entry Point) eines Effekts beim Übersetzen braucht.
// Nutzt ReShades eigenen FX-Compiler (BSD-3) und ruft D3DCompile genauso auf wie ReShade 6.8 (Stufe 1, ohne Performance-Modus).
//   fxtime <effekt.fx> <ordner mit ReShade.fxh> [NAME=WERT ...] [-O n] [-dump ordner]
#include "effect_parser.hpp"
#include "effect_codegen.hpp"
#include "effect_preprocessor.hpp"
#include <algorithm>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <memory>
#include <string>
#include <tuple>
#include <vector>

int main(int argc, char **argv)
{
    if (argc < 3) return 2;
    int opt = 1;
    bool debug = false;   // ReShade: NoDebugInfo=0
    std::string dump;
    reshadefx::preprocessor pp;
    pp.add_include_path(argv[2]);
    for (int i = 3; i < argc; ++i)
    {
        std::string a = argv[i];
        if (a == "-O" && i + 1 < argc) { opt = std::atoi(argv[++i]); continue; }
        if (a == "-debug") { debug = true; continue; }
        if (a == "-dump" && i + 1 < argc) { dump = argv[++i]; continue; }
        const size_t e = a.find('=');
        pp.add_macro_definition(a.substr(0, e), e == std::string::npos ? "1" : a.substr(e + 1));
    }
    const char *defs[][2] = {
        { "__RESHADE__", "60800" }, { "__RESHADE_PERMUTATION__", "0" }, { "__RESHADE_PERFORMANCE_MODE__", "0" },
        { "__VENDOR__", "4318" }, { "__DEVICE__", "9860" }, { "__RENDERER__", "45056" }, { "__APPLICATION__", "1" },
        { "BUFFER_WIDTH", "2560" }, { "BUFFER_HEIGHT", "1440" }, { "BUFFER_RCP_WIDTH", "(1.0 / BUFFER_WIDTH)" },
        { "BUFFER_RCP_HEIGHT", "(1.0 / BUFFER_HEIGHT)" }, { "BUFFER_COLOR_SPACE", "1" }, { "BUFFER_COLOR_FORMAT", "28" },
        { "BUFFER_COLOR_BIT_DEPTH", "8" } };
    for (auto &d : defs) pp.add_macro_definition(d[0], d[1]);
    if (!pp.append_file(argv[1])) { printf("PREPROCESS %s\n", pp.errors().c_str()); return 1; }

#ifdef RESHADE_69   // ab 6.9 gehört der Codegenerator dem Parser
    reshadefx::parser parser;
    parser.set_codegen_dxbc(50, debug, opt);
    const reshadefx::codegen *gen = nullptr;
    const bool parsed = parser.parse(pp.output());
    gen = parser.output();
#else
    std::unique_ptr<reshadefx::codegen> gen(reshadefx::create_codegen_dxbc(50, debug, false, opt));
    reshadefx::parser parser;
    const bool parsed = parser.parse(pp.output(), gen.get());
#endif
    if (!parsed) { printf("PARSE %s\n", parser.errors().c_str()); return 1; }

    std::vector<std::tuple<double, std::string, size_t, int>> r;
    double total = 0;
    int bad = 0;
    for (const auto &ep : gen->module().entry_points)
    {
        std::string cso, as, err;
        const auto t0 = std::chrono::steady_clock::now();
        const bool ok = gen->assemble_code_for_entry_point(ep.first, cso, as, err);
        const double s = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
        total += s;
        int ins = -1;
        const size_t p = as.find("// Approximately ");
        if (p != std::string::npos) ins = std::atoi(as.c_str() + p + 17);
        if (!ok) { ++bad; printf("FAILED %s: %s\n", ep.first.c_str(), err.substr(0, 600).c_str()); }
        r.emplace_back(s, ep.first, cso.size(), ins);
        if (!dump.empty()) std::ofstream(dump + "/" + ep.first + ".cso", std::ios::binary).write(cso.data(), cso.size());
        fflush(stdout);
    }
    std::sort(r.rbegin(), r.rend());
    printf("TOTAL %.1f s, %d entry points, %d failed\n", total, (int)r.size(), bad);
    for (size_t i = 0; i < r.size() && i < 32; ++i)
        printf("%8.2f s  %5.1f%%  %6d instr  %7d bytes  %s\n", std::get<0>(r[i]), 100 * std::get<0>(r[i]) / total, std::get<3>(r[i]), (int)std::get<2>(r[i]), std::get<1>(r[i]).c_str());
    return bad ? 1 : 0;
}
