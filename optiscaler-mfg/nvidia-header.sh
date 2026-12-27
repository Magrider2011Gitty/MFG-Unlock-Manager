#!/usr/bin/env bash
# Holt die NVIDIA-Header für OptiScaler bei NVIDIA selbst, wenn sie im Quellcode fehlen (unsere Sicherung enthält sie nicht,
# weil NVIDIA die Weitergabe nicht erlaubt), und passt sie so an, wie OptiScaler sie erwartet.
#   nvidia-header.sh <optiscaler-ordner>
set -euo pipefail
NV=v310.1.0   # die Fassung, aus der OptiScalers eigene Kopie stammt
z="$1/external/nvngx_dlss_sdk"
[ ! -f "$z/nvsdk_ngx.h" ] || exit 0
t="$(mktemp -d)/dlss"
git clone -q --filter=blob:none --no-checkout --depth 1 --branch "$NV" https://github.com/NVIDIA/DLSS.git "$t" 2>/dev/null
git -C "$t" sparse-checkout set --no-cone '/include/**'; git -C "$t" checkout -q
mkdir -p "$z"; cp "$t"/include/nvsdk_ngx{,_defs,_params,_vk,_helpers_vk}.h "$z/"
# OptiScaler spricht mit dem Treiber wie ein DLSS-Baustein: Dort sind die Parameter beschreibbar, …
sed -i -E '/(Evaluate|Create)Feature\(/s/const NVSDK_NGX_Parameter \*/NVSDK_NGX_Parameter */' "$z/nvsdk_ngx.h" "$z/nvsdk_ngx_vk.h"
# … die Einstiege werden selbst angeboten (exportiert) …
sed -i -E '/Init(_with_ProjectID)?\(/s/^NVSDK_NGX_Result /NVSDK_NGX_API NVSDK_NGX_Result /' "$z/nvsdk_ngx.h" "$z/nvsdk_ngx_vk.h"
# … und es gibt drei Einstiege mehr, die NVIDIA im öffentlichen Header nicht nennt.
cat > "$t.txt" <<'H'
NVSDK_NGX_API NVSDK_NGX_Result NVSDK_NGX_VULKAN_Init_Ext(unsigned long long, const wchar_t *, VkInstance, VkPhysicalDevice, VkDevice, NVSDK_NGX_Version, const NVSDK_NGX_FeatureCommonInfo *);
NVSDK_NGX_API NVSDK_NGX_Result NVSDK_NGX_VULKAN_Init_Ext2(unsigned long long, const wchar_t *, VkInstance, VkPhysicalDevice, VkDevice, PFN_vkGetInstanceProcAddr, PFN_vkGetDeviceProcAddr, NVSDK_NGX_Version, const NVSDK_NGX_FeatureCommonInfo *);
NVSDK_NGX_API NVSDK_NGX_Result NVSDK_NGX_VULKAN_Init_ProjectID_Ext(const char *, NVSDK_NGX_EngineType, const char *, const wchar_t *, VkInstance, VkPhysicalDevice, VkDevice, PFN_vkGetInstanceProcAddr, PFN_vkGetDeviceProcAddr, NVSDK_NGX_Version, const NVSDK_NGX_FeatureCommonInfo *);
H
n=$(grep -n 'NVSDK_NGX_VULKAN_Init(' "$z/nvsdk_ngx_vk.h" | head -1 | cut -d: -f1)
sed -i "$((n-1))r $t.txt" "$z/nvsdk_ngx_vk.h"
echo "CMP NVIDIA-Header $NV von NVIDIA geholt"
