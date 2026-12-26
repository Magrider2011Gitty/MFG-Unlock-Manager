// Testprogramm für unser DXVK (nur für GitHub, MIT-Lizenz): ein kleines DirectX-9-„Spiel“ mit Tiefenpuffer.
// Wartet, bis ReShade den Effekt übersetzt hat, arbeitet dann MFG_STEPS ab: k119 Taste, w900 warten, s<datei> Bild,
// r = Gerät zurücksetzen (wie beim Wechsel der Auflösung), n = Gerät neu anlegen.
//   d3d9test <breite> <höhe> <effektdatei oder -> <sekunden>
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d9.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

struct V { float x, y, z, w; DWORD c; };
static HWND g_wnd;
static IDirect3D9 *g_d3d;
static IDirect3DDevice9 *g_dev;
static D3DPRESENT_PARAMETERS g_pp;
static UINT g_w, g_h;
static DWORD g_frames;

static std::string read_log(const std::string &path)
{
    std::string s;
    HANDLE f = CreateFileA(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return s;
    char buf[65536]; DWORD n = 0;
    while (ReadFile(f, buf, sizeof(buf), &n, nullptr) && n > 0) s.append(buf, n);
    CloseHandle(f);
    return s;
}

static int result_for(const std::string &log, const std::string &fx)
{
    int r = 0;
    for (size_t pos = 0; pos < log.size();)
    {
        size_t e = log.find('\n', pos);
        if (e == std::string::npos) break;
        const std::string l = log.substr(pos, e - pos);
        pos = e + 1;
        if (l.find(fx) == std::string::npos) continue;
        if (l.find("Successfully compiled") != std::string::npos) r = 1;
        else if (l.find("Failed to compile") != std::string::npos) r = -1;
    }
    return r;
}

static void shot(const std::string &path)
{
    HDC sdc = GetDC(nullptr), mdc = CreateCompatibleDC(sdc);
    BITMAPINFO bi = {}; bi.bmiHeader.biSize = sizeof(bi.bmiHeader); bi.bmiHeader.biWidth = (LONG)g_w; bi.bmiHeader.biHeight = -(LONG)g_h; bi.bmiHeader.biPlanes = 1; bi.bmiHeader.biBitCount = 32;
    void *bits = nullptr; HBITMAP bm = CreateDIBSection(mdc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
    SelectObject(mdc, bm); BitBlt(mdc, 0, 0, (int)g_w, (int)g_h, sdc, 0, 0, SRCCOPY); GdiFlush();
    const DWORD n = g_w * g_h * 4;
    BITMAPFILEHEADER fh = {}; fh.bfType = 0x4D42; fh.bfOffBits = sizeof(fh) + sizeof(bi.bmiHeader); fh.bfSize = fh.bfOffBits + n;
    FILE *f = nullptr; fopen_s(&f, path.c_str(), "wb");
    if (f) { fwrite(&fh, sizeof(fh), 1, f); fwrite(&bi.bmiHeader, sizeof(bi.bmiHeader), 1, f); fwrite(bits, n, 1, f); fclose(f); }
    DeleteObject(bm); DeleteDC(mdc); ReleaseDC(nullptr, sdc);
}

static HRESULT create()
{
    g_pp = {}; g_pp.BackBufferWidth = g_w; g_pp.BackBufferHeight = g_h; g_pp.BackBufferFormat = D3DFMT_X8R8G8B8; g_pp.BackBufferCount = 1;
    g_pp.SwapEffect = D3DSWAPEFFECT_DISCARD; g_pp.hDeviceWindow = g_wnd; g_pp.Windowed = TRUE;
    g_pp.EnableAutoDepthStencil = TRUE; g_pp.AutoDepthStencilFormat = D3DFMT_D24S8; g_pp.PresentationInterval = D3DPRESENT_INTERVAL_IMMEDIATE;
    return g_d3d->CreateDevice(0, D3DDEVTYPE_HAL, g_wnd, D3DCREATE_HARDWARE_VERTEXPROCESSING, &g_pp, &g_dev);
}

static void quad(float x, float y, float s, float z, DWORD c)
{
    const V v[4] = { { x, y, z, 1, c }, { x + s, y, z, 1, c }, { x, y + s, z, 1, c }, { x + s, y + s, z, 1, c } };
    g_dev->DrawPrimitiveUP(D3DPT_TRIANGLESTRIP, 2, v, sizeof(V));
}

static void frame()
{
    MSG m; while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&m); DispatchMessageW(&m); }
    g_dev->Clear(0, nullptr, D3DCLEAR_TARGET | D3DCLEAR_ZBUFFER | D3DCLEAR_STENCIL, D3DCOLOR_XRGB(56, 76, 92), 1.0f, 0);
    if (SUCCEEDED(g_dev->BeginScene()))
    {
        g_dev->SetFVF(D3DFVF_XYZRHW | D3DFVF_DIFFUSE);
        g_dev->SetRenderState(D3DRS_ZENABLE, TRUE); g_dev->SetRenderState(D3DRS_LIGHTING, FALSE); g_dev->SetRenderState(D3DRS_CULLMODE, D3DCULL_NONE);
        // Das rote Quadrat liegt vorn und wird zuerst gezeichnet: ohne Tiefenpuffer läge das grüne darüber
        const float o = (float)(g_frames % 200);
        quad(80 + o, 80, 300, 0.2f, D3DCOLOR_XRGB(200, 60, 50));
        quad(230 + o, 200, 300, 0.7f, D3DCOLOR_XRGB(60, 170, 80));
        g_dev->EndScene();
    }
    g_dev->Present(nullptr, nullptr, nullptr, nullptr);
    ++g_frames; Sleep(5);
}

static void run(DWORD ms) { for (const ULONGLONG e = GetTickCount64() + ms; GetTickCount64() < e;) frame(); }

// Startet sich selbst ohne Adminrechte neu (mittlere Integrität, wie ein normal gestartetes Spiel)
static int as_normal_user()
{
    SetEnvironmentVariableA("MFG_NORMAL", nullptr);
    HANDLE tok = nullptr, low = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ALL_ACCESS, &tok) || !CreateRestrictedToken(tok, DISABLE_MAX_PRIVILEGE, 0, nullptr, 0, nullptr, 0, nullptr, &low)) { printf("Token: %lu\n", GetLastError()); return 7; }
    SID_IDENTIFIER_AUTHORITY auth = SECURITY_MANDATORY_LABEL_AUTHORITY; PSID sid = nullptr;
    AllocateAndInitializeSid(&auth, 1, SECURITY_MANDATORY_MEDIUM_RID, 0, 0, 0, 0, 0, 0, 0, &sid);
    TOKEN_MANDATORY_LABEL l = {}; l.Label.Attributes = SE_GROUP_INTEGRITY; l.Label.Sid = sid;
    if (!SetTokenInformation(low, TokenIntegrityLevel, &l, sizeof(l) + GetLengthSid(sid))) { printf("Integritaet: %lu\n", GetLastError()); return 7; }
    STARTUPINFOW si = {}; si.cb = sizeof(si); si.dwFlags = STARTF_USESTDHANDLES;
    si.hStdInput = GetStdHandle(STD_INPUT_HANDLE); si.hStdOutput = GetStdHandle(STD_OUTPUT_HANDLE); si.hStdError = GetStdHandle(STD_ERROR_HANDLE);
    PROCESS_INFORMATION pi = {}; std::wstring cl = GetCommandLineW();
    if (!CreateProcessAsUserW(low, nullptr, &cl[0], nullptr, nullptr, TRUE, 0, nullptr, nullptr, &si, &pi)) { printf("Start: %lu\n", GetLastError()); return 7; }
    WaitForSingleObject(pi.hProcess, INFINITE);
    DWORD code = 7; GetExitCodeProcess(pi.hProcess, &code); return (int)code;
}

int main(int argc, char **argv)
{
    if (argc < 5) return 2;
    if (GetEnvironmentVariableA("MFG_NORMAL", nullptr, 0) > 0) return as_normal_user();
    g_w = (UINT)std::atoi(argv[1]); g_h = (UINT)std::atoi(argv[2]);
    const std::string fx = argv[3]; const DWORD limit = (DWORD)std::atoi(argv[4]) * 1000;
    char self[MAX_PATH] = ""; GetModuleFileNameA(nullptr, self, MAX_PATH);
    std::string dir(self); dir.resize(dir.find_last_of('\\') + 1); SetCurrentDirectoryA(dir.c_str());

    HANDLE tok = nullptr; DWORD len = 0; BYTE buf[256] = {}; DWORD il = 0;
    if (OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &tok) && GetTokenInformation(tok, TokenIntegrityLevel, buf, sizeof(buf), &len))
    { PSID s = ((TOKEN_MANDATORY_LABEL *)buf)->Label.Sid; il = *GetSidSubAuthority(s, *GetSidSubAuthorityCount(s) - 1); }
    printf("Integritaet 0x%lX\n", (unsigned long)il);

    WNDCLASSW wc = {}; wc.lpfnWndProc = DefWindowProcW; wc.hInstance = GetModuleHandleW(nullptr); wc.lpszClassName = L"MfgD3D9"; RegisterClassW(&wc);
    g_wnd = CreateWindowExW(WS_EX_TOPMOST, wc.lpszClassName, L"D3D9", WS_POPUP | WS_VISIBLE, 0, 0, (int)g_w, (int)g_h, nullptr, nullptr, wc.hInstance, nullptr);
    SetForegroundWindow(g_wnd); SetFocus(g_wnd);
    g_d3d = Direct3DCreate9(D3D_SDK_VERSION);
    if (!g_d3d) { printf("Direct3DCreate9 fehlgeschlagen\n"); return 5; }
    D3DADAPTER_IDENTIFIER9 id = {}; g_d3d->GetAdapterIdentifier(0, 0, &id); printf("Karte: %s\n", id.Description);
    HRESULT hr = create();
    if (FAILED(hr)) { printf("CreateDevice 0x%08lX\n", (unsigned long)hr); return 5; }

    int code = fx == "-" ? 0 : 4;
    const ULONGLONG t0 = GetTickCount64(); ULONGLONG next = 0;
    if (code == 0) run(limit);
    while (code == 4 && GetTickCount64() - t0 < limit)
    {
        frame();
        if (GetTickCount64() < next) continue;
        next = GetTickCount64() + 250;
        const int r = result_for(read_log(dir + "ReShade.log"), fx);
        if (r) { code = r > 0 ? 0 : 3; printf("Effekt nach %.1f s: %d\n", (GetTickCount64() - t0) / 1000.0, r); }
    }
    char steps[1024] = "";
    if (code == 0 && GetEnvironmentVariableA("MFG_STEPS", steps, sizeof(steps)) > 0)
    {
        run(500);
        char *tk = nullptr;
        for (char *t = strtok_s(steps, " ", &tk); t; t = strtok_s(nullptr, " ", &tk))
        {
            if (*t == 'k') { const WPARAM k = (WPARAM)std::atoi(t + 1); PostMessageW(g_wnd, WM_KEYDOWN, k, 1); run(150); PostMessageW(g_wnd, WM_KEYUP, k, 0xC0000001); run(700); }
            else if (*t == 'w') run((DWORD)std::atoi(t + 1));
            else if (*t == 's') { run(100); shot(t + 1); }
            else if (*t == 'r') { hr = g_dev->Reset(&g_pp); printf("Reset 0x%08lX\n", (unsigned long)hr); if (FAILED(hr)) code = 6; run(500); }
            else if (*t == 'n') { g_dev->Release(); hr = create(); printf("Neues Geraet 0x%08lX\n", (unsigned long)hr); if (FAILED(hr)) { code = 6; break; } run(500); }
        }
    }
    printf("Bilder: %lu\nEnde %d\n", (unsigned long)g_frames, code); fflush(stdout);
    if (code != 6) g_dev->Release();
    g_d3d->Release();
    return code;
}
