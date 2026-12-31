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

// Bildschirmbild als BMP
static void shot(HWND wnd, const std::string &path)
{
    RECT rc; GetClientRect(wnd, &rc);
    HDC sdc = GetDC(nullptr), mdc = CreateCompatibleDC(sdc);
    BITMAPINFO bi = {}; bi.bmiHeader.biSize = sizeof(bi.bmiHeader); bi.bmiHeader.biWidth = rc.right; bi.bmiHeader.biHeight = -rc.bottom; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
    void *bits = nullptr; HBITMAP bm = CreateDIBSection(mdc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
    SelectObject(mdc, bm); BitBlt(mdc, 0, 0, rc.right, rc.bottom, sdc, 0, 0, SRCCOPY); GdiFlush();
    const DWORD n = (DWORD)(rc.right * rc.bottom * 4);
    BITMAPFILEHEADER fh = {}; fh.bfType = 0x4D42; fh.bfOffBits = sizeof(fh) + sizeof(bi.bmiHeader); fh.bfSize = fh.bfOffBits + n;
    FILE *f = nullptr; fopen_s(&f, path.c_str(), "wb");
    if (f) { fwrite(&fh, sizeof(fh), 1, f); fwrite(&bi.bmiHeader, sizeof(bi.bmiHeader), 1, f); fwrite(bits, n, 1, f); fclose(f); }
    DeleteObject(bm); DeleteDC(mdc); ReleaseDC(nullptr, sdc);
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

#ifdef MFG_FXWARM_TEST
    // Wie CoD4 über dgVoodoo: das erste Gerät wird gleich wieder verworfen (ReShade entlädt und lädt seine Add-ons)
    if (GetEnvironmentVariableA("MFG_TWICE", nullptr, 0) > 0)
    {
        sc->Present(0, 0);
        sc->Release(); ctx->ClearState(); ctx->Flush(); ctx->Release(); dd->Release(); dev->Release();
        Sleep(300);
        D3D11CreateDevice(pick, D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, levels, 2, D3D11_SDK_VERSION, &dev, nullptr, &ctx);
        hr = pf->CreateSwapChain(dev, &sd, &sc);
        if (FAILED(hr)) { printf("2. SwapChain: 0x%08lX\n", (unsigned long)hr); return 5; }
    }
#endif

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
#ifdef MFG_FXWARM_TEST
    // MFG_STEPS: „k119“ Taste drücken, „c<x>,<y>“ klicken, „w<ms>“ warten, „s<datei>“ Bild machen, „r“ Gerät neu anlegen
    char steps[4096] = "";
    if (code == 0 && GetEnvironmentVariableA("MFG_STEPS", steps, sizeof(steps)) > 0)
    {
        SetWindowLongPtrW(wnd, GWL_EXSTYLE, 0);
        SetWindowPos(wnd, HWND_TOPMOST, 0, 0, (int)w, (int)h, SWP_SHOWWINDOW | SWP_FRAMECHANGED);
        SetForegroundWindow(wnd); SetFocus(wnd);
        ID3D11Texture2D *bb = nullptr; ID3D11RenderTargetView *rtv = nullptr;
        sc->GetBuffer(0, __uuidof(ID3D11Texture2D), (void **)&bb); dev->CreateRenderTargetView(bb, nullptr, &rtv); bb->Release();
        // MFG_TESTBILD: Bild mit Treppenstufen, feinem Muster und glatten Flächen statt einer Farbe, für Effekte
        ID3D11Texture2D *pic = nullptr, *dst = nullptr;
        if (GetEnvironmentVariableA("MFG_TESTBILD", nullptr, 0) > 0)
        {
            std::string px((size_t)w * h * 4, '\0');
            for (UINT y = 0; y < h; ++y) for (UINT x = 0; x < w; ++x)
            {
                const float u = (float)x / w, v = (float)y / h;
                float r = 0.30f + 0.10f * v, g = 0.38f + 0.10f * v, b = 0.46f + 0.10f * v;
                const int fan = (int)((v * 1.7f - u * 0.45f + 1.0f) * 9.0f);
                if (u < 0.33f && fan % 2 == 0) { r = 0.85f; g = 0.80f; b = 0.70f; }                     // harte schräge Kanten
                if (u > 0.36f && u < 0.60f && v > 0.1f && v < 0.5f) { const float t = 0.04f * (float)((int)(((x / 2) + (y / 3)) % 3) - 1); r = 0.45f + t; g = 0.36f + t; b = 0.28f + t; }   // feines Muster
                unsigned char *p = (unsigned char *)&px[((size_t)y * w + x) * 4];
                p[0] = (unsigned char)(r * 255.0f + 0.5f); p[1] = (unsigned char)(g * 255.0f + 0.5f); p[2] = (unsigned char)(b * 255.0f + 0.5f); p[3] = 255;
            }
            D3D11_TEXTURE2D_DESC td = {}; td.Width = w; td.Height = h; td.MipLevels = td.ArraySize = 1; td.Format = fmt; td.SampleDesc.Count = 1; td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
            D3D11_SUBRESOURCE_DATA sr = { px.data(), w * 4, 0 };
            dev->CreateTexture2D(&td, &sr, &pic);
            sc->GetBuffer(0, __uuidof(ID3D11Texture2D), (void **)&dst);
        }
        const auto run = [&](DWORD ms) {
            for (const ULONGLONG e = GetTickCount64() + ms; GetTickCount64() < e;)
            {
                MSG m; while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&m); DispatchMessageW(&m); }
                const float col[4] = { 0.22f, 0.30f, 0.36f, 1.0f }; ctx->ClearRenderTargetView(rtv, col);
                if (pic && dst) ctx->CopyResource(dst, pic);
                sc->Present(0, 0); Sleep(10);
            }
        };
        run(500);
        char *next_tok = nullptr;
        for (char *t = strtok_s(steps, " ", &next_tok); t; t = strtok_s(nullptr, " ", &next_tok))
        {
            if (*t == 'k') { const WPARAM k = std::atoi(t + 1); PostMessageW(wnd, WM_KEYDOWN, k, 1); run(120); PostMessageW(wnd, WM_KEYUP, k, 0xC0000001); run(700); }
            else if (*t == 'c')
            {
                int x = 0, y = 0; sscanf_s(t + 1, "%d,%d", &x, &y); SetCursorPos(x, y); PostMessageW(wnd, WM_MOUSEMOVE, 0, MAKELPARAM(x, y)); run(200);
                PostMessageW(wnd, WM_LBUTTONDOWN, MK_LBUTTON, MAKELPARAM(x, y)); run(120); PostMessageW(wnd, WM_LBUTTONUP, 0, MAKELPARAM(x, y)); run(500);
            }
            else if (*t == 'w') run((DWORD)std::atoi(t + 1));
            else if (*t == 's') { run(100); shot(wnd, t + 1); }
        }
        rtv->Release();
        if (pic) pic->Release();
        if (dst) dst->Release();
    }
#endif
    fflush(stdout);
    sc->Release();
    ctx->ClearState();
    ctx->Release();
    dev->Release();
    return code;
}
