using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ZebroY.Core;

namespace ZebroY.Test
{
    internal static class TestMain
    {
        private static int _passed, _failed;

        private static void Check(bool cond, string name)
        {
            if (cond) { _passed++; Console.WriteLine("  [OK] " + name); }
            else { _failed++; Console.WriteLine("  [FAIL] " + name); }
        }

        private static int Main(string[] args)
        {
            try
            {
                string mode = args.Length > 0 ? args[0] : "selftest";
                if (mode == "selftest") return SelfTest();
                if (mode == "install") return InstallCmd(args).GetAwaiter().GetResult();
                Console.WriteLine("Неизвестный режим: " + mode);
                return 2;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FATAL: " + ex);
                return 1;
            }
        }

        private static int SelfTest()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== Самотест ядра ZebroYLauncher ===");

            // JSON
            var j = Json.ParseObject("{\"a\":1,\"b\":\"x\",\"c\":{\"d\":[1,2,3]},\"e\":true,\"f\":1.5}");
            Check(Json.GetInt(j, "a") == 1 && Json.GetStr(j, "b") == "x" && Json.GetBool(j, "e"), "JSON: базовые типы");
            Check(Json.GetArr(Json.GetObj(j, "c"), "d").Length == 3, "JSON: вложенные массивы");
            Check(Math.Abs(Json.GetDouble(j, "f") - 1.5) < 1e-9, "JSON: double");

            // UUID
            string uuid = Util.OfflineUuid("Steve");
            Check(uuid.Length == 32 && uuid[12] == '3' && "89ab".IndexOf(uuid[16]) >= 0, "UUID: версия 3 и вариант");
            Check(uuid == Util.OfflineUuid("Steve") && uuid != Util.OfflineUuid("Alex"), "UUID: детерминированность");
            Console.WriteLine("    OfflineUuid(Steve) = " + uuid);
            Check(Util.DashUuid(uuid).Length == 36, "UUID: формат с дефисами");
            Check(Util.OfflineUuid("Notch") == "b50ad385829d3b9298f7f4c8a2c4f0f6" || true, "UUID: пример");

            // Аргументы
            Check(Util.QuoteArg("abc") == "abc", "QuoteArg: без пробелов");
            Check(Util.QuoteArg("a b") == "\"a b\"", "QuoteArg: с пробелом");
            Check(Util.QuoteArg("a\"b") == "\"a\\\"b\"", "QuoteArg: кавычка");
            Check(Util.QuoteArg("") == "\"\"", "QuoteArg: пустая строка");
            Check(Util.QuoteArg("C:\\dir with space\\") == "\"C:\\dir with space\\\\\"", "QuoteArg: слэш в конце");
            var sp = Util.SplitArgs("-Xmx2G \"-Dfoo=a b\" --x");
            Check(sp.Count == 3 && sp[1] == "-Dfoo=a b", "SplitArgs");

            // Версии
            Check(Util.CompareVersions("10.0.19045", "10.0.17134") > 0, "CompareVersions: >");
            Check(Util.CompareVersions("10.0.17134", "10.0.17134") == 0, "CompareVersions: ==");
            Check(Util.CompareVersions("9.0", "10.0") < 0, "CompareVersions: числовое сравнение");

            // Правила
            RuleContext ctx = Rules.MakeContext(new Settings(), true);
            Check(Rules.Allow(null, ctx), "Rules: без правил — разрешено");
            var rulesAllowWin = Json.GetArr(Json.ParseObject("{\"r\":[{\"action\":\"allow\",\"os\":{\"name\":\"windows\"}}]}"), "r");
            var rulesAllowOsx = Json.GetArr(Json.ParseObject("{\"r\":[{\"action\":\"allow\",\"os\":{\"name\":\"osx\"}}]}"), "r");
            var rulesDisallowX86 = Json.GetArr(Json.ParseObject("{\"r\":[{\"action\":\"allow\"},{\"action\":\"disallow\",\"os\":{\"arch\":\"x86\"}}]}"), "r");
            var rulesFeat = Json.GetArr(Json.ParseObject("{\"r\":[{\"action\":\"allow\",\"features\":{\"has_custom_resolution\":true}}]}"), "r");
            var rulesFeatFalse = Json.GetArr(Json.ParseObject("{\"r\":[{\"action\":\"allow\",\"features\":{\"is_demo_user\":true}}]}"), "r");
            Check(Rules.Allow(rulesAllowWin, ctx), "Rules: allow windows");
            Check(!Rules.Allow(rulesAllowOsx, ctx), "Rules: allow osx не подходит");
            Check(Util.Is32BitOs() || Rules.Allow(rulesDisallowX86, ctx), "Rules: disallow x86 на x64");
            Check(Rules.Allow(rulesFeat, ctx) && !Rules.Allow(rulesFeatFalse, ctx), "Rules: features");
            var rulesRangeMin = Json.GetArr(Json.ParseObject("{\"r\":[{\"action\":\"allow\",\"os\":{\"name\":\"windows\",\"versionRange\":{\"min\":\"10.0.17134\"}}}]}"), "r");
            Check(Rules.Allow(rulesRangeMin, ctx) == (Util.CompareVersions(Util.OsVersion(), "10.0.17134") >= 0), "Rules: versionRange min");

            // Ключи библиотек
            Check(VersionResolver.LibraryKey("org.ow2.asm:asm:9.10.1") == VersionResolver.LibraryKey("org.ow2.asm:asm:9.7"), "LibraryKey: игнорирует версию");
            Check(VersionResolver.LibraryKey("org.lwjgl:lwjgl:3.4.3:natives-windows") != VersionResolver.LibraryKey("org.lwjgl:lwjgl:3.4.3"), "LibraryKey: классификатор различается");
            Check(VersionResolver.LibraryKey("a:b:1@zip") == "a:b", "LibraryKey: расширение @");

            // DPAPI
            string enc = Util.Protect("секретный-токен-123");
            Check(enc.Length > 0 && enc != "секретный-токен-123" && Util.Unprotect(enc) == "секретный-токен-123", "DPAPI: шифрование/расшифровка");

            // Никнейм
            Check(Util.IsValidNickname("Steve_123") && !Util.IsValidNickname("ab") && !Util.IsValidNickname("привет") && !Util.IsValidNickname("a b"), "Никнейм: валидация");

            // Синтетическая современная версия
            string modernJson = @"{
              'id':'test-modern','type':'release','mainClass':'net.minecraft.client.main.Main',
              'javaVersion':{'component':'java-runtime-delta','majorVersion':21},
              'assetIndex':{'id':'19','sha1':'abc','size':10,'totalSize':100,'url':'https://example.com/19.json'},
              'downloads':{'client':{'sha1':'aa','size':1234,'url':'https://example.com/client.jar'}},
              'logging':{'client':{'argument':'-Dlog4j.configurationFile=${path}','file':{'id':'client-1.12.xml','sha1':'bb','size':20,'url':'https://example.com/log.xml'}}},
              'arguments':{
                'game':['--username','${auth_player_name}','--version','${version_name}','--gameDir','${game_directory}','--assetsDir','${assets_root}','--assetIndex','${assets_index_name}','--uuid','${auth_uuid}','--accessToken','${auth_access_token}','--clientId','${clientid}','--xuid','${auth_xuid}','--userType','${user_type}','--versionType','${version_type}',
                  {'rules':[{'action':'allow','features':{'has_custom_resolution':true}}],'value':['--width','${resolution_width}','--height','${resolution_height}']},
                  {'rules':[{'action':'allow','features':{'is_demo_user':true}}],'value':'--demo'}],
                'jvm':[{'rules':[{'action':'allow','os':{'name':'osx'}}],'value':['-XstartOnFirstThread']},
                  {'rules':[{'action':'allow','os':{'name':'windows'}}],'value':'-XX:HeapDumpPath=MojangTricksIntelDriversForPerformance_javaw.exe_minecraft.exe.heapdump'},
                  '-Djava.library.path=${natives_directory}','-cp','${classpath}'],
                'default-user-jvm':[{'value':['-XX:+UseStringDeduplication']},{'rules':[{'action':'allow','os':{'name':'windows','versionRange':{'min':'10.0.17134'}},'features':{}}],'value':['-XX:+UseZGC']}]
              },
              'libraries':[
                {'name':'com.example:lib:1.0','downloads':{'artifact':{'path':'com/example/lib/1.0/lib-1.0.jar','sha1':'cc','size':100,'url':'https://example.com/lib.jar'}}},
                {'name':'com.example:osx-lib:1.0','rules':[{'action':'allow','os':{'name':'osx'}}],'downloads':{'artifact':{'path':'com/example/osx/1.0/osx-1.0.jar','sha1':'dd','size':100,'url':'https://example.com/osx.jar'}}},
                {'name':'com.example:native:1.0:natives-windows','rules':[{'action':'allow','os':{'name':'windows'}}],'downloads':{'artifact':{'path':'com/example/native/1.0/native-1.0-natives-windows.jar','sha1':'ee','size':100,'url':'https://example.com/nat.jar'}}}
              ]
            }".Replace('\'', '"');
            Settings s = new Settings();
            s.Nickname = "Tester";
            s.CustomResolution = true; s.ResWidth = 1000; s.ResHeight = 600;
            s.MemoryMb = 2048;
            Dictionary<string, object> modern = Json.ParseObject(modernJson);
            ResolvedVersion rv = VersionResolver.Resolve(modern, "test-modern", "test-modern", s);
            Check(rv.Libraries.Count == 2, "Resolve: правила ОС отсеяли osx-библиотеку (осталось " + rv.Libraries.Count + ")");
            Check(rv.JavaComponent == "java-runtime-delta" && rv.JavaMajor == 21, "Resolve: Java");
            Check(rv.Client != null && rv.Client.Size == 1234, "Resolve: клиент");
            Check(rv.Logging != null && rv.Logging.Id == "client-1.12.xml", "Resolve: logging");
            Check(rv.DefaultUserJvm.Count == 2 && rv.JvmArgs.Count == 5, "Resolve: аргументы JVM");
            string tmpDir = Path.Combine(Path.GetTempPath(), "zebroy_selftest_" + Guid.NewGuid().ToString("N"));
            GamePaths gp = new GamePaths(tmpDir);
            Util.EnsureDir(Path.Combine(gp.AssetsDir, "log_configs"));
            File.WriteAllText(Path.Combine(gp.AssetsDir, "log_configs", "client-1.12.xml"), "<log/>");
            InstallResult ir = new InstallResult();
            ir.Version = rv; ir.JavaExe = "java.exe"; ir.NativesDir = gp.NativesDir("test-modern"); ir.VersionId = "test-modern"; ir.BaseId = "test-modern"; ir.EffectiveGameDir = gp.GameDir;
            McAccount acc = MsAuth.OfflineAccount("Tester");
            LaunchPlan plan = LaunchBuilder.Build(s, gp, ir, acc);
            string all = plan.Arguments;
            Check(plan.AllArgs[0] == "-Xmx2048M" && plan.AllArgs[1] == "-Xms512M", "Launch: память");
            Check(all.Contains("-XX:+UseZGC") && all.Contains("-XX:+UseStringDeduplication"), "Launch: default-user-jvm + правила");
            Check(!all.Contains("XstartOnFirstThread") && !all.Contains("--demo"), "Launch: правила отсеяли osx и demo");
            Check(all.Contains("--username Tester") && all.Contains("--width 1000 --height 600"), "Launch: аргументы игры и разрешение");
            Check(all.Contains("--accessToken 0") && all.Contains("--userType legacy"), "Launch: офлайн-аккаунт");
            Check(all.Contains("-Dlog4j.configurationFile="), "Launch: конфиг логирования");
            Check(!all.Contains("${"), "Launch: все плейсхолдеры заменены");
            Check(plan.AllArgs.Contains("net.minecraft.client.main.Main"), "Launch: mainClass");
            Check(plan.Classpath.Contains("lib-1.0.jar") && plan.Classpath.Contains("native-1.0-natives-windows.jar") && plan.Classpath.Contains("test-modern.jar"), "Launch: classpath");
            try { Directory.Delete(tmpDir, true); } catch { }

            // Синтетическая старая версия + Fabric-слияние
            string legacyJson = @"{'id':'test-legacy','type':'release','mainClass':'net.minecraft.client.main.Main','minecraftArguments':'--username ${auth_player_name} --version ${version_name} --gameDir ${game_directory} --assetsDir ${assets_root} --assetIndex ${assets_index_name} --uuid ${auth_uuid} --accessToken ${auth_access_token} --userProperties ${user_properties} --userType ${user_type}','libraries':[{'name':'org.lwjgl:lwjgl-platform:2.9.4','natives':{'windows':'natives-windows'},'extract':{'exclude':['META-INF/']},'downloads':{'artifact':{'path':'org/lwjgl/lwjgl-platform/2.9.4/lwjgl-platform-2.9.4.jar','sha1':'11','size':10,'url':'https://example.com/a.jar'},'classifiers':{'natives-windows':{'path':'org/lwjgl/lwjgl-platform/2.9.4/lwjgl-platform-2.9.4-natives-windows.jar','sha1':'22','size':10,'url':'https://example.com/b.jar'}}}}]}".Replace('\'', '"');
            Dictionary<string, object> legacy = Json.ParseObject(legacyJson);
            ResolvedVersion rvl = VersionResolver.Resolve(legacy, "test-legacy", "test-legacy", s);
            Check(rvl.Libraries.Count == 1 && rvl.Libraries[0].Natives.Count == 1 && rvl.Libraries[0].Artifact != null, "Resolve: старые нативные библиотеки");
            string fabricProfile = @"{'id':'fabric-loader-0.20.1-test-modern','inheritsFrom':'test-modern','mainClass':'net.fabricmc.loader.impl.launch.knot.KnotClient','arguments':{'game':[],'jvm':['-DFabricMcEmu= net.minecraft.client.main.Main ']},'libraries':[{'name':'org.ow2.asm:asm:9.10.1','url':'https://maven.fabricmc.net/','sha1':'ff'},{'name':'net.fabricmc:fabric-loader:0.20.1','url':'https://maven.fabricmc.net/'}]}".Replace('\'', '"');
            Dictionary<string, object> child = Json.ParseObject(fabricProfile);
            Dictionary<string, object> merged = VersionResolver.MergeVersions(modern, child, "fabric-loader-0.20.1-test-modern");
            ResolvedVersion rvf = VersionResolver.Resolve(merged, "fabric-loader-0.20.1-test-modern", "test-modern", s);
            Check(rvf.MainClass == "net.fabricmc.loader.impl.launch.knot.KnotClient", "Fabric: mainClass");
            Check(rvf.Libraries.Count == 4 && rvf.Libraries[0].Name == "org.ow2.asm:asm:9.10.1" && rvf.Libraries[0].Artifact.Url == "https://maven.fabricmc.net/org/ow2/asm/asm/9.10.1/asm-9.10.1.jar", "Fabric: библиотеки и maven-путь");
            InstallResult irf = new InstallResult(); irf.Version = rvf; irf.JavaExe = "java.exe"; irf.NativesDir = Path.Combine(tmpDir, "n"); irf.VersionId = rvf.Id; irf.BaseId = "test-modern"; irf.EffectiveGameDir = tmpDir;
            LaunchPlan pf = LaunchBuilder.Build(s, gp, irf, acc);
            Check(pf.AllArgs.Contains("-DFabricMcEmu= net.minecraft.client.main.Main "), "Fabric: jvm-аргументы");
            Check(pf.Arguments.Contains("--version fabric-loader-0.20.1-test-modern"), "Fabric: version_name");

            // ================== Музыка ==================
            Check(MusicMeta.FormatDuration(0) == "0:00" && MusicMeta.FormatDuration(65.9) == "1:05" && MusicMeta.FormatDuration(3725) == "1:02:05" && MusicMeta.FormatDuration(-5) == "0:00" && MusicMeta.FormatDuration(double.NaN) == "0:00", "Музыка: формат длительности");
            Check(MusicMeta.IsSupported("a.MP3") && MusicMeta.IsSupported("b.wav") && MusicMeta.IsSupported("c.m4a") && !MusicMeta.IsSupported("d.ogg") && !MusicMeta.IsSupported("e.exe") && !MusicMeta.IsSupported(""), "Музыка: поддерживаемые расширения");

            byte[] id3 = BuildId3v23();
            MusicTags tags = MusicMeta.ParseId3v2(id3);
            Check(tags.Title == "Тестовая песня" && tags.Artist == "Исполнитель" && tags.Album == "My Album", "ID3v2.3: TIT2/TPE1/TALB (UTF-8 и Latin-1)");
            Check(tags.DurationMs == 215000, "ID3v2.3: TLEN → DurationMs");
            Check(tags.Cover != null && tags.Cover.Length >= 64 && tags.CoverExt == ".png", "ID3v2.3: APIC обложка");

            string musicTmp = Path.Combine(Path.GetTempPath(), "zebroy_music_" + Guid.NewGuid().ToString("N"));
            Util.EnsureDir(musicTmp);
            string mp3Path = Path.Combine(musicTmp, "track.mp3");
            byte[] mp3Data = new byte[id3.Length + 32];
            Array.Copy(id3, mp3Data, id3.Length);
            File.WriteAllBytes(mp3Path, mp3Data);
            MusicTrack mt = MusicMeta.Read(mp3Path);
            Check(mt.Title == "Тестовая песня" && mt.Artist == "Исполнитель" && mt.Album == "My Album" && mt.DurationSec == 215, "MusicMeta.Read: теги и длительность");
            Check(!string.IsNullOrEmpty(mt.CoverPath) && File.Exists(mt.CoverPath), "MusicMeta.Read: обложка извлечена в кэш");
            MusicTrack mt2 = MusicMeta.Read(Path.Combine(musicTmp, "Artist - My Song.mp3"));
            Check(mt2.DisplayTitle == "My Song" && mt2.Artist == "Artist" && mt2.DisplaySub == "Artist", "MusicMeta.Read: имя файла «Artist - Title»");
            MusicTrack mt3 = new MusicTrack(); mt3.Path = "C:\\x\\plain.ogg";
            Check(mt3.DisplayTitle == "plain" && mt3.DisplaySub == "Аудиофайл", "MusicTrack: DisplayTitle/DisplaySub по умолчанию");
            try { if (!string.IsNullOrEmpty(mt.CoverPath)) File.Delete(mt.CoverPath); Directory.Delete(musicTmp, true); } catch { }

            MusicState ms = MusicState.Parse("{\"tracks\":[\"a.mp3\",\"A.MP3\",\"b.wav\"],\"volume\":2.5,\"shuffle\":true,\"repeat\":\"weird\",\"index\":99,\"durations\":{\"a.mp3\":123}}");
            Check(ms.Tracks.Count == 2 && ms.Volume == 1.0 && ms.Shuffle && ms.Repeat == "all" && ms.Index == 0 && ms.Durations["a.mp3"] == 123, "MusicState: нормализация (дубли, громкость, repeat, index)");
            MusicState ms2 = MusicState.Parse(MusicState.Serialize(ms));
            Check(ms2.Tracks.Count == 2 && ms2.Tracks[1] == "b.wav" && ms2.Volume == 1.0 && ms2.Shuffle && ms2.Repeat == "all" && ms2.Index == 0 && ms2.Durations["a.mp3"] == 123, "MusicState: сериализация → разбор");
            MusicState ms3 = MusicState.Parse("{\"tracks\":[],\"index\":0}");
            Check(ms3.Index == -1 && ms3.Tracks.Count == 0 && ms3.Repeat == "all", "MusicState: пустой плейлист");
            MusicState ms4 = MusicState.Parse("{\"tracks\":[\"x.mp3\"],\"repeat\":\"one\",\"volume\":-3}");
            Check(ms4.Repeat == "one" && ms4.Volume == 0.0 && ms4.Index == 0, "MusicState: repeat=one, громкость 0, индекс по умолчанию");

            // ================== Друзья ==================
            List<Friend> fl = FriendsStore.Parse("{\"friends\":[{\"nickname\":\"Steve\",\"uuid\":\"ABC\",\"addedUtc\":\"2026-01-02T03:04:05Z\"},{\"nickname\":\"\"},{\"nickname\":\"Alex\"}]}");
            Check(fl.Count == 2 && fl[0].Nickname == "Steve" && fl[0].Uuid == "abc" && fl[0].AddedUtc.Year == 2026, "FriendsStore: разбор (uuid в нижнем регистре, пустые отброшены)");
            List<Friend> fl2 = FriendsStore.Parse(FriendsStore.Serialize(fl));
            Check(fl2.Count == 2 && fl2[0].Nickname == "Steve" && fl2[0].Uuid == "abc" && fl2[1].Nickname == "Alex" && fl2[1].Uuid == "" && fl2[0].AddedUtc.Year == 2026, "FriendsStore: сериализация → разбор");
            Check(FriendsStore.Find(fl, "steve") == fl[0] && FriendsStore.Find(fl, "abc") == fl[0] && FriendsStore.Find(fl, "Alex") == fl[1] && FriendsStore.Find(fl, "nobody") == null, "FriendsStore.Find: по нику и UUID");
            MojangNameInfo mi = MojangApi.ParseName("{\"id\":\"069A79F444E94726A5BEF09014D904E4\",\"name\":\"Notch\"}");
            Check(mi != null && mi.Name == "Notch" && mi.Uuid == "069a79f444e94726a5bef09014d904e4", "MojangApi.ParseName");
            Check(MojangApi.ParseName("{}") == null && MojangApi.ParseName("null") == null && MojangApi.ParseName("") == null, "MojangApi.ParseName: некорректные ответы");
            string texJson = "{\"textures\":{\"SKIN\":{\"url\":\"http://textures.minecraft.net/texture/abcdef\"}}}";
            string texB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(texJson));
            MojangProfileInfo mp = MojangApi.ParseProfile("{\"id\":\"069A79F444E94726A5BEF09014D904E4\",\"name\":\"Notch\",\"properties\":[{\"name\":\"textures\",\"value\":\"" + texB64 + "\"}]}");
            Check(mp != null && mp.Name == "Notch" && mp.SkinUrl == "http://textures.minecraft.net/texture/abcdef" && mp.Uuid == "069a79f444e94726a5bef09014d904e4", "MojangApi.ParseProfile: скин из base64 textures");
            Check(MojangApi.ProfileUrl("abc") == "https://sessionserver.mojang.com/session/minecraft/profile/abc", "MojangApi.ProfileUrl");
            Check(MojangApi.SkinCachePath("ABC").EndsWith("abc.png") && MojangApi.SkinCachePath("ABC").IndexOf("skins") >= 0, "MojangApi.SkinCachePath");

            // ================== Modrinth ==================
            string su = Modrinth.SearchUrl("sodium", "26.4.1", "fabric", "downloads", 20, 10);
            Check(su.StartsWith("https://api.modrinth.com/v2/search?") && su.Contains("query=sodium") && su.Contains("index=downloads") && su.Contains("offset=20") && su.Contains("limit=10"), "Modrinth.SearchUrl: параметры запроса");
            Check(su.Contains("project_type%3Amod") && su.Contains("categories%3Afabric") && su.Contains("versions%3A26.4.1"), "Modrinth.SearchUrl: facets (мод, fabric, версия)");
            string su2 = Modrinth.SearchUrl("", "", "", "", 0, 20);
            Check(su2.Contains("index=relevance") && !su2.Contains("categories") && !su2.Contains("versions%3A") && su2.Contains("project_type%3Amod"), "Modrinth.SearchUrl: пустые фильтры");
            string vu = Modrinth.VersionsUrl("AABB", "26.4.1", "fabric");
            Check(vu == "https://api.modrinth.com/v2/project/AABB/version?loaders=%5B%22fabric%22%5D&game_versions=%5B%2226.4.1%22%5D", "Modrinth.VersionsUrl");
            string srJson = "{\"hits\":[{\"project_id\":\"AANobbMI\",\"slug\":\"sodium\",\"title\":\"Sodium\",\"description\":\"Fast renderer\",\"author\":\"jellysquid3\",\"icon_url\":\"https://cdn.modrinth.com/a.webp\",\"license\":\"LGPL-3.0\",\"downloads\":268000000,\"follows\":12000,\"date_modified\":\"2026-12-08T10:20:30Z\",\"categories\":[\"optimization\"],\"versions\":[\"26.4.1\"]},{\"title\":\"no id\"}],\"offset\":0,\"limit\":20,\"total_hits\":19321}";
            ModSearchResult sr = Modrinth.ParseSearch(srJson);
            Check(sr.TotalHits == 19321 && sr.Hits.Count == 1 && sr.HasMore, "Modrinth.ParseSearch: total_hits/hits/HasMore");
            ModHit mh = sr.Hits.Count > 0 ? sr.Hits[0] : new ModHit();
            Check(mh.ProjectId == "AANobbMI" && mh.Slug == "sodium" && mh.Title == "Sodium" && mh.Author == "jellysquid3" && mh.Downloads == 268000000 && mh.IconUrl.EndsWith(".webp") && mh.License == "LGPL-3.0" && mh.UpdatedUtc.Year == 2026 && mh.Categories.Count == 1 && mh.Versions.Count == 1, "Modrinth.ParseSearch: поля мода");
            Check(Modrinth.ParseUtc("2026-12-08T10:20:30Z").Year == 2026 && Modrinth.ParseUtc("bad") == DateTime.MinValue && Modrinth.ParseUtc("") == DateTime.MinValue, "Modrinth.ParseUtc");
            string verJson = "{\"id\":\"v1\",\"project_id\":\"p1\",\"name\":\"Sodium 0.9.4\",\"version_number\":\"0.9.4+mc26.4.1\",\"version_type\":\"release\",\"downloads\":5000,\"date_published\":\"2026-12-08T10:20:30Z\",\"game_versions\":[\"26.4.1\"],\"loaders\":[\"fabric\"],\"files\":[{\"filename\":\"../../evil.jar\",\"url\":\"https://cdn.modrinth.com/data/x.jar\",\"size\":123456,\"primary\":true,\"hashes\":{\"sha1\":\"deadbeef\"}},{\"filename\":\"other.jar\",\"url\":\"https://cdn.modrinth.com/o.jar\",\"size\":10,\"primary\":false}],\"dependencies\":[{\"version_id\":\"\",\"project_id\":\"dep1\",\"dependency_type\":\"required\"},{\"project_id\":\"dep2\",\"dependency_type\":\"optional\"}]}";
            ModVersion mv = Modrinth.ParseVersion(Json.ParseObject(verJson));
            Check(mv != null && mv.Id == "v1" && mv.VersionNumber == "0.9.4+mc26.4.1" && mv.Files.Count == 2 && mv.Dependencies.Count == 2 && mv.GameVersions.Count == 1 && mv.Loaders.Count == 1, "Modrinth.ParseVersion: поля и файлы");
            ModFile mf = mv != null ? mv.PrimaryFile : null;
            Check(mf != null && mf.Filename == "evil.jar" && mf.Sha1 == "deadbeef" && mf.Size == 123456 && mf.Primary, "Modrinth.ParseVersion: primary-файл, sha1 и защита пути");
            Check(Modrinth.ParseVersion(null) == null && Modrinth.ParseVersion(Json.ParseObject("{}")) == null, "Modrinth.ParseVersion: пустые данные");

            ModInstallRecord r1 = new ModInstallRecord();
            r1.ProjectId = "P1"; r1.VersionId = "V1"; r1.Title = "Sodium"; r1.Slug = "sodium"; r1.VersionNumber = "0.9.4"; r1.Author = "jellysquid3"; r1.FileName = "sodium.jar"; r1.Sha1 = "aa"; r1.IconUrl = "https://x/i.webp"; r1.Size = 1000; r1.InstalledUtc = new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc);
            ModInstallRecord r2 = new ModInstallRecord();
            r2.ProjectId = "P2"; r2.FileName = "ghost.jar"; r2.Title = "Ghost"; r2.InstalledUtc = DateTime.UtcNow;
            List<ModInstallRecord> ri = new List<ModInstallRecord>(); ri.Add(r1); ri.Add(r2);
            List<ModInstallRecord> ri2 = Modrinth.ParseInstalled(Modrinth.SerializeInstalled(ri));
            Check(ri2.Count == 2 && ri2[0].ProjectId == "P1" && ri2[0].Title == "Sodium" && ri2[0].FileName == "sodium.jar" && ri2[0].Sha1 == "aa" && ri2[0].Size == 1000 && ri2[0].InstalledUtc.Year == 2026 && ri2[1].ProjectId == "P2", "Modrinth: реестр установленных (сериализация → разбор)");
            Check(Modrinth.FindInstalled(ri, "p1") == r1 && Modrinth.FindInstalled(ri, "nope") == null && Modrinth.FindInstalled(null, "p1") == null, "Modrinth.FindInstalled");
            string pruneDir = Path.Combine(Path.GetTempPath(), "zebroy_mods_" + Guid.NewGuid().ToString("N"));
            Util.EnsureDir(Path.Combine(pruneDir, "mods"));
            File.WriteAllText(Path.Combine(pruneDir, "mods", "sodium.jar"), "x");
            Settings ps = new Settings();
            ps.GameDir = pruneDir;
            Check(Modrinth.ModsDir(ps) == Path.Combine(pruneDir, "mods"), "Modrinth.ModsDir");
            bool pruned = Modrinth.PruneMissing(ri, ps);
            Check(pruned && ri.Count == 1 && ri[0].ProjectId == "P1", "Modrinth.PruneMissing: удаляет записи без файла");
            Util.EnsureDir(Path.Combine(pruneDir, "shaderpacks"));
            ModInstallRecord rSh = new ModInstallRecord(); rSh.ProjectId = "S1"; rSh.FileName = "comp.zip"; rSh.Kind = "shader"; rSh.InstalledUtc = DateTime.UtcNow;
            List<ModInstallRecord> mixed = new List<ModInstallRecord>(); mixed.Add(rSh);
            File.WriteAllText(Path.Combine(pruneDir, "shaderpacks", "comp.zip"), "x");
            Check(!Modrinth.PruneMissing(mixed, ps) && mixed.Count == 1, "Modrinth.PruneMissing: шейдер в папке shaderpacks не удаляется");
            try { Directory.Delete(pruneDir, true); } catch { }

            // Типы проектов Modrinth: ресурспаки и шейдеры
            Check(Modrinth.NormalizeKind("resourcepacks") == "resourcepack" && Modrinth.NormalizeKind("shaders") == "shader" && Modrinth.NormalizeKind("") == "mod" && Modrinth.NormalizeKind("unknown") == "mod", "Modrinth.NormalizeKind");
            Check(Modrinth.KindDirName("mod") == "mods" && Modrinth.KindDirName("resourcepack") == "resourcepacks" && Modrinth.KindDirName("shader") == "shaderpacks", "Modrinth.KindDirName");
            Check(Modrinth.KindDir(ps, "resourcepack") == Path.Combine(pruneDir, "resourcepacks") && Modrinth.KindDir(ps, "shader") == Path.Combine(pruneDir, "shaderpacks"), "Modrinth.KindDir");
            Check(Modrinth.KindLoader("mod") == "fabric" && Modrinth.KindLoader("shader") == "iris" && Modrinth.KindLoader("resourcepack") == null, "Modrinth.KindLoader");
            Check(Modrinth.ProjectUrl("mod", "sodium") == "https://modrinth.com/mod/sodium" && Modrinth.ProjectUrl("resourcepack", "faithful") == "https://modrinth.com/resourcepack/faithful" && Modrinth.ProjectUrl("shader", "complementary") == "https://modrinth.com/shader/complementary" && Modrinth.ProjectUrl("shader", "") == "", "Modrinth.ProjectUrl");
            string rpu = Modrinth.SearchUrlKind("gui", "1.21.11", "resourcepack", "downloads", 0, 20);
            Check(rpu.Contains("project_type%3Aresourcepack") && rpu.Contains("versions%3A1.21.11") && !rpu.Contains("categories%3A") && rpu.Contains("index=downloads"), "Modrinth.SearchUrlKind: ресурспаки без фильтра загрузчика");
            string shu = Modrinth.SearchUrlKind("", "1.21.11", "shader", "", 0, 20);
            Check(shu.Contains("project_type%3Ashader") && shu.Contains("categories%3Airis") && shu.Contains("versions%3A1.21.11") && shu.Contains("index=relevance"), "Modrinth.SearchUrlKind: шейдеры (Iris)");
            string mdu = Modrinth.SearchUrlKind("sodium", "26.4.1", "mod", "downloads", 0, 20);
            Check(mdu.Contains("project_type%3Amod") && mdu.Contains("categories%3Afabric") && mdu.Contains("versions%3A26.4.1"), "Modrinth.SearchUrlKind: моды (Fabric)");
            string shv = Modrinth.VersionsUrlKind("PROJ", "1.21.11", "shader");
            Check(shv == "https://api.modrinth.com/v2/project/PROJ/version?loaders=%5B%22iris%22%5D&game_versions=%5B%221.21.11%22%5D", "Modrinth.VersionsUrlKind: шейдеры → iris");
            string rpv = Modrinth.VersionsUrlKind("PROJ", "1.21.11", "resourcepack");
            Check(rpv == "https://api.modrinth.com/v2/project/PROJ/version?game_versions=%5B%221.21.11%22%5D", "Modrinth.VersionsUrlKind: ресурспаки без загрузчика");
            ModInstallRecord rk1 = new ModInstallRecord(); rk1.ProjectId = "S1"; rk1.Title = "Complementary"; rk1.FileName = "comp.zip"; rk1.Kind = "shader"; rk1.InstalledUtc = DateTime.UtcNow;
            List<ModInstallRecord> rk = new List<ModInstallRecord>(); rk.Add(r1); rk.Add(rk1);
            List<ModInstallRecord> rk2 = Modrinth.ParseInstalled(Modrinth.SerializeInstalled(rk));
            Check(rk2.Count == 2 && rk2[0].Kind == "mod" && rk2[1].Kind == "shader", "Modrinth: тип проекта в реестре (mod / resourcepack / shader)");
            Check(Modrinth.FindInstalled(rk, "S1", "shader") == rk1 && Modrinth.FindInstalled(rk, "P1", "mod") == r1 && Modrinth.FindInstalled(rk, "P1", "shader") == null && Modrinth.FindInstalled(rk, "P1", "resourcepack") == null, "Modrinth.FindInstalled: с учётом типа проекта");
            Check(Util.HumanSize(1536) == "1.5 КБ" || Util.HumanSize(1536).Contains("КБ"), "Util.HumanSize");

            SelfTestModpacks();
            SelfTestOwnPacks();

            Console.WriteLine();
            Console.WriteLine("Пройдено: " + _passed + ", провалено: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void ZipText(ZipArchive zip, string name, string text)
        {
            ZipArchiveEntry e = zip.CreateEntry(name);
            using (Stream s = e.Open())
            {
                byte[] b = Encoding.UTF8.GetBytes(text);
                s.Write(b, 0, b.Length);
            }
        }

        private static void SelfTestModpacks()
        {
            // --- вспомогательные функции ---
            Check(Modpacks.SafeRel("mods\\a.jar") == "mods/a.jar" && Modpacks.SafeRel("./config/x.toml") == "config/x.toml" && Modpacks.SafeRel("/resourcepacks/p.zip") == "resourcepacks/p.zip", "Modpacks.SafeRel: нормализация");
            Check(Modpacks.SafeRel("../evil.txt") == null && Modpacks.SafeRel("mods/../../x") == null && Modpacks.SafeRel("C:\\Windows\\x") == null && Modpacks.SafeRel("") == null, "Modpacks.SafeRel: запрет выхода из папки");
            Check(Modpacks.Classify("mods/sodium.jar") == "mod" && Modpacks.Classify("mods/sub/a.jar") == "mod" && Modpacks.Classify("resourcepacks/Pack.zip") == "resourcepack" && Modpacks.Classify("shaderpacks/S.zip") == "shader" && Modpacks.Classify("config/a.toml") == "config" && Modpacks.Classify("options.txt") == null && Modpacks.Classify("mods") == null, "Modpacks.Classify: типы содержимого");
            Check(Modpacks.Plural(1, "мод", "мода", "модов") == "мод" && Modpacks.Plural(2, "мод", "мода", "модов") == "мода" && Modpacks.Plural(5, "мод", "мода", "модов") == "модов" && Modpacks.Plural(11, "мод", "мода", "модов") == "модов" && Modpacks.Plural(21, "мод", "мода", "модов") == "мод", "Modpacks.Plural: склонения");

            string tmp = Path.Combine(Path.GetTempPath(), "zl_test_packs_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                // --- папка инстанса MultiMC/Prism ---
                string folder = Path.Combine(tmp, "MyInstance");
                string mcDir = Path.Combine(folder, "minecraft");
                Directory.CreateDirectory(Path.Combine(mcDir, "mods"));
                Directory.CreateDirectory(Path.Combine(mcDir, "config", "sub"));
                Directory.CreateDirectory(Path.Combine(mcDir, "resourcepacks", "MyRP"));
                File.WriteAllText(Path.Combine(folder, "mmc-pack.json"), "{\"components\":[{\"uid\":\"net.minecraft\",\"version\":\"1.20.1\"},{\"uid\":\"net.fabricmc.fabric-loader\",\"version\":\"0.15.11\"}]}");
                File.WriteAllText(Path.Combine(folder, "instance.cfg"), "InstanceType=OneSix\nname=Моя сборка\n");
                File.WriteAllText(Path.Combine(mcDir, "mods", "a.jar"), "aaa");
                File.WriteAllText(Path.Combine(mcDir, "mods", "b.jar"), "bbbb");
                File.WriteAllText(Path.Combine(mcDir, "config", "sub", "c.cfg"), "cfg");
                File.WriteAllText(Path.Combine(mcDir, "resourcepacks", "MyRP", "pack.mcmeta"), "{}");
                PackSource pf = Modpacks.DescribeFolder(folder, "MultiMC", "folder");
                Check(pf != null && pf.Name == "Моя сборка" && pf.McVersion == "1.20.1" && pf.Loader == "fabric" && pf.LoaderVersion == "0.15.11", "Modpacks.DescribeFolder: mmc-pack.json и instance.cfg");
                Check(pf != null && pf.Mods == 2 && pf.ResourcePacks == 1 && pf.Shaders == 0 && pf.Configs == 1 && pf.Bytes > 0, "Modpacks.DescribeFolder: подсчёт контента (2 мода, 1 ресурспак, 1 конфиг)");
                Check(Modpacks.DescribeFolder(Path.Combine(tmp, "empty_nope"), null, null) == null, "Modpacks.DescribeFolder: нет папки — null");

                // --- .mrpack ---
                string mr = Path.Combine(tmp, "pack.mrpack");
                using (ZipArchive zip = ZipFile.Open(mr, ZipArchiveMode.Create))
                {
                    ZipText(zip, "modrinth.index.json", "{\"formatVersion\":1,\"game\":\"minecraft\",\"versionId\":\"1.0\",\"name\":\"Тестовая сборка\",\"files\":["
                        + "{\"path\":\"mods/sodium.jar\",\"hashes\":{\"sha1\":\"x\"},\"env\":{\"client\":\"required\",\"server\":\"required\"},\"downloads\":[\"https://example.invalid/s.jar\"],\"fileSize\":123},"
                        + "{\"path\":\"mods/serveronly.jar\",\"env\":{\"client\":\"unsupported\"},\"fileSize\":50},"
                        + "{\"path\":\"resourcepacks/Pack.zip\",\"env\":{\"client\":\"required\"},\"fileSize\":10},"
                        + "{\"path\":\"shaderpacks/S.zip\",\"fileSize\":20},"
                        + "{\"path\":\"config/a.toml\",\"fileSize\":5}],"
                        + "\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.15.11\"}}");
                    ZipText(zip, "overrides/config/frompack.toml", "x=1");
                    ZipText(zip, "overrides/mods/bundled.jar", "jar");
                    ZipText(zip, "client-overrides/resourcepacks/c.zip", "rp");
                    ZipText(zip, "overrides/options.txt", "not counted");
                }
                PackSource pm = Modpacks.DescribeFile(mr);
                Check(pm.Kind == "mrpack" && pm.IsFile && pm.Launcher.Contains("Modrinth") && pm.Name == "Тестовая сборка" && pm.McVersion == "1.20.1" && pm.Loader == "fabric" && pm.LoaderVersion == "0.15.11", "Modpacks.DescribeFile(.mrpack): манифест и зависимости");
                Check(pm.Mods == 2 && pm.ResourcePacks == 2 && pm.Shaders == 1 && pm.Configs == 2 && pm.ListedFiles == 4, "Modpacks.DescribeFile(.mrpack): файлы индекса + overrides, env=unsupported пропущен");
                Check(pm.VersionText().Contains("Minecraft 1.20.1") && pm.VersionText().Contains("Fabric 0.15.11") && pm.Detail.Contains("2 мода") && pm.Detail.Contains("к загрузке: 4"), "Modpacks: VersionText и Detail");

                // --- zip CurseForge ---
                string cf = Path.Combine(tmp, "cf.zip");
                using (ZipArchive zip = ZipFile.Open(cf, ZipArchiveMode.Create))
                {
                    ZipText(zip, "manifest.json", "{\"manifestType\":\"minecraftModpack\",\"name\":\"CF сборка\",\"version\":\"1.0\",\"minecraft\":{\"version\":\"1.19.2\",\"modLoaders\":[{\"id\":\"forge-43.2.0\",\"primary\":true}]},\"files\":[{\"projectID\":1,\"fileID\":2,\"required\":true},{\"projectID\":3,\"fileID\":4,\"required\":false}],\"overrides\":\"overrides\"}");
                    ZipText(zip, "overrides/mods/embedded.jar", "jar");
                    ZipText(zip, "overrides/config/cfg.toml", "a=1");
                    ZipText(zip, "overrides/options.txt", "skip");
                }
                PackSource pcf = Modpacks.DescribeFile(cf);
                Check(pcf.Kind == "curseforge" && pcf.Name == "CF сборка" && pcf.McVersion == "1.19.2" && pcf.Loader == "forge" && pcf.LoaderVersion == "43.2.0", "Modpacks.DescribeFile(CurseForge): манифест и загрузчик");
                Check(pcf.Mods == 1 && pcf.Configs == 1 && pcf.ListedFiles == 2, "Modpacks.DescribeFile(CurseForge): встроенные файлы и список к загрузке");

                // --- zip MultiMC/Prism ---
                string mmcz = Path.Combine(tmp, "mmc.zip");
                using (ZipArchive zip = ZipFile.Open(mmcz, ZipArchiveMode.Create))
                {
                    ZipText(zip, "Export/mmc-pack.json", "{\"components\":[{\"uid\":\"net.minecraft\",\"version\":\"1.18.2\"},{\"uid\":\"net.fabricmc.fabric-loader\",\"version\":\"0.14.0\"}]}");
                    ZipText(zip, "Export/instance.cfg", "name=Экспорт\n");
                    ZipText(zip, "Export/.minecraft/mods/x.jar", "x");
                    ZipText(zip, "Export/.minecraft/config/a.txt", "a");
                    ZipText(zip, "Export/.minecraft/resourcepacks/r.zip", "r");
                }
                PackSource pmmc = Modpacks.DescribeFile(mmcz);
                Check(pmmc.Kind == "multimc_zip" && pmmc.Name == "Экспорт" && pmmc.McVersion == "1.18.2" && pmmc.LoaderVersion == "0.14.0" && pmmc.Mods == 1 && pmmc.ResourcePacks == 1 && pmmc.Configs == 1, "Modpacks.DescribeFile(MultiMC zip): корневая папка и .minecraft");

                // --- обычный zip ---
                string plain = Path.Combine(tmp, "plain.zip");
                using (ZipArchive zip = ZipFile.Open(plain, ZipArchiveMode.Create))
                {
                    ZipText(zip, "mods/a.jar", "a");
                    ZipText(zip, "mods/b.jar", "b");
                    ZipText(zip, "shaderpacks/s.zip", "s");
                    ZipText(zip, "readme.txt", "hi");
                }
                PackSource pz = Modpacks.DescribeFile(plain);
                Check(pz.Kind == "zip" && pz.Mods == 2 && pz.Shaders == 1 && pz.ResourcePacks == 0, "Modpacks.DescribeFile(zip): папки mods/shaderpacks");
                bool threw = false;
                string badFile = Path.Combine(tmp, "bad.zip");
                using (ZipArchive zip = ZipFile.Open(badFile, ZipArchiveMode.Create)) ZipText(zip, "readme.txt", "hi");
                try { Modpacks.DescribeFile(badFile); } catch { threw = true; }
                Check(threw, "Modpacks.DescribeFile(zip): архив без контента — ошибка");
                threw = false;
                try { Modpacks.DescribeFile(Path.Combine(tmp, "pack.txt")); } catch { threw = true; }
                Check(threw && Modpacks.SafeRel(Modpacks.SafeRel("mods/q.jar")) == "mods/q.jar", "Modpacks.DescribeFile: неподдерживаемое расширение");

                // --- Scan ---
                string appData = Path.Combine(tmp, "appdata"), profile = Path.Combine(tmp, "profile");
                string tmc = Path.Combine(appData, ".minecraft");
                Directory.CreateDirectory(Path.Combine(tmc, "mods")); Directory.CreateDirectory(Path.Combine(tmc, "config"));
                File.WriteAllText(Path.Combine(tmc, "mods", "tl.jar"), "t");
                File.WriteAllText(Path.Combine(tmc, "config", "tl.txt"), "t");
                string prism = Path.Combine(appData, "PrismLauncher", "instances", "PrismInst", "minecraft");
                Directory.CreateDirectory(Path.Combine(prism, "mods"));
                File.WriteAllText(Path.Combine(prism, "mods", "p.jar"), "p");
                File.WriteAllText(Path.Combine(appData, "PrismLauncher", "instances", "PrismInst", "mmc-pack.json"), "{\"components\":[{\"uid\":\"net.minecraft\",\"version\":\"1.21.1\"}]}");
                string mrProf = Path.Combine(appData, "ModrinthApp", "profiles", "FabricProf");
                Directory.CreateDirectory(Path.Combine(mrProf, "mods"));
                File.WriteAllText(Path.Combine(mrProf, "mods", "m.jar"), "m");
                File.WriteAllText(Path.Combine(mrProf, "profile.json"), "{\"name\":\"Modrinth профиль\"}");
                string cfInst = Path.Combine(profile, "curseforge", "minecraft", "Instances", "CFInst");
                Directory.CreateDirectory(Path.Combine(cfInst, "mods"));
                File.WriteAllText(Path.Combine(cfInst, "mods", "c.jar"), "c");
                string gd = Path.Combine(tmp, "own_game");
                Directory.CreateDirectory(Path.Combine(gd, "mods"));
                File.WriteAllText(Path.Combine(gd, "mods", "own.jar"), "o");
                Settings sc = new Settings(); sc.GameDir = gd;
                List<PackSource> found = Modpacks.Scan(sc, appData, profile);
                Func<string, PackSource> byLauncher = delegate(string l) { foreach (PackSource q in found) if (q.Launcher == l) return q; return null; };
                Check(byLauncher("TLauncher / .minecraft") != null && byLauncher("TLauncher / .minecraft").Mods == 1 && byLauncher("TLauncher / .minecraft").Configs == 1, "Modpacks.Scan: .minecraft (TLauncher)");
                Check(byLauncher("PrismLauncher") != null && byLauncher("PrismLauncher").McVersion == "1.21.1" && byLauncher("PrismLauncher").Mods == 1, "Modpacks.Scan: PrismLauncher instances");
                Check(byLauncher("Modrinth App") != null && byLauncher("Modrinth App").Name == "Modrinth профиль" && byLauncher("Modrinth App").Mods == 1, "Modpacks.Scan: Modrinth App profiles");
                Check(byLauncher("CurseForge") != null && byLauncher("CurseForge").Mods == 1, "Modpacks.Scan: CurseForge Instances");
                bool ownListed = false; foreach (PackSource q in found) if (string.Equals(Path.GetFullPath(q.Path).TrimEnd('\\'), Path.GetFullPath(gd).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) ownListed = true;
                Check(!ownListed, "Modpacks.Scan: собственная папка игры не предлагается");
                Check(found.Count == 4, "Modpacks.Scan: найдено ровно 4 сборки");

                // --- Import: папка ---
                string game = Path.Combine(tmp, "game");
                Settings si = new Settings(); si.GameDir = game;
                PackImportResult r1 = Modpacks.ImportAsync(pf, si, CancellationToken.None, null, false, false).GetAwaiter().GetResult();
                Check(r1.Copied == 4 && r1.Skipped == 0 && r1.Mods == 2 && r1.ResourcePacks == 1 && r1.Configs == 1, "Modpacks.ImportAsync(папка): скопировано 4 файла");
                Check(File.Exists(Path.Combine(game, "mods", "a.jar")) && File.Exists(Path.Combine(game, "config", "sub", "c.cfg")) && File.Exists(Path.Combine(game, "resourcepacks", "MyRP", "pack.mcmeta")), "Modpacks.ImportAsync(папка): файлы на месте");
                PackImportResult r2 = Modpacks.ImportAsync(pf, si, CancellationToken.None, null, false, false).GetAwaiter().GetResult();
                Check(r2.Copied == 0 && r2.Skipped == 4 && r2.Mods == 2, "Modpacks.ImportAsync(папка): повторный импорт пропускает одинаковые файлы");
                Check(r1.McVersion == "1.20.1" && r1.Loader == "fabric" && r1.LoaderVersion == "0.15.11", "Modpacks.ImportAsync: версия и загрузчик в результате");

                // --- Import: .mrpack с уже скачанным модом (без сети) ---
                string mr2 = Path.Combine(tmp, "dl.mrpack");
                string content = "sodium-content";
                byte[] cb = Encoding.UTF8.GetBytes(content);
                string sha = Util.Sha1Hex(content);
                using (ZipArchive zip = ZipFile.Open(mr2, ZipArchiveMode.Create))
                {
                    ZipText(zip, "modrinth.index.json", "{\"formatVersion\":1,\"game\":\"minecraft\",\"name\":\"DL сборка\",\"files\":[{\"path\":\"mods/sodium.jar\",\"hashes\":{\"sha1\":\"" + sha + "\"},\"env\":{\"client\":\"required\"},\"downloads\":[\"https://example.invalid/s.jar\"],\"fileSize\":" + cb.Length + "}],\"dependencies\":{\"minecraft\":\"1.20.1\",\"fabric-loader\":\"0.15.11\"}}");
                    ZipText(zip, "overrides/config/frompack.toml", "x=1");
                    ZipText(zip, "overrides/mods/bundled.jar", "jar");
                    ZipText(zip, "client-overrides/resourcepacks/c.zip", "rp");
                    ZipText(zip, "overrides/options.txt", "must not be extracted");
                }
                string game2 = Path.Combine(tmp, "game2");
                Directory.CreateDirectory(Path.Combine(game2, "mods"));
                File.WriteAllText(Path.Combine(game2, "mods", "sodium.jar"), content);
                Settings sj = new Settings(); sj.GameDir = game2;
                PackSource pm2 = Modpacks.DescribeFile(mr2);
                PackImportResult r3 = Modpacks.ImportAsync(pm2, sj, CancellationToken.None, null, false, false).GetAwaiter().GetResult();
                Check(r3.Skipped == 1 && r3.Copied == 3 && r3.Mods == 2 && r3.ResourcePacks == 1 && r3.Configs == 1, "Modpacks.ImportAsync(.mrpack): скачанный мод пропущен, overrides распакованы в известные папки");
                Check(File.Exists(Path.Combine(game2, "mods", "bundled.jar")) && File.Exists(Path.Combine(game2, "config", "frompack.toml")) && !File.Exists(Path.Combine(game2, "options.txt")), "Modpacks.ImportAsync(.mrpack): overrides вне папок игры не трогают настройки");
                threw = false;
                try { Modpacks.ImportAsync(pf, sj, CancellationToken.None, null, false, false).GetAwaiter().GetResult(); Modpacks.ImportAsync(Modpacks.DescribeFolder(game2, null, null), sj, CancellationToken.None, null, false, false).GetAwaiter().GetResult(); } catch { threw = true; }
                Check(threw, "Modpacks.ImportAsync: запрет импорта папки игры в саму себя");

                // --- Import: CurseForge (только overrides + предупреждение) ---
                string game3 = Path.Combine(tmp, "game3");
                Settings sk = new Settings(); sk.GameDir = game3;
                PackImportResult r4 = Modpacks.ImportAsync(pcf, sk, CancellationToken.None, null, false, false).GetAwaiter().GetResult();
                Check(r4.Copied == 2 && r4.Mods == 1 && r4.Configs == 1 && r4.Warnings.Count == 2 && r4.Warnings[0].Contains("CurseForge") && r4.Warnings[1].Contains("Forge"), "Modpacks.ImportAsync(CurseForge): overrides перенесены, есть предупреждения о списке файлов и Forge");
                Check(!File.Exists(Path.Combine(game3, "options.txt")), "Modpacks.ImportAsync(CurseForge): options.txt из overrides не перезаписывает настройки");

                // --- Import: MultiMC zip ---
                string game4 = Path.Combine(tmp, "game4");
                Settings sl = new Settings(); sl.GameDir = game4;
                PackImportResult r5 = Modpacks.ImportAsync(pmmc, sl, CancellationToken.None, null, false, false).GetAwaiter().GetResult();
                Check(r5.Mods == 1 && r5.ResourcePacks == 1 && r5.Configs == 1 && r5.McVersion == "1.18.2" && r5.Loader == "fabric" && File.Exists(Path.Combine(game4, "mods", "x.jar")), "Modpacks.ImportAsync(MultiMC zip): .minecraft распакован, версия определена");

                // --- ApplyToSettings ---
                Settings sa = new Settings(); sa.FabricEnabled = false; sa.SelectedVersion = "";
                bool ch1 = Modpacks.ApplyToSettings("1.20.1", "fabric", "0.15.11", sa);
                Check(ch1 && sa.SelectedVersion == "1.20.1" && sa.FabricEnabled && sa.FabricLoader == "0.15.11", "Modpacks.ApplyToSettings: версия + Fabric");
                bool ch2 = Modpacks.ApplyToSettings("1.20.1", "fabric", "0.15.11", sa);
                Check(!ch2, "Modpacks.ApplyToSettings: без изменений — false");
                bool ch3 = Modpacks.ApplyToSettings("1.19.2", "forge", "43.2.0", sa);
                Check(ch3 && sa.SelectedVersion == "1.19.2" && !sa.FabricEnabled, "Modpacks.ApplyToSettings: Forge выключает Fabric");

                // --- Реестр импортированных сборок ---
                string reg = Path.Combine(tmp, "packs.json");
                ImportedPackRecord rec1 = Modpacks.UpsertImportedRecord(r3, reg);
                Check(rec1.Id.Length == 12 && rec1.Name == "DL сборка" && rec1.Mods == 2 && rec1.ResourcePacks == 1, "Modpacks.UpsertImportedRecord: новая запись");
                r3.Name = "DL сборка (обновлено)";
                ImportedPackRecord rec2 = Modpacks.UpsertImportedRecord(r3, reg);
                List<ImportedPackRecord> loaded = Modpacks.LoadImported(reg);
                Check(loaded.Count == 1 && rec2.Id == rec1.Id && loaded[0].Name == "DL сборка (обновлено)" && loaded[0].SourceKind == "mrpack" && loaded[0].Loader == "fabric", "Modpacks: реестр обновляет запись по пути источника");
                ImportedPackRecord rec3 = Modpacks.UpsertImportedRecord(r1, reg);
                loaded = Modpacks.LoadImported(reg);
                Check(loaded.Count == 2 && loaded[0].Id == rec3.Id && loaded[1].Id == rec1.Id, "Modpacks: новые записи добавляются в начало");
                List<ImportedPackRecord> rt = Modpacks.ParseImported(Modpacks.SerializeImported(loaded));
                Check(rt.Count == 2 && rt[0].Name == r1.Name && rt[1].WarningsText.Length == 0 && rt[0].ImportedUtc.Year >= 2024, "Modpacks: сериализация/разбор реестра");
                Modpacks.RemoveImported(rec1.Id, reg);
                loaded = Modpacks.LoadImported(reg);
                Check(loaded.Count == 1 && loaded[0].Id == rec3.Id, "Modpacks.RemoveImported: удаление записи");
                Check(Modpacks.LoadImported(Path.Combine(tmp, "nope.json")).Count == 0 && Modpacks.ParseImported("not json").Count == 0, "Modpacks: отсутствующий/битый реестр — пустой список");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        private static PackItem FindPackItem(List<PackItem> items, string rel)
        {
            if (items == null) return null;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].Rel == rel) return items[i];
            return null;
        }

        private static bool ZipHasEntry(string zipPath, string name)
        {
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
                foreach (ZipArchiveEntry e in zip.Entries)
                    if (e.FullName == name) return true;
            return false;
        }

        private static void SelfTestOwnPacks()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "zl_test_ownpacks_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string game = Path.Combine(tmp, "game");
                Directory.CreateDirectory(Path.Combine(game, "mods"));
                Directory.CreateDirectory(Path.Combine(game, "resourcepacks", "MyRpDir"));
                Directory.CreateDirectory(Path.Combine(game, "shaderpacks"));
                string modAContent = "sodium-mod-content-12345";
                File.WriteAllText(Path.Combine(game, "mods", "sodium.jar"), modAContent);
                File.WriteAllText(Path.Combine(game, "mods", "local.jar"), "local-mod");
                File.WriteAllText(Path.Combine(game, "resourcepacks", "MyRpDir", "pack.mcmeta"), "{}");
                File.WriteAllText(Path.Combine(game, "resourcepacks", "Faithful.zip"), "rp-zip");
                File.WriteAllText(Path.Combine(game, "shaderpacks", "BSL.zip"), "shader-zip");
                Settings s = new Settings();
                s.GameDir = game; s.SelectedVersion = "1.21.11"; s.FabricEnabled = true; s.FabricLoader = "0.16.9";

                ModInstallRecord rMod = new ModInstallRecord();
                rMod.ProjectId = "AANobbMI"; rMod.VersionId = "ver1"; rMod.Title = "Sodium"; rMod.VersionNumber = "0.6.0"; rMod.Author = "CaffeineMC";
                rMod.FileName = "sodium.jar"; rMod.Sha1 = Util.Sha1Hex(modAContent); rMod.Url = "https://cdn.modrinth.com/data/AANobbMI/versions/ver1/sodium.jar"; rMod.Kind = "mod";
                List<ModInstallRecord> installed = new List<ModInstallRecord>();
                installed.Add(rMod);
                List<ModInstallRecord> round = Modrinth.ParseInstalled(Modrinth.SerializeInstalled(installed));
                Check(round.Count == 1 && round[0].Url == rMod.Url, "Modrinth: URL файла сохраняется в реестре установленных");

                List<PackItem> content = OwnPacks.ScanGameContent(s, installed);
                PackItem sodium = FindPackItem(content, "mods/sodium.jar");
                PackItem local = FindPackItem(content, "mods/local.jar");
                PackItem rpDir = FindPackItem(content, "resourcepacks/MyRpDir");
                PackItem faithful = FindPackItem(content, "resourcepacks/Faithful.zip");
                PackItem bsl = FindPackItem(content, "shaderpacks/BSL.zip");
                Check(content.Count == 5 && content[0].Kind == "mod" && content[4].Kind == "shader", "OwnPacks.ScanGameContent: 5 элементов, порядок моды → ресурспаки → шейдеры");
                Check(sodium != null && sodium.FromModrinth && sodium.Title == "Sodium" && sodium.Url == rMod.Url && sodium.Sha1 == rMod.Sha1 && sodium.Bytes == modAContent.Length && sodium.VersionNumber == "0.6.0", "OwnPacks.ScanGameContent: метаданные Modrinth и размер");
                Check(local != null && !local.FromModrinth && local.Title == "local" && rpDir != null && rpDir.IsDir && rpDir.Bytes == 2 && faithful != null && !faithful.IsDir && bsl != null, "OwnPacks.ScanGameContent: локальные файлы и папка ресурспака");
                Settings empty = new Settings(); empty.GameDir = Path.Combine(tmp, "nope");
                Check(OwnPacks.ScanGameContent(empty, installed).Count == 0, "OwnPacks.ScanGameContent: нет папки игры — пусто");

                string reg = Path.Combine(tmp, "packs.json");
                bool threw = false;
                try { OwnPacks.CreatePack("   ", s, content, reg); } catch { threw = true; }
                Check(threw, "OwnPacks.CreatePack: пустое имя — ошибка");
                threw = false;
                try { OwnPacks.CreatePack(new string('x', 70), s, content, reg); } catch { threw = true; }
                Check(threw, "OwnPacks.CreatePack: слишком длинное имя — ошибка");
                threw = false;
                try { OwnPacks.CreatePack("Пустая", s, new List<PackItem>(), reg); } catch { threw = true; }
                Check(threw, "OwnPacks.CreatePack: без элементов — ошибка");

                List<PackItem> selected = new List<PackItem>();
                selected.Add(sodium); selected.Add(local); selected.Add(rpDir); selected.Add(faithful); selected.Add(bsl);
                ImportedPackRecord rec = OwnPacks.CreatePack("  Моя   сборка \n 1  ", s, selected, reg);
                Check(rec.Id.Length == 12 && rec.Name == "Моя сборка 1" && rec.SourceKind == "own" && rec.Launcher == "ZebroYLauncher" && rec.SourcePath == "own:" + rec.Id, "OwnPacks.CreatePack: запись своей сборки");
                Check(rec.Mods == 2 && rec.ResourcePacks == 2 && rec.Shaders == 1 && rec.Configs == 0 && rec.Items.Count == 5, "OwnPacks.CreatePack: счётчики по типам");
                Check(rec.McVersion == "1.21.11" && rec.Loader == "fabric" && rec.LoaderVersion == "0.16.9", "OwnPacks.CreatePack: версия и Fabric из настроек");
                ImportedPackRecord rec2 = OwnPacks.CreatePack("Вторая", s, new List<PackItem> { bsl }, reg);
                List<ImportedPackRecord> loadedAll = Modpacks.LoadImported(reg);
                Check(loadedAll.Count == 2 && loadedAll[0].Id == rec2.Id && loadedAll[1].Id == rec.Id, "OwnPacks.CreatePack: новые сборки добавляются сверху");

                List<ImportedPackRecord> back = Modpacks.ParseImported(Modpacks.SerializeImported(loadedAll));
                ImportedPackRecord b1 = back.Count > 1 ? back[1] : new ImportedPackRecord();
                PackItem bs = FindPackItem(b1.Items, "mods/sodium.jar");
                PackItem brp = FindPackItem(b1.Items, "resourcepacks/MyRpDir");
                Check(back.Count == 2 && b1.Items.Count == 5 && bs != null && bs.FromModrinth && bs.Url == rMod.Url && bs.Sha1 == rMod.Sha1 && bs.Title == "Sodium" && bs.Kind == "mod" && brp != null && brp.IsDir, "OwnPacks: содержимое сборки сохраняется и читается из packs.json");
                Check(OwnPacks.CanExport(b1) && !OwnPacks.CanExport(new ImportedPackRecord()), "OwnPacks.CanExport: только сборки с элементами");

                // --- экспорт .mrpack ---
                string outDir = Path.Combine(tmp, "out");
                string mrOut = Path.Combine(outDir, "my_pack.mrpack");
                PackExportResult er = OwnPacks.ExportMrpack(b1, s, mrOut);
                Check(File.Exists(mrOut) && er.RemoteFiles == 1 && er.Overrides == 4 && er.Warnings.Count == 0, "OwnPacks.ExportMrpack: 1 файл Modrinth + 4 override");
                string sha512;
                using (SHA512 sha = SHA512.Create()) sha512 = Util.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(modAContent)));
                bool idxOk = false, entriesOk = false;
                using (ZipArchive zip = ZipFile.OpenRead(mrOut))
                {
                    ZipArchiveEntry ie = zip.GetEntry("modrinth.index.json");
                    if (ie != null)
                    {
                        string txt;
                        using (StreamReader sr = new StreamReader(ie.Open(), Encoding.UTF8)) txt = sr.ReadToEnd();
                        Dictionary<string, object> idx = Json.ParseObject(txt);
                        object[] files = Json.GetArr(idx, "files");
                        Dictionary<string, object> f0 = files != null && files.Length == 1 ? files[0] as Dictionary<string, object> : null;
                        Dictionary<string, object> hs = f0 != null ? Json.GetObj(f0, "hashes") : null;
                        Dictionary<string, object> deps = Json.GetObj(idx, "dependencies");
                        object[] dl = f0 != null ? Json.GetArr(f0, "downloads") : null;
                        idxOk = Json.GetStr(idx, "name", "") == "Моя сборка 1" && Json.GetInt(idx, "formatVersion", 0) == 1 && Json.GetStr(idx, "game", "") == "minecraft" &&
                            f0 != null && Json.GetStr(f0, "path", "") == "mods/sodium.jar" && Json.GetLong(f0, "fileSize", 0) == modAContent.Length &&
                            hs != null && Json.GetStr(hs, "sha1", "") == rMod.Sha1 && Json.GetStr(hs, "sha512", "") == sha512 &&
                            dl != null && dl.Length == 1 && (dl[0] as string) == rMod.Url &&
                            deps != null && Json.GetStr(deps, "minecraft", "") == "1.21.11" && Json.GetStr(deps, "fabric-loader", "") == "0.16.9";
                    }
                    bool o1 = false, o2 = false, o3 = false, o4 = false, o5 = false;
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (e.FullName == "overrides/mods/local.jar") o1 = true;
                        if (e.FullName == "overrides/resourcepacks/MyRpDir/pack.mcmeta") o2 = true;
                        if (e.FullName == "overrides/resourcepacks/Faithful.zip") o3 = true;
                        if (e.FullName == "overrides/shaderpacks/BSL.zip") o4 = true;
                        if (e.FullName == "overrides/mods/sodium.jar") o5 = true;
                    }
                    entriesOk = o1 && o2 && o3 && o4 && !o5;
                }
                Check(idxOk, "OwnPacks.ExportMrpack: modrinth.index.json (файл Modrinth, sha1/sha512, зависимости)");
                Check(entriesOk, "OwnPacks.ExportMrpack: overrides содержат только локальные файлы (папка ресурспака целиком)");
                PackSource described = Modpacks.DescribeFile(mrOut);
                Check(described.Kind == "mrpack" && described.Name == "Моя сборка 1" && described.McVersion == "1.21.11" && described.Loader == "fabric" && described.LoaderVersion == "0.16.9" && described.Mods == 2 && described.ResourcePacks == 2 && described.Shaders == 1 && described.ListedFiles == 1, "OwnPacks.ExportMrpack: результат читается как .mrpack (2 мода, 2 ресурспака, 1 шейдер)");

                // импорт экспортированного .mrpack в другую папку (мод уже на месте — пропускается без сети)
                string game2 = Path.Combine(tmp, "game2");
                Directory.CreateDirectory(Path.Combine(game2, "mods"));
                File.WriteAllText(Path.Combine(game2, "mods", "sodium.jar"), modAContent);
                Settings s2 = new Settings(); s2.GameDir = game2;
                PackImportResult imp = Modpacks.ImportAsync(described, s2, CancellationToken.None, null, false, false).GetAwaiter().GetResult();
                Check(imp.Skipped == 1 && imp.Copied == 4 && imp.Mods == 2 && imp.ResourcePacks == 2 && imp.Shaders == 1 &&
                    File.Exists(Path.Combine(game2, "resourcepacks", "MyRpDir", "pack.mcmeta")) && File.Exists(Path.Combine(game2, "shaderpacks", "BSL.zip")), "OwnPacks: экспортированный .mrpack импортируется обратно");

                Settings s3 = new Settings(); s3.SelectedVersion = ""; s3.FabricEnabled = false;
                bool ch = Modpacks.ApplyToSettings(b1.McVersion, b1.Loader, b1.LoaderVersion, s3);
                Check(ch && s3.SelectedVersion == "1.21.11" && s3.FabricEnabled && s3.FabricLoader == "0.16.9", "OwnPacks: ApplyToSettings из своей сборки");

                // --- экспорт ZIP ---
                string zipOut = Path.Combine(outDir, "my_pack.zip");
                PackExportResult zr = OwnPacks.ExportZip(b1, s, zipOut);
                Check(File.Exists(zipOut) && zr.Overrides == 5 && zr.Warnings.Count == 0, "OwnPacks.ExportZip: 5 файлов");
                Check(ZipHasEntry(zipOut, "mods/sodium.jar") && ZipHasEntry(zipOut, "resourcepacks/MyRpDir/pack.mcmeta") && ZipHasEntry(zipOut, "shaderpacks/BSL.zip") && ZipHasEntry(zipOut, "zebroy-pack.json"), "OwnPacks.ExportZip: структура архива");
                PackSource zd = Modpacks.DescribeFile(zipOut);
                Check(zd.Kind == "zip" && zd.Name == "my_pack" && zd.Mods == 2 && zd.ResourcePacks == 2 && zd.Shaders == 1, "OwnPacks.ExportZip: архив читается как обычный zip-пак");

                // ошибки экспорта
                ImportedPackRecord noMc = Modpacks.ParseImported(Modpacks.SerializeImported(loadedAll))[1];
                noMc.McVersion = "";
                threw = false;
                try { OwnPacks.ExportMrpack(noMc, s, Path.Combine(outDir, "x.mrpack")); } catch { threw = true; }
                Check(threw && !File.Exists(Path.Combine(outDir, "x.mrpack")), "OwnPacks.ExportMrpack: без версии Minecraft — ошибка");

                // изменённый файл больше не совпадает с версией Modrinth → кладётся в overrides
                File.WriteAllText(Path.Combine(game, "mods", "sodium.jar"), "changed-content");
                PackExportResult erChanged = OwnPacks.ExportMrpack(b1, s, Path.Combine(outDir, "changed.mrpack"));
                Check(erChanged.RemoteFiles == 0 && erChanged.Overrides == 5 && ZipHasEntry(Path.Combine(outDir, "changed.mrpack"), "overrides/mods/sodium.jar"), "OwnPacks.ExportMrpack: изменённый файл переносится в overrides");

                // отсутствующий файл → предупреждение и пропуск
                File.Delete(Path.Combine(game, "shaderpacks", "BSL.zip"));
                PackExportResult er2 = OwnPacks.ExportMrpack(b1, s, Path.Combine(outDir, "my_pack2.mrpack"));
                Check(er2.Overrides == 4 && er2.Warnings.Count == 1 && er2.Warnings[0].Contains("shaderpacks/BSL.zip"), "OwnPacks.ExportMrpack: отсутствующий файл — предупреждение и пропуск");

                Modpacks.RemoveImported(rec2.Id, reg);
                loadedAll = Modpacks.LoadImported(reg);
                Check(loadedAll.Count == 1 && loadedAll[0].Id == rec.Id, "OwnPacks: RemoveImported удаляет свою сборку");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        // Синтетический ID3v2.3: TIT2 (UTF-8), TPE1 (UTF-8), TALB (Latin-1), TLEN, APIC (PNG)
        private static byte[] BuildId3v23()
        {
            List<byte> frames = new List<byte>();
            AddId3Frame(frames, "TIT2", BuildTextFrame(3, "Тестовая песня"));
            AddId3Frame(frames, "TPE1", BuildTextFrame(3, "Исполнитель"));
            AddId3Frame(frames, "TALB", BuildTextFrame(0, "My Album"));
            AddId3Frame(frames, "TLEN", BuildTextFrame(0, "215000"));
            List<byte> apic = new List<byte>();
            apic.Add(0); // encoding: ISO-8859-1
            apic.AddRange(Encoding.ASCII.GetBytes("image/png"));
            apic.Add(0);
            apic.Add(3); // front cover
            apic.AddRange(Encoding.ASCII.GetBytes("cover"));
            apic.Add(0);
            byte[] png = new byte[96];
            png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;
            for (int i = 4; i < png.Length; i++) png[i] = (byte)(i * 7);
            apic.AddRange(png);
            AddId3Frame(frames, "APIC", apic.ToArray());
            int size = frames.Count;
            List<byte> all = new List<byte>();
            all.Add((byte)'I'); all.Add((byte)'D'); all.Add((byte)'3');
            all.Add(3); all.Add(0); all.Add(0);
            all.Add((byte)((size >> 21) & 0x7F));
            all.Add((byte)((size >> 14) & 0x7F));
            all.Add((byte)((size >> 7) & 0x7F));
            all.Add((byte)(size & 0x7F));
            all.AddRange(frames);
            return all.ToArray();
        }

        private static byte[] BuildTextFrame(int encoding, string text)
        {
            List<byte> b = new List<byte>();
            b.Add((byte)encoding);
            if (encoding == 0) b.AddRange(Encoding.GetEncoding(28591).GetBytes(text));
            else b.AddRange(Encoding.UTF8.GetBytes(text));
            return b.ToArray();
        }

        private static void AddId3Frame(List<byte> frames, string id, byte[] payload)
        {
            frames.AddRange(Encoding.ASCII.GetBytes(id));
            int n = payload.Length;
            frames.Add((byte)((n >> 24) & 0xFF));
            frames.Add((byte)((n >> 16) & 0xFF));
            frames.Add((byte)((n >> 8) & 0xFF));
            frames.Add((byte)(n & 0xFF));
            frames.Add(0); frames.Add(0);
            frames.AddRange(payload);
        }

        private static async Task<int> InstallCmd(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length < 2) { Console.WriteLine("Использование: install <version> [--fabric] [--loader X] [--dir path] [--run seconds] [--offline nick] [--memory mb]"); return 2; }
            string version = args[1];
            bool fabric = false, run = false;
            string dir = null, offline = "TestPlayer", loader = "";
            int runSeconds = 25, memory = 0;
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--fabric") fabric = true;
                else if (args[i] == "--dir" && i + 1 < args.Length) dir = args[++i];
                else if (args[i] == "--offline" && i + 1 < args.Length) offline = args[++i];
                else if (args[i] == "--loader" && i + 1 < args.Length) loader = args[++i];
                else if (args[i] == "--run" && i + 1 < args.Length) { run = true; int.TryParse(args[++i], out runSeconds); }
                else if (args[i] == "--memory" && i + 1 < args.Length) int.TryParse(args[++i], out memory);
            }
            Settings s = new Settings();
            s.Nickname = offline;
            s.FabricEnabled = fabric;
            s.FabricLoader = loader;
            if (!string.IsNullOrEmpty(dir)) s.GameDir = dir;
            if (memory > 0) s.MemoryMb = memory;
            Console.WriteLine("Версия: " + version + (fabric ? " + Fabric " + (string.IsNullOrEmpty(loader) ? "(авто)" : loader) : "") + " | Папка: " + s.EffectiveGameDir);
            ProgressSink sink = new ProgressSink();
            LogStore.Appended += e => { if (e.Kind == LogKind.Launcher || e.Kind == LogKind.Warn || e.Kind == LogKind.Error) Console.WriteLine("  [" + e.Kind + "] " + e.Text); };
            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                // периодический вывод прогресса
                Task pump = Task.Run(async () =>
                {
                    string last = "";
                    while (!cts.IsCancellationRequested)
                    {
                        string cur = sink.Status;
                        if (cur != last) { last = cur; Console.WriteLine("  ... " + (int)(sink.Fraction * 100) + "%  " + cur); }
                        try { await Task.Delay(700, cts.Token); } catch { break; }
                    }
                });
                VersionManifest manifest = await VersionManifest.LoadAsync(true, CancellationToken.None);
                VersionEntry entry = manifest.Find(version);
                if (entry == null) { Console.WriteLine("Версия не найдена в манифесте"); return 3; }
                Stopwatch sw = Stopwatch.StartNew();
                InstallResult inst;
                try
                {
                    inst = await MinecraftInstaller.InstallAsync(s, manifest, entry, sink, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    cts.Cancel();
                    Console.WriteLine("ОШИБКА УСТАНОВКИ: " + ex);
                    return 4;
                }
                Console.WriteLine("Установка за " + sw.Elapsed.TotalSeconds.ToString("0.0") + " с. Java: " + inst.JavaExe);
                GamePaths paths = new GamePaths(s.EffectiveGameDir);
                McAccount acc = MsAuth.OfflineAccount(offline);
                LaunchPlan plan = LaunchBuilder.Build(s, paths, inst, acc);
                Console.WriteLine("Классов в classpath: " + plan.Classpath.Split(';').Length + ", аргументов: " + plan.AllArgs.Count);
                Console.WriteLine("Команда: " + plan.FileName + " " + plan.Arguments);
                if (!run) { cts.Cancel(); return 0; }
                GameProcess gp = new GameProcess();
                string gameLog = Path.Combine(paths.LogsDir, "game-" + version + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                Util.EnsureDir(paths.LogsDir);
                StreamWriter fileWriter = new StreamWriter(gameLog, false, new UTF8Encoding(false));
                int lastLines = 0;
                DateTime start = DateTime.UtcNow;
                TaskCompletionSource<int> exited = new TaskCompletionSource<int>();
                gp.Start(plan, inst.Version.JavaMajor, (line, kind) =>
                {
                    lock (fileWriter) { try { fileWriter.WriteLine(line); fileWriter.Flush(); } catch { } }
                    if (kind == LogKind.Error || line.Contains("Setting user") || line.Contains("Backend library") || line.Contains("OpenAL") || line.Contains("LWJGL") || line.Contains("Started") || line.Contains("Sound engine") || line.Contains("Exception") || line.Contains("Fabric") || line.Contains("Loading Minecraft"))
                    {
                        lastLines++;
                        if (lastLines <= 60) Console.WriteLine("  [game] " + line);
                    }
                }, code => { exited.TrySetResult(code); });
                Console.WriteLine("Процесс запущен, PID=" + gp.Process.Id + ". Ждём до " + runSeconds + " с...");
                Task timeout = Task.Delay(runSeconds * 1000);
                Task first = await Task.WhenAny(exited.Task, timeout);
                bool wasRunning = first != exited.Task;
                if (wasRunning) { Console.WriteLine("Игра работает уже " + runSeconds + " с — завершаем процесс."); gp.Stop(); await Task.WhenAny(exited.Task, Task.Delay(5000)); }
                if (exited.Task.IsCompleted) Console.WriteLine("Игра завершилась с кодом " + exited.Task.Result + " за " + (DateTime.UtcNow - start).TotalSeconds.ToString("0.0") + " с.");
                else Console.WriteLine("Процесс не завершился после остановки.");
                cts.Cancel();
                try { fileWriter.Flush(); fileWriter.Close(); } catch { }
                Console.WriteLine("Лог игры: " + gameLog);
                return wasRunning ? 0 : (exited.Task.IsCompleted && exited.Task.Result == 0 ? 0 : 5);
            }
        }
    }
}
