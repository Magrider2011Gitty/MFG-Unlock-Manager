// Prüft die eigene DLSS-5-Stufe auf Windows' Software-Grafikkarte (WARP) mit dem Platzhalter-Modell, dazu die Echtheitsprüfung.
// Aufruf: nrtest.exe <NVIDIA-DLL> <fremd unterschriebene Datei>
#include "mfg_nr_testmodel.hpp"
#include "../src/mfg_nr_trust.hpp"
#include "../src/mfg_nr_nvidia.hpp"
#include <d3d12sdklayers.h>
#include <dxgi1_4.h>
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <iterator>
#include <string>
#include <vector>
#pragma comment(lib, "d3d12.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d3dcompiler.lib")
#pragma comment(lib, "dxguid.lib")
using namespace mfg_nr;
static int bad = 0;
static void must(bool ok, const char *t) { printf("CMP %s %s\n", ok ? "✓" : "✗", t); bad += !ok; }
#define HR(x) do { const HRESULT r_ = (x); if (FAILED(r_)) { printf("CMP ✗ %s: 0x%08lX (Zeile %d)\n", #x, r_, __LINE__); exit(2); } } while (0)

static ID3D12Device *dev; static ID3D12CommandQueue *q; static ID3D12CommandAllocator *al; static ID3D12GraphicsCommandList *cl; static ID3D12Fence *fe; static UINT64 fv; static HANDLE ev;
static void begin() { HR(al->Reset()); HR(cl->Reset(al, nullptr)); }
static void finish() { HR(cl->Close()); ID3D12CommandList *l[] = { cl }; q->ExecuteCommandLists(1, l); q->Signal(fe, ++fv); fe->SetEventOnCompletion(fv, ev); WaitForSingleObject(ev, 30000); }
static UINT bpp(DXGI_FORMAT f) { return f == DXGI_FORMAT_R16G16B16A16_FLOAT || f == DXGI_FORMAT_R32G32_FLOAT ? 8 : 4; }

static ID3D12Resource *buffer(UINT64 n, D3D12_HEAP_TYPE t)
{
	D3D12_HEAP_PROPERTIES hp = { t }; D3D12_RESOURCE_DESC d = {}; d.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER; d.Width = n; d.Height = 1; d.DepthOrArraySize = 1; d.MipLevels = 1; d.SampleDesc.Count = 1; d.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
	ID3D12Resource *r; HR(dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &d, t == D3D12_HEAP_TYPE_UPLOAD ? D3D12_RESOURCE_STATE_GENERIC_READ : D3D12_RESOURCE_STATE_COPY_DEST, nullptr, IID_PPV_ARGS(&r))); return r;
}
struct Tex
{
	ID3D12Resource *t = nullptr, *up = nullptr, *rb = nullptr; UINT w, h, pitch; DXGI_FORMAT f; D3D12_RESOURCE_STATES rest;
	Tex(UINT w_, UINT h_, DXGI_FORMAT f_, bool out) : w(w_), h(h_), f(f_), rest(out ? D3D12_RESOURCE_STATE_UNORDERED_ACCESS : D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE)
	{
		pitch = (w * bpp(f) + 255) & ~255u;
		D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT }; D3D12_RESOURCE_DESC d = {}; d.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D; d.Width = w; d.Height = h; d.DepthOrArraySize = 1; d.MipLevels = 1; d.Format = f; d.SampleDesc.Count = 1;
		if (out) d.Flags = D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
		HR(dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &d, rest, nullptr, IID_PPV_ARGS(&t))); up = buffer(UINT64(pitch) * h, D3D12_HEAP_TYPE_UPLOAD); rb = buffer(UINT64(pitch) * h, D3D12_HEAP_TYPE_READBACK);
	}
	~Tex() { t->Release(); up->Release(); rb->Release(); }
	void move(bool in, ID3D12Resource *b)
	{
		D3D12_RESOURCE_BARRIER x = {}; x.Transition = { t, 0, rest, in ? D3D12_RESOURCE_STATE_COPY_DEST : D3D12_RESOURCE_STATE_COPY_SOURCE }; cl->ResourceBarrier(1, &x);
		D3D12_TEXTURE_COPY_LOCATION a = { t, D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX }, c = { b, D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT }; c.PlacedFootprint.Footprint = { f, w, h, 1, pitch };
		cl->CopyTextureRegion(in ? &a : &c, 0, 0, 0, in ? &c : &a, nullptr);
		const auto s = x.Transition.StateBefore; x.Transition.StateBefore = x.Transition.StateAfter; x.Transition.StateAfter = s; cl->ResourceBarrier(1, &x);
	}
	template <class F> void fill(F fn) { BYTE *p; HR(up->Map(0, nullptr, (void **)&p)); for (UINT y = 0; y < h; ++y) for (UINT x = 0; x < w; ++x) fn(x, y, p + y * pitch + x * bpp(f)); up->Unmap(0, nullptr); begin(); move(true, up); finish(); }
	std::vector<BYTE> read() { begin(); move(false, rb); finish(); std::vector<BYTE> v(SIZE_T(w) * h * bpp(f)); BYTE *p; HR(rb->Map(0, nullptr, (void **)&p)); for (UINT y = 0; y < h; ++y) memcpy(&v[SIZE_T(y) * w * bpp(f)], p + y * pitch, w * bpp(f)); rb->Unmap(0, nullptr); return v; }
};
static const UINT W = 320, H = 180;
static BYTE pattern(int x, int y) { return BYTE(((x * 7919) ^ (y * 104729)) * 2654435761u >> 24); }   // jedes Pixel anders: Ein Versatz fällt sofort auf
static void scene(Tex &c, int shift) { c.fill([&](UINT x, UINT y, BYTE *p) { const BYTE v = pattern(int(x) - shift, y); p[0] = v; p[1] = BYTE(255 - v); p[2] = v / 2; p[3] = 255; }); }
static int worst(Tex &a, Tex &b, int edge)
{
	const auto x = a.read(), y = b.read(); int m = 0;
	for (UINT j = 0; j < a.h; ++j) for (UINT i = edge; i + edge < a.w; ++i) for (int k = 0; k < 3; ++k) m = (std::max)(m, abs(int(x[(j * a.w + i) * 4 + k]) - int(y[(j * a.w + i) * 4 + k])));
	return m;
}
static void logline(const char *t) { printf("    [nr] %s\n", t); }

int main(int argc, char **argv)
{
	SetConsoleOutputCP(CP_UTF8);
	ID3D12Debug *dbg = nullptr; if (SUCCEEDED(D3D12GetDebugInterface(IID_PPV_ARGS(&dbg)))) dbg->EnableDebugLayer();
	IDXGIFactory4 *fac; HR(CreateDXGIFactory1(IID_PPV_ARGS(&fac))); IDXGIAdapter *ad; HR(fac->EnumWarpAdapter(IID_PPV_ARGS(&ad))); HR(D3D12CreateDevice(ad, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&dev)));
	ID3D12InfoQueue *iq = nullptr; dev->QueryInterface(IID_PPV_ARGS(&iq)); printf("CMP Prüfschicht von Direct3D: %s\n", iq ? "an" : "nicht vorhanden");
	D3D12_COMMAND_QUEUE_DESC qd = {}; HR(dev->CreateCommandQueue(&qd, IID_PPV_ARGS(&q))); HR(dev->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&al)));
	HR(dev->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, al, nullptr, IID_PPV_ARGS(&cl))); HR(cl->Close()); HR(dev->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&fe))); ev = CreateEventA(nullptr, FALSE, FALSE, nullptr);
	{
		Tex c(W, H, DXGI_FORMAT_R8G8B8A8_UNORM, false), o(W, H, DXGI_FORMAT_R8G8B8A8_UNORM, true), d(W / 2, H / 2, DXGI_FORMAT_R32_FLOAT, false), m(W / 2, H / 2, DXGI_FORMAT_R32G32_FLOAT, false);
		d.fill([](UINT, UINT, BYTE *p) { *(float *)p = 0.25f; });
		auto motion = [&](float x) { m.fill([&](UINT, UINT, BYTE *p) { ((float *)p)[0] = x; ((float *)p)[1] = 0; }); };
		TestModel tm; Stage st(&tm, logline); Frame f; f.color = c.t; f.output = o.t; f.depth = d.t; f.motion = m.t; f.depth_reversed = true;
		auto go = [&](UINT64 n) { f.number = n; begin(); const Result r = st.run(dev, cl, f); finish(); return r; };

		scene(c, 0); motion(0);
		must(go(1) == Result::drawn && tm.last_reset && worst(c, o, 0) <= 1, "erstes Bild: Modell läuft, ohne Verlauf");
		must(abs(int(o.read()[3]) - 191) <= 1, "Tiefe kommt an, auch umgekehrt");
		scene(c, 4); motion(-2);   // Bild wandert 4 Pixel nach rechts; die Bewegung liegt in halber Auflösung vor
		must(go(2) == Result::drawn && !tm.last_reset && tm.last_sx == 2 && worst(c, o, 8) <= 1, "bewegtes Bild: Verlauf wird richtig nachgeführt");
		scene(c, 8); motion(2); go(3); must(worst(c, o, 8) > 40, "Gegenprobe: falsche Richtung fällt auf");
		scene(c, 12); motion(-2); st.settings.intensity = 0; go(4); must(worst(c, o, 0) <= 1, "Stärke 0: unverändertes Bild"); st.settings.intensity = 1;
		must(tm.prepared == 1, "nur einmal vorbereitet"); st.settings.preset = 2; go(5); must(tm.prepared == 2 && tm.last_reset, "anderes Modell: neu vorbereitet, ohne Verlauf");

		scene(c, 20); f.motion = nullptr; must(go(6) == Result::passed && worst(c, o, 0) == 0, "ohne Bewegung: das Spielbild bleibt"); f.motion = m.t;
		must(go(7) == Result::drawn && tm.last_reset, "danach geht es ohne alten Verlauf weiter");
		scene(c, 24); f.hdr = true; must(go(8) == Result::passed && worst(c, o, 0) == 0, "HDR: das Spielbild bleibt"); f.hdr = false;
		{
			Tex k(W / 2, H, DXGI_FORMAT_R8G8B8A8_UNORM, true); f.output = k.t; must(go(9) == Result::untouched, "falsche Ausgabegröße: nichts angefasst"); f.output = o.t;
			Tex c2(W / 2, H / 2, DXGI_FORMAT_R8G8B8A8_UNORM, false), o2(W / 2, H / 2, DXGI_FORMAT_R8G8B8A8_UNORM, true); scene(c2, 0); motion(0);
			f.color = c2.t; f.output = o2.t; must(go(10) == Result::drawn && tm.last_reset && tm.prepared == 3 && worst(c2, o2, 0) <= 1, "neue Auflösung: neu vorbereitet"); f.color = c.t; f.output = o.t;
		}
		tm.mode = 1; scene(c, 28); bool all = true; for (UINT64 n = 11; n < 14; ++n) all = go(n) == Result::passed && all; tm.mode = 0;
		must(all && worst(c, o, 0) == 0 && go(14) == Result::passed, "Modell lehnt dreimal ab: Spielbild bleibt, Stufe geht aus");

		TestModel t2; Stage s2(&t2, logline); t2.mode = 2; f.number = 1; begin(); const Result r = s2.run(dev, cl, f); cl->Close(); begin(); finish();
		must(r == Result::crashed, "Absturz im Modell wird abgefangen"); t2.mode = 0; f.number = 2; begin(); const Result r2 = s2.run(dev, cl, f); finish(); must(r2 == Result::passed && worst(c, o, 0) == 0, "danach bleibt das Modell aus, das Spielbild läuft weiter");
		Stage s3(create_nvidia_model(), logline); begin(); const Result r3 = s3.run(dev, cl, f); finish(); must(!interface_built && r3 == Result::passed, "ohne NVIDIAs Schnittstelle: Spielbild unverändert");
	}
	if (iq)
	{
		UINT64 errs = 0; for (UINT64 i = 0, n = iq->GetNumStoredMessages(); i < n; ++i) { SIZE_T z = 0; iq->GetMessage(i, nullptr, &z); std::vector<char> b(z); auto *x = (D3D12_MESSAGE *)b.data(); iq->GetMessage(i, x, &z); if (x->Severity <= D3D12_MESSAGE_SEVERITY_ERROR) { if (++errs < 6) printf("    D3D12: %s\n", x->pDescription); } }
		must(errs == 0, "keine Fehler in der Prüfschicht von Direct3D 12");
	}
	if (argc > 2)
	{
		const auto wide = [](const char *a) { return std::wstring(a, a + strlen(a)); }; const std::wstring nv = wide(argv[1]), ms = wide(argv[2]);
		wprintf(L"    NVIDIA-Datei: %ls\n    andere Datei: %ls\n", signer(nv.c_str()).c_str(), signer(ms.c_str()).c_str());
		must(genuine(nv.c_str()), "NVIDIAs Datei wird als echt erkannt"); must(!signer(ms.c_str()).empty() && !genuine(ms.c_str()), "gültig unterschrieben, aber nicht von NVIDIA: abgelehnt");
		std::ifstream in(argv[1], std::ios::binary); std::vector<char> b((std::istreambuf_iterator<char>(in)), {}); b[b.size() / 3] ^= 1; { std::ofstream out("veraendert.dll", std::ios::binary); out.write(b.data(), b.size()); }
		must(!genuine(L"veraendert.dll"), "ein einziges geändertes Byte: abgelehnt"); must(!genuine(L"gibtsnicht.dll"), "fehlende Datei: abgelehnt");
	}
	return bad ? 1 : 0;
}
