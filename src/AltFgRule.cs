// MFG Unlock Manager – Frame Generation ohne MFG-Addon: reine Regeln (ohne Windows prüfbar)
using System;

namespace MFGUnlockManager
{
    static class AltFgRule
    {
        // Woher OptiScaler die Bilddaten nimmt: aus der DLSS-Frame-Generation des Spiels (braucht Streamline 2) oder aus dessen DLSS-Upscaler
        public static string Input(bool hasFg, int slMajor, bool hasSr)
        {
            if (hasFg && slMajor >= 2) return "dlssg";
            return hasSr ? "upscaler" : null;
        }

        // Grund, warum es in diesem Spiel nicht geht; null = geht
        public static string Why(bool is32, string api, bool antiCheat, bool feeder, bool foreignOpti, string input)
        {
            api = api ?? "";
            bool dx12 = api.Contains("DX12"), other = api.Contains("DX11") || api.Contains("DX9") || api.Contains("DX10") || api.Contains("DX8") || api.Contains("Vulkan") || api.Contains("OpenGL") || api.Contains("DDraw");
            if (is32) return "nur für 64-Bit-Spiele";
            if (antiCheat) return "bei Anti-Cheat gesperrt";
            if (other && !dx12) return "nur für DirectX 12";
            if (feeder) return "nicht zusammen mit dem DLSS5-Feeder";
            if (foreignOpti) return "hier liegt schon ein fremdes OptiScaler";
            if (input == null) return "das Spiel bringt kein DLSS mit";
            return null;
        }

        // Dasselbe für Apex Neural Rendering: hängt sich an die DLSS-Schnittstelle, braucht also die Frame Generation des Spiels
        public static string WhyAnr(bool is32, string api, bool antiCheat, bool feeder, bool hasFg, bool foreign)
        {
            api = api ?? "";
            bool ok = api.Contains("DX12") || api.Contains("Vulkan"), other = api.Contains("DX11") || api.Contains("DX9") || api.Contains("DX10") || api.Contains("DX8") || api.Contains("OpenGL") || api.Contains("DDraw");
            if (is32) return "nur für 64-Bit-Spiele";
            if (antiCheat) return "bei Anti-Cheat gesperrt";
            if (!hasFg) return "das Spiel bringt keine DLSS Frame Generation mit";
            if (other && !ok) return "nur für DirectX 12 und Vulkan";
            if (feeder) return "nicht zusammen mit dem DLSS5-Feeder";
            if (foreign) return "hier ist schon OptiScaler eingebaut – erst entfernen";
            return null;
        }

        // ANR im letzten Lauf: 1 geladen, -1 nicht geladen, 0 seit dem Einbau nicht gespielt
        public static int Seen(DateTime since, DateTime played, DateTime anrLog)
        {
            if (anrLog > since) return 1;
            return played > since.AddSeconds(20) ? -1 : 0;
        }

        // Gemerkter Stand im Manifest: Art|OptiScaler von uns eingebaut|Addon pausiert|alte Werte (Input, Output, Enabled, Upscaler)
        public static string Pack(string mode, bool ownOpti, bool paused, string[] old)
        {
            return mode + "|" + (ownOpti ? "1" : "0") + "|" + (paused ? "1" : "0") + "|" + string.Join("|", old);
        }
        public static string[] Unpack(string v)
        {
            string[] p = (v ?? "").Split('|');
            return p.Length == 7 && (p[0] == "fsr" || p[0] == "xess" || p[0] == "dlss" || p[0] == "anr") ? p : null;
        }
        public static string Label(string mode) { return mode == "fsr" ? "FSR-FG · 2x" : mode == "xess" ? "XeSS-FG" : mode == "dlss" ? "DLSS-FG · 2x (Spiel)" : mode == "anr" ? "ANR-FG · bis 6x" : ""; }
    }
}
