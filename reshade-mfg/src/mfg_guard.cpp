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

void mfg::guard_start()
{
	if (s_handler == nullptr)
		s_handler = AddVectoredExceptionHandler(1, &on_fault);
}
void mfg::guard_stop()
{
	if (s_handler != nullptr)
		RemoveVectoredExceptionHandler(s_handler);
	s_handler = nullptr;
}
void mfg::guard_flush()
{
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
	if (s_written < s_count)
		guard_flush();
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
bool mfg::fake_key(int key, const void *caller)
{
	if (s_key == 0 || key != s_key)
		return false;
	// Nur RenoDX sieht die Taste, nicht das Spiel
	HMODULE module = nullptr;
	if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, static_cast<LPCWSTR>(caller), &module) ||
		GetProcAddress(module, "RenoDX_NR_GetControlApi") == nullptr)
		return false;
	// Einmal „nicht gedrückt“, dann „gedrückt“: So erkennt es den Wechsel auch, wenn die Taste gerade noch unten war
	const int n = s_polls++;
	if (n >= 2)
		s_key = 0;
	return n == 1 || n == 2;
}
