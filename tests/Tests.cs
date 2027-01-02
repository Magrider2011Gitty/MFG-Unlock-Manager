// MFG Unlock Manager – automatische Tests der Log-Auswertung (src\LogParse.cs)
// Läuft bei jedem Build auf GitHub (build.yml) vor dem Release; schlägt ein Test fehl, entsteht kein Release.
// Die Logs in tests\fixtures stammen aus echten Testläufen (Benutzername entfernt) bzw. sind aus echten Meldungen nachgebaut.
// Neuer Fall: Log nach fixtures legen und unten einen Check ergänzen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MFGUnlockManager;

static class Tests
{
    static int failed, passed;
    static string dir;

    static string F(string name) { return File.ReadAllText(Path.Combine(dir, name)); }

    static void Check(string what, bool ok, string detail)
    {
        if (ok) { passed++; Console.WriteLine("  ok    " + what); }
        else { failed++; Console.WriteLine("  FAIL  " + what + (detail != null ? "  -> " + detail : "")); }
    }
    static void Check(string what, bool ok) { Check(what, ok, null); }

    static void Eq<T>(string what, T expected, T actual)
    {
        Check(what, EqualityComparer<T>.Default.Equals(expected, actual), "erwartet " + expected + ", war " + actual);
    }

    static ModFile F(string path, int bits, string product = "", string desc = "", string company = "", bool paused = false)
    {
        return new ModFile { Path = path, Bits = bits, Product = product, Description = desc, Company = company, Paused = paused, Version = "1.0" };
    }
    static string Keys(List<ModItem> l) { return string.Join(",", l.Select(m => m.Key + (m.Off ? "-" : "")).ToArray()); }

    static EasyFacts Facts(Gpu g) { return new EasyFacts { Gpu = g, HasFg = true, Mult = "bis 4x" }; }
    static EasyItem Of(EasyFacts f, string key) { return EasyRule.Items(f).First(x => x.Key == key); }
    static void EasyTests()
    {
        Console.WriteLine("Einfache Ansicht:");
        Check("Karten erkannt", EasyRule.Detect(new[] { "Intel(R) UHD Graphics", "NVIDIA GeForce RTX 4090" }) == Gpu.Rtx40 && EasyRule.Detect(new[] { "NVIDIA GeForce RTX 5070 Ti" }) == Gpu.Rtx50 && EasyRule.Detect(new[] { "NVIDIA GeForce RTX 6080" }) == Gpu.Rtx50 && EasyRule.Detect(new[] { "NVIDIA RTX 6000 Ada Generation" }) != Gpu.Unknown && EasyRule.Detect(new[] { "NVIDIA GeForce RTX 3060" }) == Gpu.Rtx
            && EasyRule.Detect(new[] { "NVIDIA GeForce GTX 1660" }) == Gpu.Gtx && EasyRule.Detect(new[] { "AMD Radeon RX 7800 XT" }) == Gpu.Amd && EasyRule.Detect(new[] { "Intel(R) Arc(TM) A770" }) == Gpu.Intel && EasyRule.Detect(new[] { "Microsoft Basic Display Adapter" }) == Gpu.Unknown);
        EasyFacts f = Facts(Gpu.Rtx40);
        Check("RTX 40: alles geht, MFG und Bild empfohlen", EasyRule.Items(f).All(x => x.Can) && Of(f, "mfg").Best && Of(f, "bild").Best && !Of(f, "fsr").Best);
        f = Facts(Gpu.Amd);
        Check("AMD: freie Mittel gehen, NVIDIA-Wege nicht", EasyRule.Items(f).All(x => x.Can == x.Free) && Of(f, "fsr").Best && Of(f, "mfg").Why.Contains("RTX 40"));
        f = Facts(Gpu.Rtx50);
        Check("RTX 50: kein MFG-Addon, aber DLSS 5", !Of(f, "mfg").Can && Of(f, "dlss5").Can && Of(f, "fsr").Best);
        f = Facts(Gpu.Rtx40); f.OnlyTwo = true;
        Check("nur 2x: keine falsche Empfehlung", EasyRule.Items(f).Count(x => x.Best) == 1 && Of(f, "anr").Note == "2x");
        f = Facts(Gpu.Rtx40); f.AntiCheat = "EasyAntiCheat"; f.PicOn = true;
        Check("Anti-Cheat sperrt alles, Ausschalten geht", EasyRule.Items(f).Where(x => !x.On).All(x => !x.Can) && Of(f, "bild").Can);
        f = Facts(Gpu.Rtx40); f.Is32 = true; Check("32-Bit: kein MFG", !Of(f, "mfg").Can);
        f = Facts(Gpu.Rtx40); f.MfgOn = true; f.Mult = "4x"; f.Dlss5On = true;
        Eq("Kurztext", "MFG 4x + DLSS 5", EasyRule.Short(EasyRule.Items(f)));
        f.PicOn = true; Eq("frei und NVIDIA getrennt", "Freie Variante: Bild  ·  NVIDIA: MFG 4x + DLSS 5", EasyRule.Split(EasyRule.Items(f))); f.PicOn = false;
        Check("fremdes DLSS 5 nicht abschaltbar", !Of(f, "dlss5").Can && Of(f, "dlss5").On);
        f.AltFg = "fsr"; f.AltWhy = "egal"; Check("Ersatz löst MFG ab", !Of(f, "mfg").On && Of(f, "fsr").On && Of(f, "fsr").Can);
        List<string> l = new List<string> { "Techniques=A@a.fx" };
        PresetEdit.SetPicture(l, true); PresetEdit.SetPicture(l, true); Check("Bild an: einmal und zuletzt", l[0] == "Techniques=A@a.fx,MFG_Bild@MFG_Bild.fx" && PresetEdit.PictureOn(l));
        PresetEdit.SetPicture(l, false); Check("Bild aus: Rest bleibt", l[0] == "Techniques=A@a.fx" && !PresetEdit.PictureOn(l));
        l = new List<string>(); PresetEdit.SetPicture(l, true); Check("leeres Preset", PresetEdit.PictureOn(l));
    }

    static void ModTests()
    {
        Console.WriteLine("Mods erkennen und Konflikte:");
        const string D = @"D:\GTAIV\", H = D + @"host64\";
        List<ModItem> gta = ModList.Merge(new[] {
            F(D + "dxgi.dll", 32, "ReShade", "ReShade mit MFG (Feeder, Probe, Menü)"), F(D + "d3d9.dll", 32, "DXVK", "Direct3D 9 Runtime"), F(D + "dinput8.dll", 32, "Ultimate ASI Loader", "ASI Loader"),
            F(D + "ScriptHook.dll", 32), F(D + "ScriptHookDotNet.asi", 32), F(D + @"plugins\GTAIV.EFLC.FusionFix.asi", 32), F(D + "ZolikaPatch.asi", 32), F(H + "renodx-dlss5.addon64", 64),
            F(D + "xinput1_3.dll", 32, "Microsoft DirectX for Windows", "", "Microsoft Corporation"), F(D + "bink2w32.dll", 32) });
        Eq("GTA IV: alle Mods, nichts vom Spiel", "reshade,dxvk,renodx,asiloader,scripthook,asi:gtaiv.eflc.fusionfix.asi,asi:scripthookdotnet.asi,asi:zolikapatch.asi", Keys(gta));
        Eq("ReShade mit MFG am Namen erkannt", "ReShade+", gta[0].Short);
        Eq("GTA IV: Helfer mit 64-Bit ist kein Konflikt", 0, ModList.Conflicts(gta, 32, false).Count);
        // Rest von Autopilot: 64-Bit-dxgi.dll im 32-Bit-Spiel
        List<ModWarning> w = ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 64, "RTXMFG") }), 32, false);
        Check("64-Bit-Datei im 32-Bit-Spiel gemeldet", w.Count == 1 && w[0].Keys[0] == "rtxmfg" && w[0].Text.Contains("64-Bit-Datei"));
        Eq("abgeschaltet: keine Warnung", 0, ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 64, "RTXMFG", "", "", true) }), 32, false).Count);
        Eq("ReShade doppelt", 1, ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 64, "ReShade"), F(D + "d3d11.dll", 64, "ReShade") }), 64, false).Count);
        Eq("ReShade mit falscher Bitbreite zählt nicht als doppelt", 1, ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 32, "ReShade"), F(D + "dinput8.dll", 64, "ReShade") }), 32, false).Count);
        Eq("ReShade über OptiScaler ist nicht doppelt", 0, ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 64, "OptiScaler"), F(D + "ReShade64.dll", 64, "ReShade") }), 64, false).Count);
        Eq("Ein ReShade an, eines aus ist nicht doppelt", 0, ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 64, "ReShade"), F(D + "d3d11.dll", 64, "ReShade", "", "", true) }), 64, false).Count);
        Eq("dgVoodoo als d3d9 mit eigenem DXVK-dxgi erlaubt", 0, ModList.Conflicts(ModList.Merge(new[] { F(D + "d3d9.dll", 32, "dgVoodoo"), F(D + "dxgi.dll", 32, "DXVK") }), 32, false).Count);
        // Echter Ordner von GTA IV (29.12.2026): unser ReShade über DXVK, dazu ein ungenutztes ReShade32.dll
        List<ModItem> real = ModList.Merge(new[] { F(D + "ReShade32.dll", 32, "ReShade"), F(D + "mfg-reshade32.dll", 32, "ReShade", "ReShade mit MFG"), F(D + "d3d9.dll", 32, "DXVK"), F(D + "dinput8.dll", 32, "Ultimate-ASI-Loader-Win32"), F(D + "xlive.dll", 32),
            F(D + "ZMenuIV.asi", 32), F(D + "ScriptHook.dll", 32), F(D + "ScriptHookHook.dll", 32) });
        Eq("GTA IV wie beim Nutzer", "reshade,dxvk,asiloader,scripthook,xlive,asi:zmenuiv.asi", Keys(real));
        Eq("GTA IV wie beim Nutzer: kein Fehlalarm", 0, ModList.Conflicts(real, 32, false).Count);
        real.First(m => m.Key == "asiloader").State = ModState.Off;
        Eq("ASI-Loader aus: Hinweis", 1, ModList.Conflicts(real, 32, false).Count);
        Eq("DLSS 5 doppelt", 1, ModList.Conflicts(ModList.Merge(new[] { F(D + "dxgi.dll", 64, "OptiScaler"), F(D + "renodx-dlss5.addon64", 64) }), 64, true).Count);
        Eq("abgeschaltete Datei erkannt", "asi:x.asi-", Keys(ModList.Merge(new[] { F(D + "x.asi", 32, "", "", "", true) })));
        Eq("Windows- und Treiberdateien sind keine Mods", "", Keys(ModList.Merge(new[] { F(D + "d3d11.dll", 64, "Microsoft® Windows® Operating System", "", "Microsoft Corporation"), F(D + "dbghelp.dll", 64), F(D + "vorbisfile.dll", 32, "Ogg Vorbis") })));
        Eq("Unbekannte Proxy-DLL wird genannt", "Unbekannter Mod (version.dll)", ModList.Merge(new[] { F(D + "version.dll", 64) })[0].Name);
    }

    static void MirrorTests()
    {
        Console.WriteLine("Zweite Ablage:");
        const string R = "Wer/Tool", A = "https://api.github.com/repos/Wer/Tool/releases";
        Eq("Liste", "liste", MirrorRule.Wants(A + "?per_page=100", R)); Eq("neueste", "neueste", MirrorRule.Wants(A + "/latest", R)); Eq("ein Release", "tag:quellen", MirrorRule.Wants(A + "/tags/quellen", R));
        Eq("Bausteinliste", "bausteine", MirrorRule.Wants("https://raw.githubusercontent.com/Wer/Tool/main/bausteine.json", R)); Eq("Datei", "datei:v3.70/x y.exe", MirrorRule.Wants("https://github.com/Wer/Tool/releases/download/v3.70/x%20y.exe", R));
        Check("fremde Projekte nie", MirrorRule.Wants("https://api.github.com/repos/Wer/Tool2/releases/latest", R) == null && MirrorRule.Wants("https://api.github.com/repos/a/b/releases/latest", R) == null && MirrorRule.Wants(A, "") == null);
        Eq("Reihen", "v|mfg-reshade|mfg-dxvk|mfg-reserve|feeder|quellen|mfg-optiscaler", string.Join("|", new[] { "v3.70", "mfg-reshade-v6.9.1-r8", "mfg-dxvk-v3.2.1-r2", "mfg-reserve-r1", "feeder-v2.0.0-r5", "quellen", "mfg-optiscaler-v0.9.5-r1" }.Select(t => MirrorRule.Family(t)).ToArray()));
        string dig = "sha256:" + new string('a', 64);
        string j = "{\"format\":1,\"bausteine\":\"{}\",\"releases\":[{\"tag_name\":\"v3.69\",\"published_at\":\"2026-12-31T10:00:00Z\",\"prerelease\":false,\"assets\":[{\"name\":\"T.exe\",\"digest\":\"" + dig + "\",\"browser_download_url\":\"v3.69/T.exe\"}]},"
            + "{\"tag_name\":\"feeder-v2-r5\",\"published_at\":\"2026-12-20T10:00:00Z\",\"prerelease\":true,\"assets\":[{\"name\":\"f.zip\",\"digest\":\"\",\"browser_download_url\":\"https://x.y/f.zip\"}]}]}";
        Check("NAS: Pfad aus relativer Adresse", MirrorRule.Answer(j, "neueste", @"\\NAS\b\ablage\", "").Contains(@"\\\\NAS\\b\\ablage\\v3.69\\T.exe"));
        Check("Web: Adresse ergänzt", MirrorRule.Answer(j, "tag:v3.69", "https://m.de/a/", "").Contains("https://m.de/a/v3.69/T.exe"));
        Check("ohne Prüfsumme nicht verwendbar", MirrorRule.Answer(j, "tag:feeder-v2-r5", "https://m.de/a/", "").Contains("sha256:fehlt"));
        Check("unbekanntes Release", MirrorRule.Answer(j, "tag:v1", "https://m.de/a/", "") == null);
        string seen = MirrorRule.Seen("", MirrorRule.Releases(MirrorRule.Js().DeserializeObject("[{\"tag_name\":\"v3.70\",\"published_at\":\"2026-12-31T12:00:00Z\"},{\"tag_name\":\"feeder-v2-r5\",\"published_at\":\"2026-12-20T10:00:00Z\"}]")));
        string f = MirrorRule.Answer(j, "liste", "https://m.de/a/", seen);
        Check("veraltete Ablage dreht nichts zurück", !f.Contains("v3.69") && f.Contains("feeder-v2-r5") && MirrorRule.Answer(j, "neueste", "https://m.de/a/", seen) == null);
        bool no = false; try { MirrorRule.Answer(j.Replace("v3.69/T.exe", "../T.exe"), "liste", "https://m.de/a/", ""); } catch { no = true; } Check("Ausbruch aus dem Ordner abgelehnt", no);
        Eq("Projektseite", "https://codeberg.org/wer/tool/raw/branch/ablage/", MirrorRule.Address(" https://codeberg.org/wer/tool.git "));
        Eq("Ordner im Web", "https://m.de/a/", MirrorRule.Address("https://m.de/a/ablage.json")); Eq("leer", "", MirrorRule.Address(" "));
        no = false; try { MirrorRule.Address("C:\\x"); } catch { no = true; } Check("keine Webadresse abgelehnt", no);
    }

    static void RollbackTests()
    {
        Console.WriteLine("Rückweg nach einem Update:");
        const string B = "MFG 4x + DLSS 5 lief";
        Eq("alles lief", "", RollbackRule.Lost(B, true, true, false, false, 600));
        Eq("DLSS 5 fehlt", "DLSS 5 lief nicht", RollbackRule.Lost(B, true, false, false, false, 600));
        Eq("DLSS 5 selbst ausgeschaltet: kein Angebot", "", RollbackRule.Lost(B, true, false, true, false, 600));
        Eq("nur kurz im Menü: kein Angebot", "", RollbackRule.Lost(B, false, false, false, false, 40));
        Eq("Absturz zählt immer", "das Spiel ist abgestürzt", RollbackRule.Lost(B, false, false, false, true, 5));
        Eq("lief vorher nicht: kein Angebot", "", RollbackRule.Lost("MFG 2x lief", true, false, false, false, 600));
        Eq("von Hand gemerkt: nur bei Absturz", "", RollbackRule.Lost("von Hand gemerkt", false, false, false, false, 600));
        Dictionary<string, string> d = RollbackRule.Read("renodx@renodx-dlss5-v10.8.0;mfg@");
        Check("Festhalten: lesen und schreiben", d.Count == 2 && d["renodx"] == "renodx-dlss5-v10.8.0" && RollbackRule.Write(d) == "renodx@renodx-dlss5-v10.8.0;mfg@" && RollbackRule.Read("").Count == 0);
    }

    static void CatalogTests(string file)
    {
        Console.WriteLine("Bausteinliste:");
        List<string> bad = new List<string>();
        CatalogData built = CatalogData.BuiltIn(), repo = CatalogData.Parse(File.ReadAllText(file), bad);
        Eq("Liste im Repo ohne Fehler", 0, bad.Count);
        Eq("Liste im Repo kennt alle Bausteine", "", string.Join(",", built.Parts.Keys.Where(k => repo.Part(k) == null || repo.Part(k).Repo.Length == 0).ToArray()));
        Eq("Shader-Speicher von RDR in der Liste", 1, repo.Shaders.Count);
        CatalogData own = CatalogData.Parse("{\"bausteine\":{\"feeder\":{\"quelle\":\"neu/feeder\"},\"mfg\":{\"fassung\":\"v3\"}}}", bad);
        CatalogData all = built.With(repo).With(own);
        Check("eigene Angabe geht vor, Rest bleibt", all.Part("feeder").Repo == "neu/feeder" && all.Part("mfg").Repo == built.Part("mfg").Repo && all.Part("mfg").Pin == "v3" && all.Part("bridge").Repo == built.Part("bridge").Repo && all.Shaders.Count == 1);
        CatalogEntry e = new CatalogEntry { Repo = "a/b" };
        e.Avoid.Add("v5");
        Eq("zurückgezogene Fassung übersprungen", "v4", CatalogData.Choose(new[] { "v5", "v4", "v3" }, e));
        e.Pin = "v3";
        Eq("feste Fassung", "v3", CatalogData.Choose(new[] { "v5", "v4", "v3" }, e));
        Eq("feste Fassung fehlt: nichts anderes nehmen", null, CatalogData.Choose(new[] { "v5" }, e));
        bad.Clear();
        CatalogData evil = CatalogData.Parse("{\"bausteine\":{\"mfg\":{\"quelle\":\"https://x.y/z\"},\"opti\":{\"quelle\":\"a/../b\"}},\"shaderspeicher\":[{\"exe\":\"a.exe\",\"ordner\":\"C:\\\\Windows\",\"dateien\":\"*.cache\"},{\"exe\":\"a.exe\",\"ordner\":\"%APPDATA%\\\\..\\\\Documents\",\"dateien\":\"*.cache\"},{\"exe\":\"a.exe\",\"ordner\":\"%APPDATA%\\\\Spiel\",\"dateien\":\"*.*\"},{\"exe\":\"a.exe\",\"ordner\":\"%APPDATA%\",\"dateien\":\"*.cache\"}]}", bad);
        Check("unzulässige Quellen und Ordner werden ausgelassen", bad.Count == 6 && evil.Shaders.Count == 0 && evil.Part("mfg").Repo == "");
        bool thrown = false; try { CatalogData.Parse("{\"format\":2}", bad); } catch { thrown = true; }
        bool thrown2 = false; try { CatalogData.Parse("<html>", bad); } catch { thrown2 = true; }
        Check("zu neuer oder unlesbarer Aufbau wird abgelehnt", thrown && thrown2);
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        dir = args.Length > 0 ? args[0] : Path.Combine("tests", "fixtures");
        Console.WriteLine("Fixtures: " + Path.GetFullPath(dir));

        Console.WriteLine("Übersetzungsfehler (ReShade.log):");
        Dictionary<string, List<string>> e = LogParse.CompileErrors(F("cod4_reshade_cached.log"));
        Eq("CoD4 aus Cache: keine Fehler", 0, e.Count);
        Check("CoD4 aus Cache: Feed in ~0,01 s", LogParse.CompileSeconds(F("cod4_reshade_cached.log"), "DLSS5_Feed.fx") < 1 && LogParse.CompileSeconds(F("cod4_reshade_cached.log"), "DLSS5_Feed.fx") >= 0);

        e = LogParse.CompileErrors(F("cod4_reshade_oom.log"));
        Check("Speicherfehler: DLSS5_Feed.fx erkannt", e.ContainsKey("DLSS5_Feed.fx"));
        Check("Speicherfehler: als out of memory gemeldet", e.ContainsKey("DLSS5_Feed.fx") && e["DLSS5_Feed.fx"].Contains(LogParse.OutOfMemory));
        Check("Speicherfehler: Lumenite nicht betroffen", !e.ContainsKey("lumenite_Kernel.fx"));

        e = LogParse.CompileErrors(F("cod4_reshade_oom_then_ok.log"));
        Eq("Erst Fehler, dann 152 s erfolgreich: zählt als übersetzt", 0, e.Count);
        Check("152-s-Übersetzung gemessen", Math.Abs(LogParse.CompileSeconds(F("cod4_reshade_oom_then_ok.log"), "DLSS5_Feed.fx") - 152.672) < 0.01);

        e = LogParse.CompileErrors(F("header_missing.log"));
        Check("Fehlender ReShade.fxh-Header erkannt", e.ContainsKey("DLSS5_Feed.fx") && e["DLSS5_Feed.fx"].Any(x => x.Contains("X1507")));

        string crash = F("rdr_crash.log"), feedCrash = F("rdr_feed_crash.log");
        Eq("RDR-Absturz: Modul erkannt", "sl.dlss_g.dll", LogParse.CrashModule(crash));
        Eq("Sauber beendet ist kein Absturz", "", LogParse.CrashModule("[session] v10 pid=1\n[first-chance] v10 at=a.dll+0x1\n[exit] v10 process-exit"));
        Check("RDR-Absturz: Ursache erkannt", LogParse.FeederTookNgx(feedCrash, "result=-1 (failed) 0xBAD0000B: the GAME's own NGX feature did not start, so") && !LogParse.FeederTookNgx(F("rdr_feed_native.log"), "the GAME's own NGX feature did not start"));
        Check("Vorabfrage „NotImplemented“ ist kein Fehler", LogParse.FeedErrors(feedCrash).Count == 0);
        string rdr = F("rdr_feed_native.log");
        Check("RDR: eigenes DLSS erkannt", LogParse.NativeDlss(rdr) && LogParse.OwnBuild(rdr) == "r3" && LogParse.FeedErrors(rdr).Count == 0);
        Check("CoD4: kein eigenes DLSS", !LogParse.NativeDlss(F("cod4_feed_vulkan.log")));
        Check("MFG: fehlendes XeSS ist kein Fehler", !LogParse.MfgFailed("[MFG Unlock] mfgunlock: xmx failed: libxess_fg.dll not found") && LogParse.MfgFailed("Failed to load add-on renodx-mfgunlock.addon64 with error code 126"));
        string vk = F("cod4_feed_vulkan.log");
        Eq("Vulkan-Lauf ohne Fehlalarm", "", string.Join("|", LogParse.FeedErrors(vk).ToArray()));
        Eq("Fassung des eigenen Builds", "r3", LogParse.OwnBuild(vk));
        Check("Echte Fehlercodes zählen weiter", LogParse.FeedErrors("a evaluate -> 0xBAD00012\nb device removed 0x887A0005\nc copy failed\nd color import=0x1C2FA878").Count == 3);
        Check("Noch am Übersetzen erkannt (4 min ohne Ergebnis)", LogParse.CompilePending(F("cod4_reshade_compiling.log"), "DLSS5_Feed.fx"));
        Check("Fertig übersetzt: nicht mehr ausstehend", !LogParse.CompilePending(F("cod4_reshade_cached.log"), "DLSS5_Feed.fx"));
        Check("Fehlgeschlagen: nicht mehr ausstehend", !LogParse.CompilePending(F("cod4_reshade_oom.log"), "DLSS5_Feed.fx"));

        string cd = @"H:\Spiele\Call of Duty 4", rl = "13:28 | INFO  | Initializing crosire's ReShade version '6.9.0.2242' (32-bit) loaded from '{0}' into 'H:\\Spiele\\Call of Duty 4\\iw3sp.exe' (0x1) ...\r\n";
        Eq("Fremdes ReShade aus Windows erkannt", @"C:\x\dlss5-autopilot\reshade-vulkan\ReShade32.dll", LogParse.ForeignReShade(string.Format(rl, @"C:\x\dlss5-autopilot\reshade-vulkan\ReShade32.dll"), cd));
        Check("Eigenes ReShade im Spielordner ist nicht fremd", LogParse.ForeignReShade(string.Format(rl, cd + @"\mfg-reshade32.dll"), cd) == null);

        Console.WriteLine("RenoDX im Helfer (host64\\ReShade.log):");
        NrVerdict v = LogParse.Verdict(F("cod4_host64_reshade_engaged.log"));
        Check("Verdikt gefunden", v != null);
        if (v != null)
        {
            Check("Letzter Stand ENGAGED (Zeilen mit stage=- nicht übersehen)", v.Engaged, v.State + "/" + v.Stage);
            Eq("1713 Berechnungen", 1713, v.Evals);
            Eq("FPS mit DLSS 5", 71, v.FpsWith);
            Eq("FPS ohne DLSS 5", 160, v.FpsWithout);
        }
        v = LogParse.Verdict(F("host64_not_engaged_only.log"));
        Check("Nur NOT_ENGAGED: nicht aktiv", v != null && !v.Engaged && v.Stage == "injected" && v.Evals == 0);
        Check("Kein Verdikt in leerem Text", LogParse.Verdict("") == null);
        Check("Custom Runtime akzeptiert", LogParse.CustomRuntimeAccepted(F("cod4_host64_reshade_engaged.log")));

        Console.WriteLine("Helfer-Log (dlss5-feed-host.log):");
        Check("Neural-Feature aktiv erkannt", LogParse.NeuralActive(F("cod4_host_neural_active.log")));
        Eq("Keine echten Fehlerzeilen (Signatur-Rauschen gefiltert)", 0, LogParse.HostErrors(F("cod4_host_neural_active.log")).Count);

        Console.WriteLine("Feeder (dlss5-feed.cfg / dlss5-feed.log):");
        Eq("CoD4-cfg: Modus Inert (0)", 0, LogParse.FeedMode(F("cod4_feed_inert.cfg")));
        Eq("Modus voll (2), mit Leerzeichen", 2, LogParse.FeedMode(F("feed_full.cfg")));
        Eq("Modus Transporttest (1)", 1, LogParse.FeedMode(F("feed_test.cfg")));
        Eq("Modus fehlt -> -1", -1, LogParse.FeedMode("enabled=1"));
        Eq("cfg-Wert cast_key", "118", LogParse.CfgValue(F("cod4_feed_inert.cfg"), "cast_key"));

        DateTime end = new DateTime(2026, 12, 17, 0, 2, 37);
        DateTime start = LogParse.FeedStart(F("cod4_feed_inert.log"), end);
        Eq("Spielstart aus Feed-Log", new DateTime(2026, 12, 17, 0, 0, 18), start);
        Eq("Spielstart über Mitternacht", new DateTime(2026, 12, 16, 23, 59, 50), LogParse.FeedStart("23:59:50.100  attached.\n", new DateTime(2026, 12, 17, 0, 5, 0)));
        Check("Helfer-Log von 23:34 ist ALT für Lauf ab 00:00", LogParse.HostStale(new DateTime(2026, 12, 16, 23, 34, 45), start, end));
        Check("Helfer-Log von 00:01 ist aktuell", !LogParse.HostStale(new DateTime(2026, 12, 17, 0, 1, 30), start, end));

        Check("cfg mit Leerzeichen erkannt (Feeder ignoriert solche Zeilen)", LogParse.CfgHasIgnoredLines(F("cod4_feed_spaces.cfg")));
        List<string> c = F("cod4_feed_spaces.cfg").Replace("\r", "").Split('\n').ToList();
        LogParse.CfgSet(c, new Dictionary<string, string> { { "preset", "5" }, { "host_window", "3" } });
        string ct = string.Join("\n", c.ToArray());
        Check("cfg danach ohne Leerzeichen", !LogParse.CfgHasIgnoredLines(ct) && c.Contains("preset=5") && c.Contains("host_window=3") && c.Contains("mode=2") && c.Contains("cast_key=119"), ct);
        Eq("cfg: kein Schlüssel doppelt", 1, c.Count(x => x.StartsWith("host_window=")));
        Eq("Tiefe auf 1 gelöscht = üblich", 0, LogParse.DepthDirection(5000, 3));
        Eq("Tiefe auf 0 gelöscht = umgekehrt", 1, LogParse.DepthDirection(10, 4000));
        Eq("Gemischt = unklar", -1, LogParse.DepthDirection(3000, 2000));

        Console.WriteLine("Add-ons:");
        Check("MFG Probe geladen", LogParse.AddonLoaded(F("cod4_reshade_cached.log"), "MFG Probe"));
        foreach (string f in new[] { "cod4_reshade_cached.log", "cod4_reshade_oom.log" })
            Check("Statuspfad der Probe gilt nicht als MFG-Addon (" + f + ")", !F(f).Split('\n').Any(LogParse.IsMfgLine));
        Check("Echtes MFG-Addon erkannt", LogParse.IsMfgLine(@"12:00:00:000 [ 1] | INFO  | Loading add-on from 'D:\Spiel\renodx-mfgunlock.addon64' ..."));
        Check("Feeder geladen", LogParse.AddonLoaded(F("cod4_reshade_cached.log"), "DLSS 5 Feed"));

        Console.WriteLine("ReShade-Preset (echtes CoD4-Preset, Restore stand vor Feed):");
        List<string> p = F("cod4_preset_restore_first.ini").Replace("\r", "").Split('\n').ToList();
        int before = p.Count(x => x.Contains("RESTORE_") || x.Contains("VALIDATE_"));
        Check("Falsche Reihenfolge erkannt", PresetEdit.RestoreBeforeFeed(p));
        Eq("Feeder-Technik ist nicht Restore", "DLSS5_Feed@DLSS5_Feed.fx", PresetEdit.FeedTechnique(p));
        PresetEdit.Configure(p, PresetEdit.BuiltIn, "Lumenite_Kernel@lumenite_Kernel.fx");
        Check("SetToggle findet die Technik", PresetEdit.SetToggle(p, "118,0,0,0"));
        Eq("Reihenfolge Feed, Restore; Lumenite aus", "DLSS5_Feed@DLSS5_Feed.fx,DLSS5_Feed_Restore@DLSS5_Feed.fx", PresetEdit.Get(p, "Techniques"));
        Eq("Provider 5", 5, PresetEdit.Provider(p));
        Eq("F7 schaltet Feed", "118,0,0,0", PresetEdit.Get(p, "KeyDLSS5_Feed@DLSS5_Feed.fx"));
        Eq("F7 schaltet Restore mit", "118,0,0,0", PresetEdit.Get(p, "KeyDLSS5_Feed_Restore@DLSS5_Feed.fx"));
        Eq("Effekt-Einstellungen unverändert", before, p.Count(x => x.Contains("RESTORE_") || x.Contains("VALIDATE_")));
        PresetEdit.Configure(p, PresetEdit.Lumenite, "Lumenite_Kernel@lumenite_Kernel.fx");
        Eq("Zurück auf Lumenite", "Lumenite_Kernel@lumenite_Kernel.fx,DLSS5_Feed@DLSS5_Feed.fx,DLSS5_Feed_Restore@DLSS5_Feed.fx", PresetEdit.Get(p, "Techniques"));
        PresetEdit.SetRestore(p, false);
        Eq("Restore aus", "Lumenite_Kernel@lumenite_Kernel.fx,DLSS5_Feed@DLSS5_Feed.fx", PresetEdit.Get(p, "Techniques"));
        Check("Eigener Feeder-Build erkannt", PresetEdit.OwnShader("uniform bool DLSS5_OUTPUT_LATE") && !PresetEdit.OwnShader("DLSS5_MV_PROVIDER == 5") && !PresetEdit.OwnShader(null));
        Check("ReShade mit MFG erkannt", PresetEdit.IsBundleDescription("ReShade mit MFG (inoffizieller Build, MFG Unlock Manager) 32-Bit") && !PresetEdit.IsBundleDescription("crosire's ReShade post-processing injector for 32-bit") && !PresetEdit.IsBundleDescription(null));
        Check("Restore-Taste entfernt, Feed-Taste bleibt", PresetEdit.Get(p, "KeyDLSS5_Feed_Restore@DLSS5_Feed.fx") == null && PresetEdit.Get(p, "KeyDLSS5_Feed@DLSS5_Feed.fx") == "118,0,0,0");
        List<string> empty = new List<string>();
        PresetEdit.Configure(empty, PresetEdit.BuiltIn, "x@x.fx");
        Eq("Leeres Preset: Feed aktiv", "DLSS5_Feed@DLSS5_Feed.fx", PresetEdit.Get(empty, "Techniques"));
        // GTA IV nach DLSS5 Autopilot: Die Angabe steht zusätzlich beim Effekt und hat dort Vorrang
        List<string> gta = new List<string> { "PreprocessorDefinitions=DLSS5_MV_PROVIDER=3", "Techniques=Lumenite_Kernel@lumenite_Kernel.fx,DLSS5_Feed@DLSS5_Feed.fx", "", "[DLSS5_Feed.fx]", "CAMERA_EXACT=1", "PreprocessorDefinitions=DLSS5_MV_PROVIDER=3,X=1", "MV_SNAP=0" };
        Check("GTA IV: Lumenite an ist kein Fehler", !PresetEdit.NoMotion(gta));
        PresetEdit.Configure(gta, PresetEdit.BuiltIn, "Lumenite_Kernel@lumenite_Kernel.fx");
        Eq("GTA IV: Provider 5 gilt wirklich", 5, PresetEdit.Provider(gta));
        Eq("GTA IV: Angabe beim Effekt entfernt, andere bleibt", "PreprocessorDefinitions=X=1", gta.Skip(gta.IndexOf("[DLSS5_Feed.fx]")).First(x => x.StartsWith("Pre")));
        gta[gta.IndexOf("PreprocessorDefinitions=X=1")] = "PreprocessorDefinitions=DLSS5_MV_PROVIDER=3";
        Check("GTA IV: fehlende Bewegungserkennung erkannt", PresetEdit.NoMotion(gta));
        PresetEdit.Define(empty, "RESHADE_DEPTH_INPUT_IS_REVERSED", "0");
        Eq("Tiefenrichtung neben Provider", 5, PresetEdit.Provider(empty));

        Console.WriteLine("Begleitprogramme, abgefangene Fehler, doppelte Einträge:");
        Check("Starter und Absturzmelder sind nicht das Spiel", LogParse.Companion(@"F:\x\PlayRDR.exe", @"F:\x\RDR.exe") && LogParse.Companion(@"F:\x\RDRMessage.exe", @"F:\x\RDR.exe"));
        Check("Zweite Spiel-EXE bleibt ein Spiel", !LogParse.Companion("iw3mp.exe", "iw3sp.exe") && !LogParse.Companion("RDR.exe", "RDR.exe"));
        Check("GTA IV: Unterordner des Steam-Eintrags erkannt", LogParse.Inside(@"D:\S\Grand Theft Auto IV\GTAIV\", @"d:\s\Grand Theft Auto IV") && !LogParse.Inside(@"D:\S\Grand Theft Auto IV", @"D:\S\Grand Theft Auto"));
        string cf = "MFG: caught access violation at KERNELBASE.dll+0x1234, reading 0x10, thread 4432. The game goes on. Called from: ntdll.dll+0x1 < renodx-mfgunlock.addon64+0x5555 < KERNEL32.dll+0x14f80\nMFG: caught access violation at mfg-renotest.dll+0x1060, writing 0x10, thread 1. The game goes on. Called from: ";
        Eq("Verursacher statt Windows-Modul", "renodx-mfgunlock.addon64+0x5555|mfg-renotest.dll+0x1060", string.Join("|", LogParse.CaughtFaults(cf).ToArray()));
        Check("Fehlerzeile zählt nicht als MFG-Addon-Zeile", !LogParse.IsMfgLine(cf.Split('\n')[0]) && LogParse.IsMfgLine("[MFG Unlock] mfgunlock: x"));
        Check("dgVoodoo-Speicherangabe gelesen", LogParse.Megabytes("4096") == 4096 && LogParse.Megabytes(" 1GB ") == 1024 && LogParse.Megabytes("auto") == 0 && LogParse.Megabytes(null) == 0);
        Check("Vermutung des Helfers ist kein Fehler", LogParse.HostGuess("18:09:52.977  [host] WARNING: renodx-dlss5 v4.6 with NVIDIA driver 621.47 is a combination measured to fail. The neural evaluate faults inside"));

        int su, sr;
        Check("Gespeicherte Shader: letzte Zeile zählt", LogParse.SavedShaders("MFG: saved shaders of the game so far: 2 reused, 1 refused by the driver\nMFG: saved shaders of the game so far: 5 reused, 2290 refused by the driver", out su, out sr) && su == 5 && sr == 2290 && !LogParse.SavedShaders("", out su, out sr));
        Console.WriteLine("Frame Generation ohne Addon:");
        Eq("Spiel mit DLSS-FG und Streamline 2", "dlssg", AltFgRule.Input(true, 2, true));
        Eq("altes Streamline: über den Upscaler", "upscaler", AltFgRule.Input(true, 1, true));
        Eq("ohne DLSS-FG: über den Upscaler", "upscaler", AltFgRule.Input(false, 0, true));
        Check("ohne DLSS gar nicht", AltFgRule.Input(false, 0, false) == null);
        Check("DX12 oder unbekannt geht", AltFgRule.Why(false, "DX12", false, false, false, "dlssg") == null && AltFgRule.Why(false, "DX11/DX12", false, false, false, "dlssg") == null && AltFgRule.Why(false, "?", false, false, false, "dlssg") == null);
        Check("Vulkan, 32-Bit, Anti-Cheat, Feeder, fremdes OptiScaler nicht", AltFgRule.Why(false, "Vulkan", false, false, false, "dlssg") != null && AltFgRule.Why(true, "DX12", false, false, false, "dlssg") != null
            && AltFgRule.Why(false, "DX12", true, false, false, "dlssg") != null && AltFgRule.Why(false, "DX12", false, true, false, "dlssg") != null && AltFgRule.Why(false, "DX12", false, false, true, "dlssg") != null);
        Check("ANR: DX12, Vulkan oder unbekannt geht", AltFgRule.WhyAnr(false, "DX12", false, false, true, false) == null && AltFgRule.WhyAnr(false, "Vulkan", false, false, true, false) == null && AltFgRule.WhyAnr(false, "?", false, false, true, false) == null);
        Check("ANR: ohne DLSS-FG, 32-Bit, DX11, Anti-Cheat, Feeder, fremde Datei nicht", AltFgRule.WhyAnr(false, "DX12", false, false, false, false) != null && AltFgRule.WhyAnr(true, "DX12", false, false, true, false) != null && AltFgRule.WhyAnr(false, "DX11", false, false, true, false) != null
            && AltFgRule.WhyAnr(false, "DX12", true, false, true, false) != null && AltFgRule.WhyAnr(false, "DX12", false, true, true, false) != null && AltFgRule.WhyAnr(false, "DX12", false, false, true, true) != null);
        DateTime ein = new DateTime(2027, 1, 1, 12, 0, 0);
        Check("ANR: geladen, nicht geladen, noch nicht gespielt", AltFgRule.Seen(ein, ein.AddHours(1), ein.AddHours(1)) == 1 && AltFgRule.Seen(ein, ein.AddHours(1), DateTime.MinValue) == -1 && AltFgRule.Seen(ein, ein.AddHours(1), ein.AddHours(-1)) == -1
            && AltFgRule.Seen(ein, ein.AddHours(-1), DateTime.MinValue) == 0);
        Check("ANR: gemerkter Stand", AltFgRule.Unpack(AltFgRule.Pack("anr", false, true, new[] { "", "", "", "" }))[2] == "1");
        ModItem nv = ModList.Identify(new ModFile { Path = @"C:\S\_nvngx.dll", Company = "NVIDIA Corporation" }), ap = ModList.Identify(new ModFile { Path = @"C:\S\_nvngx.dll", Company = "Apex Compute" });
        Check("ANR erkannt, NVIDIAs eigene Datei nicht", nv == null && ap != null && ap.Key == "anr");
        string[] up = AltFgRule.Unpack(AltFgRule.Pack("fsr", true, false, new[] { "auto", "nofg", "false", "dlss" }));
        Check("gemerkter Stand übersteht Speichern", up != null && up[1] == "1" && up[2] == "0" && up[4] == "nofg" && up[6] == "dlss" && AltFgRule.Unpack("quatsch") == null);
        MirrorTests();
        List<string> pic = new List<string> { "Techniques=MFG_Bild@MFG_Bild.fx,Andere@a.fx", "TechniqueSorting=MFG_Bild@MFG_Bild.fx,Andere@a.fx" };
        PresetEdit.Configure(pic, PresetEdit.BuiltIn, "x@x.fx");
        Check("Bildverbesserung bleibt an und läuft nach DLSS 5", PresetEdit.Items(pic, "Techniques").Last() == "MFG_Bild@MFG_Bild.fx" && PresetEdit.Items(pic, "TechniqueSorting").Last() == "MFG_Bild@MFG_Bild.fx" && PresetEdit.Items(pic, "Techniques").Count == 3);
        EasyTests();
        RollbackTests();
        ModTests();
        CatalogTests(args.Length > 1 ? args[1] : "bausteine.json");
        Console.WriteLine();
        Console.WriteLine(passed + " bestanden, " + failed + " fehlgeschlagen.");
        return failed == 0 ? 0 : 1;
    }
}
