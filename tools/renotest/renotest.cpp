// Nachbau von RenoDX DLSS5 für den Test auf GitHub: fragt seine Umschalttaste ab wie das Original (GetAsyncKeyState, Wechsel
// von „oben“ nach „unten“) und meldet jede Änderung in die ReShade.log. RENOTEST_AV=1 löst zusätzlich einen abgefangenen
// Speicherfehler aus.
#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <psapi.h>
extern "C" __declspec(dllexport) const char *NAME = "DLSS 5 Neural Rendering";
extern "C" __declspec(dllexport) const void *RenoDX_NR_GetControlApi(int) { return nullptr; }
static HMODULE g_ich, g_rs; static volatile bool g_ende;
typedef void (*PFN_Log)(void *, int, const char *); static PFN_Log g_log;
// Beobachtet die Pipelines (Ereignis 26, init_pipeline): Ab da lässt ReShade gespeicherte Shader des Spiels weg
static void beobachte(void *, unsigned long long, unsigned, const void *, unsigned long long) {}
static void av() { __try { *reinterpret_cast<volatile int *>(0x10) = 1; } __except (EXCEPTION_EXECUTE_HANDLER) {} }
// RENOTEST_VIA=<dll>: Die Tastenabfrage läuft über eine fremde DLL, so wie OptiScaler sich davor hängt
typedef SHORT (WINAPI *PFN_Key)(int); static PFN_Key g_key = GetAsyncKeyState;
static DWORD WINAPI lauf(void *)
{
    bool an = true, unten = false;
    if (const char *via = getenv("RENOTEST_VIA")) if (HMODULE z = LoadLibraryA(via)) g_key = (PFN_Key)GetProcAddress(z, "Abfrage");
    g_log(g_ich, 3, "DLSS5 Generic: DLSS5 active settings: intensity=1.000000 style=0 enabled=ON");
    if (getenv("RENOTEST_AV") != nullptr) { Sleep(4000); av(); }
    while (!g_ende)
    {
        DWORD pid = 0; GetWindowThreadProcessId(GetForegroundWindow(), &pid);
        const bool jetzt = g_key(VK_F6) < 0;
        if (jetzt && !unten) { an = !an; char b[80]; sprintf_s(b, "DLSS5 Generic: NR toggled %s via F6", an ? "ON" : "OFF"); g_log(g_ich, 3, b); }
        unten = jetzt; Sleep(10);
    }
    return 0;
}
BOOL APIENTRY DllMain(HMODULE m, DWORD r, void *)
{
    static HANDLE t;
    if (r == DLL_PROCESS_ATTACH)
    {
        g_ich = m; HMODULE mods[512]; DWORD n = 0; K32EnumProcessModules(GetCurrentProcess(), mods, sizeof(mods), &n);
        typedef bool (*PFN_Reg)(void *, unsigned); PFN_Reg reg = nullptr;
        for (DWORD i = 0; i < n / sizeof(HMODULE) && reg == nullptr; ++i) { reg = (PFN_Reg)GetProcAddress(mods[i], "ReShadeRegisterAddon"); g_rs = mods[i]; }
        if (reg == nullptr || !reg(m, 18)) return FALSE;
        g_log = (PFN_Log)GetProcAddress(g_rs, "ReShadeLogMessage");
        if (getenv("RENOTEST_PSO") != nullptr) ((void (*)(void *, unsigned, void *))GetProcAddress(g_rs, "ReShadeRegisterEventForAddon"))(m, 26, (void *)&beobachte);
        t = CreateThread(nullptr, 0, lauf, nullptr, 0, nullptr);
    }
    else if (r == DLL_PROCESS_DETACH)
    {
        g_ende = true; if (t) WaitForSingleObject(t, 200);
        ((void (*)(void *))GetProcAddress(g_rs, "ReShadeUnregisterAddon"))(m);
    }
    return TRUE;
}
