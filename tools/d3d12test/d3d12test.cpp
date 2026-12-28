// Leeres DirectX-12-Programm für den Test auf GitHub (Software-Adapter): Hält sich der Feeder heraus, wenn das Spiel
// eigenes DLSS mitbringt? d3d12test <sekunden> [dll]  -  lädt die DLL (Attrappe von sl.interposer.dll) vor dem Gerät.
#include <windows.h>
#include <d3d12.h>
#include <dxgi1_4.h>
#include <cstdio>
#include <cstdlib>
#include <string>

#define PRUEFE(x, n) do { const HRESULT hr_ = (x); if (FAILED(hr_)) { printf("Fehler %d: 0x%08lX\n", n, hr_); return n; } } while (0)

static std::string lies(const char *p)
{
    std::string s; FILE *f = _fsopen(p, "rb", _SH_DENYNO);
    if (f == nullptr) return s;
    char b[4096]; for (size_t n; (n = fread(b, 1, sizeof(b), f)) > 0;) s.append(b, n);
    fclose(f); return s;
}

// Wie RDR: Der Absturzmelder des Spiels hört als Erster mit und schlägt auch bei Fehlern an, die danach abgefangen werden
static long g_av = 0; static void *g_av_wo = nullptr;
static LONG CALLBACK melder(EXCEPTION_POINTERS *e)
{
    if (e->ExceptionRecord->ExceptionCode == EXCEPTION_ACCESS_VIOLATION && InterlockedIncrement(&g_av) == 1) g_av_wo = e->ExceptionRecord->ExceptionAddress;
    return EXCEPTION_CONTINUE_SEARCH;
}
static void wegwerfgeraet(IDXGIAdapter *ad)
{
    ID3D12Device *d = nullptr; ID3D12CommandQueue *q = nullptr; D3D12_COMMAND_QUEUE_DESC qd = {};
    if (SUCCEEDED(D3D12CreateDevice(ad, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&d)))) { d->CreateCommandQueue(&qd, IID_PPV_ARGS(&q)); Sleep(900); if (q) q->Release(); d->Release(); }
}

int main(int argc, char **argv)
{
    const bool rdr = getenv("MFG_RDR") != nullptr;
    const DWORD secs = argc > 1 ? atoi(argv[1]) : 60;
    if (argc > 2 && LoadLibraryA(argv[2]) == nullptr) { printf("DLL fehlt\n"); return 20; }
    WNDCLASSA wc = {}; wc.lpfnWndProc = DefWindowProcA; wc.hInstance = GetModuleHandleA(nullptr); wc.lpszClassName = "d3d12test"; RegisterClassA(&wc);
    const UINT w = 640, h = 360;
    HWND wnd = CreateWindowA("d3d12test", "d3d12test", WS_POPUP | WS_VISIBLE, 0, 0, w, h, nullptr, nullptr, wc.hInstance, nullptr);
    IDXGIFactory4 *fac; PRUEFE(CreateDXGIFactory1(IID_PPV_ARGS(&fac)), 1);
    IDXGIAdapter *ad; PRUEFE(fac->EnumWarpAdapter(IID_PPV_ARGS(&ad)), 2);
    if (rdr) { wegwerfgeraet(ad); AddVectoredExceptionHandler(1, melder); wegwerfgeraet(ad); wegwerfgeraet(ad); }
    ID3D12Device *dev; PRUEFE(D3D12CreateDevice(ad, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&dev)), 3);
    D3D12_COMMAND_QUEUE_DESC qd = {}; ID3D12CommandQueue *q; PRUEFE(dev->CreateCommandQueue(&qd, IID_PPV_ARGS(&q)), 4);
    DXGI_SWAP_CHAIN_DESC1 sd = {}; sd.Width = w; sd.Height = h; sd.Format = DXGI_FORMAT_R8G8B8A8_UNORM; sd.SampleDesc.Count = 1;
    sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; sd.BufferCount = 2; sd.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    IDXGISwapChain1 *s1; PRUEFE(fac->CreateSwapChainForHwnd(q, wnd, &sd, nullptr, nullptr, &s1), 5);
    IDXGISwapChain3 *sc; PRUEFE(s1->QueryInterface(IID_PPV_ARGS(&sc)), 6);
    D3D12_DESCRIPTOR_HEAP_DESC hd = {}; hd.Type = D3D12_DESCRIPTOR_HEAP_TYPE_RTV; hd.NumDescriptors = 2;
    ID3D12DescriptorHeap *heap; PRUEFE(dev->CreateDescriptorHeap(&hd, IID_PPV_ARGS(&heap)), 7);
    ID3D12Resource *bb[2]; D3D12_CPU_DESCRIPTOR_HANDLE rtv[2];
    for (UINT i = 0; i < 2; ++i)
    {
        PRUEFE(sc->GetBuffer(i, IID_PPV_ARGS(&bb[i])), 8);
        rtv[i] = heap->GetCPUDescriptorHandleForHeapStart(); rtv[i].ptr += i * dev->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_RTV);
        dev->CreateRenderTargetView(bb[i], nullptr, rtv[i]);
    }
    ID3D12CommandAllocator *al; PRUEFE(dev->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&al)), 9);
    ID3D12GraphicsCommandList *cl; PRUEFE(dev->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, al, nullptr, IID_PPV_ARGS(&cl)), 10); cl->Close();
    ID3D12Fence *fe; PRUEFE(dev->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&fe)), 11);
    HANDLE ev = CreateEventA(nullptr, FALSE, FALSE, nullptr);
    UINT64 n = 0; const ULONGLONG ende = GetTickCount64() + secs * 1000ull; ULONGLONG schluss = 0, sieh = 0;
    while (GetTickCount64() < ende && (schluss == 0 || GetTickCount64() < schluss))
    {
        MSG m; while (PeekMessageA(&m, nullptr, 0, 0, PM_REMOVE)) DispatchMessageA(&m);
        const UINT i = sc->GetCurrentBackBufferIndex();
        al->Reset(); cl->Reset(al, nullptr);
        D3D12_RESOURCE_BARRIER b = {}; b.Transition.pResource = bb[i]; b.Transition.StateBefore = D3D12_RESOURCE_STATE_PRESENT; b.Transition.StateAfter = D3D12_RESOURCE_STATE_RENDER_TARGET;
        cl->ResourceBarrier(1, &b);
        const float c[4] = { 0.2f, (n % 60) / 60.0f, 0.4f, 1.0f }; cl->ClearRenderTargetView(rtv[i], c, 0, nullptr);
        b.Transition.StateBefore = D3D12_RESOURCE_STATE_RENDER_TARGET; b.Transition.StateAfter = D3D12_RESOURCE_STATE_PRESENT; cl->ResourceBarrier(1, &b);
        cl->Close(); ID3D12CommandList *l[] = { cl }; q->ExecuteCommandLists(1, l);
        PRUEFE(sc->Present(0, 0), 12);
        q->Signal(fe, ++n); if (fe->GetCompletedValue() < n) { fe->SetEventOnCompletion(n, ev); WaitForSingleObject(ev, 10000); }
        Sleep(10);
        // Sobald der Feeder das erste Bild bekommen hat, noch fünf Sekunden weiter
        if (!rdr && schluss == 0 && GetTickCount64() > sieh) { sieh = GetTickCount64() + 1000; if (lies("dlss5-feed.log").find("opening same-device") != std::string::npos) schluss = GetTickCount64() + 5000; }
    }
    printf("%llu Bilder\n", n);
    sc->Release(); s1->Release();
    if (rdr) { printf("MELDER %ld\n", g_av); return 0; }
    return schluss != 0 ? 0 : 30;
}
