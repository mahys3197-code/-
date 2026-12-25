using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ZebroY.Core
{
    public class LaunchPlan
    {
        public string FileName, Arguments, WorkingDir, Classpath;
        public List<string> AllArgs = new List<string>();
    }

    /// <summary>Сборка командной строки запуска Minecraft (ванилла и Fabric).</summary>
    public static class LaunchBuilder
    {
        private static readonly Regex VarRegex = new Regex(@"\$\{([a-zA-Z0-9_]+)\}", RegexOptions.Compiled);

        public static string Substitute(string input, Dictionary<string, string> vars)
        {
            if (input == null) return "";
            return VarRegex.Replace(input, delegate(Match m)
            {
                string v;
                return vars.TryGetValue(m.Groups[1].Value, out v) ? v : m.Value;
            });
        }

        private static void ExpandEntry(object entry, RuleContext ctx, Dictionary<string, string> vars, List<string> output)
        {
            string s = entry as string;
            if (s != null) { output.Add(Substitute(s, vars)); return; }
            Dictionary<string, object> d = entry as Dictionary<string, object>;
            if (d == null) return;
            if (!Rules.Allow(Json.GetArr(d, "rules"), ctx)) return;
            object val = Json.Get(d, "value");
            string vs = val as string;
            if (vs != null) { output.Add(Substitute(vs, vars)); return; }
            object[] arr = val as object[];
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    string os = o as string;
                    if (os != null) output.Add(Substitute(os, vars));
                }
            }
        }

        public static LaunchPlan Build(Settings s, GamePaths paths, InstallResult inst, McAccount account)
        {
            ResolvedVersion rv = inst.Version;
            RuleContext ctx = Rules.MakeContext(s, s.CustomResolution);

            // ---------- Classpath ----------
            List<string> cpList = new List<string>();
            HashSet<string> cpSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ResolvedLibrary rl in rv.Libraries)
            {
                if (rl.Artifact == null) continue;
                string full = Path.Combine(paths.LibrariesDir, rl.Artifact.Path.Replace('/', Path.DirectorySeparatorChar));
                if (cpSeen.Add(full)) cpList.Add(full);
            }
            string clientJar = paths.VersionJar(inst.BaseId);
            if (cpSeen.Add(clientJar)) cpList.Add(clientJar);
            string classpath = string.Join(";", cpList.ToArray());

            // ---------- Переменные ----------
            Dictionary<string, string> vars = new Dictionary<string, string>();
            vars["auth_player_name"] = account.Name;
            vars["version_name"] = inst.VersionId;
            vars["game_directory"] = paths.GameDir;
            vars["assets_root"] = paths.AssetsDir;
            vars["assets_index_name"] = string.IsNullOrEmpty(rv.AssetsIndexId) ? "legacy" : rv.AssetsIndexId;
            vars["auth_uuid"] = account.Uuid;
            vars["auth_access_token"] = account.AccessToken;
            vars["auth_session"] = "token:" + account.AccessToken + ":" + account.Uuid;
            vars["clientid"] = "0";
            vars["auth_xuid"] = string.IsNullOrEmpty(account.Xuid) ? "0" : account.Xuid;
            vars["user_type"] = account.IsMicrosoft ? "msa" : "legacy";
            vars["version_type"] = string.IsNullOrEmpty(rv.Type) ? "release" : rv.Type;
            vars["user_properties"] = "{}";
            vars["game_assets"] = Path.Combine(paths.AssetsDir, "virtual", string.IsNullOrEmpty(rv.AssetsIndexId) ? "legacy" : rv.AssetsIndexId);
            vars["library_directory"] = paths.LibrariesDir;
            vars["classpath_separator"] = ";";
            vars["classpath"] = classpath;
            vars["natives_directory"] = inst.NativesDir;
            vars["launcher_name"] = Settings.AppName;
            vars["launcher_version"] = Settings.Version;
            vars["resolution_width"] = s.ResWidth.ToString(CultureInfo.InvariantCulture);
            vars["resolution_height"] = s.ResHeight.ToString(CultureInfo.InvariantCulture);
            vars["profile_name"] = account.Name;
            vars["primary_jar"] = clientJar;

            // ---------- JVM ----------
            List<string> jvm = new List<string>();
            int mem = s.EffectiveMemoryMb;
            jvm.Add("-Xmx" + mem + "M");
            jvm.Add("-Xms" + Math.Min(512, mem) + "M");
            foreach (object o in rv.DefaultUserJvm) ExpandEntry(o, ctx, vars, jvm);
            if (rv.JvmArgs.Count > 0)
            {
                foreach (object o in rv.JvmArgs) ExpandEntry(o, ctx, vars, jvm);
                // На всякий случай: если в аргументах нет classpath — добавим
                bool hasCp = false;
                foreach (string a in jvm) if (a == classpath || a == "-cp" || a == "-classpath") { hasCp = a == classpath; }
                if (!hasCp && !jvm.Contains(classpath)) { jvm.Add("-cp"); jvm.Add(classpath); }
            }
            else
            {
                jvm.Add("-Djava.library.path=" + inst.NativesDir);
                jvm.Add("-Dminecraft.launcher.brand=" + Settings.AppName);
                jvm.Add("-Dminecraft.launcher.version=" + Settings.Version);
                jvm.Add("-cp");
                jvm.Add(classpath);
            }
            if (rv.Logging != null && !string.IsNullOrEmpty(rv.Logging.Id))
            {
                string logPath = Path.Combine(paths.AssetsDir, "log_configs", rv.Logging.Id);
                if (File.Exists(logPath))
                {
                    string arg = rv.Logging.Argument ?? "-Dlog4j.configurationFile=${path}";
                    jvm.Add(arg.Replace("${path}", logPath));
                }
            }
            if (!string.IsNullOrWhiteSpace(s.JvmArgs)) jvm.AddRange(Util.SplitArgs(s.JvmArgs));

            // ---------- Игра ----------
            List<string> game = new List<string>();
            if (rv.GameArgs.Count > 0)
            {
                foreach (object o in rv.GameArgs) ExpandEntry(o, ctx, vars, game);
            }
            if (!string.IsNullOrEmpty(rv.LegacyArgs))
            {
                foreach (string tok in Util.SplitArgs(rv.LegacyArgs)) game.Add(Substitute(tok, vars));
            }

            // ---------- Итог ----------
            List<string> all = new List<string>();
            all.AddRange(jvm);
            all.Add(rv.MainClass);
            all.AddRange(game);
            StringBuilder cmd = new StringBuilder();
            for (int i = 0; i < all.Count; i++)
            {
                if (i > 0) cmd.Append(' ');
                cmd.Append(Util.QuoteArg(all[i]));
            }
            LaunchPlan plan = new LaunchPlan();
            plan.FileName = inst.JavaExe;
            plan.Arguments = cmd.ToString();
            plan.WorkingDir = paths.GameDir;
            plan.Classpath = classpath;
            plan.AllArgs = all;
            return plan;
        }
    }

    /// <summary>Запуск процесса игры с перехватом stdout/stderr.</summary>
    public class GameProcess
    {
        public Process Process;
        private readonly object _sync = new object();

        public Process Start(LaunchPlan plan, int javaMajor, Action<string, LogKind> onLine, Action<int> onExit)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = plan.FileName;
            psi.Arguments = plan.Arguments;
            psi.WorkingDirectory = plan.WorkingDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Encoding enc = javaMajor >= 18 ? new UTF8Encoding(false) : Encoding.Default;
            psi.StandardOutputEncoding = enc;
            psi.StandardErrorEncoding = enc;
            Process p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;
            p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                if (onLine != null) onLine(e.Data, LogKind.GameOut);
            };
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                LogKind kind = LogKind.Game;
                string t = e.Data;
                if (t.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("ERROR", StringComparison.Ordinal) >= 0 || t.StartsWith("\tat ", StringComparison.Ordinal)) kind = LogKind.GameError;
                else if (t.IndexOf("WARN", StringComparison.Ordinal) >= 0) kind = LogKind.GameWarn;
                if (onLine != null) onLine(t, kind);
            };
            p.Exited += delegate(object sender, EventArgs e)
            {
                int code = -1;
                try { p.WaitForExit(); code = p.ExitCode; } catch { }
                if (onExit != null) onExit(code);
            };
            lock (_sync) { Process = p; }
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            return p;
        }

        public void Stop()
        {
            lock (_sync)
            {
                try { if (Process != null && !Process.HasExited) Process.Kill(); } catch { }
            }
        }

        public bool IsRunning
        {
            get
            {
                lock (_sync)
                {
                    try { return Process != null && !Process.HasExited; } catch { return false; }
                }
            }
        }
    }
}
