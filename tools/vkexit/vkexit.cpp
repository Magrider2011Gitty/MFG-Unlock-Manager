// Test-Add-on (nur für GitHub, MIT-Lizenz): gibt wie der Feeder erst beim Ende des Vulkan-Geräts ein eigenes Bild frei.
// Genau dabei stürzte Call of Duty 4 am 26.12.2026 beim Beenden ab.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <vulkan/vulkan.h>
#include <reshade.hpp>
#include <cstdio>
using namespace reshade::api;

static device *g_dev; static resource g_img; static PFN_vkDestroyImage g_destroy;

static void note(const char *t) { FILE *f = nullptr; fopen_s(&f, "vkexit.txt", "a"); if (f) { fprintf(f, "%s\n", t); fclose(f); } }

static void on_init(effect_runtime *rt)
{
    device *dev = rt->get_device();
    if (g_dev != nullptr || dev->get_api() != device_api::vulkan) return;
    const auto gdpa = reinterpret_cast<PFN_vkGetDeviceProcAddr>(GetProcAddress(GetModuleHandleW(L"vulkan-1.dll"), "vkGetDeviceProcAddr"));
    g_destroy = reinterpret_cast<PFN_vkDestroyImage>(gdpa(reinterpret_cast<VkDevice>(static_cast<uintptr_t>(dev->get_native())), "vkDestroyImage"));
    if (g_destroy != nullptr && dev->create_resource(resource_desc(256, 256, 1, 1, format::r8g8b8a8_unorm, 1, memory_heap::gpu_only, resource_usage::shader_resource), nullptr, resource_usage::shader_resource, &g_img)) { g_dev = dev; note("angelegt"); }
}

static bool release(device *dev)
{
    __try { g_destroy(reinterpret_cast<VkDevice>(static_cast<uintptr_t>(dev->get_native())), (VkImage)g_img.handle, nullptr); return true; }
    __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

static void on_destroy(device *dev)
{
    if (dev != g_dev) return;
    g_dev = nullptr; note(release(dev) ? "freigegeben" : "ABSTURZ");
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        if (!reshade::register_addon(module)) return FALSE;
        reshade::register_event<reshade::addon_event::init_effect_runtime>(on_init);
        reshade::register_event<reshade::addon_event::destroy_device>(on_destroy);
    }
    else if (reason == DLL_PROCESS_DETACH) reshade::unregister_addon(module);
    return TRUE;
}
