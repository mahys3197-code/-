using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    /// <summary>Загрузка и поиск среды Java (официальные runtime-сборки Mojang).</summary>
    public static class JavaRuntime
    {
        private const string AllUrl = "https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";
        private static Dictionary<string, object> _all;

        public static string ComponentFor(int major, string component)
        {
            if (!string.IsNullOrEmpty(component)) return component;
            if (major <= 8) return "jre-legacy";
            if (major <= 16) return "java-runtime-alpha";
            if (major == 17) return "java-runtime-beta";
            if (major <= 21) return "java-runtime-delta";
            return "java-runtime-epsilon";
        }

        private static async Task<Dictionary<string, object>> GetAllAsync(CancellationToken ct, ProgressSink sink)
        {
            if (_all != null) return _all;
            try
            {
                _all = await Http.GetJsonAsync(AllUrl, ct).ConfigureAwait(false);
                return _all;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                // кэш
                try
                {
                    string cache = Path.Combine(Settings.CacheDir, "java_all.json");
                    if (File.Exists(cache))
                    {
                        Dictionary<string, object> cached = Json.ParseObject(File.ReadAllText(cache));
                        if (cached != null)
                        {
                            if (sink != null) sink.Log("Не удалось обновить список Java (" + ex.Message + "), используется кэш.", LogKind.Warn);
                            _all = cached;
                            return _all;
                        }
                    }
                }
                catch { }
                throw;
            }
        }

        public static async Task<string> EnsureAsync(Settings s, GamePaths paths, int major, string component, ProgressSink sink, double from, double to, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(s.JavaPath))
            {
                string custom = Environment.ExpandEnvironmentVariables(s.JavaPath.Trim().Trim('"'));
                if (File.Exists(custom)) { sink.Log("Используется Java из настроек: " + custom); return custom; }
                sink.Log("Указанный в настройках путь к Java не найден — используется автоматическая загрузка.", LogKind.Warn);
            }
            string comp = ComponentFor(major, component);
            string platform = Util.RuntimePlatform();
            sink.Set("Проверка Java " + major + "…", from);
            Dictionary<string, object> all = await GetAllAsync(ct, sink).ConfigureAwait(false);
            Dictionary<string, object> plat = Json.GetObj(all, platform) ?? Json.GetObj(all, "windows-x64");
            object[] entries = plat != null ? Json.GetArr(plat, comp) : null;
            if (entries == null || entries.Length == 0)
            {
                // если компонент неизвестен — берём любой java-runtime-* из манифеста
                if (plat != null)
                {
                    foreach (KeyValuePair<string, object> kv in plat)
                    {
                        if (!kv.Key.StartsWith("java-runtime", StringComparison.OrdinalIgnoreCase)) continue;
                        object[] e2 = kv.Value as object[];
                        if (e2 != null && e2.Length > 0) { entries = e2; comp = kv.Key; break; }
                    }
                }
            }
            if (entries == null || entries.Length == 0) throw new Exception("Не найдена среда Java «" + comp + "» для платформы " + platform + ".");
            Dictionary<string, object> entry = entries[0] as Dictionary<string, object>;
            Dictionary<string, object> ver = entry != null ? Json.GetObj(entry, "version") : null;
            string verName = ver != null ? Json.GetStr(ver, "name", "runtime") : "runtime";
            Dictionary<string, object> man = entry != null ? Json.GetObj(entry, "manifest") : null;
            string manifestUrl = man != null ? Json.GetStr(man, "url") : null;
            if (string.IsNullOrEmpty(manifestUrl)) throw new Exception("В манифесте Java нет ссылки на файлы.");
            string rtDir = Path.Combine(paths.RuntimeDir, comp, platform, verName);
            string javaExe = Path.Combine(rtDir, "bin", "java.exe");
            string javawExe = Path.Combine(rtDir, "bin", "javaw.exe");
            if (File.Exists(javaExe) && File.Exists(javawExe))
            {
                sink.Log("Java " + major + " найдена: " + rtDir);
                sink.Set("Java " + major + " найдена", to);
                return javaExe;
            }

            sink.Set("Загрузка Java " + major + "…", from);
            string mtext = await Http.GetStringAsync(manifestUrl, ct).ConfigureAwait(false);
            try
            {
                Util.EnsureDir(Settings.CacheDir);
                File.WriteAllText(Path.Combine(Settings.CacheDir, "java_" + comp + "_" + platform + ".json"), mtext);
            }
            catch { }
            Dictionary<string, object> mf = Json.ParseObject(mtext);
            Dictionary<string, object> files = mf != null ? Json.GetObj(mf, "files") : null;
            if (files == null) throw new Exception("Некорректный манифест Java.");
            Util.EnsureDir(rtDir);
            List<DownloadItem> items = new List<DownloadItem>();
            foreach (KeyValuePair<string, object> kv in files)
            {
                string rel = kv.Key;
                Dictionary<string, object> fd = kv.Value as Dictionary<string, object>;
                if (fd == null) continue;
                string type = Json.GetStr(fd, "type", "file");
                if (rel.Contains("..") || Path.IsPathRooted(rel)) continue;
                string full = Path.Combine(rtDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (type == "directory") { Util.EnsureDir(full); continue; }
                if (type == "link") continue;
                Dictionary<string, object> downloads = Json.GetObj(fd, "downloads");
                Dictionary<string, object> raw = downloads != null ? Json.GetObj(downloads, "raw") : null;
                if (raw == null) continue;
                long size = Json.GetLong(raw, "size");
                if (Util.FileExistsWithSize(full, size)) continue;
                items.Add(new DownloadItem { Url = Json.GetStr(raw, "url"), Dest = full, Sha1 = Json.GetStr(raw, "sha1"), Size = size });
            }
            if (items.Count > 0)
            {
                long totalBytes = 0;
                foreach (DownloadItem it in items) totalBytes += it.Size;
                sink.Log("Скачивание Java " + major + " (" + Util.HumanSize(totalBytes) + ", файлов: " + items.Count + ")…");
                await DownloadMany.RunAsync(items, 8, "Загрузка Java " + major, from, to, sink, ct).ConfigureAwait(false);
            }
            if (!File.Exists(javaExe))
            {
                // возможно, файлы были скачаны не полностью — попробуем ещё раз без кэширования размеров
                throw new Exception("После загрузки Java не найден java.exe (" + rtDir + ").");
            }
            sink.Log("Java " + major + " установлена: " + rtDir);
            sink.Set("Java " + major + " готова", to);
            return javaExe;
        }
    }
}
