using System;
using System.Collections.Generic;
using System.IO;

namespace ZebroY.Core
{
    /// <summary>Настройки лаунчера. Хранятся в %APPDATA%\ZebroYLauncher\config.json.</summary>
    public class Settings
    {
        public const string AppName = "ZebroYLauncher";
        public const string DisplayName = "ZebroYLauncher";
        public const string Version = "1.0.0";

        // Аккаунт
        public string Nickname = "Player";
        public string AccountType = "offline"; // offline | microsoft
        public string RefreshTokenEnc = "";
        public string McToken = "";
        public string McTokenExpires = ""; // ISO UTC
        public string MsName = "";
        public string MsUuid = "";
        public string MsXuid = "";

        // Игра
        public string GameDir = "";
        public string SelectedVersion = "";
        public bool FabricEnabled = false;
        public string FabricLoader = ""; // пусто = последний стабильный
        public int MemoryMb = 0; // 0 = авто
        public bool CustomResolution = false;
        public int ResWidth = 1280;
        public int ResHeight = 720;
        public string JavaPath = "";
        public string JvmArgs = "";
        public bool MinimizeOnLaunch = true;
        public bool IncludeSnapshots = false;
        public bool IncludeOld = false;

        // Внешний вид
        public string Theme = "emerald";
        public string SceneStyle = "mountains"; // mountains | aurora | grid | minimal | waves | cosmos
        public string AccentHex = "";            // пусто = акцент из темы
        public int GlowIntensity = 100;          // 0..200 %
        public int BgDim = 0;                    // 0..70 % затемнения фона
        public int CardAlpha = 50;               // 0..100 — плотность карточек
        public int CardRadius = 18;              // 4..28 — скругление карточек
        public int SidebarOpacity = 100;         // 50..100 % — плотность сайдбара
        public bool SceneAnimated = true;        // дрейфующие свечения и анимация фона
        public bool ShowMiniPlayer = true;       // блок под меню: мини-плеер (иначе часы)
        public string BgImage = "";             // путь к собственному фоновому изображению (пусто = стиль сцены)
        public string StartPage = "main";        // main | music | friends | mods | settings

        // Прочее
        public string ClientIdOverride = "";

        private static readonly object SaveLock = new object();
        private static Settings _current;

        public static Settings Current
        {
            get
            {
                if (_current == null) _current = Load();
                return _current;
            }
        }

        public static string DataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName); }
        }

        public static string CacheDir { get { return Path.Combine(DataDir, "cache"); } }
        public static string LogsDir { get { return Path.Combine(DataDir, "logs"); } }
        public static string ConfigPath { get { return Path.Combine(DataDir, "config.json"); } }

        public string EffectiveGameDir
        {
            get
            {
                string d = GameDir;
                if (string.IsNullOrWhiteSpace(d))
                {
                    d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".zebroy");
                }
                try { d = Environment.ExpandEnvironmentVariables(d.Trim().Trim('"')); } catch { }
                return d;
            }
        }

        public string EffectiveClientId
        {
            get { return string.IsNullOrWhiteSpace(ClientIdOverride) ? DefaultClientId : ClientIdOverride.Trim(); }
        }

        public const string DefaultClientId = "c36a9fb6-4f2a-41ff-90bd-ae7cc92031eb";

        public string RefreshToken
        {
            get { return Util.Unprotect(RefreshTokenEnc); }
            set { RefreshTokenEnc = Util.Protect(value ?? ""); }
        }

        public bool HasMicrosoftAccount
        {
            get { return !string.IsNullOrEmpty(MsUuid) && !string.IsNullOrEmpty(MsName); }
        }

        public int EffectiveMemoryMb
        {
            get
            {
                int total = Util.TotalRamMb();
                int max = MaxMemoryMb;
                int m = MemoryMb;
                if (m <= 0) m = DefaultMemoryMb();
                if (m < 512) m = 512;
                if (m > max) m = max;
                return m;
            }
        }

        public static int MaxMemoryMb
        {
            get
            {
                int total = Util.TotalRamMb();
                int max = ((total - 1536) / 512) * 512;
                if (max < 1024) max = 1024;
                if (max > 32768) max = 32768;
                return max;
            }
        }

        public static int DefaultMemoryMb()
        {
            int total = Util.TotalRamMb();
            if (total >= 15000) return 4096;
            if (total >= 7000) return 2048;
            if (total >= 3500) return 1536;
            return 1024;
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (File.Exists(ConfigPath))
                {
                    Dictionary<string, object> d = Json.ParseObject(File.ReadAllText(ConfigPath));
                    if (d != null)
                    {
                        s.Nickname = Json.GetStr(d, "nickname", s.Nickname);
                        s.AccountType = Json.GetStr(d, "accountType", s.AccountType);
                        s.RefreshTokenEnc = Json.GetStr(d, "refreshTokenEnc", "");
                        s.McToken = Json.GetStr(d, "mcToken", "");
                        s.McTokenExpires = Json.GetStr(d, "mcTokenExpires", "");
                        s.MsName = Json.GetStr(d, "msName", "");
                        s.MsUuid = Json.GetStr(d, "msUuid", "");
                        s.MsXuid = Json.GetStr(d, "msXuid", "");
                        s.GameDir = Json.GetStr(d, "gameDir", "");
                        s.SelectedVersion = Json.GetStr(d, "selectedVersion", "");
                        s.FabricEnabled = Json.GetBool(d, "fabricEnabled", false);
                        s.FabricLoader = Json.GetStr(d, "fabricLoader", "");
                        s.MemoryMb = Json.GetInt(d, "memoryMb", 0);
                        s.CustomResolution = Json.GetBool(d, "customResolution", false);
                        s.ResWidth = Json.GetInt(d, "resWidth", 1280);
                        s.ResHeight = Json.GetInt(d, "resHeight", 720);
                        s.JavaPath = Json.GetStr(d, "javaPath", "");
                        s.JvmArgs = Json.GetStr(d, "jvmArgs", "");
                        s.MinimizeOnLaunch = Json.GetBool(d, "minimizeOnLaunch", true);
                        s.IncludeSnapshots = Json.GetBool(d, "includeSnapshots", false);
                        s.IncludeOld = Json.GetBool(d, "includeOld", false);
                        s.Theme = Json.GetStr(d, "theme", "emerald");
                        s.SceneStyle = Json.GetStr(d, "sceneStyle", "mountains");
                        s.AccentHex = Json.GetStr(d, "accentHex", "");
                        s.GlowIntensity = Json.GetInt(d, "glowIntensity", 100);
                        s.BgDim = Json.GetInt(d, "bgDim", 0);
                        s.CardAlpha = Json.GetInt(d, "cardAlpha", 50);
                        s.CardRadius = Json.GetInt(d, "cardRadius", 18);
                        s.SidebarOpacity = Json.GetInt(d, "sidebarOpacity", 100);
                        s.SceneAnimated = Json.GetBool(d, "sceneAnimated", true);
                        s.ShowMiniPlayer = Json.GetBool(d, "showMiniPlayer", true);
                        s.BgImage = Json.GetStr(d, "bgImage", "");
                        s.StartPage = Json.GetStr(d, "startPage", "main");
                        s.ClientIdOverride = Json.GetStr(d, "clientIdOverride", "");
                    }
                }
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось прочитать настройки: " + ex.Message, LogKind.Warn);
            }
            if (s.AccountType != "microsoft") s.AccountType = "offline";
            if (!Util.IsValidNickname(s.Nickname)) s.Nickname = "Player";
            if (s.ResWidth < 320) s.ResWidth = 854;
            if (s.ResHeight < 240) s.ResHeight = 480;
            s.SceneStyle = NormalizeChoice(s.SceneStyle, new string[] { "mountains", "aurora", "grid", "minimal", "waves", "cosmos" }, "mountains");
            s.StartPage = NormalizeChoice(s.StartPage, new string[] { "main", "music", "friends", "mods", "settings" }, "main");
            if (s.GlowIntensity < 0) s.GlowIntensity = 0;
            if (s.GlowIntensity > 200) s.GlowIntensity = 200;
            if (s.BgDim < 0) s.BgDim = 0;
            if (s.BgDim > 70) s.BgDim = 70;
            if (s.CardAlpha < 0) s.CardAlpha = 0;
            if (s.CardAlpha > 100) s.CardAlpha = 100;
            if (s.CardRadius < 4) s.CardRadius = 4;
            if (s.CardRadius > 28) s.CardRadius = 28;
            if (s.SidebarOpacity < 50) s.SidebarOpacity = 50;
            if (s.SidebarOpacity > 100) s.SidebarOpacity = 100;
            if (s.AccentHex != null) s.AccentHex = s.AccentHex.Trim();
            if (s.BgImage != null) s.BgImage = s.BgImage.Trim();
            else s.BgImage = "";
            if (s.AccentHex != null)
            {
                // допускаем только корректный HEX-цвет акцента (#RRGGBB)
                string a = s.AccentHex.Trim();
                if (a.StartsWith("#")) a = a.Substring(1);
                if (a.Length == 6 && IsHex(a)) s.AccentHex = "#" + a.ToUpperInvariant();
                else s.AccentHex = "";
            }
            return s;
        }

        private static bool IsHex(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return s.Length > 0;
        }

        private static string NormalizeChoice(string v, string[] allowed, string fallback)
        {
            if (!string.IsNullOrEmpty(v))
            {
                for (int i = 0; i < allowed.Length; i++)
                    if (string.Equals(v, allowed[i], StringComparison.OrdinalIgnoreCase)) return allowed[i];
            }
            return fallback;
        }

        public void Save()
        {
            lock (SaveLock)
            {
                try
                {
                    Util.EnsureDir(DataDir);
                    Util.EnsureDir(LogsDir);
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["version"] = 1;
                    d["nickname"] = Nickname;
                    d["accountType"] = AccountType;
                    d["refreshTokenEnc"] = RefreshTokenEnc;
                    d["mcToken"] = McToken;
                    d["mcTokenExpires"] = McTokenExpires;
                    d["msName"] = MsName;
                    d["msUuid"] = MsUuid;
                    d["msXuid"] = MsXuid;
                    d["gameDir"] = GameDir;
                    d["selectedVersion"] = SelectedVersion;
                    d["fabricEnabled"] = FabricEnabled;
                    d["fabricLoader"] = FabricLoader;
                    d["memoryMb"] = MemoryMb;
                    d["customResolution"] = CustomResolution;
                    d["resWidth"] = ResWidth;
                    d["resHeight"] = ResHeight;
                    d["javaPath"] = JavaPath;
                    d["jvmArgs"] = JvmArgs;
                    d["minimizeOnLaunch"] = MinimizeOnLaunch;
                    d["includeSnapshots"] = IncludeSnapshots;
                    d["includeOld"] = IncludeOld;
                    d["theme"] = Theme;
                    d["sceneStyle"] = SceneStyle;
                    d["accentHex"] = AccentHex;
                    d["glowIntensity"] = GlowIntensity;
                    d["bgDim"] = BgDim;
                    d["cardAlpha"] = CardAlpha;
                    d["cardRadius"] = CardRadius;
                    d["sidebarOpacity"] = SidebarOpacity;
                    d["sceneAnimated"] = SceneAnimated;
                    d["showMiniPlayer"] = ShowMiniPlayer;
                    d["bgImage"] = BgImage;
                    d["startPage"] = StartPage;
                    d["clientIdOverride"] = ClientIdOverride;
                    string tmp = ConfigPath + ".tmp";
                    File.WriteAllText(tmp, Json.Serialize(d));
                    if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                    File.Move(tmp, ConfigPath);
                }
                catch (Exception ex)
                {
                    LogStore.Add("Не удалось сохранить настройки: " + ex.Message, LogKind.Warn);
                }
            }
        }
    }
}
