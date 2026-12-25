using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ZebroY.Core
{
    /// <summary>Элемент собственной сборки: файл или папка из каталогов mods / resourcepacks / shaderpacks.</summary>
    public class PackItem
    {
        public string Kind = "mod"; // mod | resourcepack | shader
        public string Rel = "";     // путь относительно папки игры: mods/sodium.jar
        public string FileName = ""; // имя файла или папки
        public string Title = "";   // отображаемое название
        public long Bytes;
        public bool IsDir;
        public bool FromModrinth;   // есть прямая ссылка Modrinth + sha1 (файл пойдёт в files .mrpack)
        public string ProjectId = "", VersionId = "", VersionNumber = "", Author = "", Url = "", Sha1 = "", IconUrl = "";
    }

    public class PackExportResult
    {
        public string Path = "";
        public int RemoteFiles, Overrides;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Свои сборки: сборка из установленного контента, сохранение в реестр, экспорт в .mrpack (Modrinth) и ZIP.
    /// </summary>
    public static class OwnPacks
    {
        public const string OwnSourceKind = "own";
        public const int MaxNameLength = 64;
        private static readonly string[] Kinds = new string[] { "mod", "resourcepack", "shader" };

        // ================== Содержимое папки игры ==================
        public static List<PackItem> ScanGameContent(Settings s)
        {
            return ScanGameContent(s, Modrinth.LoadInstalled());
        }

        /// <summary>Список установленных модов, ресурспаков и шейдеров в папке игры (с метаданными Modrinth, если они есть).</summary>
        public static List<PackItem> ScanGameContent(Settings s, List<ModInstallRecord> installed)
        {
            List<PackItem> res = new List<PackItem>();
            string gameDir = (s != null && !string.IsNullOrEmpty(s.EffectiveGameDir)) ? s.EffectiveGameDir : "";
            if (gameDir.Length == 0 || !Directory.Exists(gameDir)) return res;
            for (int k = 0; k < Kinds.Length; k++)
            {
                string kind = Kinds[k];
                string dirName = Modrinth.KindDirName(kind);
                string dir = Path.Combine(gameDir, dirName);
                if (!Directory.Exists(dir)) continue;
                List<PackItem> group = new List<PackItem>();
                try
                {
                    foreach (string f in Directory.GetFiles(dir))
                    {
                        string name = Path.GetFileName(f);
                        if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                        PackItem it = MakeItem(kind, dirName, name, false, f, installed);
                        if (it != null) group.Add(it);
                    }
                    foreach (string d in Directory.GetDirectories(dir))
                    {
                        string name = Path.GetFileName(d);
                        if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                        PackItem it = MakeItem(kind, dirName, name, true, d, installed);
                        if (it != null) group.Add(it);
                    }
                }
                catch { }
                group.Sort(delegate(PackItem a, PackItem b)
                {
                    return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
                });
                res.AddRange(group);
            }
            return res;
        }

        private static ModInstallRecord FindRecord(List<ModInstallRecord> installed, string kind, string fileName)
        {
            if (installed == null) return null;
            for (int i = 0; i < installed.Count; i++)
            {
                ModInstallRecord r = installed[i];
                if (r == null) continue;
                if (Modrinth.NormalizeKind(r.Kind) == kind && string.Equals(r.FileName, fileName, StringComparison.OrdinalIgnoreCase)) return r;
            }
            return null;
        }

        private static PackItem MakeItem(string kind, string dirName, string name, bool isDir, string fullPath, List<ModInstallRecord> installed)
        {
            PackItem it = new PackItem();
            it.Kind = kind;
            it.Rel = dirName + "/" + name;
            it.FileName = name;
            it.IsDir = isDir;
            it.Title = isDir ? name : Path.GetFileNameWithoutExtension(name);
            if (string.IsNullOrEmpty(it.Title)) it.Title = name;
            try { it.Bytes = isDir ? DirSize(fullPath) : new FileInfo(fullPath).Length; } catch { }
            ModInstallRecord rec = FindRecord(installed, kind, name);
            if (rec != null)
            {
                if (!string.IsNullOrEmpty(rec.Title)) it.Title = rec.Title;
                it.ProjectId = rec.ProjectId ?? "";
                it.VersionId = rec.VersionId ?? "";
                it.VersionNumber = rec.VersionNumber ?? "";
                it.Author = rec.Author ?? "";
                it.Url = rec.Url ?? "";
                it.Sha1 = rec.Sha1 ?? "";
                it.IconUrl = rec.IconUrl ?? "";
                string pid = it.ProjectId;
                it.FromModrinth = !string.IsNullOrEmpty(it.Url) && !string.IsNullOrEmpty(it.Sha1) &&
                    !pid.StartsWith("pack:", StringComparison.OrdinalIgnoreCase);
            }
            return it;
        }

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

        private static PackItem CloneItem(PackItem src)
        {
            PackItem c = new PackItem();
            c.Kind = src.Kind; c.Rel = src.Rel; c.FileName = src.FileName; c.Title = src.Title; c.Bytes = src.Bytes;
            c.IsDir = src.IsDir; c.FromModrinth = src.FromModrinth; c.ProjectId = src.ProjectId ?? "";
            c.VersionId = src.VersionId ?? ""; c.VersionNumber = src.VersionNumber ?? ""; c.Author = src.Author ?? "";
            c.Url = src.Url ?? ""; c.Sha1 = src.Sha1 ?? ""; c.IconUrl = src.IconUrl ?? "";
            return c;
        }

        // ================== Создание своей сборки ==================
        public static string NormalizePackName(string name)
        {
            string s = (name ?? "").Trim();
            StringBuilder sb = new StringBuilder();
            bool lastSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsControl(c) || char.IsWhiteSpace(c)) c = ' ';
                if (c == ' ')
                {
                    if (lastSpace) continue;
                    lastSpace = true;
                }
                else lastSpace = false;
                sb.Append(c);
            }
            string res = sb.ToString().Trim();
            if (res.Length == 0) throw new Exception("Укажите название сборки.");
            if (res.Length > MaxNameLength) throw new Exception("Название сборки слишком длинное — до " + MaxNameLength + " символов.");
            return res;
        }

        public static ImportedPackRecord CreatePack(string name, Settings s, List<PackItem> selected)
        {
            return CreatePack(name, s, selected, Modpacks.RegistryPath);
        }

        /// <summary>Сохраняет свою сборку из выбранных элементов в реестр (packs.json).</summary>
        public static ImportedPackRecord CreatePack(string name, Settings s, List<PackItem> selected, string registryPath)
        {
            string nm = NormalizePackName(name);
            if (selected == null || selected.Count == 0) throw new Exception("Выберите хотя бы один мод, ресурспак или шейдер.");
            ImportedPackRecord rec = new ImportedPackRecord();
            rec.Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            rec.Name = nm;
            rec.SourceKind = OwnSourceKind;
            rec.Launcher = "ZebroYLauncher";
            rec.SourcePath = OwnSourceKind + ":" + rec.Id;
            rec.McVersion = s != null ? (s.SelectedVersion ?? "") : "";
            rec.Loader = (s != null && s.FabricEnabled) ? "fabric" : "";
            rec.LoaderVersion = (s != null && s.FabricEnabled) ? (s.FabricLoader ?? "") : "";
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PackItem src in selected)
            {
                if (src == null) continue;
                string rel = Modpacks.SafeRel(src.Rel);
                if (rel == null) continue;
                string kind = Modpacks.Classify(rel);
                if (kind == null) continue;
                if (!seen.Add(rel)) continue;
                PackItem c = CloneItem(src);
                c.Rel = rel; c.Kind = kind;
                if (string.IsNullOrEmpty(c.FileName)) c.FileName = Path.GetFileName(rel);
                if (string.IsNullOrEmpty(c.Title)) c.Title = c.FileName;
                rec.Items.Add(c);
                if (kind == "mod") rec.Mods++;
                else if (kind == "resourcepack") rec.ResourcePacks++;
                else if (kind == "shader") rec.Shaders++;
            }
            if (rec.Items.Count == 0) throw new Exception("В выбранных элементах нет подходящих файлов.");
            rec.WarningsText = "";
            rec.ImportedUtc = DateTime.UtcNow;
            List<ImportedPackRecord> list = Modpacks.LoadImported(registryPath);
            list.Insert(0, rec);
            Modpacks.SaveImported(list, registryPath);
            return rec;
        }

        public static bool CanExport(ImportedPackRecord rec)
        {
            return rec != null && rec.Items != null && rec.Items.Count > 0;
        }

        // ================== Экспорт ==================
        private static string GameDirOf(Settings s)
        {
            if (s == null || string.IsNullOrEmpty(s.EffectiveGameDir)) return "";
            return s.EffectiveGameDir;
        }

        private static string Sha512File(string path)
        {
            using (SHA512 sha = SHA512.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                return Util.Hex(sha.ComputeHash(fs));
            }
        }

        private static void WriteEntry(ZipArchive zip, string entryName, string srcFile)
        {
            ZipArchiveEntry e = zip.CreateEntry(entryName.Replace('\\', '/'), CompressionLevel.Optimal);
            using (Stream es = e.Open())
            using (FileStream fs = File.OpenRead(srcFile))
            {
                byte[] buf = new byte[81920];
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0) es.Write(buf, 0, n);
            }
        }

        private static int AddDirToZip(ZipArchive zip, string rootDir, string prefix)
        {
            int count = 0;
            string root = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                WriteEntry(zip, prefix.TrimEnd('/') + "/" + rel, f);
                count++;
            }
            return count;
        }

        private static string PrepareTemp(string full)
        {
            Util.EnsureDir(Path.GetDirectoryName(full));
            string tmp = full + ".tmp";
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            return tmp;
        }

        /// <summary>
        /// Экспорт в формат Modrinth .mrpack: файлы с известной ссылкой Modrinth попадают в files (скачиваются при импорте),
        /// остальные — в overrides. Возвращает статистику; при ошибке бросает исключение.
        /// </summary>
        public static PackExportResult ExportMrpack(ImportedPackRecord rec, Settings s, string exportPath)
        {
            if (rec == null) throw new Exception("Сборка не найдена.");
            if (string.IsNullOrEmpty(exportPath)) throw new Exception("Не указан файл для сохранения.");
            string mc = rec.McVersion ?? "";
            if (mc.Length == 0) throw new Exception("В сборке не указана версия Minecraft — выберите версию на главной странице и создайте сборку заново.");
            if (rec.Items == null || rec.Items.Count == 0) throw new Exception("В сборке нет файлов для экспорта.");
            string gameDir = GameDirOf(s);
            string full = Path.GetFullPath(exportPath);
            string tmp = PrepareTemp(full);
            PackExportResult res = new PackExportResult();
            res.Path = full;
            try
            {
                List<Dictionary<string, object>> filesJson = new List<Dictionary<string, object>>();
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    foreach (PackItem it in rec.Items)
                    {
                        if (it == null) continue;
                        string rel = Modpacks.SafeRel(it.Rel);
                        if (rel == null || Modpacks.Classify(rel) == null)
                        {
                            res.Warnings.Add("Пропущен элемент с недопустимым путём: " + (it.Rel ?? ""));
                            continue;
                        }
                        string src = gameDir.Length > 0 ? Path.Combine(gameDir, rel.Replace('/', Path.DirectorySeparatorChar)) : "";
                        bool fileExists = src.Length > 0 && File.Exists(src);
                        bool dirExists = src.Length > 0 && Directory.Exists(src);
                        if (!fileExists && !dirExists)
                        {
                            res.Warnings.Add("Файл не найден в папке игры и пропущен: " + rel);
                            continue;
                        }
                        bool remote = fileExists && it.FromModrinth && !string.IsNullOrEmpty(it.Url) && !string.IsNullOrEmpty(it.Sha1);
                        if (remote)
                        {
                            string sha1 = "", sha512 = "";
                            long size = 0;
                            try
                            {
                                sha1 = Util.Sha1File(src);
                                sha512 = Sha512File(src);
                                size = new FileInfo(src).Length;
                            }
                            catch { remote = false; }
                            // файл на диске изменился и больше не совпадает с версией Modrinth — кладём его как override
                            if (remote && !string.Equals(sha1, it.Sha1, StringComparison.OrdinalIgnoreCase)) remote = false;
                            if (remote)
                            {
                                Dictionary<string, object> hashes = new Dictionary<string, object>();
                                hashes["sha1"] = sha1;
                                if (sha512.Length > 0) hashes["sha512"] = sha512;
                                Dictionary<string, object> env = new Dictionary<string, object>();
                                env["client"] = "required";
                                env["server"] = "required";
                                Dictionary<string, object> fj = new Dictionary<string, object>();
                                fj["path"] = rel;
                                fj["hashes"] = hashes;
                                fj["env"] = env;
                                fj["downloads"] = new string[] { it.Url };
                                fj["fileSize"] = size;
                                filesJson.Add(fj);
                                res.RemoteFiles++;
                                continue;
                            }
                        }
                        if (fileExists)
                        {
                            WriteEntry(zip, "overrides/" + rel, src);
                            res.Overrides++;
                        }
                        else if (dirExists)
                        {
                            res.Overrides += AddDirToZip(zip, src, "overrides/" + rel);
                        }
                    }
                    if (filesJson.Count == 0 && res.Overrides == 0)
                        throw new Exception("Файлы сборки не найдены в папке игры — экспортировать нечего.");

                    Dictionary<string, object> idx = new Dictionary<string, object>();
                    idx["formatVersion"] = 1;
                    idx["game"] = "minecraft";
                    idx["versionId"] = "1.0.0";
                    idx["name"] = string.IsNullOrEmpty(rec.Name) ? "Сборка" : rec.Name;
                    idx["summary"] = "Сборка создана в ZebroYLauncher";
                    idx["files"] = filesJson.ToArray();
                    Dictionary<string, object> deps = new Dictionary<string, object>();
                    deps["minecraft"] = mc;
                    if (string.Equals(rec.Loader, "fabric", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(rec.LoaderVersion))
                        deps["fabric-loader"] = rec.LoaderVersion;
                    idx["dependencies"] = deps;
                    ZipArchiveEntry ie = zip.CreateEntry("modrinth.index.json", CompressionLevel.Optimal);
                    using (Stream es = ie.Open())
                    using (StreamWriter sw = new StreamWriter(es, new UTF8Encoding(false)))
                        sw.Write(Json.Serialize(idx));
                }
                Util.SafeMove(tmp, full, true);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
            return res;
        }

        /// <summary>Экспорт в обычный ZIP с папками mods / resourcepacks / shaderpacks (можно импортировать обратно).</summary>
        public static PackExportResult ExportZip(ImportedPackRecord rec, Settings s, string exportPath)
        {
            if (rec == null) throw new Exception("Сборка не найдена.");
            if (string.IsNullOrEmpty(exportPath)) throw new Exception("Не указан файл для сохранения.");
            if (rec.Items == null || rec.Items.Count == 0) throw new Exception("В сборке нет файлов для экспорта.");
            string gameDir = GameDirOf(s);
            string full = Path.GetFullPath(exportPath);
            string tmp = PrepareTemp(full);
            PackExportResult res = new PackExportResult();
            res.Path = full;
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    foreach (PackItem it in rec.Items)
                    {
                        if (it == null) continue;
                        string rel = Modpacks.SafeRel(it.Rel);
                        if (rel == null || Modpacks.Classify(rel) == null)
                        {
                            res.Warnings.Add("Пропущен элемент с недопустимым путём: " + (it.Rel ?? ""));
                            continue;
                        }
                        string src = gameDir.Length > 0 ? Path.Combine(gameDir, rel.Replace('/', Path.DirectorySeparatorChar)) : "";
                        if (src.Length > 0 && File.Exists(src))
                        {
                            WriteEntry(zip, rel, src);
                            res.Overrides++;
                        }
                        else if (src.Length > 0 && Directory.Exists(src))
                        {
                            int n = AddDirToZip(zip, src, rel);
                            if (n == 0) res.Warnings.Add("Папка пуста и пропущена: " + rel);
                            res.Overrides += n;
                        }
                        else
                        {
                            res.Warnings.Add("Файл не найден в папке игры и пропущен: " + rel);
                        }
                    }
                    if (res.Overrides == 0) throw new Exception("Файлы сборки не найдены в папке игры — экспортировать нечего.");
                    Dictionary<string, object> info = new Dictionary<string, object>();
                    info["name"] = string.IsNullOrEmpty(rec.Name) ? "Сборка" : rec.Name;
                    info["format"] = "zebroy-pack";
                    info["mcVersion"] = rec.McVersion ?? "";
                    info["loader"] = rec.Loader ?? "";
                    info["loaderVersion"] = rec.LoaderVersion ?? "";
                    info["summary"] = "Сборка создана в ZebroYLauncher";
                    ZipArchiveEntry ie = zip.CreateEntry("zebroy-pack.json", CompressionLevel.Optimal);
                    using (Stream es = ie.Open())
                    using (StreamWriter sw = new StreamWriter(es, new UTF8Encoding(false)))
                        sw.Write(Json.Serialize(info));
                }
                Util.SafeMove(tmp, full, true);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
            return res;
        }
    }
}
