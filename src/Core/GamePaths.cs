using System;
using System.IO;

namespace ZebroY.Core
{
    /// <summary>Пути внутри папки игры.</summary>
    public class GamePaths
    {
        public string GameDir, VersionsDir, LibrariesDir, AssetsDir, RuntimeDir, LogsDir;

        public GamePaths(string gameDir)
        {
            GameDir = gameDir;
            VersionsDir = Path.Combine(gameDir, "versions");
            LibrariesDir = Path.Combine(gameDir, "libraries");
            AssetsDir = Path.Combine(gameDir, "assets");
            RuntimeDir = Path.Combine(gameDir, "runtime");
            LogsDir = Path.Combine(gameDir, "logs");
        }

        public string VersionDir(string id) { return Path.Combine(VersionsDir, id); }
        public string VersionJson(string id) { return Path.Combine(VersionsDir, id, id + ".json"); }
        public string VersionJar(string id) { return Path.Combine(VersionsDir, id, id + ".jar"); }
        public string NativesDir(string id) { return Path.Combine(VersionsDir, id, "natives"); }
    }
}
