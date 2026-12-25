using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    /// <summary>Краткая информация о моде из результатов поиска Modrinth.</summary>
    public class ModHit
    {
        public string ProjectId = "", Slug = "", Title = "", Description = "", Author = "", IconUrl = "", License = "";
        public long Downloads, Follows;
        public DateTime UpdatedUtc;
        public List<string> Categories = new List<string>();
        public List<string> Versions = new List<string>();
    }

    public class ModSearchResult
    {
        public List<ModHit> Hits = new List<ModHit>();
        public int TotalHits, Offset, Limit;
        public bool HasMore { get { return Hits.Count > 0 && Offset + Hits.Count < TotalHits; } }
    }

    public class ModFile
    {
        public string Filename = "", Url = "", Sha1 = "";
        public long Size;
        public bool Primary;
    }

    public class ModDependency
    {
        public string VersionId = "", ProjectId = "", DependencyType = "";
    }

    public class ModVersion
    {
        public string Id = "", ProjectId = "", Name = "", VersionNumber = "", VersionType = "", Changelog = "";
        public long Downloads;
        public DateTime PublishedUtc;
        public List<string> GameVersions = new List<string>();
        public List<string> Loaders = new List<string>();
        public List<ModFile> Files = new List<ModFile>();
        public List<ModDependency> Dependencies = new List<ModDependency>();

        public ModFile PrimaryFile
        {
            get
            {
                for (int i = 0; i < Files.Count; i++) if (Files[i].Primary) return Files[i];
                return Files.Count > 0 ? Files[0] : null;
            }
        }
    }

    public class ModProjectInfo
    {
        public string Id = "", Slug = "", Title = "", Description = "", IconUrl = "";
    }

    /// <summary>Запись об установленном лаунчером моде (хранится в %APPDATA%\ZebroYLauncher\mods.json).</summary>
    public class ModInstallRecord
    {
        public string ProjectId = "", VersionId = "", Title = "", Slug = "", VersionNumber = "", Author = "";
        public string FileName = "", Sha1 = "", IconUrl = "", Description = "";
        public string Url = ""; // прямая ссылка на файл версии (для экспорта своей сборки)
        public string Kind = "mod"; // mod | resourcepack | shader
        public long Size;
        public DateTime InstalledUtc;
    }

    /// <summary>Клиент открытого API Modrinth (поиск, версии, зависимости, установка модов для Fabric).</summary>
    public static class Modrinth
    {
        public const string ApiBase = "https://api.modrinth.com/v2";
        public const string SiteBase = "https://modrinth.com/mod/";

        public static string ModsDir(Settings s)
        {
            return Path.Combine(s.EffectiveGameDir, "mods");
        }

        // ---------- Типы проектов: моды, ресурспаки, шейдеры ----------
        public static string NormalizeKind(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return "mod";
            string k = kind.Trim().ToLowerInvariant();
            if (k == "resourcepack" || k == "resourcepacks" || k == "rp" || k == "ресурспак" || k == "ресурспаки") return "resourcepack";
            if (k == "shader" || k == "shaders" || k == "шейдер" || k == "шейдеры") return "shader";
            return "mod";
        }

        /// <summary>Имя папки в каталоге игры для данного типа: mods / resourcepacks / shaderpacks.</summary>
        public static string KindDirName(string kind)
        {
            string k = NormalizeKind(kind);
            if (k == "resourcepack") return "resourcepacks";
            if (k == "shader") return "shaderpacks";
            return "mods";
        }

        public static string KindDir(Settings s, string kind)
        {
            return Path.Combine(s.EffectiveGameDir, KindDirName(kind));
        }

        /// <summary>Раздел modrinth.com для типа проекта: mod / resourcepack / shader.</summary>
        public static string KindSitePath(string kind)
        {
            string k = NormalizeKind(kind);
            if (k == "resourcepack") return "resourcepack";
            if (k == "shader") return "shader";
            return "mod";
        }

        /// <summary>Фильтр загрузчика для типа проекта: моды — fabric, шейдеры — iris, ресурспаки — без фильтра.</summary>
        public static string KindLoader(string kind)
        {
            string k = NormalizeKind(kind);
            if (k == "resourcepack") return null;
            if (k == "shader") return "iris";
            return "fabric";
        }

        /// <summary>Ссылка на страницу проекта на modrinth.com. kindSite — раздел сайта (mod/resourcepack/shader).</summary>
        public static string ProjectUrl(string kind, string slugOrId)
        {
            if (string.IsNullOrEmpty(slugOrId)) return "";
            return "https://modrinth.com/" + KindSitePath(kind) + "/" + slugOrId;
        }

        public static string RegistryPath { get { return Path.Combine(Settings.DataDir, "mods.json"); } }

        // ---------- URL ----------
        public static string SearchUrl(string query, string mcVersion, string loader, string sort, int offset, int limit)
        {
            List<string> facets = new List<string>();
            facets.Add("[\"project_type:mod\"]");
            if (!string.IsNullOrEmpty(loader)) facets.Add("[\"categories:" + loader + "\"]");
            if (!string.IsNullOrEmpty(mcVersion)) facets.Add("[\"versions:" + mcVersion + "\"]");
            string facetsJson = "[" + string.Join(",", facets.ToArray()) + "]";
            string index = string.IsNullOrEmpty(sort) ? "relevance" : sort;
            return ApiBase + "/search?query=" + Uri.EscapeDataString(query ?? "") +
                "&facets=" + Uri.EscapeDataString(facetsJson) +
                "&index=" + Uri.EscapeDataString(index) +
                "&offset=" + offset.ToString(CultureInfo.InvariantCulture) +
                "&limit=" + limit.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>URL поиска с учётом типа проекта (мод / ресурспак / шейдер) и его загрузчика.</summary>
        public static string SearchUrlKind(string query, string mcVersion, string kind, string sort, int offset, int limit)
        {
            string k = NormalizeKind(kind);
            List<string> facets = new List<string>();
            facets.Add("[\"project_type:" + k + "\"]");
            string loader = KindLoader(k);
            if (!string.IsNullOrEmpty(loader)) facets.Add("[\"categories:" + loader + "\"]");
            if (!string.IsNullOrEmpty(mcVersion)) facets.Add("[\"versions:" + mcVersion + "\"]");
            string facetsJson = "[" + string.Join(",", facets.ToArray()) + "]";
            string index = string.IsNullOrEmpty(sort) ? "relevance" : sort;
            return ApiBase + "/search?query=" + Uri.EscapeDataString(query ?? "") +
                "&facets=" + Uri.EscapeDataString(facetsJson) +
                "&index=" + Uri.EscapeDataString(index) +
                "&offset=" + offset.ToString(CultureInfo.InvariantCulture) +
                "&limit=" + limit.ToString(CultureInfo.InvariantCulture);
        }

        public static string VersionsUrlKind(string projectId, string mcVersion, string kind)
        {
            return VersionsUrl(projectId, mcVersion, KindLoader(kind));
        }

        public static string VersionsUrl(string projectId, string mcVersion, string loader)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(ApiBase).Append("/project/").Append(Uri.EscapeDataString(projectId ?? "")).Append("/version");
            bool first = true;
            if (!string.IsNullOrEmpty(loader))
            {
                sb.Append(first ? '?' : '&').Append("loaders=").Append(Uri.EscapeDataString("[\"" + loader + "\"]"));
                first = false;
            }
            if (!string.IsNullOrEmpty(mcVersion))
            {
                sb.Append(first ? '?' : '&').Append("game_versions=").Append(Uri.EscapeDataString("[\"" + mcVersion + "\"]"));
            }
            return sb.ToString();
        }

        // ---------- Дата ----------
        public static DateTime ParseUtc(string s)
        {
            if (string.IsNullOrEmpty(s)) return DateTime.MinValue;
            try
            {
                DateTime dt;
                if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt)) return dt;
            }
            catch { }
            return DateTime.MinValue;
        }

        // ---------- Разбор JSON ----------
        public static ModSearchResult ParseSearch(string json)
        {
            ModSearchResult res = new ModSearchResult();
            Dictionary<string, object> d = Json.ParseObject(json);
            if (d == null) return res;
            res.TotalHits = Json.GetInt(d, "total_hits", 0);
            res.Offset = Json.GetInt(d, "offset", 0);
            res.Limit = Json.GetInt(d, "limit", 0);
            object[] hits = Json.GetArr(d, "hits");
            if (hits != null)
            {
                foreach (object o in hits)
                {
                    Dictionary<string, object> h = o as Dictionary<string, object>;
                    if (h == null) continue;
                    ModHit hit = new ModHit();
                    hit.ProjectId = Json.GetStr(h, "project_id", "");
                    hit.Slug = Json.GetStr(h, "slug", "");
                    hit.Title = Json.GetStr(h, "title", "");
                    hit.Description = Json.GetStr(h, "description", "");
                    hit.Author = Json.GetStr(h, "author", "");
                    hit.IconUrl = Json.GetStr(h, "icon_url", "");
                    hit.License = Json.GetStr(h, "license", "");
                    hit.Downloads = Json.GetLong(h, "downloads", 0);
                    hit.Follows = Json.GetLong(h, "follows", 0);
                    hit.UpdatedUtc = ParseUtc(Json.GetStr(h, "date_modified", ""));
                    ReadStrings(Json.GetArr(h, "categories"), hit.Categories);
                    ReadStrings(Json.GetArr(h, "versions"), hit.Versions);
                    if (!string.IsNullOrEmpty(hit.ProjectId)) res.Hits.Add(hit);
                }
            }
            return res;
        }

        private static void ReadStrings(object[] arr, List<string> into)
        {
            if (arr == null) return;
            foreach (object o in arr)
            {
                string s = o as string;
                if (!string.IsNullOrEmpty(s)) into.Add(s);
            }
        }

        private static ModFile ParseFile(Dictionary<string, object> d)
        {
            if (d == null) return null;
            ModFile f = new ModFile();
            f.Filename = Json.GetStr(d, "filename", "");
            f.Url = Json.GetStr(d, "url", "");
            f.Size = Json.GetLong(d, "size", 0);
            f.Primary = Json.GetBool(d, "primary", false);
            Dictionary<string, object> hashes = Json.GetObj(d, "hashes");
            f.Sha1 = Json.GetStr(hashes, "sha1", "");
            if (string.IsNullOrEmpty(f.Filename) || string.IsNullOrEmpty(f.Url)) return null;
            // защита от путей вида ..\ в имени файла
            f.Filename = Path.GetFileName(f.Filename);
            if (string.IsNullOrEmpty(f.Filename)) return null;
            return f;
        }

        public static ModVersion ParseVersion(Dictionary<string, object> d)
        {
            if (d == null) return null;
            ModVersion v = new ModVersion();
            v.Id = Json.GetStr(d, "id", "");
            v.ProjectId = Json.GetStr(d, "project_id", "");
            v.Name = Json.GetStr(d, "name", "");
            v.VersionNumber = Json.GetStr(d, "version_number", "");
            v.VersionType = Json.GetStr(d, "version_type", "");
            v.Changelog = Json.GetStr(d, "changelog", "");
            v.Downloads = Json.GetLong(d, "downloads", 0);
            v.PublishedUtc = ParseUtc(Json.GetStr(d, "date_published", ""));
            ReadStrings(Json.GetArr(d, "game_versions"), v.GameVersions);
            ReadStrings(Json.GetArr(d, "loaders"), v.Loaders);
            object[] files = Json.GetArr(d, "files");
            if (files != null)
            {
                foreach (object o in files)
                {
                    ModFile f = ParseFile(o as Dictionary<string, object>);
                    if (f != null) v.Files.Add(f);
                }
            }
            object[] deps = Json.GetArr(d, "dependencies");
            if (deps != null)
            {
                foreach (object o in deps)
                {
                    Dictionary<string, object> dd = o as Dictionary<string, object>;
                    if (dd == null) continue;
                    ModDependency dep = new ModDependency();
                    dep.VersionId = Json.GetStr(dd, "version_id", "");
                    dep.ProjectId = Json.GetStr(dd, "project_id", "");
                    dep.DependencyType = Json.GetStr(dd, "dependency_type", "");
                    if (!string.IsNullOrEmpty(dep.VersionId) || !string.IsNullOrEmpty(dep.ProjectId)) v.Dependencies.Add(dep);
                }
            }
            return string.IsNullOrEmpty(v.Id) ? null : v;
        }

        public static ModProjectInfo ParseProject(Dictionary<string, object> d)
        {
            if (d == null) return null;
            ModProjectInfo p = new ModProjectInfo();
            p.Id = Json.GetStr(d, "id", "");
            p.Slug = Json.GetStr(d, "slug", "");
            p.Title = Json.GetStr(d, "title", "");
            p.Description = Json.GetStr(d, "description", "");
            p.IconUrl = Json.GetStr(d, "icon_url", "");
            if (string.IsNullOrEmpty(p.Title)) p.Title = p.Slug;
            return p;
        }

        // ---------- Сетевые методы ----------
        public static async Task<ModSearchResult> SearchAsync(string query, string mcVersion, string loader, string sort, int offset, int limit, CancellationToken ct)
        {
            string url = SearchUrl(query, mcVersion, loader, sort, offset, limit);
            string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            return ParseSearch(text);
        }

        /// <summary>Поиск по каталогу Modrinth с учётом типа проекта (моды, ресурспаки, шейдеры).</summary>
        public static async Task<ModSearchResult> SearchKindAsync(string query, string mcVersion, string kind, string sort, int offset, int limit, CancellationToken ct)
        {
            string url = SearchUrlKind(query, mcVersion, kind, sort, offset, limit);
            string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            return ParseSearch(text);
        }

        /// <summary>Список версий проекта, подходящих под выбранную версию игры и загрузчик данного типа проекта.</summary>
        public static async Task<List<ModVersion>> GetVersionsKindAsync(string projectId, string mcVersion, string kind, CancellationToken ct)
        {
            return await GetVersionsAsync(projectId, mcVersion, KindLoader(kind), ct).ConfigureAwait(false);
        }

        public static async Task<List<ModVersion>> GetVersionsAsync(string projectId, string mcVersion, string loader, CancellationToken ct)
        {
            string url = VersionsUrl(projectId, mcVersion, loader);
            string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            object[] arr = Json.Parse(text) as object[];
            List<ModVersion> list = new List<ModVersion>();
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    ModVersion v = ParseVersion(o as Dictionary<string, object>);
                    if (v != null) list.Add(v);
                }
            }
            return list;
        }

        public static async Task<ModVersion> GetVersionAsync(string versionId, CancellationToken ct)
        {
            string url = ApiBase + "/version/" + Uri.EscapeDataString(versionId ?? "");
            Dictionary<string, object> d = await Http.GetJsonAsync(url, ct).ConfigureAwait(false);
            return ParseVersion(d);
        }

        public static async Task<ModProjectInfo> GetProjectAsync(string projectId, CancellationToken ct)
        {
            string url = ApiBase + "/project/" + Uri.EscapeDataString(projectId ?? "");
            Dictionary<string, object> d = await Http.GetJsonAsync(url, ct).ConfigureAwait(false);
            return ParseProject(d);
        }

        // ---------- Зависимости ----------
        /// <summary>Возвращает обязательные зависимости (рекурсивно), без самого мода.</summary>
        public static async Task<List<ModVersion>> ResolveDependenciesAsync(ModVersion root, string mcVersion, string loader, CancellationToken ct)
        {
            List<ModVersion> result = new List<ModVersion>();
            if (root == null) return result;
            HashSet<string> visitedProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> visitedVersions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Queue<ModVersion> queue = new Queue<ModVersion>();
            queue.Enqueue(root);
            if (!string.IsNullOrEmpty(root.Id)) visitedVersions.Add(root.Id);
            if (!string.IsNullOrEmpty(root.ProjectId)) visitedProjects.Add(root.ProjectId);

            while (queue.Count > 0)
            {
                ModVersion cur = queue.Dequeue();
                for (int i = 0; i < cur.Dependencies.Count; i++)
                {
                    ModDependency dep = cur.Dependencies[i];
                    if (dep == null || !string.Equals(dep.DependencyType, "required", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(dep.ProjectId) && visitedProjects.Contains(dep.ProjectId)) continue;
                    if (!string.IsNullOrEmpty(dep.VersionId) && visitedVersions.Contains(dep.VersionId)) continue;

                    ModVersion dv = null;
                    if (!string.IsNullOrEmpty(dep.VersionId))
                    {
                        dv = await GetVersionAsync(dep.VersionId, ct).ConfigureAwait(false);
                    }
                    else if (!string.IsNullOrEmpty(dep.ProjectId))
                    {
                        List<ModVersion> list = await GetVersionsAsync(dep.ProjectId, mcVersion, loader, ct).ConfigureAwait(false);
                        if (list.Count > 0) dv = list[0];
                    }
                    if (dv == null)
                    {
                        string what = !string.IsNullOrEmpty(dep.ProjectId) ? dep.ProjectId : dep.VersionId;
                        throw new Exception("Не удалось найти обязательную зависимость (" + what + ") для Minecraft " + mcVersion + " • " + loader + ".");
                    }
                    if (!string.IsNullOrEmpty(dv.Id))
                    {
                        if (visitedVersions.Contains(dv.Id)) continue;
                        visitedVersions.Add(dv.Id);
                    }
                    if (!string.IsNullOrEmpty(dv.ProjectId))
                    {
                        if (visitedProjects.Contains(dv.ProjectId)) continue;
                        visitedProjects.Add(dv.ProjectId);
                    }
                    result.Add(dv);
                    queue.Enqueue(dv);
                }
            }
            return result;
        }

        // ---------- Реестр установленных ----------
        public static List<ModInstallRecord> ParseInstalled(string json)
        {
            List<ModInstallRecord> list = new List<ModInstallRecord>();
            if (string.IsNullOrEmpty(json)) return list;
            Dictionary<string, object> d = Json.ParseObject(json);
            object[] arr = Json.GetArr(d, "mods");
            if (arr == null) return list;
            foreach (object o in arr)
            {
                Dictionary<string, object> m = o as Dictionary<string, object>;
                if (m == null) continue;
                ModInstallRecord r = new ModInstallRecord();
                r.ProjectId = Json.GetStr(m, "projectId", "");
                r.VersionId = Json.GetStr(m, "versionId", "");
                r.Title = Json.GetStr(m, "title", "");
                r.Slug = Json.GetStr(m, "slug", "");
                r.VersionNumber = Json.GetStr(m, "versionNumber", "");
                r.Author = Json.GetStr(m, "author", "");
                r.FileName = Json.GetStr(m, "fileName", "");
                r.Sha1 = Json.GetStr(m, "sha1", "");
                r.Url = Json.GetStr(m, "url", "");
                r.IconUrl = Json.GetStr(m, "iconUrl", "");
                r.Description = Json.GetStr(m, "description", "");
                r.Kind = NormalizeKind(Json.GetStr(m, "kind", "mod"));
                r.Size = Json.GetLong(m, "size", 0);
                r.InstalledUtc = ParseUtc(Json.GetStr(m, "installedUtc", ""));
                if (!string.IsNullOrEmpty(r.FileName) && !string.IsNullOrEmpty(r.ProjectId)) list.Add(r);
            }
            return list;
        }

        public static string SerializeInstalled(List<ModInstallRecord> list)
        {
            List<Dictionary<string, object>> arr = new List<Dictionary<string, object>>();
            if (list != null)
            {
                foreach (ModInstallRecord r in list)
                {
                    if (r == null) continue;
                    Dictionary<string, object> m = new Dictionary<string, object>();
                    m["projectId"] = r.ProjectId ?? "";
                    m["versionId"] = r.VersionId ?? "";
                    m["title"] = r.Title ?? "";
                    m["slug"] = r.Slug ?? "";
                    m["versionNumber"] = r.VersionNumber ?? "";
                    m["author"] = r.Author ?? "";
                    m["fileName"] = r.FileName ?? "";
                    m["sha1"] = r.Sha1 ?? "";
                    m["url"] = r.Url ?? "";
                    m["iconUrl"] = r.IconUrl ?? "";
                    m["description"] = r.Description ?? "";
                    m["kind"] = NormalizeKind(r.Kind);
                    m["size"] = r.Size;
                    m["installedUtc"] = r.InstalledUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    arr.Add(m);
                }
            }
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["version"] = 1;
            root["mods"] = arr.ToArray();
            return Json.Serialize(root);
        }

        public static List<ModInstallRecord> LoadInstalled()
        {
            try
            {
                if (File.Exists(RegistryPath)) return ParseInstalled(File.ReadAllText(RegistryPath, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось прочитать список установленных модов: " + ex.Message, LogKind.Warn);
            }
            return new List<ModInstallRecord>();
        }

        public static void SaveInstalled(List<ModInstallRecord> list)
        {
            try
            {
                Util.EnsureDir(Settings.DataDir);
                string tmp = RegistryPath + ".tmp";
                File.WriteAllText(tmp, SerializeInstalled(list), new UTF8Encoding(false));
                Util.SafeMove(tmp, RegistryPath, true);
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось сохранить список установленных модов: " + ex.Message, LogKind.Warn);
            }
        }

        public static ModInstallRecord FindInstalled(List<ModInstallRecord> list, string projectId)
        {
            if (list == null || string.IsNullOrEmpty(projectId)) return null;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i].ProjectId, projectId, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        /// <summary>Поиск установленной записи конкретного типа проекта (мод / ресурспак / шейдер).</summary>
        public static ModInstallRecord FindInstalled(List<ModInstallRecord> list, string projectId, string kind)
        {
            if (list == null || string.IsNullOrEmpty(projectId)) return null;
            string k = NormalizeKind(kind);
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].ProjectId, projectId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(NormalizeKind(list[i].Kind), k, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        /// <summary>Убирает из списка записи, файлы которых были удалены вручную (с учётом папки каждого типа).</summary>
        public static bool PruneMissing(List<ModInstallRecord> list, Settings s)
        {
            bool changed = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                string dir = KindDir(s, list[i].Kind);
                string path = Path.Combine(dir, list[i].FileName);
                if (!File.Exists(path)) { list.RemoveAt(i); changed = true; }
            }
            return changed;
        }

        // ---------- Установка ----------
        /// <summary>Скачивает мод и все его обязательные зависимости в папку mods. Возвращает список установленных записей.</summary>
        public static Task<List<ModInstallRecord>> InstallAsync(ModVersion root, ModHit rootHit, Settings s, string mcVersion, string loader, CancellationToken ct, Action<string> status)
        {
            return InstallKindAsync(root, rootHit, s, mcVersion, "mod", ct, status);
        }

        /// <summary>Скачивает проект выбранного типа (мод / ресурспак / шейдер) в соответствующую папку игры. Возвращает список установленных записей.</summary>
        public static async Task<List<ModInstallRecord>> InstallKindAsync(ModVersion root, ModHit rootHit, Settings s, string mcVersion, string kind, CancellationToken ct, Action<string> status)
        {
            string k = NormalizeKind(kind);
            string kindName = k == "resourcepack" ? "Ресурспак" : (k == "shader" ? "Шейдер" : "Мод");
            if (root == null) throw new Exception("Не удалось выбрать подходящую версию.");
            string loader = KindLoader(k);
            // Зависимости (Fabric-моды) разрешаем только для модов; у ресурспаков и шейдеров их не бывает.
            List<ModVersion> deps = (k == "mod" && !string.IsNullOrEmpty(loader))
                ? await ResolveDependenciesAsync(root, mcVersion, loader, ct).ConfigureAwait(false)
                : new List<ModVersion>();
            List<ModVersion> steps = new List<ModVersion>(deps);
            steps.Add(root);

            string dir = KindDir(s, k);
            Util.EnsureDir(dir);
            List<ModInstallRecord> installed = LoadInstalled();
            List<ModInstallRecord> added = new List<ModInstallRecord>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < steps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                ModVersion step = steps[i];
                bool isRoot = i == steps.Count - 1;
                ModFile file = step.PrimaryFile;
                if (file == null) throw new Exception("У версии «" + (string.IsNullOrEmpty(step.Name) ? step.Id : step.Name) + "» нет файла для скачивания.");

                string projectKey = string.IsNullOrEmpty(step.ProjectId) ? step.Id : step.ProjectId;
                if (!seen.Add(projectKey)) continue;

                ModInstallRecord existing = FindInstalled(installed, step.ProjectId, k);
                if (existing != null && string.Equals(existing.Sha1, file.Sha1, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(dir, existing.FileName)))
                {
                    if (isRoot) throw new Exception(kindName + " «" + (string.IsNullOrEmpty(existing.Title) ? step.Name : existing.Title) + "» уже установлен.");
                    continue;
                }

                // метаданные проекта
                string title = "", slug = "", iconUrl = "", desc = "", author = "";
                if (isRoot && rootHit != null)
                {
                    title = rootHit.Title; slug = rootHit.Slug; iconUrl = rootHit.IconUrl; desc = rootHit.Description; author = rootHit.Author;
                }
                else
                {
                    try
                    {
                        ModProjectInfo p = await GetProjectAsync(step.ProjectId, ct).ConfigureAwait(false);
                        if (p != null) { title = p.Title; slug = p.Slug; iconUrl = p.IconUrl; desc = p.Description; }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
                if (string.IsNullOrEmpty(title)) title = string.IsNullOrEmpty(step.Name) ? file.Filename : step.Name;

                if (status != null)
                    status("Скачивание: " + title + "  •  " + Util.HumanSize(file.Size));

                string dest = Path.Combine(dir, file.Filename);
                try
                {
                    await Http.DownloadAsync(file.Url, dest, file.Sha1, file.Size, ct, null, 3).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    throw new Exception("Не удалось скачать «" + title + "»: " + ex.Message, ex);
                }

                // убираем старую версию этого же проекта, если файл назывался иначе
                if (existing != null)
                {
                    if (!string.Equals(existing.FileName, file.Filename, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(Path.Combine(dir, existing.FileName)); } catch { }
                    }
                    installed.Remove(existing);
                }
                // чужой файл с тем же именем в той же папке — просто заменяем запись
                for (int j = installed.Count - 1; j >= 0; j--)
                {
                    if (string.Equals(NormalizeKind(installed[j].Kind), k, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(installed[j].FileName, file.Filename, StringComparison.OrdinalIgnoreCase)) installed.RemoveAt(j);
                }

                ModInstallRecord rec = new ModInstallRecord();
                rec.ProjectId = step.ProjectId;
                rec.VersionId = step.Id;
                rec.Title = title;
                rec.Slug = slug;
                rec.VersionNumber = step.VersionNumber;
                rec.Author = author;
                rec.FileName = file.Filename;
                rec.Sha1 = file.Sha1;
                rec.Url = file.Url ?? "";
                rec.IconUrl = iconUrl;
                rec.Description = desc;
                rec.Kind = k;
                rec.Size = file.Size;
                rec.InstalledUtc = DateTime.UtcNow;
                installed.Add(rec);
                SaveInstalled(installed);
                added.Add(rec);
            }
            return added;
        }
    }
}
