using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    /// <summary>Найденная сборка (папка инстанса, .mrpack, zip-архив или .minecraft).</summary>
    public class PackSource
    {
        public string Name = "";
        public string Launcher = "";
        public string Kind = "folder"; // folder | mrpack | curseforge | multimc_zip | zip
        public string Path = "";
        public string McVersion = "";
        public string Loader = "";        // fabric | forge | quilt | neoforge | "" (ванилла/неизвестно)
        public string LoaderVersion = "";
        public int Mods, ResourcePacks, Shaders, Configs, ListedFiles;
        public long Bytes;
        public string Detail = "";
        public bool IsFile;

        public string VersionText()
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(McVersion)) parts.Add("Minecraft " + McVersion);
            if (!string.IsNullOrEmpty(Loader))
            {
                string l = Loader;
                if (l == "fabric") l = "Fabric";
                else if (l == "forge") l = "Forge";
                else if (l == "quilt") l = "Quilt";
                else if (l == "neoforge") l = "NeoForge";
                if (!string.IsNullOrEmpty(LoaderVersion)) l += " " + LoaderVersion;
                parts.Add(l);
            }
            return string.Join("  •  ", parts.ToArray());
        }
    }

    public class PackImportResult
    {
        public string Name = "";
        public string SourceKind = "", SourcePath = "", Launcher = "";
        public string McVersion = "", Loader = "", LoaderVersion = "";
        public int Mods, ResourcePacks, Shaders, Configs;
        public int Downloaded, Copied, Skipped;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>Запись об импортированной сборке (хранится в %APPDATA%\ZebroYLauncher\packs.json).</summary>
    public class ImportedPackRecord
    {
        public string Id = "";
        public string Name = "";
        public string SourceKind = "", SourcePath = "", Launcher = "";
        public string McVersion = "", Loader = "", LoaderVersion = "";
        public int Mods, ResourcePacks, Shaders, Configs;
        public string WarningsText = "";
        public DateTime ImportedUtc;
        public List<PackItem> Items = new List<PackItem>(); // содержимое своей сборки (SourceKind == "own")
    }

    /// <summary>
    /// Импорт сборок из других лаунчеров: .mrpack (Modrinth), zip CurseForge, MultiMC/Prism (папка или zip),
    /// а также обычные папки .minecraft / инстансов (TLauncher и т.п.).
    /// </summary>
    public static class Modpacks
    {
        public static string RegistryPath { get { return Path.Combine(Settings.DataDir, "packs.json"); } }

        // ================== Вспомогательные ==================
        public static string Plural(int n, string one, string few, string many)
        {
            int n10 = n % 10, n100 = n % 100;
            if (n10 == 1 && n100 != 11) return one;
            if (n10 >= 2 && n10 <= 4 && (n100 < 10 || n100 >= 20)) return few;
            return many;
        }

        private static bool IsLetterOrDigit(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        /// <summary>Безопасный относительный путь (только вперёд, без .. и абсолютных путей).</summary>
        public static string SafeRel(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string p = path.Replace('\\', '/').Trim();
            while (p.StartsWith("./", StringComparison.Ordinal)) p = p.Substring(2);
            p = p.TrimStart('/');
            if (p.Length == 0) return null;
            if (p.IndexOf(':') >= 0) return null;
            string[] segs = p.Split('/');
            List<string> ok = new List<string>();
            for (int i = 0; i < segs.Length; i++)
            {
                string s = segs[i];
                if (s.Length == 0 || s == ".") continue;
                if (s == "..") return null;
                ok.Add(s);
            }
            if (ok.Count == 0) return null;
            return string.Join("/", ok.ToArray());
        }

        /// <summary>Тип содержимого по относительному пути внутри папки игры: mod | resourcepack | shader | config | null.</summary>
        public static string Classify(string rel)
        {
            string p = SafeRel(rel);
            if (p == null) return null;
            int slash = p.IndexOf('/');
            if (slash <= 0 || slash >= p.Length - 1) return null;
            string top = p.Substring(0, slash).ToLowerInvariant();
            if (top == "mods") return "mod";
            if (top == "resourcepacks") return "resourcepack";
            if (top == "shaderpacks") return "shader";
            if (top == "config") return "config";
            return null;
        }

        private static string PluralKind(string kind, int n)
        {
            if (kind == "resourcepack") return n + " " + Plural(n, "ресурспак", "ресурспака", "ресурспаков");
            if (kind == "shader") return n + " " + Plural(n, "шейдер", "шейдера", "шейдеров");
            if (kind == "config") return n + " " + Plural(n, "конфиг", "конфига", "конфигов");
            return n + " " + Plural(n, "мод", "мода", "модов");
        }

        public static string BuildDetail(PackSource p)
        {
            List<string> parts = new List<string>();
            if (p.Mods > 0) parts.Add(PluralKind("mod", p.Mods));
            if (p.ResourcePacks > 0) parts.Add(PluralKind("resourcepack", p.ResourcePacks));
            if (p.Shaders > 0) parts.Add(PluralKind("shader", p.Shaders));
            if (p.Configs > 0) parts.Add(PluralKind("config", p.Configs));
            if (p.ListedFiles > 0) parts.Add("к загрузке: " + p.ListedFiles);
            if (p.Bytes > 0) parts.Add(Util.HumanSize(p.Bytes));
            return string.Join("  •  ", parts.ToArray());
        }

        private static string LoaderDisplay(string loader, string version)
        {
            if (string.IsNullOrEmpty(loader)) return "";
            string l = loader;
            if (l == "fabric") l = "Fabric";
            else if (l == "forge") l = "Forge";
            else if (l == "quilt") l = "Quilt";
            else if (l == "neoforge") l = "NeoForge";
            if (!string.IsNullOrEmpty(version)) l += " " + version;
            return l;
        }

        // ================== Чтение zip ==================
        private static ZipArchiveEntry FindEntry(ZipArchive zip, string name)
        {
            for (int i = 0; i < zip.Entries.Count; i++)
            {
                ZipArchiveEntry e = zip.Entries[i];
                string n = e.FullName.Replace('\\', '/').TrimStart('/');
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return e;
            }
            return null;
        }

        private static string ReadEntryText(ZipArchive zip, string name)
        {
            try
            {
                ZipArchiveEntry e = FindEntry(zip, name);
                if (e == null)
                {
                    string root = CommonZipRoot(zip);
                    if (root.Length > 0) e = FindEntry(zip, root + name);
                }
                if (e == null) return null;
                using (StreamReader sr = new StreamReader(e.Open(), Encoding.UTF8, true))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        /// <summary>Если все файлы архива лежат внутри одной общей папки (например, «MyPack/…») — возвращает её префикс с «/».</summary>
        private static string CommonZipRoot(ZipArchive zip)
        {
            string root = null;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (IsDirEntry(e)) continue;
                string n = e.FullName.Replace('\\', '/').TrimStart('/');
                int slash = n.IndexOf('/');
                if (slash <= 0) return "";
                string first = n.Substring(0, slash);
                if (root == null) root = first;
                else if (!string.Equals(root, first, StringComparison.OrdinalIgnoreCase)) return "";
            }
            if (string.IsNullOrEmpty(root)) return "";
            string low = root.ToLowerInvariant();
            if (low == "mods" || low == "resourcepacks" || low == "shaderpacks" || low == "config"
                || low == "overrides" || low == "client-overrides" || low == ".minecraft" || low == "minecraft")
                return "";
            return root + "/";
        }

        private static bool IsDirEntry(ZipArchiveEntry e)
        {
            return e.FullName.EndsWith("/", StringComparison.Ordinal) || e.FullName.EndsWith("\\", StringComparison.Ordinal);
        }

        // ================== Разбор манифестов ==================
        private static void ApplyDependencies(Dictionary<string, object> deps, PackSource p)
        {
            if (deps == null) return;
            string mc = Json.GetStr(deps, "minecraft", "");
            if (!string.IsNullOrEmpty(mc)) p.McVersion = mc;
            string fl = Json.GetStr(deps, "fabric-loader", "");
            string fo = Json.GetStr(deps, "forge", "");
            string qu = Json.GetStr(deps, "quilt-loader", "");
            string nf = Json.GetStr(deps, "neoforge", "");
            if (!string.IsNullOrEmpty(fl)) { p.Loader = "fabric"; p.LoaderVersion = fl; }
            else if (!string.IsNullOrEmpty(qu)) { p.Loader = "quilt"; p.LoaderVersion = qu; }
            else if (!string.IsNullOrEmpty(nf)) { p.Loader = "neoforge"; p.LoaderVersion = nf; }
            else if (!string.IsNullOrEmpty(fo)) { p.Loader = "forge"; p.LoaderVersion = fo; }
        }

        private static void ApplyDependenciesResult(Dictionary<string, object> deps, PackImportResult res)
        {
            if (deps == null) return;
            string mc = Json.GetStr(deps, "minecraft", "");
            if (!string.IsNullOrEmpty(mc)) res.McVersion = mc;
            string fl = Json.GetStr(deps, "fabric-loader", "");
            string fo = Json.GetStr(deps, "forge", "");
            string qu = Json.GetStr(deps, "quilt-loader", "");
            string nf = Json.GetStr(deps, "neoforge", "");
            if (!string.IsNullOrEmpty(fl)) { res.Loader = "fabric"; res.LoaderVersion = fl; }
            else if (!string.IsNullOrEmpty(qu)) { res.Loader = "quilt"; res.LoaderVersion = qu; }
            else if (!string.IsNullOrEmpty(nf)) { res.Loader = "neoforge"; res.LoaderVersion = nf; }
            else if (!string.IsNullOrEmpty(fo)) { res.Loader = "forge"; res.LoaderVersion = fo; }
        }

        private static string NormalizeLoaderName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string s = id.Trim().ToLowerInvariant();
            if (s.StartsWith("fabric")) return "fabric";
            if (s.StartsWith("quilt")) return "quilt";
            if (s.StartsWith("neoforge")) return "neoforge";
            if (s.StartsWith("forge")) return "forge";
            return s;
        }

        private static string LoaderVersionFromId(string id, string loader)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(loader)) return "";
            string s = id.Trim();
            if (s.Length > loader.Length && s[loader.Length] == '-') return s.Substring(loader.Length + 1);
            return "";
        }

        /// <summary>Разбор modrinth.index.json (mrpack).</summary>
        public static void ParseMrpackIndex(string json, PackSource p)
        {
            Dictionary<string, object> d = Json.ParseObject(json);
            if (d == null) return;
            string name = Json.GetStr(d, "name", "");
            if (!string.IsNullOrEmpty(name)) p.Name = name;
            ApplyDependencies(Json.GetObj(d, "dependencies"), p);
            object[] files = Json.GetArr(d, "files");
            if (files != null)
            {
                long bytes = 0;
                int cfg = 0, listed = 0;
                Dictionary<string, bool> mods = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, bool> rp = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, bool> sh = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (object o in files)
                {
                    Dictionary<string, object> f = o as Dictionary<string, object>;
                    if (f == null) continue;
                    Dictionary<string, object> env = Json.GetObj(f, "env");
                    if (env != null && string.Equals(Json.GetStr(env, "client", ""), "unsupported", StringComparison.OrdinalIgnoreCase)) continue;
                    string path = SafeRel(Json.GetStr(f, "path", ""));
                    if (path == null) continue;
                    string kind = Classify(path);
                    if (kind == null) continue;
                    listed++;
                    bytes += Json.GetLong(f, "fileSize", 0);
                    if (kind == "config") { cfg++; continue; }
                    string top = TopOf(path);
                    if (kind == "mod") mods[top] = true;
                    else if (kind == "resourcepack") rp[top] = true;
                    else if (kind == "shader") sh[top] = true;
                }
                p.Mods = mods.Count; p.ResourcePacks = rp.Count; p.Shaders = sh.Count; p.Configs = cfg; p.ListedFiles = listed;
                p.Bytes = bytes;
            }
        }

        private static void ParseMultiMcManifest(string mmcJson, PackSource p)
        {
            Dictionary<string, object> d = Json.ParseObject(mmcJson ?? "");
            if (d == null) return;
            object[] comps = Json.GetArr(d, "components");
            if (comps == null) return;
            foreach (object o in comps)
            {
                Dictionary<string, object> c = o as Dictionary<string, object>;
                if (c == null) continue;
                string uid = Json.GetStr(c, "uid", "");
                string ver = Json.GetStr(c, "version", "");
                if (string.Equals(uid, "net.minecraft", StringComparison.OrdinalIgnoreCase)) p.McVersion = ver;
                else if (string.Equals(uid, "net.fabricmc.fabric-loader", StringComparison.OrdinalIgnoreCase)) { p.Loader = "fabric"; p.LoaderVersion = ver; }
                else if (string.Equals(uid, "org.quiltmc.quilt-loader", StringComparison.OrdinalIgnoreCase)) { p.Loader = "quilt"; p.LoaderVersion = ver; }
                else if (string.Equals(uid, "net.minecraftforge", StringComparison.OrdinalIgnoreCase)) { p.Loader = "forge"; p.LoaderVersion = ver; }
                else if (string.Equals(uid, "net.neoforged", StringComparison.OrdinalIgnoreCase)) { p.Loader = "neoforge"; p.LoaderVersion = ver; }
            }
        }

        private static string ParseInstanceCfgName(string cfg)
        {
            if (string.IsNullOrEmpty(cfg)) return "";
            string[] lines = cfg.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                string l = line.Trim();
                if (l.StartsWith("name=", StringComparison.OrdinalIgnoreCase)) return l.Substring(5).Trim();
            }
            return "";
        }

        // ================== Описание источников ==================
        private static long DirSize(string dir)
        {
            long total = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        private static int CountFilesRecursive(string dir)
        {
            try { return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length; }
            catch { return 0; }
        }

        private static int CountTopEntries(string dir)
        {
            if (!Directory.Exists(dir)) return 0;
            int n = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(f);
                    if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                    if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    n++;
                }
                foreach (string d in Directory.GetDirectories(dir))
                {
                    string name = Path.GetFileName(d);
                    if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                    n++;
                }
            }
            catch { }
            return n;
        }

        private static long TopEntriesBytes(string dir, bool recursive)
        {
            long total = 0;
            if (!Directory.Exists(dir)) return 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
                foreach (string d in Directory.GetDirectories(dir))
                {
                    total += DirSize(d);
                }
            }
            catch { }
            return total;
        }

        private static bool HasPackContent(string root)
        {
            if (!Directory.Exists(root)) return false;
            if (CountTopEntries(Path.Combine(root, "mods")) > 0) return true;
            if (CountTopEntries(Path.Combine(root, "resourcepacks")) > 0) return true;
            if (CountTopEntries(Path.Combine(root, "shaderpacks")) > 0) return true;
            if (CountFilesRecursive(Path.Combine(root, "config")) > 0) return true;
            return false;
        }

        private static string ContentRootOf(string dir)
        {
            if (Directory.Exists(Path.Combine(dir, "minecraft")) &&
                (HasPackContent(Path.Combine(dir, "minecraft")) || File.Exists(Path.Combine(dir, "mmc-pack.json")) || File.Exists(Path.Combine(dir, "instance.cfg"))))
                return Path.Combine(dir, "minecraft");
            if (Directory.Exists(Path.Combine(dir, ".minecraft")))
                return Path.Combine(dir, ".minecraft");
            if (Directory.Exists(Path.Combine(dir, "minecraft")) && HasPackContent(Path.Combine(dir, "minecraft")))
                return Path.Combine(dir, "minecraft");
            return dir;
        }

        private static void FillFolderContent(PackSource p, string root)
        {
            p.Mods = CountTopEntries(Path.Combine(root, "mods"));
            p.ResourcePacks = CountTopEntries(Path.Combine(root, "resourcepacks"));
            p.Shaders = CountTopEntries(Path.Combine(root, "shaderpacks"));
            p.Configs = CountFilesRecursive(Path.Combine(root, "config"));
            p.Bytes = TopEntriesBytes(Path.Combine(root, "mods"), false)
                + TopEntriesBytes(Path.Combine(root, "resourcepacks"), true)
                + TopEntriesBytes(Path.Combine(root, "shaderpacks"), true)
                + DirSize(Path.Combine(root, "config"));
        }

        /// <summary>Описывает папку инстанса (MultiMC/Prism/Modrinth/TLauncher/.minecraft). Возвращает null, если контента нет.</summary>
        public static PackSource DescribeFolder(string dir, string launcher, string kind)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string full = Path.GetFullPath(dir);
            string root = ContentRootOf(full);
            PackSource p = new PackSource();
            p.Path = full;
            p.Launcher = string.IsNullOrEmpty(launcher) ? "Папка" : launcher;
            p.Kind = string.IsNullOrEmpty(kind) ? "folder" : kind;
            p.IsFile = false;
            p.Name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(p.Name)) p.Name = full;

            string mmc = Path.Combine(full, "mmc-pack.json");
            if (File.Exists(mmc))
            {
                try { ParseMultiMcManifest(File.ReadAllText(mmc), p); } catch { }
            }
            string cfg = Path.Combine(full, "instance.cfg");
            if (File.Exists(cfg))
            {
                try
                {
                    string nm = ParseInstanceCfgName(File.ReadAllText(cfg));
                    if (!string.IsNullOrEmpty(nm)) p.Name = nm;
                }
                catch { }
            }
            string prof = Path.Combine(full, "profile.json");
            if (File.Exists(prof))
            {
                try
                {
                    Dictionary<string, object> pd = Json.ParseObject(File.ReadAllText(prof));
                    string nm = Json.GetStr(pd, "name", "");
                    if (!string.IsNullOrEmpty(nm)) p.Name = nm;
                }
                catch { }
            }
            FillFolderContent(p, root);
            if (p.Mods == 0 && p.ResourcePacks == 0 && p.Shaders == 0 && p.Configs == 0) return null;
            p.Detail = BuildDetail(p);
            return p;
        }

        /// <summary>Описывает .mrpack или .zip (CurseForge / MultiMC / обычный архив).</summary>
        public static PackSource DescribeFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) throw new Exception("Файл сборки не найден.");
            string full = Path.GetFullPath(filePath);
            string ext = Path.GetExtension(full).ToLowerInvariant();
            if (ext != ".mrpack" && ext != ".zip") throw new Exception("Поддерживаются файлы .mrpack и .zip, а также папки сборок.");
            using (ZipArchive zip = ZipFile.OpenRead(full))
            {
                string mrJson = ReadEntryText(zip, "modrinth.index.json");
                if (mrJson != null)
                {
                    PackSource p = new PackSource();
                    p.Path = full; p.Kind = "mrpack"; p.Launcher = "Modrinth (.mrpack)"; p.IsFile = true;
                    p.Name = Path.GetFileNameWithoutExtension(full);
                    ParseMrpackIndex(mrJson, p);
                    CountMrpackOverrides(zip, p);
                    p.Detail = BuildDetail(p);
                    return p;
                }
                string cfJson = ReadEntryText(zip, "manifest.json");
                if (cfJson != null)
                {
                    Dictionary<string, object> d = Json.ParseObject(cfJson);
                    Dictionary<string, object> mc = Json.GetObj(d, "minecraft");
                    if (d != null && mc != null)
                    {
                        PackSource p = new PackSource();
                        p.Path = full; p.Kind = "curseforge"; p.Launcher = "CurseForge"; p.IsFile = true;
                        p.Name = Json.GetStr(d, "name", Path.GetFileNameWithoutExtension(full));
                        p.McVersion = Json.GetStr(mc, "version", "");
                        object[] ml = Json.GetArr(mc, "modLoaders");
                        if (ml != null)
                        {
                            string bestId = null;
                            foreach (object o in ml)
                            {
                                Dictionary<string, object> m = o as Dictionary<string, object>;
                                if (m == null) continue;
                                string id = Json.GetStr(m, "id", "");
                                if (bestId == null || Json.GetBool(m, "primary", false)) bestId = id;
                                if (Json.GetBool(m, "primary", false)) break;
                            }
                            if (!string.IsNullOrEmpty(bestId))
                            {
                                p.Loader = NormalizeLoaderName(bestId);
                                p.LoaderVersion = LoaderVersionFromId(bestId, p.Loader);
                            }
                        }
                        object[] files = Json.GetArr(d, "files");
                        p.ListedFiles = files != null ? files.Length : 0;
                        string ov = Json.GetStr(d, "overrides", "overrides");
                        string ovp = SafeRel(ov);
                        if (string.IsNullOrEmpty(ovp)) ovp = "overrides";
                        string prefix = ovp + "/";
                        string cfRoot = CommonZipRoot(zip);
                        if (cfRoot.Length > 0) prefix = cfRoot + prefix;
                        Dictionary<string, bool> modsSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        Dictionary<string, bool> rpSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        Dictionary<string, bool> shSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        int cfgs = 0;
                        foreach (ZipArchiveEntry e in zip.Entries)
                        {
                            if (IsDirEntry(e)) continue;
                            string n = e.FullName.Replace('\\', '/').TrimStart('/');
                            if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                            string rel = SafeRel(n.Substring(prefix.Length));
                            if (rel == null) continue;
                            string kind = Classify(rel);
                            if (kind == null) continue;
                            if (kind == "config") { cfgs++; p.Bytes += e.Length; continue; }
                            string top = TopOf(rel);
                            if (kind == "mod") modsSeen[top] = true;
                            else if (kind == "resourcepack") rpSeen[top] = true;
                            else if (kind == "shader") shSeen[top] = true;
                            p.Bytes += e.Length;
                        }
                        p.Mods = modsSeen.Count; p.ResourcePacks = rpSeen.Count; p.Shaders = shSeen.Count; p.Configs = cfgs;
                        p.Detail = BuildDetail(p);
                        return p;
                    }
                }
                string mmcJson = ReadEntryText(zip, "mmc-pack.json");
                string instCfg = ReadEntryText(zip, "instance.cfg");
                if (mmcJson != null || instCfg != null)
                {
                    PackSource p = new PackSource();
                    p.Path = full; p.Kind = "multimc_zip"; p.Launcher = "MultiMC / Prism"; p.IsFile = true;
                    p.Name = Path.GetFileNameWithoutExtension(full);
                    string nm = ParseInstanceCfgName(instCfg);
                    if (!string.IsNullOrEmpty(nm)) p.Name = nm;
                    ParseMultiMcManifest(mmcJson, p);
                    string prefix = DetectZipPrefix(zip, true);
                    FillZipContent(zip, p, prefix, false);
                    if (p.Mods + p.ResourcePacks + p.Shaders + p.Configs == 0) return null;
                    p.Detail = BuildDetail(p);
                    return p;
                }
                // обычный архив с папками mods / resourcepacks / shaderpacks / config
                PackSource g = new PackSource();
                g.Path = full; g.Kind = "zip"; g.Launcher = "ZIP-архив"; g.IsFile = true;
                g.Name = Path.GetFileNameWithoutExtension(full);
                string gprefix = DetectZipPrefix(zip, false);
                FillZipContent(zip, g, gprefix, false);
                if (g.Mods + g.ResourcePacks + g.Shaders + g.Configs == 0)
                    throw new Exception("В архиве не найдено ни модов, ни ресурспаков, ни шейдеров, ни конфигов.");
                g.Detail = BuildDetail(g);
                return g;
            }
        }

        /// <summary>Ключ элемента внутри папки типа: «mods/a.jar» → «a.jar», «resourcepacks/MyRP/…» → «MyRP».</summary>
        private static string TopOf(string rel)
        {
            int slash = rel.IndexOf('/');
            if (slash < 0) return rel;
            string rest = rel.Substring(slash + 1);
            int slash2 = rest.IndexOf('/');
            return slash2 > 0 ? rest.Substring(0, slash2) : rest;
        }

        private static void CountMrpackOverrides(ZipArchive zip, PackSource p)
        {
            Dictionary<string, bool> modsSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> rpSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> shSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            int cfgs = p.Configs;
            string zroot = CommonZipRoot(zip);
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (IsDirEntry(e)) continue;
                string n = e.FullName.Replace('\\', '/').TrimStart('/');
                if (zroot.Length > 0)
                {
                    if (!n.StartsWith(zroot, StringComparison.OrdinalIgnoreCase)) continue;
                    n = n.Substring(zroot.Length);
                }
                string rel = null;
                if (n.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase)) rel = n.Substring(10);
                else if (n.StartsWith("client-overrides/", StringComparison.OrdinalIgnoreCase)) rel = n.Substring(17);
                if (rel == null) continue;
                rel = SafeRel(rel);
                if (rel == null) continue;
                string kind = Classify(rel);
                if (kind == null) continue;
                if (kind == "config") { cfgs++; p.Bytes += e.Length; continue; }
                string top = TopOf(rel);
                if (kind == "mod") modsSeen[top] = true;
                else if (kind == "resourcepack") rpSeen[top] = true;
                else if (kind == "shader") shSeen[top] = true;
                p.Bytes += e.Length;
            }
            p.Mods += modsSeen.Count;
            p.ResourcePacks += rpSeen.Count;
            p.Shaders += shSeen.Count;
            p.Configs = cfgs;
        }

        private static string DetectZipPrefix(ZipArchive zip, bool multimc)
        {
            string root = CommonZipRoot(zip);
            bool hasDotMc = false, hasMc = false;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (IsDirEntry(e)) continue;
                string n = e.FullName.Replace('\\', '/').TrimStart('/');
                if (root.Length > 0)
                {
                    if (!n.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    n = n.Substring(root.Length);
                }
                if (n.StartsWith(".minecraft/", StringComparison.OrdinalIgnoreCase)) hasDotMc = true;
                else if (n.StartsWith("minecraft/", StringComparison.OrdinalIgnoreCase)) hasMc = true;
            }
            if (hasDotMc) return root + ".minecraft/";
            if (hasMc) return root + "minecraft/";
            return root;
        }

        private static void FillZipContent(ZipArchive zip, PackSource p, string prefix, bool allowAll)
        {
            Dictionary<string, bool> modsSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> rpSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> shSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            int cfgs = 0;
            long bytes = 0;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (IsDirEntry(e)) continue;
                string n = e.FullName.Replace('\\', '/').TrimStart('/');
                if (prefix.Length > 0)
                {
                    if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    n = n.Substring(prefix.Length);
                }
                string rel = SafeRel(n);
                if (rel == null) continue;
                string kind = Classify(rel);
                if (kind == null)
                {
                    if (allowAll) bytes += e.Length;
                    continue;
                }
                if (kind == "config") { cfgs++; bytes += e.Length; continue; }
                string top = TopOf(rel);
                if (kind == "mod") modsSeen[top] = true;
                else if (kind == "resourcepack") rpSeen[top] = true;
                else if (kind == "shader") shSeen[top] = true;
                bytes += e.Length;
            }
            p.Mods = modsSeen.Count; p.ResourcePacks = rpSeen.Count; p.Shaders = shSeen.Count; p.Configs = cfgs; p.Bytes = bytes;
        }

        /// <summary>Описывает файл или папку, выбранные пользователем.</summary>
        public static PackSource DescribePath(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new Exception("Путь не выбран.");
            if (Directory.Exists(path))
            {
                PackSource p = DescribeFolder(path, "Папка", "folder");
                if (p == null) throw new Exception("В выбранной папке не найдено модов, ресурспаков, шейдеров или конфигов.");
                return p;
            }
            if (File.Exists(path)) return DescribeFile(path);
            throw new Exception("Файл или папка не найдены: " + path);
        }

        // ================== Поиск сборок на компьютере ==================
        public static List<PackSource> Scan(Settings s)
        {
            return Scan(s, null, null);
        }

        /// <summary>Ищет сборки в известных местах (appData/userProfile можно переопределить для тестов).</summary>
        public static List<PackSource> Scan(Settings s, string appData, string userProfile)
        {
            if (string.IsNullOrEmpty(appData)) appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(userProfile)) userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string gameDir = "";
            try { gameDir = Path.GetFullPath(s.EffectiveGameDir).TrimEnd('\\', '/'); } catch { }
            List<PackSource> list = new List<PackSource>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // .minecraft (TLauncher, официальный лаунчер и т.п.)
            TryAddFolder(list, seen, Path.Combine(appData, ".minecraft"), "TLauncher / .minecraft", "folder", gameDir);

            // PrismLauncher / MultiMC
            AddInstances(list, seen, Path.Combine(appData, "PrismLauncher", "instances"), "PrismLauncher", gameDir);
            AddInstances(list, seen, Path.Combine(appData, "MultiMC", "instances"), "MultiMC", gameDir);

            // Modrinth App
            AddInstances(list, seen, Path.Combine(appData, "ModrinthApp", "profiles"), "Modrinth App", gameDir);

            // CurseForge
            AddInstances(list, seen, Path.Combine(userProfile, "curseforge", "minecraft", "Instances"), "CurseForge", gameDir);

            // GDLauncher
            AddInstances(list, seen, Path.Combine(appData, "gdlauncher_next", "instances"), "GDLauncher", gameDir);
            AddInstances(list, seen, Path.Combine(appData, "gdlauncher", "instances"), "GDLauncher", gameDir);

            // TLauncher (некоторые сборки хранятся в отдельных папках)
            AddInstances(list, seen, Path.Combine(appData, ".tlauncher", "instances"), "TLauncher", gameDir);

            return list;
        }

        private static void AddInstances(List<PackSource> list, HashSet<string> seen, string dir, string launcher, string gameDir)
        {
            if (!Directory.Exists(dir)) return;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { return; }
            Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
            foreach (string sub in subs) TryAddFolder(list, seen, sub, launcher, "folder", gameDir);
        }

        private static void TryAddFolder(List<PackSource> list, HashSet<string> seen, string dir, string launcher, string kind, string gameDir)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                string full = Path.GetFullPath(dir).TrimEnd('\\', '/');
                if (gameDir.Length > 0 && string.Equals(full, gameDir, StringComparison.OrdinalIgnoreCase)) return;
                string root = ContentRootOf(full);
                string rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');
                if (gameDir.Length > 0 && string.Equals(rootFull, gameDir, StringComparison.OrdinalIgnoreCase)) return;
                if (!seen.Add(rootFull)) return;
                PackSource p = DescribeFolder(full, launcher, kind);
                if (p == null) return;
                // launcher для Modrinth App и т.п. мог не определиться по манифесту — проставим переданный
                if (!string.IsNullOrEmpty(launcher) && launcher != "Папка") p.Launcher = launcher;
                list.Add(p);
            }
            catch { }
        }

        // ================== Импорт ==================
        private static string GetFullDir(Settings s)
        {
            string gameDir = Path.GetFullPath(s.EffectiveGameDir);
            Util.EnsureDir(gameDir);
            return gameDir;
        }

        private static string NativeFolder(string path)
        {
            return path.Replace('/', Path.DirectorySeparatorChar);
        }

        private static bool SameFileContent(string a, string b)
        {
            try
            {
                FileInfo fa = new FileInfo(a), fb = new FileInfo(b);
                if (fa.Length != fb.Length) return false;
                return string.Equals(Util.Sha1File(a), Util.Sha1File(b), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static void CopyFileTracked(string src, string dest, List<string> copiedRel, string rel, PackImportResult res, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (File.Exists(dest) && SameFileContent(src, dest)) { res.Skipped++; copiedRel.Add(rel); return; }
            Util.EnsureDir(Path.GetDirectoryName(dest));
            File.Copy(src, dest, true);
            res.Copied++;
            copiedRel.Add(rel);
        }

        private static void ImportFolderContent(string root, string gameDir, List<string> copiedRel, PackImportResult res, CancellationToken ct, Action<string> status)
        {
            if (status != null) status("Копирование файлов сборки…");
            string[] folders = new string[] { "mods", "resourcepacks", "shaderpacks", "config" };
            foreach (string folder in folders)
            {
                string srcDir = Path.Combine(root, folder);
                if (!Directory.Exists(srcDir)) continue;
                if (folder == "config")
                {
                    foreach (string f in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
                    {
                        string sub = f.Substring(srcDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                        string rel = "config/" + sub;
                        CopyFileTracked(f, Path.Combine(gameDir, NativeFolder(rel)), copiedRel, rel, res, ct);
                    }
                }
                else
                {
                    foreach (string f in Directory.GetFiles(srcDir))
                    {
                        string name = Path.GetFileName(f);
                        string rel = folder + "/" + name;
                        CopyFileTracked(f, Path.Combine(gameDir, folder, name), copiedRel, rel, res, ct);
                    }
                    foreach (string d in Directory.GetDirectories(srcDir))
                    {
                        string top = Path.GetFileName(d);
                        foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                        {
                            string sub = f.Substring(d.Length).TrimStart('\\', '/').Replace('\\', '/');
                            string rel = folder + "/" + top + "/" + sub;
                            CopyFileTracked(f, Path.Combine(gameDir, NativeFolder(rel)), copiedRel, rel, res, ct);
                        }
                    }
                }
            }
        }

        private static void FillSummary(List<string> copiedRel, PackImportResult res, string gameDir)
        {
            Dictionary<string, bool> mods = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> rps = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> shs = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> cfgs = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (string rel in copiedRel)
            {
                string kind = Classify(rel);
                if (kind == null) continue;
                if (kind == "config") { cfgs[rel] = true; continue; }
                string top = TopOf(rel);
                if (kind == "mod") mods[top] = true;
                else if (kind == "resourcepack") rps[top] = true;
                else if (kind == "shader") shs[top] = true;
            }
            res.Mods = mods.Count; res.ResourcePacks = rps.Count; res.Shaders = shs.Count; res.Configs = cfgs.Count;
        }

        private static void RegisterPackMods(List<string> copiedRel, string gameDir, PackImportResult res)
        {
            Dictionary<string, string> entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string rel in copiedRel)
            {
                string kind = Classify(rel);
                if (kind == null || kind == "config") continue;
                string top = TopOf(rel);
                string key = kind + "|" + top;
                if (!entries.ContainsKey(key)) entries[key] = kind;
            }
            if (entries.Count == 0) return;
            List<ModInstallRecord> installed = Modrinth.LoadInstalled();
            DateTime now = DateTime.UtcNow;
            int added = 0;
            foreach (KeyValuePair<string, string> kv in entries)
            {
                string kind = kv.Value;
                string top = kv.Key.Substring(kind.Length + 1);
                string dirName = Modrinth.KindDirName(kind);
                // top — имя файла или папки внутри kind-директории (mods/, resourcepacks/, shaderpacks/)
                string path = Path.Combine(gameDir, dirName, top);
                bool isFile = File.Exists(path), isDir = Directory.Exists(path);
                if (!isFile && !isDir) continue;
                for (int i = installed.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(Modrinth.NormalizeKind(installed[i].Kind), kind, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(installed[i].FileName, top, StringComparison.OrdinalIgnoreCase))
                        installed.RemoveAt(i);
                }
                ModInstallRecord rec = new ModInstallRecord();
                rec.ProjectId = "pack:" + Util.Sha1Hex(kind + "|" + top.ToLowerInvariant()).Substring(0, 16);
                rec.VersionId = "";
                rec.Title = isFile ? Path.GetFileNameWithoutExtension(top) : top;
                rec.Slug = "";
                rec.VersionNumber = "";
                rec.Author = "Сборка: " + res.Name;
                rec.FileName = top;
                rec.IconUrl = "";
                rec.Description = "Импортировано из сборки «" + res.Name + "»" + (res.Launcher.Length > 0 ? " (" + res.Launcher + ")" : "");
                rec.Kind = kind;
                rec.Size = isFile ? new FileInfo(path).Length : DirSize(path);
                rec.Sha1 = isFile ? Util.Sha1File(path) : "";
                rec.InstalledUtc = now;
                installed.Add(rec);
                added++;
            }
            if (added > 0) Modrinth.SaveInstalled(installed);
        }

        private static void AddLoaderWarning(PackImportResult res)
        {
            if (res.Loader == "forge" || res.Loader == "quilt" || res.Loader == "neoforge")
            {
                string l = res.Loader == "forge" ? "Forge" : (res.Loader == "quilt" ? "Quilt" : "NeoForge");
                res.Warnings.Add("Сборка рассчитана на " + l + " — ZebroYLauncher запускает ваниллу и Fabric. Файлы перенесены, но для запуска может понадобиться Fabric-версия сборки.");
            }
        }

        /// <summary>Импортирует сборку в папку игры: копирует/скачивает файлы, регистрирует контент и запоминает сборку.</summary>
        public static async Task<PackImportResult> ImportAsync(PackSource src, Settings s, CancellationToken ct, Action<string> status,
            bool registerMods = true, bool registerPack = true)
        {
            if (src == null) throw new Exception("Сборка не выбрана.");
            string gameDir = GetFullDir(s);
            PackImportResult res = new PackImportResult();
            res.Name = string.IsNullOrEmpty(src.Name) ? Path.GetFileNameWithoutExtension(src.Path) : src.Name;
            res.SourceKind = src.Kind ?? "";
            res.SourcePath = src.Path ?? "";
            res.Launcher = src.Launcher ?? "";
            res.McVersion = src.McVersion ?? "";
            res.Loader = src.Loader ?? "";
            res.LoaderVersion = src.LoaderVersion ?? "";
            List<string> copiedRel = new List<string>();
            string kind = src.Kind ?? "folder";

            if (kind == "folder" || kind == "minecraft")
            {
                string full = Path.GetFullPath(src.Path);
                string root = Path.GetFullPath(Directory.Exists(full) ? ContentRootOf(full) : full).TrimEnd('\\', '/');
                if (string.Equals(root, gameDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Нельзя импортировать папку игры в саму себя — выберите папку другого лаунчера.");
                if (!Directory.Exists(root)) throw new Exception("Папка сборки не найдена: " + src.Path);
                ImportFolderContent(root, gameDir, copiedRel, res, ct, status);
                if (copiedRel.Count == 0) throw new Exception("В папке сборки не найдено модов, ресурспаков, шейдеров или конфигов.");
            }
            else if (kind == "mrpack")
            {
                await ImportMrpackAsync(src, gameDir, copiedRel, res, ct, status).ConfigureAwait(false);
            }
            else if (kind == "curseforge")
            {
                ImportCurseForgeZip(src, gameDir, copiedRel, res, ct, status);
            }
            else if (kind == "multimc_zip" || kind == "zip")
            {
                ImportContentZip(src, gameDir, copiedRel, res, ct, status, kind == "multimc_zip");
            }
            else
            {
                throw new Exception("Неизвестный тип сборки: " + kind);
            }

            FillSummary(copiedRel, res, gameDir);
            AddLoaderWarning(res);
            if (registerMods) RegisterPackMods(copiedRel, gameDir, res);
            if (registerPack) UpsertImportedRecord(res);
            return res;
        }

        private static async Task ImportMrpackAsync(PackSource src, string gameDir, List<string> copiedRel, PackImportResult res, CancellationToken ct, Action<string> status)
        {
            if (status != null) status("Чтение .mrpack…");
            using (ZipArchive zip = ZipFile.OpenRead(src.Path))
            {
                string json = ReadEntryText(zip, "modrinth.index.json");
                Dictionary<string, object> d = Json.ParseObject(json ?? "");
                if (d == null) throw new Exception("В .mrpack отсутствует корректный modrinth.index.json.");
                string name = Json.GetStr(d, "name", "");
                if (!string.IsNullOrEmpty(name)) res.Name = name;
                ApplyDependenciesResult(Json.GetObj(d, "dependencies"), res);

                // overrides и client-overrides (только известные папки игры, чтобы не затирать настройки/миры пользователя)
                string zroot = CommonZipRoot(zip);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (IsDirEntry(e)) continue;
                    string n = e.FullName.Replace('\\', '/').TrimStart('/');
                    if (zroot.Length > 0)
                    {
                        if (!n.StartsWith(zroot, StringComparison.OrdinalIgnoreCase)) continue;
                        n = n.Substring(zroot.Length);
                    }
                    string rel = null;
                    if (n.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase)) rel = n.Substring(10);
                    else if (n.StartsWith("client-overrides/", StringComparison.OrdinalIgnoreCase)) rel = n.Substring(17);
                    if (rel == null) continue;
                    rel = SafeRel(rel);
                    if (rel == null || Classify(rel) == null) continue;
                    ct.ThrowIfCancellationRequested();
                    string dest = Path.Combine(gameDir, NativeFolder(rel));
                    Util.EnsureDir(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    res.Copied++;
                    copiedRel.Add(rel);
                }

                // files из манифеста (скачивание)
                object[] files = Json.GetArr(d, "files");
                if (files != null)
                {
                    int idx = 0;
                    foreach (object o in files)
                    {
                        ct.ThrowIfCancellationRequested();
                        Dictionary<string, object> f = o as Dictionary<string, object>;
                        if (f == null) continue;
                        idx++;
                        Dictionary<string, object> env = Json.GetObj(f, "env");
                        if (env != null && string.Equals(Json.GetStr(env, "client", ""), "unsupported", StringComparison.OrdinalIgnoreCase)) continue;
                        string rel = SafeRel(Json.GetStr(f, "path", ""));
                        if (rel == null || Classify(rel) == null) continue;
                        object[] downloads = Json.GetArr(f, "downloads");
                        string url = null;
                        if (downloads != null && downloads.Length > 0) url = downloads[0] as string;
                        if (string.IsNullOrEmpty(url)) continue;
                        string sha1 = "";
                        Dictionary<string, object> hashes = Json.GetObj(f, "hashes");
                        if (hashes != null) sha1 = Json.GetStr(hashes, "sha1", "");
                        long size = Json.GetLong(f, "fileSize", 0);
                        string dest = Path.Combine(gameDir, NativeFolder(rel));
                        string fileName = Path.GetFileName(rel);
                        bool present = false;
                        if (File.Exists(dest))
                        {
                            try
                            {
                                FileInfo fi = new FileInfo(dest);
                                if ((size <= 0 || fi.Length == size) && (sha1.Length == 0 || string.Equals(Util.Sha1File(dest), sha1, StringComparison.OrdinalIgnoreCase)))
                                    present = true;
                            }
                            catch { }
                        }
                        if (present)
                        {
                            res.Skipped++;
                            copiedRel.Add(rel);
                            continue;
                        }
                        if (status != null) status("Скачивание " + fileName + " (" + idx + "/" + files.Length + ")…");
                        int lastPct = -1;
                        string curFile = fileName;
                        string curName = res.Name;
                        try
                        {
                            await Http.DownloadAsync(url, dest, sha1, size, ct, delegate(long done, long total)
                            {
                                if (status == null || total <= 0) return;
                                int pct = (int)(done * 100 / total);
                                if (pct / 20 != lastPct / 20 || pct == 100)
                                {
                                    lastPct = pct;
                                    status("Скачивание " + curFile + " — " + pct + "%");
                                }
                            }).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex)
                        {
                            throw new Exception("Не удалось скачать «" + curFile + "» для сборки «" + curName + "»: " + ex.Message, ex);
                        }
                        res.Downloaded++;
                        res.Copied++;
                        copiedRel.Add(rel);
                    }
                }
            }
        }

        private static void ImportCurseForgeZip(PackSource src, string gameDir, List<string> copiedRel, PackImportResult res, CancellationToken ct, Action<string> status)
        {
            if (status != null) status("Чтение архива CurseForge…");
            using (ZipArchive zip = ZipFile.OpenRead(src.Path))
            {
                string json = ReadEntryText(zip, "manifest.json");
                Dictionary<string, object> d = Json.ParseObject(json ?? "");
                if (d == null) throw new Exception("В архиве отсутствует корректный manifest.json.");
                string name = Json.GetStr(d, "name", "");
                if (!string.IsNullOrEmpty(name)) res.Name = name;
                Dictionary<string, object> mc = Json.GetObj(d, "minecraft");
                if (mc != null)
                {
                    string mv = Json.GetStr(mc, "version", "");
                    if (!string.IsNullOrEmpty(mv)) res.McVersion = mv;
                    object[] ml = Json.GetArr(mc, "modLoaders");
                    if (ml != null)
                    {
                        string bestId = null;
                        foreach (object o in ml)
                        {
                            Dictionary<string, object> m = o as Dictionary<string, object>;
                            if (m == null) continue;
                            string id = Json.GetStr(m, "id", "");
                            if (bestId == null || Json.GetBool(m, "primary", false)) bestId = id;
                            if (Json.GetBool(m, "primary", false)) break;
                        }
                        if (!string.IsNullOrEmpty(bestId))
                        {
                            res.Loader = NormalizeLoaderName(bestId);
                            res.LoaderVersion = LoaderVersionFromId(bestId, res.Loader);
                        }
                    }
                }
                object[] files = Json.GetArr(d, "files");
                int listed = 0;
                if (files != null)
                {
                    foreach (object o in files)
                    {
                        Dictionary<string, object> m = o as Dictionary<string, object>;
                        if (m == null) continue;
                        if (!Json.GetBool(m, "required", true)) continue;
                        listed++;
                    }
                }
                string ov = Json.GetStr(d, "overrides", "overrides");
                string ovp = SafeRel(ov);
                if (string.IsNullOrEmpty(ovp)) ovp = "overrides";
                string prefix = ovp + "/";
                string cfRoot = CommonZipRoot(zip);
                if (cfRoot.Length > 0) prefix = cfRoot + prefix;
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (IsDirEntry(e)) continue;
                    ct.ThrowIfCancellationRequested();
                    string n = e.FullName.Replace('\\', '/').TrimStart('/');
                    if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    string rel = SafeRel(n.Substring(prefix.Length));
                    if (rel == null || Classify(rel) == null) continue;
                    string dest = Path.Combine(gameDir, NativeFolder(rel));
                    Util.EnsureDir(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    res.Copied++;
                    copiedRel.Add(rel);
                }
                if (listed > 0)
                {
                    res.Warnings.Add("Файлы из списка CurseForge (" + listed + " " + Plural(listed, "файл", "файла", "файлов") + ") не скачаны: для автоматической загрузки нужен API-ключ CurseForge. Перенесены только встроенные файлы и overrides.");
                }
                if (copiedRel.Count == 0)
                {
                    if (listed > 0)
                        throw new Exception("В сборке CurseForge только список загрузок (" + listed + " " + Plural(listed, "файл", "файла", "файлов") + ") без встроенных файлов, а автоматическая загрузка с CurseForge недоступна без API-ключа. Используйте .mrpack или установите моды вручную.");
                    throw new Exception("В архиве сборки не найдено файлов.");
                }
            }
        }

        private static void ImportContentZip(PackSource src, string gameDir, List<string> copiedRel, PackImportResult res, CancellationToken ct, Action<string> status, bool multimc)
        {
            if (status != null) status("Распаковка архива сборки…");
            using (ZipArchive zip = ZipFile.OpenRead(src.Path))
            {
                if (multimc)
                {
                    string mmcJson = ReadEntryText(zip, "mmc-pack.json");
                    string instCfg = ReadEntryText(zip, "instance.cfg");
                    if (mmcJson == null && instCfg == null) throw new Exception("В архиве нет mmc-pack.json или instance.cfg — это не экспорт MultiMC/Prism.");
                    string nm = ParseInstanceCfgName(instCfg);
                    if (!string.IsNullOrEmpty(nm)) res.Name = nm;
                    if (res.McVersion.Length == 0 && res.Loader.Length == 0)
                    {
                        PackSource tmp = new PackSource();
                        ParseMultiMcManifest(mmcJson, tmp);
                        res.McVersion = tmp.McVersion; res.Loader = tmp.Loader; res.LoaderVersion = tmp.LoaderVersion;
                    }
                }
                string prefix = DetectZipPrefix(zip, multimc);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (IsDirEntry(e)) continue;
                    ct.ThrowIfCancellationRequested();
                    string n = e.FullName.Replace('\\', '/').TrimStart('/');
                    if (prefix.Length > 0)
                    {
                        if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        n = n.Substring(prefix.Length);
                    }
                    string rel = SafeRel(n);
                    if (rel == null) continue;
                    if (Classify(rel) == null) continue;
                    string dest = Path.Combine(gameDir, NativeFolder(rel));
                    Util.EnsureDir(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    res.Copied++;
                    copiedRel.Add(rel);
                }
                if (copiedRel.Count == 0) throw new Exception("В архиве не найдено ни модов, ни ресурспаков, ни шейдеров, ни конфигов.");
            }
        }

        // ================== Применение к настройкам ==================
        /// <summary>Выставляет выбранную версию и Fabric по данным сборки. Возвращает true, если настройки изменились.</summary>
        public static bool ApplyToSettings(string mcVersion, string loader, string loaderVersion, Settings s)
        {
            if (s == null) return false;
            bool changed = false;
            if (!string.IsNullOrEmpty(mcVersion) && !string.Equals(s.SelectedVersion, mcVersion, StringComparison.OrdinalIgnoreCase))
            {
                s.SelectedVersion = mcVersion;
                changed = true;
            }
            if (string.Equals(loader, "fabric", StringComparison.OrdinalIgnoreCase))
            {
                if (!s.FabricEnabled) { s.FabricEnabled = true; changed = true; }
                if (!string.IsNullOrEmpty(loaderVersion) && !string.Equals(s.FabricLoader, loaderVersion, StringComparison.OrdinalIgnoreCase))
                {
                    s.FabricLoader = loaderVersion;
                    changed = true;
                }
            }
            else if (loader == "forge" || loader == "quilt" || loader == "neoforge")
            {
                if (s.FabricEnabled) { s.FabricEnabled = false; changed = true; }
            }
            return changed;
        }

        // ================== Реестр импортированных сборок ==================
        public static List<ImportedPackRecord> LoadImported()
        {
            return LoadImported(RegistryPath);
        }

        public static List<ImportedPackRecord> LoadImported(string path)
        {
            try
            {
                if (File.Exists(path)) return ParseImported(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось прочитать список импортированных сборок: " + ex.Message, LogKind.Warn);
            }
            return new List<ImportedPackRecord>();
        }

        public static List<ImportedPackRecord> ParseImported(string json)
        {
            List<ImportedPackRecord> list = new List<ImportedPackRecord>();
            Dictionary<string, object> d = null;
            try { d = Json.ParseObject(json ?? ""); } catch { return list; }
            object[] arr = Json.GetArr(d, "packs");
            if (arr == null) return list;
            foreach (object o in arr)
            {
                Dictionary<string, object> m = o as Dictionary<string, object>;
                if (m == null) continue;
                ImportedPackRecord r = new ImportedPackRecord();
                r.Id = Json.GetStr(m, "id", "");
                r.Name = Json.GetStr(m, "name", "");
                r.SourceKind = Json.GetStr(m, "sourceKind", "");
                r.SourcePath = Json.GetStr(m, "sourcePath", "");
                r.Launcher = Json.GetStr(m, "launcher", "");
                r.McVersion = Json.GetStr(m, "mcVersion", "");
                r.Loader = Json.GetStr(m, "loader", "");
                r.LoaderVersion = Json.GetStr(m, "loaderVersion", "");
                r.Mods = Json.GetInt(m, "mods", 0);
                r.ResourcePacks = Json.GetInt(m, "resourcepacks", 0);
                r.Shaders = Json.GetInt(m, "shaders", 0);
                r.Configs = Json.GetInt(m, "configs", 0);
                r.WarningsText = Json.GetStr(m, "warnings", "");
                r.ImportedUtc = Modrinth.ParseUtc(Json.GetStr(m, "importedUtc", ""));
                r.Items = ParsePackItems(Json.GetArr(m, "items"));
                if (!string.IsNullOrEmpty(r.Id) && !string.IsNullOrEmpty(r.Name)) list.Add(r);
            }
            return list;
        }

        public static string SerializeImported(List<ImportedPackRecord> list)
        {
            List<Dictionary<string, object>> arr = new List<Dictionary<string, object>>();
            if (list != null)
            {
                foreach (ImportedPackRecord r in list)
                {
                    if (r == null) continue;
                    Dictionary<string, object> m = new Dictionary<string, object>();
                    m["id"] = r.Id ?? "";
                    m["name"] = r.Name ?? "";
                    m["sourceKind"] = r.SourceKind ?? "";
                    m["sourcePath"] = r.SourcePath ?? "";
                    m["launcher"] = r.Launcher ?? "";
                    m["mcVersion"] = r.McVersion ?? "";
                    m["loader"] = r.Loader ?? "";
                    m["loaderVersion"] = r.LoaderVersion ?? "";
                    m["mods"] = r.Mods;
                    m["resourcepacks"] = r.ResourcePacks;
                    m["shaders"] = r.Shaders;
                    m["configs"] = r.Configs;
                    m["warnings"] = r.WarningsText ?? "";
                    m["importedUtc"] = r.ImportedUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    if (r.Items != null && r.Items.Count > 0) m["items"] = SerializePackItems(r.Items);
                    arr.Add(m);
                }
            }
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["version"] = 1;
            root["packs"] = arr.ToArray();
            return Json.Serialize(root);
        }

        // ---------- Содержимое своей сборки (items) ----------
        private static Dictionary<string, object>[] SerializePackItems(List<PackItem> items)
        {
            List<Dictionary<string, object>> arr = new List<Dictionary<string, object>>();
            foreach (PackItem it in items)
            {
                if (it == null) continue;
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["kind"] = it.Kind ?? "mod";
                m["rel"] = it.Rel ?? "";
                m["fileName"] = it.FileName ?? "";
                m["title"] = it.Title ?? "";
                m["bytes"] = it.Bytes;
                m["isDir"] = it.IsDir;
                m["fromModrinth"] = it.FromModrinth;
                m["projectId"] = it.ProjectId ?? "";
                m["versionId"] = it.VersionId ?? "";
                m["versionNumber"] = it.VersionNumber ?? "";
                m["author"] = it.Author ?? "";
                m["url"] = it.Url ?? "";
                m["sha1"] = it.Sha1 ?? "";
                m["iconUrl"] = it.IconUrl ?? "";
                arr.Add(m);
            }
            return arr.ToArray();
        }

        private static List<PackItem> ParsePackItems(object[] arr)
        {
            List<PackItem> items = new List<PackItem>();
            if (arr == null) return items;
            foreach (object o in arr)
            {
                Dictionary<string, object> m = o as Dictionary<string, object>;
                if (m == null) continue;
                string rel = SafeRel(Json.GetStr(m, "rel", ""));
                if (rel == null || Classify(rel) == null) continue;
                PackItem it = new PackItem();
                it.Rel = rel;
                it.Kind = Classify(rel);
                it.FileName = Json.GetStr(m, "fileName", Path.GetFileName(rel));
                it.Title = Json.GetStr(m, "title", it.FileName);
                it.Bytes = Json.GetLong(m, "bytes", 0);
                it.IsDir = Json.GetBool(m, "isDir", false);
                it.FromModrinth = Json.GetBool(m, "fromModrinth", false);
                it.ProjectId = Json.GetStr(m, "projectId", "");
                it.VersionId = Json.GetStr(m, "versionId", "");
                it.VersionNumber = Json.GetStr(m, "versionNumber", "");
                it.Author = Json.GetStr(m, "author", "");
                it.Url = Json.GetStr(m, "url", "");
                it.Sha1 = Json.GetStr(m, "sha1", "");
                it.IconUrl = Json.GetStr(m, "iconUrl", "");
                items.Add(it);
            }
            return items;
        }

        public static void SaveImported(List<ImportedPackRecord> list, string path)
        {
            try
            {
                Util.EnsureDir(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, SerializeImported(list), new UTF8Encoding(false));
                Util.SafeMove(tmp, path, true);
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось сохранить список импортированных сборок: " + ex.Message, LogKind.Warn);
            }
        }

        public static void SaveImported(List<ImportedPackRecord> list)
        {
            SaveImported(list, RegistryPath);
        }

        public static ImportedPackRecord UpsertImportedRecord(PackImportResult res)
        {
            return UpsertImportedRecord(res, RegistryPath);
        }

        public static ImportedPackRecord UpsertImportedRecord(PackImportResult res, string path)
        {
            List<ImportedPackRecord> list = LoadImported(path);
            ImportedPackRecord rec = null;
            string srcKey = (res.SourcePath ?? "").Trim();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].SourcePath, srcKey, StringComparison.OrdinalIgnoreCase)) { rec = list[i]; break; }
            }
            bool isNew = rec == null;
            if (rec == null) rec = new ImportedPackRecord();
            if (isNew) rec.Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            rec.Name = res.Name;
            rec.SourceKind = res.SourceKind;
            rec.SourcePath = res.SourcePath;
            rec.Launcher = res.Launcher;
            rec.McVersion = res.McVersion;
            rec.Loader = res.Loader;
            rec.LoaderVersion = res.LoaderVersion;
            rec.Mods = res.Mods; rec.ResourcePacks = res.ResourcePacks; rec.Shaders = res.Shaders; rec.Configs = res.Configs;
            rec.WarningsText = res.Warnings.Count > 0 ? string.Join("\n", res.Warnings.ToArray()) : "";
            rec.ImportedUtc = DateTime.UtcNow;
            if (isNew) list.Insert(0, rec);
            SaveImported(list, path);
            return rec;
        }

        public static void RemoveImported(string id)
        {
            RemoveImported(id, RegistryPath);
        }

        public static void RemoveImported(string id, string path)
        {
            List<ImportedPackRecord> list = LoadImported(path);
            for (int i = list.Count - 1; i >= 0; i--)
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase)) list.RemoveAt(i);
            SaveImported(list, path);
        }
    }
}
