#include "mfg_builtin.hpp"
#include <d3d11_4.h>
#include <d3d12.h>
#include <dxgi1_4.h>
#include <d3dcompiler.h>
#include <dwmapi.h>
#include <psapi.h>
#include <cmath>
#include <cstdio>
#include <string>

// ReShade.dll enthält selbst ein D3D11CreateDevice (seinen Haken). Der Feeder braucht das echte.
static HRESULT WINAPI mfg_d3d11_create_device(IDXGIAdapter *a, D3D_DRIVER_TYPE t, HMODULE m, UINT f, const D3D_FEATURE_LEVEL *l, UINT n, UINT v,
	ID3D11Device **d, D3D_FEATURE_LEVEL *o, ID3D11DeviceContext **c)
{
	const HMODULE lib = LoadLibraryW(L"d3d11.dll");
	const auto fn = lib != nullptr ? reinterpret_cast<PFN_D3D11_CREATE_DEVICE>(GetProcAddress(lib, "D3D11CreateDevice")) : nullptr;
	return fn != nullptr ? fn(a, t, m, f, l, n, v, d, o, c) : E_FAIL;
}
#define D3D11CreateDevice mfg_d3d11_create_device

#pragma comment(lib, "dwmapi.lib")
#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "mfg\\feeder\\external\\ngx\\libs\\nvsdk_ngx_s.lib")

#define MFG_PANEL   1
#define MFG_PANEL_NATIVE 1
#define NAME        mfg_feed_name
#define DESCRIPTION mfg_feed_description
#define DllMain     mfg_feed_main
#include "feeder/src/dlss5-feed.cpp"

static bool MfgNativeAllowed() { return g_cfg.native_dlss_ok != 0; }
