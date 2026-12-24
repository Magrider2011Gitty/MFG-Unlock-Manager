// Welche Schleife bremst? Übersetzt eine HLSL-Datei mit verschiedenen Schleifen-Attributen.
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
    std::ifstream f(argv[1], std::ios::binary); std::stringstream ss; ss << f.rdbuf(); const std::string src = ss.str();
    std::vector<size_t> pos; for (size_t p = 0; (p = src.find("[loop]", p)) != std::string::npos; ++p) pos.push_back(p);
    const int n = (int)pos.size();
    struct Job { std::string name, mask; }; std::vector<Job> jobs;   // L=loop F=fastopt N=ohne
    jobs.push_back({ "alle loop", std::string(n, 'L') }); jobs.push_back({ "alle fastopt", std::string(n, 'F') }); jobs.push_back({ "alle ohne", std::string(n, 'N') });
    for (int i = 0; i < n; ++i) { std::string m(n, 'F'); m[i] = 'L'; jobs.push_back({ "nur diese loop", m }); }
    for (int i = 0; i < n; ++i) { std::string m(n, 'L'); m[i] = 'F'; jobs.push_back({ "nur diese fastopt", m }); }
    std::atomic<int> next(0); std::mutex mx;
    auto work = [&] { for (int j; (j = next++) < (int)jobs.size();) {
        std::string s = src;
        for (int i = n - 1; i >= 0; --i) s.replace(pos[i], 6, jobs[j].mask[i] == 'L' ? "[loop]" : jobs[j].mask[i] == 'F' ? "[fastopt]" : "");
        ID3DBlob *b = 0, *e = 0; auto t = std::chrono::steady_clock::now();
        HRESULT hr = D3DCompile(s.data(), s.size(), 0, 0, 0, argv[2], "ps_5_0", D3DCOMPILE_ENABLE_STRICTNESS | (argc > 3 ? D3DCOMPILE_OPTIMIZATION_LEVEL1 : D3DCOMPILE_OPTIMIZATION_LEVEL3), 0, &b, &e);
        double d = std::chrono::duration<double>(std::chrono::steady_clock::now() - t).count();
        std::lock_guard<std::mutex> l(mx); printf("ERG %-18s %s %8.2f s hr=%08lx %u\n", jobs[j].name.c_str(), jobs[j].mask.c_str(), d, (unsigned long)hr, b ? (unsigned)b->GetBufferSize() : 0); if (FAILED(hr) && e) printf("%.400s\n", (char *)e->GetBufferPointer()); fflush(stdout);
    } };
    std::vector<std::thread> th; for (int i = 0; i < 4; ++i) th.emplace_back(work); for (auto &t : th) t.join();
}
