using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ZebroY.Core
{
    public static class Util
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        // ---------- Хеши ----------
        public static string Hex(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2", Inv));
            return sb.ToString();
        }

        public static string Sha1Hex(byte[] data)
        {
            using (SHA1 sha = SHA1.Create()) return Hex(sha.ComputeHash(data));
        }

        public static string Sha1Hex(string text)
        {
            return Sha1Hex(Encoding.UTF8.GetBytes(text));
        }

        public static string Sha1File(string path)
        {
            using (SHA1 sha = SHA1.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                return Hex(sha.ComputeHash(fs));
            }
        }

        public static string Md5Hex(byte[] data)
        {
            using (MD5 md5 = MD5.Create()) return Hex(md5.ComputeHash(data));
        }

        // ---------- UUID ----------
        /// <summary>Офлайн-UUID как в vanilla: UUID v3 от строки "OfflinePlayer:&lt;ник&gt;", 32 hex-символа без дефисов.</summary>
        public static string OfflineUuid(string name)
        {
            byte[] hash;
            using (MD5 md5 = MD5.Create()) hash = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
            hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
            hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
            return Hex(hash);
        }

        public static string DashUuid(string hex32)
        {
            if (string.IsNullOrEmpty(hex32)) return "";
            string h = hex32.Replace("-", "");
            if (h.Length != 32) return hex32;
            return h.Substring(0, 8) + "-" + h.Substring(8, 4) + "-" + h.Substring(12, 4) + "-" + h.Substring(16, 4) + "-" + h.Substring(20, 12);
        }

        public static string RandomHex(int bytes)
        {
            byte[] b = new byte[bytes];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Hex(b);
        }

        // ---------- Аргументы командной строки ----------
        /// <summary>Корректное экранирование аргумента для Windows (CommandLineToArgvW).</summary>
        public static string QuoteArg(string a)
        {
            if (a == null) a = "";
            bool need = a.Length == 0;
            for (int i = 0; i < a.Length && !need; i++)
            {
                char c = a[i];
                if (c == ' ' || c == '\t' || c == '"' || c == '\n' || c == '\v') need = true;
            }
            if (!need) return a;
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int bs = 0;
            for (int i = 0; i < a.Length; i++)
            {
                char c = a[i];
                if (c == '\\') { bs++; }
                else if (c == '"') { sb.Append('\\', bs * 2 + 1); sb.Append('"'); bs = 0; }
                else { if (bs > 0) { sb.Append('\\', bs); bs = 0; } sb.Append(c); }
            }
            if (bs > 0) sb.Append('\\', bs * 2);
            sb.Append('"');
            return sb.ToString();
        }

        /// <summary>Разбивает строку аргументов на токены (учитывает двойные кавычки).</summary>
        public static List<string> SplitArgs(string s)
        {
            List<string> res = new List<string>();
            if (string.IsNullOrEmpty(s)) return res;
            StringBuilder cur = new StringBuilder();
            bool inQuotes = false, has = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') { inQuotes = !inQuotes; has = true; }
                else if (char.IsWhiteSpace(c) && !inQuotes)
                {
                    if (has || cur.Length > 0) { res.Add(cur.ToString()); cur.Length = 0; has = false; }
                }
                else { cur.Append(c); has = true; }
            }
            if (has || cur.Length > 0) res.Add(cur.ToString());
            return res;
        }

        // ---------- Версии ----------
        /// <summary>Сравнение версий вида "10.0.19045" / "10.0.17134". Возвращает -1, 0 или 1.</summary>
        public static int CompareVersions(string a, string b)
        {
            string[] pa = (a ?? "0").Split('.');
            string[] pb = (b ?? "0").Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                long va = 0, vb = 0;
                if (i < pa.Length) long.TryParse(pa[i], NumberStyles.Integer, Inv, out va);
                if (i < pb.Length) long.TryParse(pb[i], NumberStyles.Integer, Inv, out vb);
                if (va < vb) return -1;
                if (va > vb) return 1;
            }
            return 0;
        }

        // ---------- Форматирование ----------
        public static string HumanSize(long bytes)
        {
            if (bytes < 1024) return bytes + " Б";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0", Ru) + " КБ";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0", Ru) + " МБ";
            double gb = mb / 1024.0;
            return gb.ToString("0.00", Ru) + " ГБ";
        }

        public static string FormatDate(DateTime utc)
        {
            return utc.ToLocalTime().ToString("dd.MM.yyyy", Ru);
        }

        public static string FormatTime(DateTime local)
        {
            return local.ToString("HH:mm:ss", Ru);
        }

        // ---------- Окружение ----------
        [StructLayout(LayoutKind.Sequential)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static long TotalRamBytes()
        {
            try
            {
                MEMORYSTATUSEX m = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(m)) return (long)m.ullTotalPhys;
            }
            catch { }
            return 8L * 1024 * 1024 * 1024;
        }

        public static int TotalRamMb()
        {
            return (int)(TotalRamBytes() / (1024 * 1024));
        }

        public static bool IsArm64()
        {
            string a = (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "") + " " + (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? "");
            return a.IndexOf("ARM64", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool Is32BitOs()
        {
            if (Util.IsArm64()) return false;
            string a = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432");
            if (string.IsNullOrEmpty(a)) a = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "";
            return a.IndexOf("86", StringComparison.Ordinal) >= 0 && a.IndexOf("64", StringComparison.Ordinal) < 0;
        }

        /// <summary>Имя ОС в терминах правил Mojang: windows / linux / osx.</summary>
        public static string OsName()
        {
            return "windows";
        }

        /// <summary>Архитектура для правил Mojang: x86_64 / arm64 / x86.</summary>
        public static string OsArch()
        {
            if (IsArm64()) return "arm64";
            return Is32BitOs() ? "x86" : "x86_64";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OSVERSIONINFOEXW
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        private static extern int RtlGetVersion(ref OSVERSIONINFOEXW info);

        private static string _osVersion;

        /// <summary>Реальная версия Windows (без влияния манифеста совместимости).</summary>
        public static string OsVersion()
        {
            if (_osVersion != null) return _osVersion;
            try
            {
                OSVERSIONINFOEXW info = new OSVERSIONINFOEXW();
                info.dwOSVersionInfoSize = Marshal.SizeOf(typeof(OSVERSIONINFOEXW));
                if (RtlGetVersion(ref info) == 0 && info.dwMajorVersion > 0)
                {
                    _osVersion = info.dwMajorVersion + "." + info.dwMinorVersion + "." + info.dwBuildNumber;
                    return _osVersion;
                }
            }
            catch { }
            Version v = Environment.OSVersion.Version;
            _osVersion = v.Major + "." + v.Minor + "." + v.Build;
            return _osVersion;
        }

        public static string RuntimePlatform()
        {
            if (IsArm64()) return "windows-arm64";
            return Is32BitOs() ? "windows-x86" : "windows-x64";
        }

        // ---------- Файловая система ----------
        public static void EnsureDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        }

        public static bool FileExistsWithSize(string path, long size)
        {
            try
            {
                if (!File.Exists(path)) return false;
                if (size <= 0) return true;
                return new FileInfo(path).Length == size;
            }
            catch { return false; }
        }

        public static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        public static void SafeMove(string src, string dst, bool overwrite)
        {
            EnsureDir(Path.GetDirectoryName(dst));
            if (File.Exists(dst))
            {
                if (!overwrite) { TryDelete(src); return; }
                File.Delete(dst);
            }
            File.Move(src, dst);
        }

        // ---------- Процессы и ссылки ----------
        public static void OpenFolder(string path)
        {
            try
            {
                EnsureDir(path);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            }
            catch { }
        }

        public static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        // ---------- DPAPI ----------
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(plain);
                byte[] enc = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(enc);
            }
            catch { return ""; }
        }

        public static string Unprotect(string encBase64)
        {
            if (string.IsNullOrEmpty(encBase64)) return "";
            try
            {
                byte[] enc = Convert.FromBase64String(encBase64);
                byte[] data = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }

        // ---------- Никнейм ----------
        public static bool IsValidNickname(string nick)
        {
            if (string.IsNullOrEmpty(nick)) return false;
            if (nick.Length < 3 || nick.Length > 16) return false;
            for (int i = 0; i < nick.Length; i++)
            {
                char c = nick[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }
            return true;
        }
    }
}
