// Steht im Test für OptiScaler: reicht die Tastenabfrage weiter. Die Abfrage aus dem eigenen Faden darf unsere gespielte Taste nicht sehen.
#include <windows.h>
#include <cstdio>
extern "C" __declspec(dllexport) __declspec(noinline) SHORT WINAPI Abfrage(int k) { volatile SHORT s = GetAsyncKeyState(k); return s; }
static __declspec(noinline) bool eigen() { volatile bool b = (Abfrage(VK_F6) & 0x8000) != 0; return b; }
static DWORD WINAPI lauf(void *)
{
    int n = 0;
    for (;;) { if (eigen()) ++n; static int alt = -1; if (n != alt) { alt = n; FILE *f = nullptr; if (fopen_s(&f, "zwischen.txt", "w") == 0) { fprintf(f, "%d", n); fclose(f); } } Sleep(3); }
}
BOOL APIENTRY DllMain(HMODULE, DWORD r, void *) { if (r == DLL_PROCESS_ATTACH) CreateThread(nullptr, 0, lauf, nullptr, 0, nullptr); return TRUE; }
