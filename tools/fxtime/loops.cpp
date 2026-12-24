// Übersetzt mehrere HLSL-Dateien und stoppt die Zeit: loops <Einsprung> <Datei>...
#include <windows.h>
#include <d3dcompiler.h>
#include <cstdio>
#include <string>
#include <vector>
#include <thread>
#include <atomic>
#include <mutex>
#include <fstream>
#include <sstream>
#include <chrono>
int main(int argc, char **argv)
{
    std::atomic<int> next(2); std::mutex mx;
    auto work = [&] { for (int j; (j = next++) < argc;) {
        std::ifstream f(argv[j], std::ios::binary); std::stringstream ss; ss << f.rdbuf(); const std::string s = ss.str();
        ID3DBlob *b = 0, *e = 0; auto t = std::chrono::steady_clock::now();
        HRESULT hr = D3DCompile(s.data(), s.size(), 0, 0, 0, argv[1], "ps_5_0", D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &b, &e);
        double d = std::chrono::duration<double>(std::chrono::steady_clock::now() - t).count();
        std::lock_guard<std::mutex> l(mx); printf("ERG %-40s %8.2f s hr=%08lx %u\n", argv[j], d, (unsigned long)hr, b ? (unsigned)b->GetBufferSize() : 0); if (FAILED(hr) && e) printf("ERG %.300s\n", (char *)e->GetBufferPointer()); fflush(stdout);
    } };
    std::vector<std::thread> th; for (int i = 0; i < 4; ++i) th.emplace_back(work); for (auto &t : th) t.join();
}
