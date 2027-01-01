// Leeres DirectX-12-Programm für den Test auf GitHub (Software-Adapter): Hält sich der Feeder heraus, wenn das Spiel
// eigenes DLSS mitbringt? d3d12test <sekunden> [dll]  -  lädt die DLL (Attrappe von sl.interposer.dll) vor dem Gerät.
#include <windows.h>
#include <d3d12.h>
#include <d3dcompiler.h>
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
// und startet dafür sofort ein Programm (bei RDR das Fenster „exited unexpectedly“)
static void starte(const char *datei)
{
    char z[200]; sprintf_s(z, "cmd.exe /c echo x> %s", datei);
    STARTUPINFOA si = { sizeof(si) }; PROCESS_INFORMATION pi = {};
    if (CreateProcessA(nullptr, z, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi)) { CloseHandle(pi.hProcess); CloseHandle(pi.hThread); }
}
static long g_av = 0; static void *g_av_wo = nullptr;
static LONG CALLBACK melder(EXCEPTION_POINTERS *e)
{
    if (e->ExceptionRecord->ExceptionCode == EXCEPTION_ACCESS_VIOLATION && InterlockedIncrement(&g_av) >= 1)
    {
        HMODULE m = nullptr; g_av_wo = e->ExceptionRecord->ExceptionAddress;
        GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)g_av_wo, &m);
        starte(m == GetModuleHandleA(nullptr) ? "fenster-spiel.txt" : "fenster-addon.txt");
    }
    return EXCEPTION_CONTINUE_SEARCH;
}
static void wegwerfgeraet(IDXGIAdapter *ad)
{
    ID3D12Device *d = nullptr; ID3D12CommandQueue *q = nullptr; D3D12_COMMAND_QUEUE_DESC qd = {};
    if (SUCCEEDED(D3D12CreateDevice(ad, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&d)))) { d->CreateCommandQueue(&qd, IID_PPV_ARGS(&q)); Sleep(900); if (q) q->Release(); d->Release(); }
}

static void eigener_fehler() { __try { *reinterpret_cast<volatile int *>(0x20) = 1; } __except (EXCEPTION_EXECUTE_HANDLER) {} }

// Wie RDR: Pipeline bauen, ihr Ergebnis aufheben und beim nächsten Bauen mitgeben; zuletzt ein unbrauchbares
static int shader(ID3D12Device *dev)
{
    static const char hlsl[] = "float4 v(uint i:SV_VertexID):SV_Position{return float4(i==2?3:-1,i==1?-3:1,0,1);} float4 p():SV_Target{return 1;} RWBuffer<uint> b:register(u0); [numthreads(1,1,1)] void c(){b[0]=1;}";
    ID3DBlob *vs, *ps, *cs, *rs, *er;
    PRUEFE(D3DCompile(hlsl, sizeof(hlsl) - 1, nullptr, nullptr, nullptr, "v", "vs_5_0", 0, 0, &vs, &er), 40);
    PRUEFE(D3DCompile(hlsl, sizeof(hlsl) - 1, nullptr, nullptr, nullptr, "p", "ps_5_0", 0, 0, &ps, &er), 41);
    PRUEFE(D3DCompile(hlsl, sizeof(hlsl) - 1, nullptr, nullptr, nullptr, "c", "cs_5_0", 0, 0, &cs, &er), 42);
    D3D12_DESCRIPTOR_RANGE ra = { D3D12_DESCRIPTOR_RANGE_TYPE_UAV, 1, 0, 0, 0 }; D3D12_ROOT_PARAMETER rp = {};
    rp.ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE; rp.DescriptorTable = { 1, &ra };
    D3D12_ROOT_SIGNATURE_DESC sd = { 1, &rp, 0, nullptr, D3D12_ROOT_SIGNATURE_FLAG_NONE }; ID3D12RootSignature *sig;
    PRUEFE(D3D12SerializeRootSignature(&sd, D3D_ROOT_SIGNATURE_VERSION_1, &rs, &er), 43);
    PRUEFE(dev->CreateRootSignature(0, rs->GetBufferPointer(), rs->GetBufferSize(), IID_PPV_ARGS(&sig)), 44);
    D3D12_GRAPHICS_PIPELINE_STATE_DESC g = {}; g.pRootSignature = sig; g.VS = { vs->GetBufferPointer(), vs->GetBufferSize() }; g.PS = { ps->GetBufferPointer(), ps->GetBufferSize() };
    g.BlendState.RenderTarget[0].RenderTargetWriteMask = 15; g.SampleMask = UINT_MAX; g.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID; g.RasterizerState.CullMode = D3D12_CULL_MODE_NONE;
    g.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE; g.NumRenderTargets = 1; g.RTVFormats[0] = DXGI_FORMAT_R8G8B8A8_UNORM; g.SampleDesc.Count = 1;
    D3D12_COMPUTE_PIPELINE_STATE_DESC k = {}; k.pRootSignature = sig; k.CS = { cs->GetBufferPointer(), cs->GetBufferSize() };
    ID3D12PipelineState *a, *b; ID3DBlob *ga, *ka;
    PRUEFE(dev->CreateGraphicsPipelineState(&g, IID_PPV_ARGS(&a)), 45); PRUEFE(a->GetCachedBlob(&ga), 46); a->Release();
    PRUEFE(dev->CreateComputePipelineState(&k, IID_PPV_ARGS(&b)), 47); PRUEFE(b->GetCachedBlob(&ka), 48); b->Release();
    g.CachedPSO = { ga->GetBufferPointer(), ga->GetBufferSize() }; k.CachedPSO = { ka->GetBufferPointer(), ka->GetBufferSize() };
    PRUEFE(dev->CreateGraphicsPipelineState(&g, IID_PPV_ARGS(&a)), 49); a->Release();
    PRUEFE(dev->CreateComputePipelineState(&k, IID_PPV_ARGS(&b)), 50); b->Release();
    char muell[256]; memset(muell, 0x5A, sizeof(muell)); g.CachedPSO = { muell, sizeof(muell) }; k.CachedPSO = g.CachedPSO;
    PRUEFE(dev->CreateGraphicsPipelineState(&g, IID_PPV_ARGS(&a)), 51); a->Release();
    PRUEFE(dev->CreateComputePipelineState(&k, IID_PPV_ARGS(&b)), 52); b->Release();
    printf("SHADER ok\n");
    return 0;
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
    if (getenv("MFG_PSO") != nullptr) { const int r = shader(dev); if (r != 0) return r; }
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
        // MFG_TASTE=<Nummer>: dreimal kurz drücken, jeweils mit Abstand
        static const int taste = getenv("MFG_TASTE") != nullptr ? atoi(getenv("MFG_TASTE")) : 0; static int schritt = 0;
        static const ULONGLONG anfang = GetTickCount64();
        if (taste != 0 && schritt < 6 && GetTickCount64() > anfang + 4000 + (schritt / 2) * 1500 + (schritt % 2) * 150)
        {
            if (schritt % 2 == 0) { SetForegroundWindow(wnd); SetFocus(wnd); }
            keybd_event(BYTE(taste), BYTE(MapVirtualKeyA(taste, MAPVK_VK_TO_VSC)), schritt % 2 != 0 ? KEYEVENTF_KEYUP : 0, 0); ++schritt;
        }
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
    if (getenv("MFG_EIGEN") != nullptr) { eigener_fehler(); Sleep(1500); }
    printf("%llu Bilder\n", n);
    sc->Release(); s1->Release();
    if (rdr) { printf("MELDER %ld\n", g_av); return 0; }
    return schluss != 0 ? 0 : 30;
}
