using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    /// <summary>Друг в локальном списке лаунчера.</summary>
    public class Friend
    {
        public string Nickname = "";
        public string Uuid = ""; // 32 hex-символа или пусто (офлайн-ник без проверки Mojang)
        public DateTime AddedUtc;
    }

    /// <summary>Хранилище списка друзей: %APPDATA%\ZebroYLauncher\friends.json.</summary>
    public static class FriendsStore
    {
        public static string FilePath { get { return Path.Combine(Settings.DataDir, "friends.json"); } }

        public static List<Friend> Parse(string json)
        {
            List<Friend> list = new List<Friend>();
            if (string.IsNullOrEmpty(json)) return list;
            Dictionary<string, object> d = Json.ParseObject(json);
            object[] arr = Json.GetArr(d, "friends");
            if (arr == null) return list;
            foreach (object o in arr)
            {
                Dictionary<string, object> m = o as Dictionary<string, object>;
                if (m == null) continue;
                Friend f = new Friend();
                f.Nickname = Json.GetStr(m, "nickname", "").Trim();
                f.Uuid = (Json.GetStr(m, "uuid", "") ?? "").Trim().ToLowerInvariant();
                f.AddedUtc = Modrinth.ParseUtc(Json.GetStr(m, "addedUtc", ""));
                if (f.Nickname.Length > 0 && f.Nickname.Length <= 32) list.Add(f);
            }
            return list;
        }

        public static string Serialize(List<Friend> list)
        {
            List<Dictionary<string, object>> arr = new List<Dictionary<string, object>>();
            if (list != null)
            {
                foreach (Friend f in list)
                {
                    if (f == null) continue;
                    Dictionary<string, object> m = new Dictionary<string, object>();
                    m["nickname"] = f.Nickname ?? "";
                    m["uuid"] = f.Uuid ?? "";
                    m["addedUtc"] = f.AddedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    arr.Add(m);
                }
            }
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["version"] = 1;
            root["friends"] = arr.ToArray();
            return Json.Serialize(root);
        }

        public static List<Friend> Load()
        {
            try
            {
                if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось прочитать список друзей: " + ex.Message, LogKind.Warn);
            }
            return new List<Friend>();
        }

        public static void Save(List<Friend> list)
        {
            try
            {
                Util.EnsureDir(Settings.DataDir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Serialize(list), new UTF8Encoding(false));
                Util.SafeMove(tmp, FilePath, true);
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось сохранить список друзей: " + ex.Message, LogKind.Warn);
            }
        }

        public static Friend Find(List<Friend> list, string nickOrUuid)
        {
            if (list == null || string.IsNullOrEmpty(nickOrUuid)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                Friend f = list[i];
                if (string.Equals(f.Nickname, nickOrUuid, StringComparison.OrdinalIgnoreCase)) return f;
                if (!string.IsNullOrEmpty(f.Uuid) && string.Equals(f.Uuid, nickOrUuid, StringComparison.OrdinalIgnoreCase)) return f;
            }
            return null;
        }
    }

    public class MojangNameInfo
    {
        public string Uuid = "", Name = "";
    }

    public class MojangProfileInfo
    {
        public string Uuid = "", Name = "", SkinUrl = "";
    }

    /// <summary>Официальные API Mojang: поиск игрока по нику и его скин.</summary>
    public static class MojangApi
    {
        /// <summary>Ищет игрока по нику. Возвращает null, если такого ника нет (404/400).</summary>
        public static async Task<MojangNameInfo> LookupNameAsync(string nick, CancellationToken ct)
        {
            string url = "https://api.mojang.com/users/profiles/minecraft/" + Uri.EscapeDataString(nick ?? "");
            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["Accept"] = "application/json";
            HttpResult r = await Http.SendAsync(HttpMethod.Get, url, null, null, headers, ct, 25).ConfigureAwait(false);
            if (r.Status == 404 || r.Status == 204 || r.Status == 400) return null;
            if (r.Status == 429) throw new Exception("Mojang временно ограничил число запросов. Попробуйте через минуту.");
            if (!r.Ok) throw new Exception("Сервер Mojang ответил ошибкой HTTP " + r.Status + ".");
            return ParseName(r.Body);
        }

        public static MojangNameInfo ParseName(string json)
        {
            Dictionary<string, object> d = Json.ParseObject(json);
            if (d == null) return null;
            string id = Json.GetStr(d, "id", ""), name = Json.GetStr(d, "name", "");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) return null;
            MojangNameInfo info = new MojangNameInfo();
            info.Uuid = id.ToLowerInvariant();
            info.Name = name;
            return info;
        }

        public static string ProfileUrl(string uuid)
        {
            return "https://sessionserver.mojang.com/session/minecraft/profile/" + Uri.EscapeDataString(uuid ?? "");
        }

        public static MojangProfileInfo ParseProfile(string json)
        {
            Dictionary<string, object> d = Json.ParseObject(json);
            if (d == null) return null;
            MojangProfileInfo p = new MojangProfileInfo();
            p.Uuid = (Json.GetStr(d, "id", "") ?? "").ToLowerInvariant();
            p.Name = Json.GetStr(d, "name", "");
            object[] props = Json.GetArr(d, "properties");
            if (props != null)
            {
                foreach (object o in props)
                {
                    Dictionary<string, object> pr = o as Dictionary<string, object>;
                    if (pr == null || Json.GetStr(pr, "name", "") != "textures") continue;
                    string b64 = Json.GetStr(pr, "value", "");
                    if (string.IsNullOrEmpty(b64)) continue;
                    try
                    {
                        string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                        Dictionary<string, object> tex = Json.GetObj(Json.ParseObject(decoded), "textures");
                        Dictionary<string, object> skin = Json.GetObj(tex, "SKIN");
                        p.SkinUrl = Json.GetStr(skin, "url", "");
                    }
                    catch { }
                }
            }
            return p;
        }

        public static async Task<MojangProfileInfo> GetProfileAsync(string uuid, CancellationToken ct)
        {
            string text = await Http.GetStringAsync(ProfileUrl(uuid), ct).ConfigureAwait(false);
            return ParseProfile(text);
        }

        public static string SkinCachePath(string uuid)
        {
            return Path.Combine(Settings.CacheDir, "skins", (uuid ?? "").ToLowerInvariant() + ".png");
        }

        /// <summary>Скачивает скин в кэш, если его ещё нет. Возвращает true, если файл скина доступен.</summary>
        public static async Task<bool> EnsureSkinAsync(string uuid, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(uuid)) return false;
            string path = SkinCachePath(uuid);
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 100) return true;
            }
            catch { }
            MojangProfileInfo p = await GetProfileAsync(uuid, ct).ConfigureAwait(false);
            if (p == null || string.IsNullOrEmpty(p.SkinUrl)) return false;
            byte[] bytes = await Http.GetBytesAsync(p.SkinUrl, ct).ConfigureAwait(false);
            if (bytes == null || bytes.Length < 100) return false;
            try
            {
                Util.EnsureDir(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                Util.SafeMove(tmp, path, true);
                return true;
            }
            catch { return false; }
        }
    }
}
