// ReShade mit MFG – Vergleichsbilder mit und ohne DLSS 5 (MIT-Lizenz, MFG Unlock Manager)
//
// Zwei Aufnahmen derselben Stelle, kurz nacheinander. Gespeichert werden beide einzeln in voller Auflösung und
// nebeneinander in einem Bild, links ohne, rechts mit DLSS 5.
#include "mfg_compare.hpp"
#include "dll_log.hpp"
#include <atomic>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fpng.h>
#include <mutex>
#include <thread>
#include <vector>
#include <Windows.h>
#include <ShlObj.h>

#pragma comment(lib, "gdi32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "ole32.lib")

namespace
{
	struct picture
	{
		std::vector<uint8_t> rgba;
		unsigned width = 0, height = 0;
		int state = 0;
	};

	picture s_pics[2];
	int s_wanted = -1;
	void (*s_step)(reshade::api::effect_runtime *) = nullptr;
	std::atomic<int> s_saved = 0;
	std::mutex s_mutex;
	std::string s_where;

	std::string utf8(const std::wstring &w)
	{
		std::string r(WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()), nullptr, 0, nullptr, nullptr), '\0');
		WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()), &r[0], static_cast<int>(r.size()), nullptr, nullptr);
		return r;
	}

	bool write_png(const std::wstring &file, const std::vector<uint8_t> &rgb, unsigned width, unsigned height)
	{
		std::vector<uint8_t> data;
		if (!fpng::fpng_encode_image_to_memory(rgb.data(), width, height, 3, data))
			return false;
		FILE *f = nullptr;
		if (_wfopen_s(&f, file.c_str(), L"wb") != 0 || f == nullptr)
			return false;
		const bool ok = fwrite(data.data(), 1, data.size(), f) == data.size();
		return fclose(f) == 0 && ok;
	}

	std::vector<uint8_t> rgb_of(const picture &p)
	{
		std::vector<uint8_t> r(static_cast<size_t>(p.width) * p.height * 3);
		for (size_t i = 0, n = static_cast<size_t>(p.width) * p.height; i < n; ++i)
			std::memcpy(&r[i * 3], &p.rgba[i * 4], 3);
		return r;
	}

	// Beschriftung über den beiden Hälften, mit Windows gezeichnet
	std::vector<uint8_t> heading(unsigned width, unsigned bar, const wchar_t *left, const wchar_t *right)
	{
		std::vector<uint8_t> r(static_cast<size_t>(width) * bar * 3, 20);
		BITMAPINFO bi = {};
		bi.bmiHeader.biSize = sizeof(bi.bmiHeader);
		bi.bmiHeader.biWidth = static_cast<LONG>(width);
		bi.bmiHeader.biHeight = -static_cast<LONG>(bar);
		bi.bmiHeader.biPlanes = 1;
		bi.bmiHeader.biBitCount = 32;
		void *bits = nullptr;
		const HDC dc = CreateCompatibleDC(nullptr);
		const HBITMAP bmp = dc != nullptr ? CreateDIBSection(dc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
		if (bmp != nullptr)
		{
			const HGDIOBJ old_bmp = SelectObject(dc, bmp);
			const HFONT font = CreateFontW(-static_cast<int>(bar * 55 / 100), 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, ANTIALIASED_QUALITY, DEFAULT_PITCH, L"Segoe UI");
			const HGDIOBJ old_font = SelectObject(dc, font);
			const RECT all = { 0, 0, static_cast<LONG>(width), static_cast<LONG>(bar) };
			const HBRUSH back = CreateSolidBrush(RGB(18, 20, 24));
			FillRect(dc, &all, back);
			DeleteObject(back);
			SetBkMode(dc, TRANSPARENT);
			const auto text = [&](const wchar_t *t, COLORREF color, int middle) {
				const int n = static_cast<int>(wcslen(t));
				SIZE size = {};
				GetTextExtentPoint32W(dc, t, n, &size);
				SetTextColor(dc, color);
				TextOutW(dc, middle - size.cx / 2, (static_cast<int>(bar) - size.cy) / 2, t, n);
			};
			text(left, RGB(232, 234, 237), static_cast<int>(width / 4));
			text(right, RGB(118, 185, 0), static_cast<int>(width / 4 * 3));
			GdiFlush();
			const uint8_t *s = static_cast<const uint8_t *>(bits);
			for (size_t i = 0, n = static_cast<size_t>(width) * bar; i < n; ++i)
				r[i * 3] = s[i * 4 + 2], r[i * 3 + 1] = s[i * 4 + 1], r[i * 3 + 2] = s[i * 4];
			SelectObject(dc, old_font);
			DeleteObject(font);
			SelectObject(dc, old_bmp);
			DeleteObject(bmp);
		}
		if (dc != nullptr)
			DeleteDC(dc);
		return r;
	}

	void save(picture off, picture on, std::wstring folder, bool english)
	{
		if (folder.empty())
		{
			PWSTR pictures = nullptr;
			if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Pictures, 0, nullptr, &pictures)) && pictures != nullptr)
				folder = std::wstring(pictures) + L"\\MFG Vergleich";
			CoTaskMemFree(pictures);
		}
		wchar_t exe[MAX_PATH] = L"";
		GetModuleFileNameW(nullptr, exe, MAX_PATH);
		std::wstring game = exe;
		game = game.substr(game.find_last_of(L'\\') + 1);
		game = game.substr(0, game.find_last_of(L'.'));
		SYSTEMTIME t;
		GetLocalTime(&t);
		wchar_t stamp[48];
		swprintf_s(stamp, L" %04d-%02d-%02d %02d-%02d-%02d ", t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond);
		const std::wstring base = folder + L"\\" + game + stamp;

		bool ok = !folder.empty() && off.width == on.width && off.height == on.height;
		if (ok)
		{
			SHCreateDirectoryExW(nullptr, folder.c_str(), nullptr);
			const std::vector<uint8_t> a = rgb_of(off), b = rgb_of(on);
			ok = write_png(base + (english ? L"without DLSS 5.png" : L"ohne DLSS 5.png"), a, off.width, off.height) &&
				write_png(base + (english ? L"with DLSS 5.png" : L"mit DLSS 5.png"), b, on.width, on.height);

			const unsigned bar = off.height / 24 < 32 ? 32 : off.height / 24, width = off.width * 2;
			const size_t row = static_cast<size_t>(off.width) * 3;
			std::vector<uint8_t> both = heading(width, bar, english ? L"without DLSS 5" : L"ohne DLSS 5", english ? L"with DLSS 5" : L"mit DLSS 5");
			both.reserve(both.size() + row * 2 * off.height);
			for (unsigned y = 0; y < off.height; ++y)
			{
				both.insert(both.end(), a.begin() + y * row, a.begin() + (y + 1) * row);
				both.insert(both.end(), b.begin() + y * row, b.begin() + (y + 1) * row);
			}
			ok = write_png(base + (english ? L"comparison.png" : L"Vergleich.png"), both, width, off.height + bar) && ok;
		}
		{
			const std::lock_guard<std::mutex> lock(s_mutex);
			s_where = utf8(folder);
		}
		reshade::log::message(ok ? reshade::log::level::info : reshade::log::level::error, ok ? "MFG: comparison pictures saved to '%s*.png'." : "MFG: comparison pictures could not be saved to '%s*.png'.", utf8(base).c_str());
		s_saved = ok ? 1 : -1;
	}
}

void mfg::compare_step_with(void (*step)(reshade::api::effect_runtime *))
{
	s_step = step;
}

void mfg::compare_present(reshade::api::effect_runtime *runtime, unsigned width, unsigned height, bool hdr, const std::function<bool(void *)> &grab)
{
	if (s_step == nullptr)
		return;
	if (s_wanted >= 0)
	{
		picture &p = s_pics[s_wanted];
		p.width = width;
		p.height = height;
		p.rgba.resize(static_cast<size_t>(width) * height * 4);
		p.state = !hdr && grab(p.rgba.data()) ? 1 : -1;
		s_wanted = -1;
	}
	s_step(runtime);
}

void mfg::compare_grab(int slot)
{
	s_pics[slot].state = 0;
	s_wanted = slot;
}
int mfg::compare_grabbed(int slot)
{
	return s_pics[slot].state;
}
void mfg::compare_drop()
{
	s_wanted = -1;
	for (picture &p : s_pics)
		p = picture();
}
void mfg::compare_save(const char *folder, bool english)
{
	std::wstring w(folder != nullptr ? MultiByteToWideChar(CP_UTF8, 0, folder, -1, nullptr, 0) : 0, L'\0');
	if (!w.empty())
	{
		MultiByteToWideChar(CP_UTF8, 0, folder, -1, &w[0], static_cast<int>(w.size()));
		w.pop_back();
	}
	s_saved = 0;
	std::thread(save, std::move(s_pics[0]), std::move(s_pics[1]), std::move(w), english).detach();
	compare_drop();
}
int mfg::compare_saved(std::string &where)
{
	const int r = s_saved;
	if (r != 0)
	{
		const std::lock_guard<std::mutex> lock(s_mutex);
		where = s_where;
	}
	return r;
}
