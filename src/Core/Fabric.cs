using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    public class FabricLoaderInfo
    {
        public string Version;
        public bool Stable;
    }

    /// <summary>Работа с Fabric Meta API.</summary>
    public static class Fabric
    {
        private const string MetaUrl = "https://meta.fabricmc.net/v2";

        public static async Task<List<FabricLoaderInfo>> GetLoadersAsync(string gameVersion, CancellationToken ct)
        {
            string url = MetaUrl + "/versions/loader/" + Uri.EscapeDataString(gameVersion);
            string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            object[] arr = Json.Parse(text) as object[];
            List<FabricLoaderInfo> list = new List<FabricLoaderInfo>();
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    Dictionary<string, object> loader = d != null ? Json.GetObj(d, "loader") : null;
                    if (loader == null) continue;
                    string v = Json.GetStr(loader, "version");
                    if (string.IsNullOrEmpty(v)) continue;
                    list.Add(new FabricLoaderInfo { Version = v, Stable = Json.GetBool(loader, "stable", false) });
                }
            }
            return list;
        }

        public static string PickLoader(List<FabricLoaderInfo> loaders, string preferred)
        {
            if (loaders == null || loaders.Count == 0) return null;
            if (!string.IsNullOrEmpty(preferred))
            {
                foreach (FabricLoaderInfo l in loaders) if (l.Version == preferred) return l.Version;
            }
            foreach (FabricLoaderInfo l in loaders) if (l.Stable) return l.Version;
            return loaders[0].Version;
        }

        public static async Task<Dictionary<string, object>> GetProfileAsync(string gameVersion, string loaderVersion, CancellationToken ct)
        {
            string url = MetaUrl + "/versions/loader/" + Uri.EscapeDataString(gameVersion) + "/" + Uri.EscapeDataString(loaderVersion) + "/profile/json";
            string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            Dictionary<string, object> d = Json.ParseObject(text);
            if (d == null || string.IsNullOrEmpty(Json.GetStr(d, "id"))) throw new Exception("Fabric вернул некорректный профиль.");
            return d;
        }
    }
}
