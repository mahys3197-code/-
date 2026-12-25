using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ZebroY.Core;

namespace ZebroY.Ui
{
    /// <summary>Загрузка, декодирование (включая WebP через WPF) и кэширование изображений для интерфейса.</summary>
    public static class Images
    {
        /// <summary>Декодирует байты изображения в Bitmap (собственный экземпляр, без блокировки потока). Сначала GDI+, для WebP — WPF.</summary>
        public static Bitmap FromBytes(byte[] data)
        {
            if (data == null || data.Length < 16) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                using (Image img = Image.FromStream(ms))
                {
                    return ScaleTo(new Bitmap(img), 256, 256);
                }
            }
            catch { }
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                {
                    System.Windows.Media.Imaging.BitmapDecoder dec = System.Windows.Media.Imaging.BitmapDecoder.Create(ms,
                        System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    if (dec == null || dec.Frames == null || dec.Frames.Count == 0) return null;
                    System.Windows.Media.Imaging.BitmapFrame frame = dec.Frames[0];
                    System.Windows.Media.Imaging.FormatConvertedBitmap conv = new System.Windows.Media.Imaging.FormatConvertedBitmap(frame,
                        System.Windows.Media.PixelFormats.Bgra32, null, 0);
                    int w = conv.PixelWidth, h = conv.PixelHeight;
                    if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return null;
                    byte[] px = new byte[w * h * 4];
                    conv.CopyPixels(px, w * 4, 0);
                    Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try { System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length); }
                    finally { bmp.UnlockBits(bd); }
                    return ScaleTo(bmp, 256, 256);
                }
            }
            catch { }
            return null;
        }

        /// <summary>Уменьшает изображение до max×max (пропорционально), если оно больше. Возвращает новый Bitmap (исходный освобождается).</summary>
        public static Bitmap ScaleTo(Bitmap src, int maxW, int maxH)
        {
            if (src == null) return null;
            try
            {
                if (src.Width <= maxW && src.Height <= maxH) return src;
                float k = Math.Min((float)maxW / src.Width, (float)maxH / src.Height);
                int w = Math.Max(1, (int)Math.Round(src.Width * k));
                int h = Math.Max(1, (int)Math.Round(src.Height * k));
                Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(dst))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                src.Dispose();
                return dst;
            }
            catch
            {
                return src;
            }
        }

        /// <summary>Читает локальный файл изображения и уменьшает его до maxSize по большей стороне. При ошибке возвращает null.</summary>
        public static Bitmap LoadFile(string path, int maxSize)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (!File.Exists(path)) return null;
                byte[] data = File.ReadAllBytes(path);
                if (data.Length < 16 || data.Length > 40 * 1024 * 1024) return null;
                Bitmap bmp = FromBytes(data);
                if (bmp == null) return null;
                return ScaleTo(bmp, maxSize, maxSize);
            }
            catch { return null; }
        }

        /// <summary>Рисует изображение как «обложку» с заполнением прямоугольника и скруглёнными углами.</summary>
        public static void DrawCover(Graphics g, Bitmap bmp, RectangleF r, float rad)
        {
            if (bmp == null || r.Width <= 0 || r.Height <= 0) return;
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath clip = Ui.Round(r, rad)) g.SetClip(clip, CombineMode.Intersect);
                float srcAspect = (float)bmp.Width / Math.Max(1, bmp.Height);
                float dstAspect = r.Width / Math.Max(1f, r.Height);
                RectangleF src;
                if (srcAspect > dstAspect)
                {
                    float w = bmp.Height * dstAspect;
                    src = new RectangleF((bmp.Width - w) / 2f, 0f, w, bmp.Height);
                }
                else
                {
                    float h = bmp.Width / dstAspect;
                    src = new RectangleF(0f, (bmp.Height - h) / 2f, bmp.Width, h);
                }
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    PointF[] dst = new PointF[] { new PointF(r.X, r.Y), new PointF(r.Right, r.Y), new PointF(r.X, r.Bottom) };
                    g.DrawImage(bmp, dst, src, GraphicsUnit.Pixel, ia);
                }
            }
            finally { g.Restore(st); }
        }

        /// <summary>Рисует голову персонажа Minecraft из скина 64×64 (или 64×32). Возвращает false, если скин непригоден.</summary>
        public static bool DrawSkinFace(Graphics g, RectangleF r, Bitmap skin, Theme t)
        {
            if (skin == null || skin.Width < 64 || skin.Height < 32) return false;
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath clip = Ui.Round(r, r.Width * 0.24f)) g.SetClip(clip, CombineMode.Intersect);
                InterpolationMode oldI = g.InterpolationMode;
                PixelOffsetMode oldP = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                PointF[] dst = new PointF[] { new PointF(r.X, r.Y), new PointF(r.Right, r.Y), new PointF(r.X, r.Bottom) };
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    // лицо 8×8 в (8,8)
                    g.DrawImage(skin, dst, new RectangleF(8f, 8f, 8f, 8f), GraphicsUnit.Pixel, ia);
                    // второй слой (шапка/волосы) 8×8 в (40,8)
                    RectangleF hat = new RectangleF(40f, 8f, 8f, 8f);
                    if (skin.Height >= 16) g.DrawImage(skin, dst, hat, GraphicsUnit.Pixel, ia);
                }
                g.InterpolationMode = oldI;
                g.PixelOffsetMode = oldP;
            }
            catch { }
            finally { g.Restore(st); }
            Ui.DrawRound(g, t.A(Color.White, 70), r, r.Width * 0.24f, 1.2f);
            return true;
        }
    }

    /// <summary>Кэш удалённых иконок (например, иконок модов Modrinth в формате WebP): память + диск.</summary>
    public static class RemoteIcons
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
        private static readonly HashSet<string> Pending = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> Failed = new HashSet<string>(StringComparer.Ordinal);
        public static event Action Changed;

        private static string DiskPath(string url)
        {
            return Path.Combine(Settings.CacheDir, "icons", Util.Sha1Hex(url) + ".png");
        }

        /// <summary>Возвращает иконку из памяти/диска или запускает фоновую загрузку. По завершении вызывается Changed.</summary>
        public static Bitmap Get(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (Sync)
            {
                Bitmap bmp;
                if (Cache.TryGetValue(url, out bmp)) return bmp;
                if (Failed.Contains(url) || Pending.Contains(url)) return null;
                Pending.Add(url);
            }
            // диск читаем вне блокировки
            string path = DiskPath(url);
            if (File.Exists(path))
            {
                Bitmap disk = Images.LoadFile(path, 128);
                if (disk != null)
                {
                    lock (Sync) { Pending.Remove(url); Cache[url] = disk; }
                    return disk;
                }
                try { File.Delete(path); } catch { }
            }
            Fetch(url);
            return null;
        }

        private static async void Fetch(string url)
        {
            try
            {
                byte[] bytes = await Http.GetBytesAsync(url, CancellationToken.None, 30).ConfigureAwait(false);
                Bitmap bmp = Images.FromBytes(bytes);
                if (bmp != null)
                {
                    try
                    {
                        string path = DiskPath(url);
                        Util.EnsureDir(Path.GetDirectoryName(path));
                        bmp.Save(path, ImageFormat.Png);
                    }
                    catch { }
                    lock (Sync) { Cache[url] = bmp; Pending.Remove(url); Failed.Remove(url); }
                    Action h = Changed;
                    if (h != null) h();
                    return;
                }
            }
            catch { }
            lock (Sync) { Pending.Remove(url); Failed.Add(url); }
        }

        /// <summary>Сбрасывает отметку об ошибке, чтобы попробовать загрузить иконки ещё раз (например, при обновлении списка).</summary>
        public static void ForgetFailures()
        {
            lock (Sync) Failed.Clear();
        }
    }
}
