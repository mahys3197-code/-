using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ZebroY.Core
{
    public class MusicTrack
    {
        public string Path = "", Title = "", Artist = "", Album = "", CoverPath = "";
        public int DurationSec;

        public string DisplayTitle
        {
            get
            {
                if (string.IsNullOrEmpty(Title)) return System.IO.Path.GetFileNameWithoutExtension(Path ?? "");
                return Title;
            }
        }

        public string DisplaySub
        {
            get
            {
                string s = "";
                if (!string.IsNullOrEmpty(Artist)) s = Artist;
                if (!string.IsNullOrEmpty(Album))
                {
                    if (s.Length > 0) s += "  •  ";
                    s += Album;
                }
                if (s.Length == 0) s = "Аудиофайл";
                return s;
            }
        }
    }

    /// <summary>Теги, извлечённые из ID3v2/ID3v1 (для MP3) или из имени файла.</summary>
    public class MusicTags
    {
        public string Title = "", Artist = "", Album = "";
        public long DurationMs;
        public byte[] Cover;
        public string CoverExt = "";
    }

    /// <summary>Чтение метаданных аудиофайлов (ID3v2/ID3v1, обложки) без сторонних библиотек.</summary>
    public static class MusicMeta
    {
        private static readonly string[] SupportedExts = new string[] { ".mp3", ".wav", ".wma", ".m4a", ".aac" };
        private static readonly string[] FolderCovers = new string[] { "cover.jpg", "cover.png", "folder.jpg", "folder.png", "front.jpg", "front.png" };

        public static string OpenFileFilter
        {
            get { return "Аудиофайлы (*.mp3;*.wav;*.wma;*.m4a;*.aac)|*.mp3;*.wav;*.wma;*.m4a;*.aac|Все файлы (*.*)|*.*"; }
        }

        public static bool IsSupported(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            for (int i = 0; i < SupportedExts.Length; i++) if (SupportedExts[i] == ext) return true;
            return false;
        }

        public static string FormatDuration(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) seconds = 0;
            int total = (int)Math.Floor(seconds + 0.0001);
            int h = total / 3600, m = (total % 3600) / 60, s = total % 60;
            if (h > 0) return h + ":" + m.ToString("00") + ":" + s.ToString("00");
            return m + ":" + s.ToString("00");
        }

        // ---------- Кодировки ----------
        private static Encoding Latin1 { get { return Encoding.GetEncoding(28591); } }
        private static Encoding Cp1251 { get { return Encoding.GetEncoding(1251); } }

        /// <summary>Эвристика для «старых» тегов: кириллица в CP1251 или западноевропейская латиница в ISO-8859-1.</summary>
        private static string DecodeLegacy(byte[] data, int off, int len)
        {
            if (len <= 0) return "";
            int cyr = 0, c1 = 0;
            for (int i = 0; i < len; i++)
            {
                byte b = data[off + i];
                if (b >= 0xC0) cyr++;
                else if (b >= 0x80 && b <= 0xBF) c1++;
            }
            Encoding enc = (cyr >= 2 && cyr >= c1 * 2) ? Cp1251 : Latin1;
            return enc.GetString(data, off, len);
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\uFEFF", "");
            string[] parts = s.Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(p);
            }
            return sb.ToString().Trim();
        }

        private static string DecodeFrameText(byte[] data, int off, int len, int encoding)
        {
            if (len <= 1) return "";
            int p = off + 1, n = len - 1;
            try
            {
                if (encoding == 1)
                {
                    string s = Encoding.Unicode.GetString(data, p, n);
                    return Clean(s);
                }
                if (encoding == 2)
                {
                    string s = Encoding.BigEndianUnicode.GetString(data, p, n);
                    return Clean(s);
                }
                if (encoding == 3)
                {
                    string s = Encoding.UTF8.GetString(data, p, n);
                    return Clean(s);
                }
                return Clean(DecodeLegacy(data, p, n));
            }
            catch { return ""; }
        }

        // ---------- Разбор ID3v2 ----------
        private static int ReadInt32BE(byte[] d, int p)
        {
            return (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];
        }

        private static int Synchsafe(byte[] d, int p)
        {
            return ((d[p] & 0x7F) << 21) | ((d[p + 1] & 0x7F) << 14) | ((d[p + 2] & 0x7F) << 7) | (d[p + 3] & 0x7F);
        }

        public static MusicTags ParseId3v2(byte[] data)
        {
            MusicTags tags = new MusicTags();
            if (data == null || data.Length < 10) return tags;
            if (data[0] != (byte)'I' || data[1] != (byte)'D' || data[2] != (byte)'3') return tags;
            int ver = data[3];
            int flags = data[5];
            if (ver < 2 || ver > 4) return tags;
            int size = Synchsafe(data, 6);
            int end = Math.Min(data.Length, 10 + size);
            int pos = 10;
            if ((flags & 0x40) != 0)
            {
                // расширенный заголовок
                if (ver == 3 && pos + 4 <= end) { int es = ReadInt32BE(data, pos); pos += 4 + es; }
                else if (ver == 4 && pos + 4 <= end) { int es = Synchsafe(data, pos); pos += es; }
            }
            if (ver == 2)
            {
                while (pos + 6 <= end)
                {
                    if (data[pos] == 0) break;
                    string id = Encoding.ASCII.GetString(data, pos, 3);
                    int fsize = (data[pos + 3] << 16) | (data[pos + 4] << 8) | data[pos + 5];
                    pos += 6;
                    if (fsize <= 0 || pos + fsize > end) break;
                    HandleFrame(tags, id, data, pos, fsize, ver);
                    pos += fsize;
                }
            }
            else
            {
                while (pos + 10 <= end)
                {
                    if (data[pos] == 0) break;
                    string id = Encoding.ASCII.GetString(data, pos, 4);
                    int fsize = ver == 4 ? Synchsafe(data, pos + 4) : ReadInt32BE(data, pos + 4);
                    pos += 10;
                    if (fsize <= 0 || pos + fsize > end) break;
                    HandleFrame(tags, id, data, pos, fsize, ver);
                    pos += fsize;
                }
            }
            return tags;
        }

        private static void HandleFrame(MusicTags tags, string id, byte[] data, int off, int len, int ver)
        {
            if (id == "TIT2" || id == "TT2") { string s = DecodeFrameText(data, off, len, data[off]); if (s.Length > 0) tags.Title = s; }
            else if (id == "TPE1" || id == "TP1") { string s = DecodeFrameText(data, off, len, data[off]); if (s.Length > 0) tags.Artist = s; }
            else if (id == "TALB" || id == "TAL") { string s = DecodeFrameText(data, off, len, data[off]); if (s.Length > 0) tags.Album = s; }
            else if (id == "TLEN" || id == "TLE")
            {
                string s = DecodeFrameText(data, off, len, data[off]);
                long ms;
                if (long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ms) && ms > 0 && ms < 24L * 3600 * 1000) tags.DurationMs = ms;
            }
            else if (id == "APIC") ParseApic(tags, data, off, len);
            else if (id == "PIC") ParsePic(tags, data, off, len);
        }

        private static void ParseApic(MusicTags tags, byte[] data, int off, int len)
        {
            int end = off + len;
            if (off + 4 > end) return;
            int encoding = data[off];
            int p = off + 1;
            int mimeStart = p;
            while (p < end && data[p] != 0) p++;
            string mime = Encoding.ASCII.GetString(data, mimeStart, p - mimeStart);
            p++;
            if (p >= end) return;
            p++; // тип картинки
            if (encoding == 1 || encoding == 2)
            {
                while (p + 1 < end && !(data[p] == 0 && data[p + 1] == 0)) p += 2;
                p += 2;
            }
            else
            {
                while (p < end && data[p] != 0) p++;
                p++;
            }
            if (p >= end) return;
            int imgLen = end - p;
            if (imgLen < 64) return;
            byte[] img = new byte[imgLen];
            Array.Copy(data, p, img, 0, imgLen);
            string ext = ".jpg";
            string ml = mime.ToLowerInvariant();
            if (ml.IndexOf("png") >= 0) ext = ".png";
            else if (ml.IndexOf("jpeg") >= 0 || ml.IndexOf("jpg") >= 0) ext = ".jpg";
            else if (img[0] == 0x89 && img[1] == 0x50) ext = ".png";
            tags.Cover = img;
            tags.CoverExt = ext;
        }

        private static void ParsePic(MusicTags tags, byte[] data, int off, int len)
        {
            int end = off + len;
            if (off + 6 > end) return;
            int encoding = data[off];
            string fmt = Encoding.ASCII.GetString(data, off + 1, 3).ToUpperInvariant();
            int p = off + 5;
            p++; // тип картинки
            if (encoding == 1 || encoding == 2)
            {
                while (p + 1 < end && !(data[p] == 0 && data[p + 1] == 0)) p += 2;
                p += 2;
            }
            else
            {
                while (p < end && data[p] != 0) p++;
                p++;
            }
            if (p >= end) return;
            int imgLen = end - p;
            if (imgLen < 64) return;
            byte[] img = new byte[imgLen];
            Array.Copy(data, p, img, 0, imgLen);
            tags.Cover = img;
            tags.CoverExt = fmt == "PNG" ? ".png" : ".jpg";
        }

        // ---------- Разбор ID3v1 ----------
        public static void ParseId3v1(byte[] data, int tagStart, MusicTags tags)
        {
            if (data == null || tagStart < 0 || tagStart + 128 > data.Length) return;
            if (data[tagStart] != (byte)'T' || data[tagStart + 1] != (byte)'A' || data[tagStart + 2] != (byte)'G') return;
            if (string.IsNullOrEmpty(tags.Title)) tags.Title = Clean(DecodeLegacy(data, tagStart + 3, 30));
            if (string.IsNullOrEmpty(tags.Artist)) tags.Artist = Clean(DecodeLegacy(data, tagStart + 33, 30));
            if (string.IsNullOrEmpty(tags.Album)) tags.Album = Clean(DecodeLegacy(data, tagStart + 63, 30));
        }

        // ---------- Чтение файла ----------
        public static MusicTags ReadTags(string path)
        {
            MusicTags tags = new MusicTags();
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int headLen = (int)Math.Min(fs.Length, 2097152L);
                    if (headLen >= 10)
                    {
                        byte[] head = new byte[headLen];
                        int got = ReadFully(fs, head, 0, headLen);
                        if (got >= 10) tags = ParseId3v2(got == headLen ? head : head);
                    }
                    if (fs.Length >= 128)
                    {
                        fs.Seek(-128, SeekOrigin.End);
                        byte[] tail = new byte[128];
                        if (ReadFully(fs, tail, 0, 128) == 128) ParseId3v1(tail, 0, tags);
                    }
                }
            }
            catch { }
            return tags;
        }

        private static int ReadFully(Stream s, byte[] buf, int off, int len)
        {
            int total = 0;
            while (total < len)
            {
                int n = s.Read(buf, off + total, len - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }

        private static string[] ParseFileName(string path)
        {
            // "Artist - Title.mp3" → [Artist, Title]
            string name = Path.GetFileNameWithoutExtension(path ?? "").Trim();
            int idx = name.IndexOf(" - ", StringComparison.Ordinal);
            if (idx > 0 && idx + 3 < name.Length)
                return new string[] { name.Substring(0, idx).Trim(), name.Substring(idx + 3).Trim() };
            return new string[] { "", name };
        }

        /// <summary>Читает метаданные и обложку трека. Никогда не бросает исключений.</summary>
        public static MusicTrack Read(string path)
        {
            MusicTrack t = new MusicTrack();
            t.Path = path ?? "";
            string[] fn = ParseFileName(path);
            string fArtist = fn[0], fTitle = fn[1];
            MusicTags tags = new MusicTags();
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) tags = ReadTags(path);

            t.Title = !string.IsNullOrEmpty(tags.Title) ? tags.Title : fTitle;
            if (!string.IsNullOrEmpty(tags.Artist)) t.Artist = tags.Artist;
            else if (string.IsNullOrEmpty(tags.Title)) t.Artist = fArtist; // артист из имени файла — только если тегов нет
            t.Album = tags.Album ?? "";
            if (tags.DurationMs > 0) t.DurationSec = (int)Math.Round(tags.DurationMs / 1000.0);

            // обложка из тегов → в кэш
            if (tags.Cover != null && tags.Cover.Length > 64)
            {
                try
                {
                    FileInfo fi = new FileInfo(path);
                    string key = Util.Sha1Hex(Encoding.UTF8.GetBytes(path.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks));
                    string dir = Path.Combine(Settings.CacheDir, "covers");
                    string cover = Path.Combine(dir, key + (string.IsNullOrEmpty(tags.CoverExt) ? ".jpg" : tags.CoverExt));
                    if (!File.Exists(cover))
                    {
                        Util.EnsureDir(dir);
                        File.WriteAllBytes(cover, tags.Cover);
                    }
                    t.CoverPath = cover;
                }
                catch { }
            }
            // обложка из папки
            if (string.IsNullOrEmpty(t.CoverPath) && !string.IsNullOrEmpty(path))
            {
                try
                {
                    string folder = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(folder))
                    {
                        for (int i = 0; i < FolderCovers.Length; i++)
                        {
                            string c = Path.Combine(folder, FolderCovers[i]);
                            if (File.Exists(c)) { t.CoverPath = c; break; }
                        }
                    }
                }
                catch { }
            }
            return t;
        }
    }

    /// <summary>Состояние плеера: плейлист, громкость, перемешивание, повтор. Хранится в music.json.</summary>
    public class MusicState
    {
        public List<string> Tracks = new List<string>();
        public double Volume = 0.8;
        public bool Shuffle = false;
        public string Repeat = "all"; // off | all | one
        public int Index = -1;
        public Dictionary<string, int> Durations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static string FilePath { get { return Path.Combine(Settings.DataDir, "music.json"); } }

        public static MusicState Parse(string json)
        {
            MusicState st = new MusicState();
            if (string.IsNullOrEmpty(json)) return st;
            Dictionary<string, object> d = Json.ParseObject(json);
            if (d == null) return st;
            object[] tracks = Json.GetArr(d, "tracks");
            if (tracks != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (object o in tracks)
                {
                    string p = o as string;
                    if (string.IsNullOrEmpty(p) || !seen.Add(p)) continue;
                    st.Tracks.Add(p);
                }
            }
            st.Volume = Json.GetDouble(d, "volume", 0.8);
            if (st.Volume < 0) st.Volume = 0;
            if (st.Volume > 1) st.Volume = 1;
            st.Shuffle = Json.GetBool(d, "shuffle", false);
            string rep = Json.GetStr(d, "repeat", "all");
            if (rep != "off" && rep != "one" && rep != "all") rep = "all";
            st.Repeat = rep;
            st.Index = Json.GetInt(d, "index", -1);
            if (st.Index < 0 || st.Index >= st.Tracks.Count) st.Index = st.Tracks.Count > 0 ? 0 : -1;
            Dictionary<string, object> durs = Json.GetObj(d, "durations");
            if (durs != null)
            {
                foreach (KeyValuePair<string, object> kv in durs)
                {
                    try { st.Durations[kv.Key] = Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture); } catch { }
                }
            }
            return st;
        }

        public static string Serialize(MusicState st)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["version"] = 1;
            d["tracks"] = st.Tracks.ToArray();
            d["volume"] = st.Volume;
            d["shuffle"] = st.Shuffle;
            d["repeat"] = st.Repeat;
            d["index"] = st.Index;
            Dictionary<string, object> durs = new Dictionary<string, object>();
            foreach (KeyValuePair<string, int> kv in st.Durations) durs[kv.Key] = kv.Value;
            d["durations"] = durs;
            return Json.Serialize(d);
        }

        public static MusicState Load()
        {
            try
            {
                if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось прочитать плейлист: " + ex.Message, LogKind.Warn);
            }
            return new MusicState();
        }

        public void Save()
        {
            try
            {
                Util.EnsureDir(Settings.DataDir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Serialize(this), new UTF8Encoding(false));
                Util.SafeMove(tmp, FilePath, true);
            }
            catch (Exception ex)
            {
                LogStore.Add("Не удалось сохранить плейлист: " + ex.Message, LogKind.Warn);
            }
        }
    }
}
