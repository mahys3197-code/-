using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    public class DownloadItem
    {
        public string Url, Dest, Sha1, Label;
        public long Size;
        public long LastReported;
    }

    /// <summary>Параллельная загрузка набора файлов с общим прогрессом.</summary>
    public static class DownloadMany
    {
        public static async Task RunAsync(List<DownloadItem> items, int parallelism, string label, double from, double to, ProgressSink sink, CancellationToken ct)
        {
            int total = items == null ? 0 : items.Count;
            if (total == 0)
            {
                sink.Set(label + ": всё уже на месте", to);
                return;
            }
            long totalBytes = 0;
            bool haveAllSizes = true;
            foreach (DownloadItem it in items)
            {
                if (it.Size <= 0) haveAllSizes = false;
                else totalBytes += it.Size;
            }
            object sync = new object();
            long doneBytes = 0;
            int doneCount = 0;
            int next = -1;
            Exception firstError = null;

            Action report = () =>
            {
                double local;
                string extra = "";
                if (haveAllSizes && totalBytes > 0)
                {
                    local = (double)Math.Min(doneBytes, totalBytes) / totalBytes;
                    extra = "  •  " + Util.HumanSize(Math.Min(doneBytes, totalBytes)) + " / " + Util.HumanSize(totalBytes);
                }
                else
                {
                    local = (double)doneCount / total;
                }
                if (local < 0) local = 0;
                if (local > 1) local = 1;
                sink.Set(label + ": " + doneCount + " из " + total + extra, from + (to - from) * local);
            };

            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                int workers = Math.Min(parallelism, total);
                Task[] tasks = new Task[workers];
                for (int w = 0; w < workers; w++)
                {
                    tasks[w] = Task.Run(async () =>
                    {
                        try
                        {
                            while (true)
                            {
                                int i = Interlocked.Increment(ref next);
                                if (i >= items.Count) break;
                                DownloadItem it = items[i];
                                it.LastReported = 0;
                                await Http.DownloadAsync(it.Url, it.Dest, it.Sha1, it.Size, linked.Token, (done, tot) =>
                                {
                                    if (!haveAllSizes) return;
                                    lock (sync)
                                    {
                                        long delta = done - it.LastReported;
                                        if (delta < 0) { delta = done; }
                                        it.LastReported = done;
                                        doneBytes += delta;
                                        report();
                                    }
                                }).ConfigureAwait(false);
                                lock (sync)
                                {
                                    doneCount++;
                                    report();
                                }
                            }
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex)
                        {
                            lock (sync) { if (firstError == null) firstError = ex; }
                            linked.Cancel();
                            throw;
                        }
                    });
                }
                try
                {
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    if (firstError != null) throw new Exception(firstError.Message, firstError);
                    throw;
                }
            }
            sink.Set(label + ": готово", to);
        }
    }

    public class InstallResult
    {
        public ResolvedVersion Version;
        public string JavaExe;
        public string NativesDir;
        public string VersionId;
        public string BaseId;
        public string EffectiveGameDir;
        public bool UsedFabric;
        public string FabricLoaderUsed;
        public ResolvedVersion Resolved { get { return Version; } }
    }

    /// <summary>Полная установка версии: метаданные, клиент, библиотеки, ресурсы, Java и нативные библиотеки.</summary>
    public static class MinecraftInstaller
    {
        public static void EnsureBaseDirs(GamePaths p)
        {
            Util.EnsureDir(p.GameDir);
            Util.EnsureDir(p.VersionsDir);
            Util.EnsureDir(p.LibrariesDir);
            Util.EnsureDir(p.AssetsDir);
        }

        public static async Task<Dictionary<string, object>> LoadVersionJsonAsync(GamePaths paths, VersionEntry entry, ProgressSink sink, CancellationToken ct)
        {
            string cachePath = paths.VersionJson(entry.Id);
            if (File.Exists(cachePath))
            {
                try
                {
                    Dictionary<string, object> cached = Json.ParseObject(File.ReadAllText(cachePath));
                    if (cached != null) return cached;
                }
                catch { }
            }
            sink.Set("Получение описания версии " + entry.Id + "…", 0.01);
            string text = await Http.GetStringAsync(entry.Url, ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(entry.Sha1))
            {
                string h = Util.Sha1Hex(System.Text.Encoding.UTF8.GetBytes(text));
                if (!string.Equals(h, entry.Sha1, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Контрольная сумма описания версии не совпала (возможно, повреждён ответ сети).");
            }
            Dictionary<string, object> d = Json.ParseObject(text);
            if (d == null) throw new Exception("Некорректное описание версии " + entry.Id);
            try
            {
                Util.EnsureDir(Path.GetDirectoryName(cachePath));
                File.WriteAllText(cachePath, text, new UTF8Encoding(false));
            }
            catch { }
            return d;
        }

        public static string FabricProfileId(string loaderVersion, string gameVersion)
        {
            return "fabric-loader-" + loaderVersion + "-" + gameVersion;
        }

        /// <summary>Ищет установленную версию (для галочки «Установлена»).</summary>
        public static bool IsInstalled(GamePaths paths, string versionId)
        {
            try { return File.Exists(paths.VersionJson(versionId)) && File.Exists(paths.VersionJar(versionId)); }
            catch { return false; }
        }

        private static long SumSizes(List<DownloadItem> items)
        {
            long s = 0;
            foreach (DownloadItem it in items) s += Math.Max(0, it.Size);
            return s;
        }

        public static async Task<InstallResult> InstallAsync(Settings s, VersionManifest manifest, VersionEntry entry, ProgressSink sink, CancellationToken ct)
        {
            if (entry == null) throw new Exception("Версия не выбрана.");
            GamePaths paths = new GamePaths(s.EffectiveGameDir);
            EnsureBaseDirs(paths);

            sink.Set("Получение данных о версии…", 0.01);
            Dictionary<string, object> baseJson = await LoadVersionJsonAsync(paths, entry, sink, ct).ConfigureAwait(false);
            string effectiveId = entry.Id;
            string baseId = entry.Id;
            string fabricLoaderUsed = null;
            Dictionary<string, object> childJson = null;

            if (s.FabricEnabled)
            {
                sink.Set("Определение версии Fabric Loader…", 0.02);
                List<FabricLoaderInfo> loaders = await Fabric.GetLoadersAsync(entry.Id, ct).ConfigureAwait(false);
                if (loaders.Count == 0)
                    throw new Exception("Fabric Loader недоступен для версии " + entry.Id + ". Отключите Fabric или выберите другую версию.");
                fabricLoaderUsed = Fabric.PickLoader(loaders, s.FabricLoader);
                sink.Set("Получение профиля Fabric " + fabricLoaderUsed + "…", 0.025);
                childJson = await Fabric.GetProfileAsync(entry.Id, fabricLoaderUsed, ct).ConfigureAwait(false);
                effectiveId = Json.GetStr(childJson, "id", FabricProfileId(fabricLoaderUsed, entry.Id));
                try
                {
                    string pp = paths.VersionJson(effectiveId);
                    Util.EnsureDir(Path.GetDirectoryName(pp));
                    File.WriteAllText(pp, Json.Serialize(childJson), new UTF8Encoding(false));
                }
                catch { }
                sink.Log("Fabric Loader " + fabricLoaderUsed + " для Minecraft " + entry.Id + " (" + effectiveId + ")");
            }

            Dictionary<string, object> effective = childJson == null ? baseJson : VersionResolver.MergeVersions(baseJson, childJson, effectiveId);
            ResolvedVersion rv = VersionResolver.Resolve(effective, effectiveId, baseId, s);
            if (rv.Client == null) throw new Exception("В описании версии отсутствует файл клиента.");

            // ---------- 1. Клиент, библиотеки, конфиг логирования ----------
            List<DownloadItem> files = new List<DownloadItem>();
            long clientSize = 0;
            string clientJar = paths.VersionJar(baseId);
            if (!Util.FileExistsWithSize(clientJar, rv.Client.Size))
            {
                files.Add(new DownloadItem { Url = rv.Client.Url, Dest = clientJar, Sha1 = rv.Client.Sha1, Size = rv.Client.Size, Label = "client" });
                clientSize += rv.Client.Size;
            }
            foreach (ResolvedLibrary rl in rv.Libraries)
            {
                if (rl.Artifact != null) AddLibItem(files, paths, rl.Artifact);
                foreach (Artifact n in rl.Natives) AddLibItem(files, paths, n);
            }
            string logConfigPath = null;
            if (rv.Logging != null && !string.IsNullOrEmpty(rv.Logging.Id))
            {
                logConfigPath = Path.Combine(paths.AssetsDir, "log_configs", rv.Logging.Id);
                if (!Util.FileExistsWithSize(logConfigPath, rv.Logging.Size))
                    files.Add(new DownloadItem { Url = rv.Logging.Url, Dest = logConfigPath, Sha1 = rv.Logging.Sha1, Size = rv.Logging.Size });
            }
            long libBytes = SumSizes(files) - clientSize;
            sink.Log("Minecraft " + entry.Id + ": библиотек " + rv.Libraries.Count + ", к загрузке файлов: " + files.Count + " (" + Util.HumanSize(libBytes + clientSize) + ").");
            if (files.Count > 0) sink.Set("Загрузка клиента и библиотек…", 0.05);
            await DownloadMany.RunAsync(files, 8, "Клиент и библиотеки", 0.04, 0.42, sink, ct).ConfigureAwait(false);

            // ---------- 2. Ресурсы (assets) ----------
            Dictionary<string, object> assetIndexJson = null;
            string indexId = string.IsNullOrEmpty(rv.AssetsIndexId) ? "legacy" : rv.AssetsIndexId;
            string indexDir = Path.Combine(paths.AssetsDir, "indexes");
            string indexPath = Path.Combine(indexDir, indexId + ".json");
            Util.EnsureDir(indexDir);
            bool existsIndex = File.Exists(indexPath) && (rv.AssetsIndexSize <= 0 || new FileInfo(indexPath).Length == rv.AssetsIndexSize);
            if (!existsIndex && !string.IsNullOrEmpty(rv.AssetsIndexUrl))
            {
                sink.Set("Загрузка списка ресурсов…", 0.43);
                await Http.DownloadAsync(rv.AssetsIndexUrl, indexPath, rv.AssetsIndexSha1, rv.AssetsIndexSize, ct, null).ConfigureAwait(false);
            }
            if (File.Exists(indexPath))
            {
                try { assetIndexJson = Json.ParseObject(File.ReadAllText(indexPath)); } catch { assetIndexJson = null; }
            }
            if (assetIndexJson == null)
            {
                sink.Log("Список ресурсов недоступен — пропускаю загрузку ресурсов.", LogKind.Warn);
            }
            else
            {
                Dictionary<string, object> objects = Json.GetObj(assetIndexJson, "objects") ?? new Dictionary<string, object>();
                Dictionary<string, long> hashSizes = new Dictionary<string, long>();
                foreach (KeyValuePair<string, object> kv in objects)
                {
                    Dictionary<string, object> o = kv.Value as Dictionary<string, object>;
                    if (o == null) continue;
                    string hash = Json.GetStr(o, "hash");
                    if (string.IsNullOrEmpty(hash) || hash.Length < 2) continue;
                    hashSizes[hash] = Json.GetLong(o, "size");
                }
                List<DownloadItem> assetItems = new List<DownloadItem>();
                foreach (KeyValuePair<string, long> kv in hashSizes)
                {
                    string hash = kv.Key;
                    string dest = Path.Combine(paths.AssetsDir, "objects", hash.Substring(0, 2), hash);
                    if (Util.FileExistsWithSize(dest, kv.Value)) continue;
                    assetItems.Add(new DownloadItem { Url = "https://resources.download.minecraft.net/" + hash.Substring(0, 2) + "/" + hash, Dest = dest, Sha1 = hash, Size = kv.Value });
                }
                sink.Log("Ресурсы: " + objects.Count + " объектов, уникальных файлов " + hashSizes.Count + ", к загрузке " + assetItems.Count + " (" + Util.HumanSize(SumSizes(assetItems)) + ").");
                await DownloadMany.RunAsync(assetItems, 12, "Загрузка ресурсов", 0.45, 0.90, sink, ct).ConfigureAwait(false);

                bool virt = Json.GetBool(assetIndexJson, "virtual", false);
                bool mapRes = Json.GetBool(assetIndexJson, "map_to_resources", false);
                if (virt || mapRes)
                {
                    sink.Set("Подготовка ресурсов для старой версии…", 0.905);
                    CopyVirtualAssets(paths, indexId, objects, mapRes, virt);
                }
            }

            // ---------- 3. Нативные библиотеки (старый формат) ----------
            string nativesDir = paths.NativesDir(effectiveId);
            List<ResolvedLibrary> legacyNatives = new List<ResolvedLibrary>();
            foreach (ResolvedLibrary rl in rv.Libraries) if (rl.Natives.Count > 0) legacyNatives.Add(rl);
            if (legacyNatives.Count > 0)
            {
                StringBuilder stamp = new StringBuilder();
                foreach (ResolvedLibrary rl in legacyNatives)
                    foreach (Artifact n in rl.Natives) stamp.Append(n.Path).Append('|');
                string stampHash = Util.Sha1Hex(stamp.ToString());
                string stampPath = Path.Combine(nativesDir, ".extracted");
                string oldStamp = "";
                try { if (File.Exists(stampPath)) oldStamp = File.ReadAllText(stampPath).Trim(); } catch { }
                if (oldStamp != stampHash || !Directory.Exists(nativesDir))
                {
                    sink.Set("Распаковка нативных библиотек…", 0.91);
                    try { if (Directory.Exists(nativesDir)) Directory.Delete(nativesDir, true); } catch { }
                    Util.EnsureDir(nativesDir);
                    foreach (ResolvedLibrary rl in legacyNatives)
                    {
                        foreach (Artifact n in rl.Natives)
                        {
                            string jar = Path.Combine(paths.LibrariesDir, n.Path.Replace('/', Path.DirectorySeparatorChar));
                            if (!File.Exists(jar)) continue;
                            try { ExtractNatives(jar, nativesDir, rl.ExtractExclude); }
                            catch (Exception ex) { sink.Log("Не удалось распаковать " + n.Path + ": " + ex.Message, LogKind.Warn); }
                        }
                    }
                    try { File.WriteAllText(stampPath, stampHash); } catch { }
                }
            }
            else
            {
                Util.EnsureDir(nativesDir);
            }

            // ---------- 4. Java ----------
            sink.Set("Проверка Java…", 0.91);
            string javaExe = await JavaRuntime.EnsureAsync(s, paths, rv.JavaMajor, rv.JavaComponent, sink, 0.91, 0.995, ct).ConfigureAwait(false);

            sink.Set("Установка завершена", 1.0);
            InstallResult res = new InstallResult();
            res.Version = rv;
            res.JavaExe = javaExe;
            res.NativesDir = nativesDir;
            res.VersionId = effectiveId;
            res.BaseId = baseId;
            res.EffectiveGameDir = paths.GameDir;
            res.UsedFabric = s.FabricEnabled;
            res.FabricLoaderUsed = fabricLoaderUsed;
            return res;
        }

        private static void AddLibItem(List<DownloadItem> files, GamePaths paths, Artifact a)
        {
            if (a == null || string.IsNullOrEmpty(a.Url) || string.IsNullOrEmpty(a.Path)) return;
            string dest = Path.Combine(paths.LibrariesDir, a.Path.Replace('/', Path.DirectorySeparatorChar));
            if (Util.FileExistsWithSize(dest, a.Size)) return;
            files.Add(new DownloadItem { Url = a.Url, Dest = dest, Sha1 = a.Sha1, Size = a.Size });
        }

        private static void ExtractNatives(string jarPath, string nativesDir, List<string> excludes)
        {
            using (ZipArchive zip = ZipFile.OpenRead(jarPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName;
                    if (name.EndsWith("/") || name.EndsWith("\\")) continue;
                    if (name.Contains("..")) continue;
                    bool skip = false;
                    foreach (string ex in excludes)
                    {
                        if (ex.Length > 0 && name.StartsWith(ex, StringComparison.OrdinalIgnoreCase)) { skip = true; break; }
                    }
                    if (skip) continue;
                    string dest = Path.Combine(nativesDir, name.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
                    Util.EnsureDir(Path.GetDirectoryName(dest));
                    try { entry.ExtractToFile(dest, true); } catch { }
                }
            }
        }

        private static void CopyVirtualAssets(GamePaths paths, string indexId, Dictionary<string, object> objects, bool mapRes, bool virt)
        {
            foreach (KeyValuePair<string, object> kv in objects)
            {
                Dictionary<string, object> o = kv.Value as Dictionary<string, object>;
                if (o == null) continue;
                string hash = Json.GetStr(o, "hash");
                long size = Json.GetLong(o, "size");
                if (string.IsNullOrEmpty(hash) || hash.Length < 2) continue;
                string src = Path.Combine(paths.AssetsDir, "objects", hash.Substring(0, 2), hash);
                if (!File.Exists(src)) continue;
                List<string> targets = new List<string>();
                string name = kv.Key.Replace('/', Path.DirectorySeparatorChar);
                if (name.Contains("..") || Path.IsPathRooted(name)) continue;
                if (mapRes) targets.Add(Path.Combine(paths.GameDir, "resources", name));
                if (virt) targets.Add(Path.Combine(paths.AssetsDir, "virtual", indexId, name));
                foreach (string dst in targets)
                {
                    try
                    {
                        if (Util.FileExistsWithSize(dst, size)) continue;
                        Util.EnsureDir(Path.GetDirectoryName(dst));
                        File.Copy(src, dst, true);
                    }
                    catch { }
                }
            }
        }
    }
}
