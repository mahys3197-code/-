using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace ZebroY.Core
{
    public enum LogKind
    {
        Launcher,
        Game,
        GameOut,
        Error,
        Warn,
        Ok,
        GameError,
        GameWarn
    }

    public class LogEntry
    {
        public DateTime Time;
        public LogKind Kind;
        public string Text;
    }

    /// <summary>Общий журнал лаунчера (в памяти для UI + файл на диске).</summary>
    public static class LogStore
    {
        private static readonly object Sync = new object();
        private static readonly List<LogEntry> Entries = new List<LogEntry>();
        private const int MaxEntries = 4000;

        public static event Action<LogEntry> Appended;
        public static event Action Cleared;

        public static void Add(string text, LogKind kind = LogKind.Launcher)
        {
            if (text == null) return;
            LogEntry e = new LogEntry { Time = DateTime.Now, Kind = kind, Text = text };
            lock (Sync)
            {
                Entries.Add(e);
                if (Entries.Count > MaxEntries) Entries.RemoveRange(0, 500);
            }
            // Сырой вывод игры (GameOut) не пишем в launcher.log — для него есть отдельный файл сессии в logs\game-*.log
            if (kind != LogKind.GameOut)
            {
                try { File.AppendAllText(Path.Combine(Settings.LogsDir, "launcher.log"), "[" + e.Time.ToString("yyyy-MM-dd HH:mm:ss") + "] " + text + Environment.NewLine); }
                catch { }
            }
            Action<LogEntry> h = Appended;
            if (h != null) h(e);
        }

        public static List<LogEntry> Snapshot()
        {
            lock (Sync) return new List<LogEntry>(Entries);
        }

        public static void Clear()
        {
            lock (Sync) Entries.Clear();
            Action h = Cleared;
            if (h != null) h();
        }

        public static string AllText()
        {
            List<LogEntry> list = Snapshot();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                sb.Append('[').Append(list[i].Time.ToString("HH:mm:ss")).Append("] ").Append(list[i].Text).Append(Environment.NewLine);
            }
            return sb.ToString();
        }
    }

    /// <summary>Потокобезопасный приёмник прогресса: установщик пишет, UI-таймер читает.</summary>
    public class ProgressSink
    {
        private volatile string _status = "";
        private long _fractionBits;

        public string Status { get { return _status; } }
        public double Fraction { get { return BitConverter.Int64BitsToDouble(Interlocked.Read(ref _fractionBits)); } }

        public void Set(string status, double fraction)
        {
            if (fraction < 0) fraction = 0;
            if (fraction > 1) fraction = 1;
            Interlocked.Exchange(ref _fractionBits, BitConverter.DoubleToInt64Bits(fraction));
            _status = status ?? "";
        }

        public void Log(string text, LogKind kind = LogKind.Launcher)
        {
            LogStore.Add(text, kind);
        }
    }
}
