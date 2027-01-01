// ReShade mit MFG – ruhiger Spielstart, Fehlerschreiber und RenoDX-Schalter (MIT-Lizenz, MFG Unlock Manager)
#include "reshade.hpp"
#include "addon_manager.hpp"
#include "dll_log.hpp"
#include "ini_file.hpp"
#include "mfg_guard.hpp"
#include <atomic>
#include <cstdio>
#include <cstring>
#include <string>
#include <Windows.h>

extern HMODULE g_module_handle;

// ---- Add-ons beim Start geladen lassen

static std::atomic<bool> s_presented = false, s_kept = false;

bool mfg::keep_addons()
{
	if (s_presented)
		return false;
	bool on = true;
	reshade::global_config().get("MFG_UNLOCK", "KeepAddons", on);
	if (!on)
		return false;

	// Die Add-ons verweisen auf diese DLL: Sie darf dann nicht vor ihnen verschwinden
	HMODULE self = nullptr;
	GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN | GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(g_module_handle), &self);
	s_kept = true;
	reshade::log::message(reshade::log::level::info, "MFG: the game dropped a graphics device before its first picture; the add-ons stay loaded.");
	return true;
}
bool mfg::addons_kept()
{
	return s_kept.exchange(false);
}

// ---- Fehlerschreiber

namespace
{
	constexpr int max_faults = 12, max_frames = 8;

	struct place { char module[40]; DWORD64 offset; };
	struct fault
	{
		std::atomic<bool> ready;
		DWORD thread;
		ULONG_PTR kind, target;
		const void *address;
		place at, stack[max_frames];
		int frames;
	};

	fault s_faults[max_faults];
	std::atomic<int> s_count = 0, s_written = 0;
	PVOID s_handler = nullptr;

	// Name eines Moduls ohne die Sperren des Laders (die der fehlerhafte Thread gerade halten kann): aus dem eigenen Kopf
	// des Moduls. So stimmt er auch dann, wenn das Modul beim Schreiben der Zeile längst entladen ist.
	void where(const void *address, place &out)
	{
		void *base = nullptr;
		RtlPcToFileHeader(const_cast<void *>(address), &base);
		out.offset = reinterpret_cast<DWORD64>(address);
		strcpy_s(out.module, "?");
		if (base == nullptr)
			return;
		out.offset = reinterpret_cast<const char *>(address) - static_cast<const char *>(base);
		const auto image = static_cast<const char *>(base);
		const auto nt = reinterpret_cast<const IMAGE_NT_HEADERS *>(image + reinterpret_cast<const IMAGE_DOS_HEADER *>(image)->e_lfanew);
		const IMAGE_DATA_DIRECTORY &dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT];
		if (dir.VirtualAddress != 0 && dir.Size >= sizeof(IMAGE_EXPORT_DIRECTORY))
		{
			const DWORD name = reinterpret_cast<const IMAGE_EXPORT_DIRECTORY *>(image + dir.VirtualAddress)->Name;
			if (name != 0 && name < nt->OptionalHeader.SizeOfImage)
				strncpy_s(out.module, image + name, _TRUNCATE);
		}
		else if ((nt->FileHeader.Characteristics & IMAGE_FILE_DLL) == 0)
			strcpy_s(out.module, "(game)");
	}

	LONG CALLBACK on_fault(EXCEPTION_POINTERS *ep)
	{
		const EXCEPTION_RECORD &r = *ep->ExceptionRecord;
		if (r.ExceptionCode != EXCEPTION_ACCESS_VIOLATION)
			return EXCEPTION_CONTINUE_SEARCH;

		// Dieselbe Stelle nur einmal
		const int have = s_count;
		for (int i = 0; i < have && i < max_faults; ++i)
			if (s_faults[i].address == r.ExceptionAddress)
				return EXCEPTION_CONTINUE_SEARCH;
		if (have >= max_faults)
			return EXCEPTION_CONTINUE_SEARCH;
		const int n = s_count++;
		if (n >= max_faults)
			return EXCEPTION_CONTINUE_SEARCH;

		fault &f = s_faults[n];
		f.thread = GetCurrentThreadId();
		f.kind = r.NumberParameters >= 2 ? r.ExceptionInformation[0] : 0;
		f.target = r.NumberParameters >= 2 ? r.ExceptionInformation[1] : 0;
		f.address = r.ExceptionAddress;
		where(r.ExceptionAddress, f.at);

		// Aufrufkette: die eigenen Schritte und die von Windows bis zur Fehlerstelle überspringen
		void *trace[48];
		const USHORT got = RtlCaptureStackBackTrace(0, 48, trace, nullptr);
		int from = 0;
		for (int i = 0; i < got; ++i)
			if (trace[i] == r.ExceptionAddress) { from = i + 1; break; }
		f.frames = 0;
		for (int i = from; i < got && f.frames < max_frames; ++i)
			where(trace[i], f.stack[f.frames++]);
		f.ready = true;
		return EXCEPTION_CONTINUE_SEARCH;
	}
}

// ---- Absturzfenster des Spiels zurückhalten
// Red Dead Redemption startet sein Fenster „exited unexpectedly“ bei jedem Speicherfehler, auch wenn das Add-on ihn gleich
// danach selbst abfängt. Kommt der Programmstart mitten aus der Fehlerbehandlung und liegt der Fehler in einem Add-on, fällt
// er aus. Bei einem echten Absturz läuft er über UnhandledExceptionFilter, das bleibt unberührt. [MFG_UNLOCK] QuietFaults=0.

namespace
{
	std::atomic<int> s_held = 0, s_shaders_taken = 0, s_shaders_refused = 0;

#ifdef _WIN64
	decltype(&CreateProcessA) s_process_a = nullptr;
	decltype(&CreateProcessW) s_process_w = nullptr;
	void **s_slot_a = nullptr, **s_slot_w = nullptr;

	bool inside(const void *address, const char *module, const char *function)
	{
		const HMODULE m = GetModuleHandleA(module);
		const auto start = m != nullptr ? reinterpret_cast<DWORD64>(GetProcAddress(m, function)) : 0;
		if (start == 0)
			return false;
		DWORD64 base = 0, base2 = 0;
		const RUNTIME_FUNCTION *const f = RtlLookupFunctionEntry(start, &base, nullptr);
		const RUNTIME_FUNCTION *const g = RtlLookupFunctionEntry(reinterpret_cast<DWORD64>(address), &base2, nullptr);
		return f != nullptr && f == g;
	}
	bool handled_addon_fault()
	{
		void *trace[62];
		const USHORT got = RtlCaptureStackBackTrace(0, 62, trace, nullptr);
		for (int i = 0; i + 1 < got; ++i)
		{
			if (inside(trace[i], "kernelbase.dll", "UnhandledExceptionFilter"))
				return false;
			if (!inside(trace[i], "ntdll.dll", "KiUserExceptionDispatcher"))
				continue;
			HMODULE module = nullptr;
			wchar_t name[MAX_PATH] = L"";
			if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, static_cast<LPCWSTR>(trace[i + 1]), &module) || module == nullptr)
				return false;
			const DWORD n = GetModuleFileNameW(module, name, MAX_PATH);
			return n > 8 && n < MAX_PATH && _wcsicmp(name + n - 8, L".addon64") == 0;
		}
		return false;
	}

	BOOL WINAPI process_a(LPCSTR a, LPSTR b, LPSECURITY_ATTRIBUTES c, LPSECURITY_ATTRIBUTES d, BOOL e, DWORD f, LPVOID g, LPCSTR h, LPSTARTUPINFOA i, LPPROCESS_INFORMATION j)
	{
		if (handled_addon_fault())
		{
			++s_held;
			SetLastError(ERROR_CANCELLED);
			return FALSE;
		}
		return s_process_a(a, b, c, d, e, f, g, h, i, j);
	}
	BOOL WINAPI process_w(LPCWSTR a, LPWSTR b, LPSECURITY_ATTRIBUTES c, LPSECURITY_ATTRIBUTES d, BOOL e, DWORD f, LPVOID g, LPCWSTR h, LPSTARTUPINFOW i, LPPROCESS_INFORMATION j)
	{
		if (handled_addon_fault())
		{
			++s_held;
			SetLastError(ERROR_CANCELLED);
			return FALSE;
		}
		return s_process_w(a, b, c, d, e, f, g, h, i, j);
	}

	bool put(void **slot, void *value)
	{
		DWORD old = 0;
		if (!VirtualProtect(slot, sizeof(void *), PAGE_READWRITE, &old))
			return false;
		InterlockedExchangePointer(slot, value);
		VirtualProtect(slot, sizeof(void *), old, &old);
		return true;
	}
	// Eintrag in der Importtabelle der Spiel-EXE; gesucht über den Wert, nicht über den Namen
	void **find_import(const void *function)
	{
		const auto image = reinterpret_cast<char *>(GetModuleHandleW(nullptr));
		const auto nt = reinterpret_cast<const IMAGE_NT_HEADERS *>(image + reinterpret_cast<const IMAGE_DOS_HEADER *>(image)->e_lfanew);
		const IMAGE_DATA_DIRECTORY &dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
		if (dir.VirtualAddress == 0)
			return nullptr;
		for (auto d = reinterpret_cast<const IMAGE_IMPORT_DESCRIPTOR *>(image + dir.VirtualAddress); d->FirstThunk != 0 && d->Name != 0; ++d)
			for (auto slot = reinterpret_cast<void **>(image + d->FirstThunk); *slot != nullptr; ++slot)
				if (*slot == function)
					return slot;
		return nullptr;
	}
	void hold_start()
	{
		bool on = true;
		reshade::global_config().get("MFG_UNLOCK", "QuietFaults", on);
		if (!on || s_process_a != nullptr)
			return;
		s_process_a = &CreateProcessA;
		s_process_w = &CreateProcessW;
		const HMODULE k = GetModuleHandleW(L"kernel32.dll");
		if (k == nullptr)
			return;
		s_process_a = reinterpret_cast<decltype(s_process_a)>(GetProcAddress(k, "CreateProcessA"));
		s_process_w = reinterpret_cast<decltype(s_process_w)>(GetProcAddress(k, "CreateProcessW"));
		if (void **slot = find_import(reinterpret_cast<const void *>(s_process_a)); slot != nullptr && put(slot, reinterpret_cast<void *>(&process_a)))
			s_slot_a = slot;
		if (void **slot = find_import(reinterpret_cast<const void *>(s_process_w)); slot != nullptr && put(slot, reinterpret_cast<void *>(&process_w)))
			s_slot_w = slot;
	}
	void hold_stop()
	{
		if (s_slot_a != nullptr && *s_slot_a == reinterpret_cast<void *>(&process_a))
			put(s_slot_a, reinterpret_cast<void *>(s_process_a));
		if (s_slot_w != nullptr && *s_slot_w == reinterpret_cast<void *>(&process_w))
			put(s_slot_w, reinterpret_cast<void *>(s_process_w));
		s_slot_a = s_slot_w = nullptr;
	}
#else
	void hold_start() {}
	void hold_stop() {}
#endif
}

void mfg::saved_shader(bool taken)
{
	++(taken ? s_shaders_taken : s_shaders_refused);
}

void mfg::guard_start()
{
	hold_start();
	if (s_handler == nullptr)
		s_handler = AddVectoredExceptionHandler(1, &on_fault);
}
void mfg::guard_stop()
{
	hold_stop();
	if (s_handler != nullptr)
		RemoveVectoredExceptionHandler(s_handler);
	s_handler = nullptr;
}
void mfg::guard_flush()
{
	if (const int held = s_held.exchange(0); held != 0)
		reshade::log::message(reshade::log::level::info, "MFG: held back the game's crash window (%d): the fault came from an add-on, which handles it itself.", held);

	static int told_taken = 0, told_refused = 0;
	if (const int taken = s_shaders_taken, refused = s_shaders_refused; taken != told_taken || refused != told_refused)
	{
		told_taken = taken;
		told_refused = refused;
		reshade::log::message(reshade::log::level::info, "MFG: saved shaders of the game so far: %d reused, %d refused by the driver and built anew.", taken, refused);
	}
	while (s_written < s_count && s_written < max_faults && s_faults[s_written].ready)
	{
		const fault &f = s_faults[s_written++];
		std::string chain;
		for (int i = 0; i < f.frames; ++i)
		{
			char part[80];
			sprintf_s(part, "%s%s+0x%llx", i != 0 ? " < " : "", f.stack[i].module, f.stack[i].offset);
			chain += part;
		}
		reshade::log::message(reshade::log::level::info, "MFG: caught access violation at %s+0x%llx, %s 0x%llx, thread %lu. The game goes on. Called from: %s",
			f.at.module, f.at.offset, f.kind == 1 ? "writing" : f.kind == 8 ? "executing" : "reading", static_cast<unsigned long long>(f.target), f.thread, chain.c_str());
	}
}
void mfg::present()
{
	if (!s_presented)
		s_presented = true;
	static ULONGLONG next = 0;
	if (s_written < s_count || s_held != 0)
		guard_flush();
	else if (const ULONGLONG now = GetTickCount64(); now >= next)
	{
		next = now + 15000;
		guard_flush();
	}
}

// ---- RenoDX DLSS5 umschalten

namespace
{
	std::atomic<int> s_state = -1, s_key = 0, s_polls = 0;
	std::atomic<ULONGLONG> s_asked = 0;
	std::atomic<bool> s_failed = false;
}

void mfg::renodx_log(const char *message)
{
	if (message == nullptr || std::strstr(message, "DLSS5") == nullptr)
		return;
	int state = -1;
	if (const char *t = std::strstr(message, "NR toggled "))
		state = std::strncmp(t + 11, "ON", 2) == 0 ? 1 : std::strncmp(t + 11, "OFF", 3) == 0 ? 0 : -1;
	else if (std::strstr(message, "active settings") != nullptr)
		if (const char *e = std::strstr(message, "enabled="))
			state = std::strncmp(e + 8, "ON", 2) == 0 ? 1 : std::strncmp(e + 8, "OFF", 3) == 0 ? 0 : -1;
	if (state < 0)
		return;
	s_state = state;
	s_asked = 0;
	s_failed = false;
}
int mfg::renodx_state()
{
	return s_state;
}
bool mfg::renodx_toggle(int key)
{
	if (s_state < 0 || key <= 0 || key > 255 || renodx_busy())
		return false;
	s_failed = false;
	s_polls = 0;
	s_asked = GetTickCount64();
	s_key = key;
	return true;
}
bool mfg::renodx_busy()
{
	const ULONGLONG asked = s_asked;
	if (asked == 0)
		return false;
	if (GetTickCount64() - asked < 1500)
		return true;
	s_asked = 0;
	s_key = 0;
	s_failed = true;
	return false;
}
bool mfg::renodx_failed()
{
	return s_failed;
}
// OptiScaler hängt sich selbst vor die Tastenabfrage. Dann kommt der Aufruf von ihm, und RenoDX steht erst ein, zwei Ebenen dahinter.
static HMODULE module_of(const void *address)
{
	HMODULE module = nullptr;
	return GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, static_cast<LPCWSTR>(address), &module) ? module : nullptr;
}
static bool asked_by_renodx(const void *caller)
{
	const HMODULE first = module_of(caller);
	if (first == nullptr)
		return false;
	if (GetProcAddress(first, "RenoDX_NR_GetControlApi") != nullptr)
		return true;
	void *trace[12];
	const USHORT got = RtlCaptureStackBackTrace(0, 12, trace, nullptr);
	int i = 0;
	while (i < got && trace[i] != caller)
		++i;
	// Höchstens zwei Ebenen desselben Zwischenstücks: Fragt es die Taste für sich selbst ab, liegen mehr davon übereinander
	int same = 0;
	for (; i < got && module_of(trace[i]) == first; ++i)
		if (++same > 2)
			return false;
	const HMODULE next = i < got ? module_of(trace[i]) : nullptr;
	return next != nullptr && GetProcAddress(next, "RenoDX_NR_GetControlApi") != nullptr;
}
bool mfg::fake_key(int key, const void *caller)
{
	if (s_key == 0 || key != s_key)
		return false;
	// Nur RenoDX sieht die Taste, nicht das Spiel
	if (!asked_by_renodx(caller))
		return false;
	// Einmal „nicht gedrückt“, dann „gedrückt“: So erkennt es den Wechsel auch, wenn die Taste gerade noch unten war
	const int n = s_polls++;
	if (n >= 2)
		s_key = 0;
	return n == 1 || n == 2;
}
