// MFG Unlock Manager – „4-GB-Modus“ (Large Address Aware) für 32-Bit-Spiele
// Setzt nur ein Bit im PE-Kopf der EXE (IMAGE_FILE_LARGE_ADDRESS_AWARE): das Spiel darf dann auf 64-Bit-Windows 4 statt 2 GB Adressraum nutzen.
// Vorher wird die Original-EXE als .mfgbak gesichert; Ausschalten stellt sie wieder her.
using System;
using System.IO;

namespace MFGUnlockManager
{
    static class Laa
    {
        const ushort Flag = 0x0020;

        static int CharOffset(byte[] head)
        {
            if (head.Length < 0x40 || head[0] != (byte)'M' || head[1] != (byte)'Z') return -1;
            int pe = BitConverter.ToInt32(head, 0x3c);
            if (pe <= 0 || pe + 24 > head.Length || head[pe] != (byte)'P' || head[pe + 1] != (byte)'E') return -1;
            if (BitConverter.ToUInt16(head, pe + 4) != 0x14c) return -1;   // nur 32-Bit x86
            return pe + 22;
        }

        static byte[] Head(string exe)
        {
            using (FileStream fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] b = new byte[Math.Min(4096, (int)fs.Length)];
                fs.Read(b, 0, b.Length);
                return b;
            }
        }

        public static bool Applicable(string exe) { try { return exe != null && File.Exists(exe) && CharOffset(Head(exe)) > 0; } catch { return false; } }

        public static bool IsOn(string exe)
        {
            try { byte[] h = Head(exe); int o = CharOffset(h); return o > 0 && (BitConverter.ToUInt16(h, o) & Flag) != 0; }
            catch { return false; }
        }

        public static bool ByTool(string exe) { return exe != null && File.Exists(exe + Util.BackupExt) && IsOn(exe); }

        public static void Enable(string exe, Action<string> log)
        {
            byte[] h = Head(exe);
            int o = CharOffset(h);
            if (o < 0) throw new Exception("Keine 32-Bit-EXE – der 4-GB-Modus ist nur für 32-Bit-Spiele.");
            if (IsOn(exe)) { log(Path.GetFileName(exe) + " nutzt bereits 4 GB."); return; }
            string bak = exe + Util.BackupExt;
            if (!File.Exists(bak)) File.Copy(exe, bak);
            ushort ch = (ushort)(BitConverter.ToUInt16(h, o) | Flag);
            using (FileStream fs = new FileStream(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                fs.Seek(o, SeekOrigin.Begin);
                fs.Write(BitConverter.GetBytes(ch), 0, 2);
            }
            log("✓ 4-GB-Modus für " + Path.GetFileName(exe) + " an (Original gesichert als " + Path.GetFileName(bak) + ").");
        }

        public static void Disable(string exe, Action<string> log)
        {
            string bak = exe + Util.BackupExt;
            if (File.Exists(bak))
            {
                File.Copy(bak, exe, true);
                File.Delete(bak);
                log("4-GB-Modus aus – Original-" + Path.GetFileName(exe) + " wiederhergestellt.");
                return;
            }
            byte[] h = Head(exe);
            int o = CharOffset(h);
            if (o < 0) return;
            ushort ch = (ushort)(BitConverter.ToUInt16(h, o) & ~Flag);
            using (FileStream fs = new FileStream(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                fs.Seek(o, SeekOrigin.Begin);
                fs.Write(BitConverter.GetBytes(ch), 0, 2);
            }
            log("4-GB-Modus für " + Path.GetFileName(exe) + " aus.");
        }
    }
}
