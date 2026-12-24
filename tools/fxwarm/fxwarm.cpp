// mfg-fxwarm – übersetzt ReShade-Effekte VOR dem Spielstart (MIT-Lizenz, MFG Unlock Manager)
//
// ReShade übersetzt Effekte erst im laufenden Spiel und legt das Ergebnis in einen Zwischenspeicher
// (%TEMP%\ReShade). In alten 32-Bit-Spielen dauert das viele Minuten oder scheitert am Speicher.
// Dieses Programm ist ein leeres D3D11-Fenster, das ReShade lädt und wartet, bis der Effekt übersetzt ist.
// Das Tool legt es dafür unter dem NAMEN DER SPIEL-EXE in einen eigenen Ordner, zusammen mit einer Kopie von
// ReShade (dxgi.dll), ReShade.ini, Preset und den Add-ons des Spiels: dann ist der Schlüssel des Zwischenspeichers
// derselbe, und das Spiel findet den fertigen Effekt vor. Am Spielordner wird nichts verändert.
//
//   mfg-fxwarm <breite> <höhe> <dxgi-format> <effektdatei> <sekunden> [any]
// Ende: 0 = übersetzt (oder schon im Zwischenspeicher), 3 = Effekt fehlerhaft, 4 = Zeit abgelaufen, 5 = D3D11/ReShade nicht da
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

static std::string read_log(const std::wstring &path)
{
    std::string s;
    HANDLE f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return s;
    char buf[65536];
    DWORD n = 0;
    while (ReadFile(f, buf, sizeof(buf), &n, nullptr) && n > 0) s.append(buf, n);
    CloseHandle(f);
    return s;
}

// Ergebniszeile von ReShade zu dieser Effektdatei: 1 = Erfolg, -1 = Fehler, 0 = noch nichts
static int result_for(const std::string &log, const std::string &fx, std::string &line)
{
    int r = 0;
    size_t pos = 0;
    while (pos < log.size())
    {
        size_t e = log.find('\n', pos);
        if (e == std::string::npos) break;
        const std::string l = log.substr(pos, e - pos);
        pos = e + 1;
        if (l.find(fx) == std::string::npos) continue;
        if (l.find("Successfully compiled") != std::string::npos) { r = 1; line = l; }
        else if (l.find("Failed to compile") != std::string::npos) { r = -1; line = l; }
    }
    return r;
}

#ifdef MFG_FXWARM_TEST
// Nur für den Test auf GitHub: dort gibt es keine Grafikkarte, und ReShade überspringt den Software-Adapter.
typedef HRESULT(STDMETHODCALLTYPE *GetDescFn)(IDXGIAdapter *, DXGI_ADAPTER_DESC *);
static GetDescFn g_get_desc = nullptr;
static HRESULT STDMETHODCALLTYPE fake_get_desc(IDXGIAdapter *a, DXGI_ADAPTER_DESC *d)
{
    const HRESULT hr = g_get_desc(a, d);
    if (SUCCEEDED(hr)) { d->VendorId = 0x10DE; d->DeviceId = 0x2684; }
    return hr;
}
static void fake_adapter(IDXGIAdapter *a)
{
    void **vt = *(void ***)a;
    DWORD old = 0;
    VirtualProtect(&vt[8], sizeof(void *), PAGE_READWRITE, &old);   // 8 = IDXGIAdapter::GetDesc
    g_get_desc = (GetDescFn)vt[8];
    vt[8] = (void *)&fake_get_desc;
    VirtualProtect(&vt[8], sizeof(void *), old, &old);
}
#endif

int main(int argc, char **argv)
{
    if (argc < 6) return 2;
    const UINT w = (UINT)std::atoi(argv[1]), h = (UINT)std::atoi(argv[2]);
    const DXGI_FORMAT fmt = (DXGI_FORMAT)std::atoi(argv[3]);
    const std::string fx = argv[4];
    const DWORD limit = (DWORD)std::atoi(argv[5]) * 1000;
    const bool any = argc > 6 && std::strcmp(argv[6], "any") == 0;   // jede Grafikkarte (Test auf GitHub: Software-Adapter)

    wchar_t self[MAX_PATH] = L"";
    GetModuleFileNameW(nullptr, self, MAX_PATH);
    std::wstring dir(self);
    dir.resize(dir.find_last_of(L'\\') + 1);
    SetCurrentDirectoryW(dir.c_str());
    if (GetFileAttributesW((dir + L"dxgi.dll").c_str()) == INVALID_FILE_ATTRIBUTES) { printf("ReShade (dxgi.dll) fehlt.\n"); return 5; }

    WNDCLASSW wc = {};
    wc.lpfnWndProc = DefWindowProcW;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpszClassName = L"MfgFxWarm";
    RegisterClassW(&wc);
    HWND wnd = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, wc.lpszClassName, L"MFG Unlock Manager", WS_POPUP, -32000, -32000, (int)w, (int)h, nullptr, nullptr, wc.hInstance, nullptr);

    IDXGIFactory1 *factory = nullptr;
    if (FAILED(CreateDXGIFactory1(__uuidof(IDXGIFactory1), (void **)&factory))) return 5;
    // Die NVIDIA-Karte wählen: Hersteller- und Gerätenummer stecken im Schlüssel des Zwischenspeichers
    IDXGIAdapter1 *pick = nullptr;
    for (UINT i = 0;; ++i)
    {
        IDXGIAdapter1 *a = nullptr;
        if (FAILED(factory->EnumAdapters1(i, &a))) break;
        DXGI_ADAPTER_DESC1 d = {};
        a->GetDesc1(&d);
        if (pick == nullptr && (any || d.VendorId == 0x10DE)) pick = a; else a->Release();
    }
    if (pick == nullptr) { printf("Keine NVIDIA-Grafikkarte gefunden.\n"); return 5; }

#ifdef MFG_FXWARM_TEST
    fake_adapter(pick);
#endif

    DXGI_SWAP_CHAIN_DESC sd = {};
    sd.BufferDesc.Width = w;
    sd.BufferDesc.Height = h;
    sd.BufferDesc.Format = fmt;
    sd.SampleDesc.Count = 1;
    sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    sd.BufferCount = 1;
    sd.OutputWindow = wnd;
    sd.Windowed = TRUE;
    const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    ID3D11Device *dev = nullptr;
    ID3D11DeviceContext *ctx = nullptr;
    IDXGISwapChain *sc = nullptr;
    HRESULT hr = D3D11CreateDevice(pick, D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, levels, 2, D3D11_SDK_VERSION, &dev, nullptr, &ctx);
    if (FAILED(hr)) { printf("D3D11-Gerät: 0x%08lX\n", (unsigned long)hr); return 5; }
    IDXGIDevice *dd = nullptr;
    IDXGIAdapter *ad = nullptr;
    IDXGIFactory *pf = nullptr;
    dev->QueryInterface(__uuidof(IDXGIDevice), (void **)&dd);
    dd->GetAdapter(&ad);
    ad->GetParent(__uuidof(IDXGIFactory), (void **)&pf);
    hr = pf->CreateSwapChain(dev, &sd, &sc);
    if (FAILED(hr)) { printf("SwapChain: 0x%08lX\n", (unsigned long)hr); return 5; }

    const ULONGLONG t0 = GetTickCount64();
    ULONGLONG next = 0;
    int code = 4;
    while (GetTickCount64() - t0 < limit)
    {
        MSG m;
        while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&m); DispatchMessageW(&m); }
        sc->Present(0, 0);
        Sleep(10);
        if (GetTickCount64() < next) continue;
        next = GetTickCount64() + 250;
        std::string line;
        const int r = result_for(read_log(dir + L"ReShade.log"), fx, line);
        if (r != 0)
        {
            printf("%.1f s: %s\n", (GetTickCount64() - t0) / 1000.0, line.c_str());
            code = r > 0 ? 0 : 3;
            break;
        }
    }
    if (code == 4) printf("Zeit abgelaufen.\n");
    fflush(stdout);
    sc->Release();
    ctx->ClearState();
    ctx->Release();
    dev->Release();
    return code;
}
