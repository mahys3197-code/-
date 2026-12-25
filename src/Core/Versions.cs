using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    public class VersionEntry
    {
        public string Id, Type, Url, Sha1;
        public DateTime ReleaseTime;
        public bool IsLatestRelease, IsLatestSnapshot;

        public string TypeLabel
        {
            get
            {
                if (IsLatestRelease) return "последний релиз";
                switch (Type)
                {
                    case "release": return "релиз";
                    case "snapshot": return "снапшот";
                    case "old_beta": return "бета";
                    case "old_alpha": return "альфа";
                    default: return Type ?? "";
                }
            }
        }

        public bool IsOld { get { return Type == "old_beta" || Type == "old_alpha"; } }
    }

    public class VersionManifest
    {
        public const string ManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        public List<VersionEntry> Versions = new List<VersionEntry>();
        public string LatestRelease = "", LatestSnapshot = "";

        public static string CachePath { get { return Path.Combine(Settings.CacheDir, "version_manifest_v2.json"); } }

        public VersionEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (VersionEntry v in Versions) if (v.Id == id) return v;
            return null;
        }

        public VersionEntry Latest
        {
            get
            {
                VersionEntry v = Find(LatestRelease);
                if (v == null && Versions.Count > 0) v = Versions[0];
                return v;
            }
        }

        /// <summary>Загружает манифест из сети; при ошибке использует кэш.</summary>
        public static async Task<VersionManifest> LoadAsync(bool forceRefresh, CancellationToken ct, bool networkFirst = true)
        {
            Exception netErr = null;
            if (networkFirst)
            {
                try
                {
                    string text = await Http.GetStringAsync(ManifestUrl, ct).ConfigureAwait(false);
                    VersionManifest m = Parse(text);
                    try
                    {
                        Util.EnsureDir(Settings.CacheDir);
                        string tmp = CachePath + ".tmp";
                        File.WriteAllText(tmp, text);
                        if (File.Exists(CachePath)) File.Delete(CachePath);
                        File.Move(tmp, CachePath);
                    }
                    catch { }
                    return m;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { netErr = ex; }
            }
            VersionManifest cached = LoadCache();
            if (cached != null)
            {
                if (netErr != null) LogStore.Add("Нет связи с Mojang, используется сохранённый список версий. " + netErr.Message, LogKind.Warn);
                return cached;
            }
            if (netErr != null) throw netErr;
            throw new Exception("Не удалось получить список версий Minecraft.");
        }

        public static VersionManifest LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath)) return null;
                return Parse(File.ReadAllText(CachePath));
            }
            catch { return null; }
        }

        public static VersionManifest Parse(string text)
        {
            Dictionary<string, object> d = Json.ParseObject(text);
            if (d == null) throw new Exception("Некорректный список версий.");
            VersionManifest m = new VersionManifest();
            Dictionary<string, object> latest = Json.GetObj(d, "latest");
            if (latest != null)
            {
                m.LatestRelease = Json.GetStr(latest, "release", "");
                m.LatestSnapshot = Json.GetStr(latest, "snapshot", "");
            }
            object[] arr = Json.GetArr(d, "versions");
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    Dictionary<string, object> vo = o as Dictionary<string, object>;
                    if (vo == null) continue;
                    VersionEntry v = new VersionEntry();
                    v.Id = Json.GetStr(vo, "id", "");
                    v.Type = Json.GetStr(vo, "type", "release");
                    v.Url = Json.GetStr(vo, "url", "");
                    v.Sha1 = Json.GetStr(vo, "sha1", "");
                    DateTime dt;
                    if (DateTime.TryParse(Json.GetStr(vo, "releaseTime", ""), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt)) v.ReleaseTime = dt; else v.ReleaseTime = DateTime.MinValue;
                    v.IsLatestRelease = v.Type == "release" && v.Id == m.LatestRelease;
                    v.IsLatestSnapshot = v.Type == "snapshot" && v.Id == m.LatestSnapshot;
                    if (!string.IsNullOrEmpty(v.Id)) m.Versions.Add(v);
                }
            }
            return m;
        }
    }

    /// <summary>Контекст для проверки правил (rules) из описания версии.</summary>
    public class RuleContext
    {
        public string OsName = Util.OsName();
        public string OsArch = Util.OsArch();
        public string OsVersion = Util.OsVersion();
        public Dictionary<string, bool> Features = new Dictionary<string, bool>();
    }

    public static class Rules
    {
        public static RuleContext MakeContext(Settings s, bool customResolution)
        {
            RuleContext c = new RuleContext();
            c.Features["is_demo_user"] = false;
            c.Features["has_custom_resolution"] = customResolution;
            c.Features["has_quick_plays_support"] = false;
            c.Features["is_quick_play_singleplayer"] = false;
            c.Features["is_quick_play_multiplayer"] = false;
            c.Features["is_quick_play_realms"] = false;
            return c;
        }

        public static bool Allow(object[] rules, RuleContext ctx)
        {
            if (rules == null || rules.Length == 0) return true;
            bool allowed = false;
            foreach (object ro in rules)
            {
                Dictionary<string, object> rule = ro as Dictionary<string, object>;
                if (rule == null) continue;
                string action = Json.GetStr(rule, "action", "allow");
                if (Matches(rule, ctx)) allowed = (action == "allow");
            }
            return allowed;
        }

        private static bool Matches(Dictionary<string, object> rule, RuleContext ctx)
        {
            Dictionary<string, object> os = Json.GetObj(rule, "os");
            if (os != null)
            {
                string name = Json.GetStr(os, "name");
                if (!string.IsNullOrEmpty(name) && !string.Equals(name, ctx.OsName, StringComparison.OrdinalIgnoreCase)) return false;
                string arch = Json.GetStr(os, "arch");
                if (!string.IsNullOrEmpty(arch) && !string.Equals(arch, ctx.OsArch, StringComparison.OrdinalIgnoreCase)) return false;
                string ver = Json.GetStr(os, "version");
                if (!string.IsNullOrEmpty(ver))
                {
                    try { if (!Regex.IsMatch(ctx.OsVersion, ver)) return false; }
                    catch { return false; }
                }
                Dictionary<string, object> range = Json.GetObj(os, "versionRange");
                if (range != null)
                {
                    string min = Json.GetStr(range, "min");
                    string max = Json.GetStr(range, "max");
                    if (!string.IsNullOrEmpty(min) && Util.CompareVersions(ctx.OsVersion, min) < 0) return false;
                    if (!string.IsNullOrEmpty(max) && Util.CompareVersions(ctx.OsVersion, max) >= 0) return false;
                }
            }
            Dictionary<string, object> feats = Json.GetObj(rule, "features");
            if (feats != null)
            {
                foreach (KeyValuePair<string, object> kv in feats)
                {
                    bool expected;
                    try { expected = Convert.ToBoolean(kv.Value, CultureInfo.InvariantCulture); } catch { expected = false; }
                    bool actual = false;
                    ctx.Features.TryGetValue(kv.Key, out actual);
                    if (actual != expected) return false;
                }
            }
            return true;
        }
    }

    public class Artifact
    {
        public string Path, Url, Sha1;
        public long Size;
    }

    public class ResolvedLibrary
    {
        public string Name;
        public Artifact Artifact;
        public List<Artifact> Natives = new List<Artifact>();
        public List<string> ExtractExclude = new List<string>();
    }

    public class LoggingFile
    {
        public string Id, Url, Sha1, Argument;
        public long Size;
    }

    public class ResolvedVersion
    {
        public string Id, BaseId, MainClass, Type;
        public string AssetsIndexId, AssetsIndexUrl, AssetsIndexSha1;
        public long AssetsIndexSize;
        public int JavaMajor = 8;
        public string JavaComponent = "";
        public List<ResolvedLibrary> Libraries = new List<ResolvedLibrary>();
        public List<object> JvmArgs = new List<object>();
        public List<object> GameArgs = new List<object>();
        public List<object> DefaultUserJvm = new List<object>();
        public string LegacyArgs;
        public Artifact Client;
        public LoggingFile Logging;
    }

    public static class VersionResolver
    {
        /// <summary>Ключ библиотеки для дедупликации: group:artifact[:classifier] (без версии).</summary>
        public static string LibraryKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string n = name;
            int at = n.IndexOf('@');
            if (at >= 0) n = n.Substring(0, at);
            string[] p = n.Split(':');
            if (p.Length >= 4) return p[0] + ":" + p[1] + ":" + p[3];
            if (p.Length >= 2) return p[0] + ":" + p[1];
            return n;
        }

        private static void AddLibraries(List<object> target, HashSet<string> seen, object[] source)
        {
            if (source == null) return;
            foreach (object o in source)
            {
                Dictionary<string, object> lib = o as Dictionary<string, object>;
                if (lib == null) continue;
                string key = LibraryKey(Json.GetStr(lib, "name"));
                if (seen.Add(key)) target.Add(o);
            }
        }

        /// <summary>Объединяет родительскую версию (ванилла) и дочерний профиль Fabric.</summary>
        public static Dictionary<string, object> MergeVersions(Dictionary<string, object> parent, Dictionary<string, object> child, string effectiveId)
        {
            Dictionary<string, object> eff = new Dictionary<string, object>(parent);
            eff["id"] = effectiveId;
            string mc = Json.GetStr(child, "mainClass");
            if (!string.IsNullOrEmpty(mc)) eff["mainClass"] = mc;
            if (!eff.ContainsKey("type") && child.ContainsKey("type")) eff["type"] = child["type"];

            List<object> libs = new List<object>();
            HashSet<string> seen = new HashSet<string>();
            AddLibraries(libs, seen, Json.GetArr(child, "libraries"));
            AddLibraries(libs, seen, Json.GetArr(parent, "libraries"));
            eff["libraries"] = libs.ToArray();

            Dictionary<string, object> pa = Json.GetObj(parent, "arguments");
            Dictionary<string, object> ca = Json.GetObj(child, "arguments");
            if (pa != null || ca != null)
            {
                List<object> game = new List<object>();
                List<object> jvm = new List<object>();
                if (pa != null)
                {
                    object[] g = Json.GetArr(pa, "game"); if (g != null) game.AddRange(g);
                    object[] j = Json.GetArr(pa, "jvm"); if (j != null) jvm.AddRange(j);
                }
                if (ca != null)
                {
                    object[] g = Json.GetArr(ca, "game"); if (g != null) game.AddRange(g);
                    object[] j = Json.GetArr(ca, "jvm"); if (j != null) jvm.AddRange(j);
                }
                Dictionary<string, object> na = new Dictionary<string, object>();
                na["game"] = game.ToArray();
                na["jvm"] = jvm.ToArray();
                eff["arguments"] = na;
                eff.Remove("minecraftArguments");
            }
            return eff;
        }

        public static ResolvedVersion Resolve(Dictionary<string, object> effective, string effectiveId, string baseId, Settings settings)
        {
            ResolvedVersion rv = new ResolvedVersion();
            rv.Id = effectiveId;
            rv.BaseId = baseId;
            rv.MainClass = Json.GetStr(effective, "mainClass", "");
            rv.Type = Json.GetStr(effective, "type", "release");
            rv.LegacyArgs = Json.GetStr(effective, "minecraftArguments");

            Dictionary<string, object> ai = Json.GetObj(effective, "assetIndex");
            if (ai != null)
            {
                rv.AssetsIndexId = Json.GetStr(ai, "id");
                rv.AssetsIndexUrl = Json.GetStr(ai, "url");
                rv.AssetsIndexSha1 = Json.GetStr(ai, "sha1");
                rv.AssetsIndexSize = Json.GetLong(ai, "size");
            }
            else
            {
                rv.AssetsIndexId = Json.GetStr(effective, "assets", "legacy");
            }

            Dictionary<string, object> jv = Json.GetObj(effective, "javaVersion");
            if (jv != null)
            {
                rv.JavaMajor = Json.GetInt(jv, "majorVersion", 8);
                rv.JavaComponent = Json.GetStr(jv, "component", "");
            }
            else
            {
                rv.JavaMajor = 8;
                rv.JavaComponent = "";
            }

            Dictionary<string, object> dl = Json.GetObj(effective, "downloads");
            Dictionary<string, object> cl = dl != null ? Json.GetObj(dl, "client") : null;
            if (cl != null)
            {
                rv.Client = new Artifact { Path = "client.jar", Url = Json.GetStr(cl, "url"), Sha1 = Json.GetStr(cl, "sha1"), Size = Json.GetLong(cl, "size") };
            }

            Dictionary<string, object> lg = Json.GetObj(effective, "logging");
            Dictionary<string, object> lc = lg != null ? Json.GetObj(lg, "client") : null;
            if (lc != null)
            {
                Dictionary<string, object> lf = Json.GetObj(lc, "file");
                if (lf != null && !string.IsNullOrEmpty(Json.GetStr(lf, "url")))
                {
                    rv.Logging = new LoggingFile { Id = Json.GetStr(lf, "id"), Url = Json.GetStr(lf, "url"), Sha1 = Json.GetStr(lf, "sha1"), Size = Json.GetLong(lf, "size"), Argument = Json.GetStr(lc, "argument", "-Dlog4j.configurationFile=${path}") };
                }
            }

            RuleContext ctx = Rules.MakeContext(settings, false);
            object[] libsRaw = Json.GetArr(effective, "libraries");
            if (libsRaw != null)
            {
                foreach (object lo in libsRaw)
                {
                    Dictionary<string, object> lib = lo as Dictionary<string, object>;
                    if (lib == null) continue;
                    if (!Rules.Allow(Json.GetArr(lib, "rules"), ctx)) continue;
                    string name = Json.GetStr(lib, "name", "");
                    Dictionary<string, object> downloads = Json.GetObj(lib, "downloads");
                    ResolvedLibrary rl = new ResolvedLibrary();
                    rl.Name = name;
                    bool has = false;

                    if (downloads != null)
                    {
                        Dictionary<string, object> art = Json.GetObj(downloads, "artifact");
                        if (art != null && !string.IsNullOrEmpty(Json.GetStr(art, "url")))
                        {
                            rl.Artifact = new Artifact { Path = Json.GetStr(art, "path"), Url = Json.GetStr(art, "url"), Sha1 = Json.GetStr(art, "sha1"), Size = Json.GetLong(art, "size") };
                            has = true;
                        }
                        Dictionary<string, object> nativesMap = Json.GetObj(lib, "natives");
                        Dictionary<string, object> classifiers = Json.GetObj(downloads, "classifiers");
                        if (nativesMap != null && classifiers != null)
                        {
                            string classifier = Json.GetStr(nativesMap, ctx.OsName);
                            if (!string.IsNullOrEmpty(classifier))
                            {
                                classifier = classifier.Replace("${arch}", Util.Is32BitOs() ? "32" : "64");
                                Dictionary<string, object> c = Json.GetObj(classifiers, classifier);
                                if (c != null && !string.IsNullOrEmpty(Json.GetStr(c, "url")))
                                {
                                    rl.Natives.Add(new Artifact { Path = Json.GetStr(c, "path"), Url = Json.GetStr(c, "url"), Sha1 = Json.GetStr(c, "sha1"), Size = Json.GetLong(c, "size") });
                                    Dictionary<string, object> ex = Json.GetObj(lib, "extract");
                                    object[] exArr = ex != null ? Json.GetArr(ex, "exclude") : null;
                                    if (exArr != null) foreach (object e in exArr) rl.ExtractExclude.Add(Convert.ToString(e, CultureInfo.InvariantCulture));
                                }
                            }
                        }
                    }
                    else
                    {
                        // Библиотека в maven-координатах (Fabric и др.)
                        string baseUrl = Json.GetStr(lib, "url", "https://libraries.minecraft.net/");
                        string coord = name;
                        string ext = "jar";
                        int at = coord.IndexOf('@');
                        if (at >= 0) { ext = coord.Substring(at + 1); coord = coord.Substring(0, at); }
                        string[] p = coord.Split(':');
                        if (p.Length >= 3)
                        {
                            string classic = p.Length > 3 ? p[3] : null;
                            string rel = p[0].Replace('.', '/') + "/" + p[1] + "/" + p[2] + "/" + p[1] + "-" + p[2] + (classic != null ? "-" + classic : "") + "." + ext;
                            if (!baseUrl.EndsWith("/")) baseUrl += "/";
                            rl.Artifact = new Artifact { Path = rel, Url = baseUrl + rel, Sha1 = Json.GetStr(lib, "sha1"), Size = Json.GetLong(lib, "size") };
                            has = true;
                        }
                    }
                    if (has) rv.Libraries.Add(rl);
                }
            }

            Dictionary<string, object> args = Json.GetObj(effective, "arguments");
            if (args != null)
            {
                object[] g = Json.GetArr(args, "game"); if (g != null) rv.GameArgs.AddRange(g);
                object[] j = Json.GetArr(args, "jvm"); if (j != null) rv.JvmArgs.AddRange(j);
                object[] u = Json.GetArr(args, "default-user-jvm"); if (u != null) rv.DefaultUserJvm.AddRange(u);
            }
            return rv;
        }
    }
}
