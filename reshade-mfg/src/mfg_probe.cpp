#include "mfg_builtin.hpp"
#include <atomic>
#include <chrono>
#include <cstdio>
#include <mutex>
#include <string>
#include <vector>
#define NAME        mfg_probe_name
#define DESCRIPTION mfg_probe_description
#define DllMain     mfg_probe_main
#include "probe/probe.cpp"

// Dieselbe Einblendung für Meldungen aus dem Menü (Vergleichsbilder)
#include "mfg_compare.hpp"
void mfg::toast(const char *title, const char *sub, bool good)
{
	std::lock_guard<std::mutex> lock(g_mutex);
	g_toast.title = title;
	g_toast.sub = sub;
	g_toast.color = good ? IM_COL32(118, 185, 0, 255) : IM_COL32(240, 172, 46, 255);
	g_toast.until = clock::now() + std::chrono::seconds(5);
	g_toast.active = true;
}
