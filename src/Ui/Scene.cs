using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ZebroY.Ui
{
    /// <summary>
    /// Процедурный фон лаунчера. Стили: «mountains» (ночные горы), «aurora» (полярное сияние),
    /// «grid» (ретро-сетка), «minimal» (чистый градиент с бликами). Статика кэшируется в bitmap.
    /// </summary>
    public class SceneRenderer : IDisposable
    {
        private readonly Theme _t;
        private readonly string _style;
        private readonly Bitmap _staticBmp;
        private Bitmap _customBmp;
        private readonly Bitmap[] _glows = new Bitmap[3];
        private readonly ColorMatrix _matrix = new ColorMatrix();
        private readonly ImageAttributes _ia = new ImageAttributes();
        private readonly float _w, _h;
        private float _glowK = 1f;
        private int _dimAlpha;
        private bool _animated = true;
        private bool _disposed;

        public SceneRenderer(Theme t, float w, float h) : this(t, w, h, "mountains", null) { }

        public SceneRenderer(Theme t, float w, float h, string style) : this(t, w, h, style, null) { }

        public SceneRenderer(Theme t, float w, float h, string style, string bgImage)
        {
            _t = t; _w = w; _h = h;
            _style = NormalizeStyle(style);
            int pw = Math.Max(1, (int)Math.Round(w * Ui.K));
            int ph = Math.Max(1, (int)Math.Round(h * Ui.K));
            _staticBmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
            if (!string.IsNullOrEmpty(bgImage))
            {
                try
                {
                    if (System.IO.File.Exists(bgImage))
                    {
                        using (Image src = Image.FromFile(bgImage))
                            _customBmp = new Bitmap(src);
                    }
                }
                catch { _customBmp = null; }
            }
            using (Graphics g = Graphics.FromImage(_staticBmp))
            {
                g.ScaleTransform(Ui.K, Ui.K);
                Configure(g);
                if (_customBmp != null) RenderCustomStatic(g);
                else RenderStatic(g);
            }
            _glows[0] = MakeGlow(t.Glow1, 74);
            _glows[1] = MakeGlow(t.Glow2, 54);
            _glows[2] = MakeGlow(t.Glow3, 40);
        }

        /// <summary>Собственное фоновое изображение пользователя (растянуто «в обрез» с лёгким затемнением для читаемости).</summary>
        private void RenderCustomStatic(Graphics g)
        {
            float W = _w, H = _h;
            using (LinearGradientBrush baseBg = new LinearGradientBrush(new RectangleF(0, -1, W, H + 2), _t.BgTop, _t.BgBottom, 90f))
                g.FillRectangle(baseBg, 0f, 0f, W, H);
            float iw = _customBmp.Width, ih = _customBmp.Height;
            if (iw > 0f && ih > 0f)
            {
                float scale = Math.Max(W / iw, H / ih);
                float dw = iw * scale, dh = ih * scale;
                float dx = (W - dw) / 2f, dy = (H - dh) / 2f;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(_customBmp, new Rectangle((int)dx, (int)dy, (int)Math.Ceiling(dw), (int)Math.Ceiling(dh)), 0, 0, _customBmp.Width, _customBmp.Height, GraphicsUnit.Pixel, ia);
                }
            }
            // лёгкая вуаль, чтобы текст и карточки читались на любом фоне
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(54, 4, 6, 10))) g.FillRectangle(veil, 0f, 0f, W, H);
            using (LinearGradientBrush top = new LinearGradientBrush(new RectangleF(0, 0, W, H * 0.28f), Color.FromArgb(110, 3, 5, 8), Color.FromArgb(0, 3, 5, 8), 90f))
                g.FillRectangle(top, 0f, 0f, W, H * 0.28f);
            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.55f, W, H * 0.45f + 2), Color.FromArgb(0, 3, 5, 8), Color.FromArgb(170, 3, 5, 8), 90f))
                g.FillRectangle(bot, 0f, H * 0.55f, W, H * 0.45f + 2f);
            using (LinearGradientBrush left = new LinearGradientBrush(new RectangleF(0, 0, 420f, H), Color.FromArgb(120, 3, 5, 8), Color.FromArgb(0, 3, 5, 8), 0f))
                g.FillRectangle(left, 0f, 0f, 420f, H);
        }

        public static string NormalizeStyle(string style)
        {
            if (string.Equals(style, "aurora", StringComparison.OrdinalIgnoreCase)) return "aurora";
            if (string.Equals(style, "grid", StringComparison.OrdinalIgnoreCase)) return "grid";
            if (string.Equals(style, "minimal", StringComparison.OrdinalIgnoreCase)) return "minimal";
            if (string.Equals(style, "waves", StringComparison.OrdinalIgnoreCase)) return "waves";
            if (string.Equals(style, "cosmos", StringComparison.OrdinalIgnoreCase)) return "cosmos";
            return "mountains";
        }

        /// <summary>Яркость свечений (0..2), задаётся настройкой «Яркость свечения».</summary>
        public float GlowK
        {
            get { return _glowK; }
            set { _glowK = Math.Max(0f, Math.Min(2f, value)); }
        }

        /// <summary>Затемнение фона в процентах (0..70).</summary>
        public int DimPercent
        {
            get { return _dimAlpha * 100 / 255; }
            set { _dimAlpha = Math.Max(0, Math.Min(70, value)) * 255 / 100; }
        }

        public bool Animated
        {
            get { return _animated; }
            set { _animated = value; }
        }

        private static void Configure(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        private static Bitmap MakeGlow(Color c, int peakAlpha)
        {
            int n = 160;
            Bitmap bmp = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int[] row = new int[n];
                float half = (n - 1) / 2f;
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x - half) / half, dy = (y - half) / half;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        float f = 1f - d;
                        if (f < 0) f = 0;
                        f = (float)Math.Pow(f, 2.4) * peakAlpha;
                        int a = (int)f;
                        if (a > 255) a = 255;
                        row[x] = (a << 24) | (c.R << 16) | (c.G << 8) | c.B; // premultiplied
                    }
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), n);
                }
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        private static float Hash(int i, int seed)
        {
            unchecked
            {
                uint x = (uint)(i * 374761393 + seed * 668265263);
                x = (x ^ (x >> 13)) * 1274126177u;
                x = x ^ (x >> 16);
                return (x & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private static float Noise(float x, int seed)
        {
            float fx = (float)Math.Floor(x);
            if (fx < -1000000f) fx = -1000000f;
            if (fx > 1000000f) fx = 1000000f;
            int i = (int)fx;
            float f = x - fx;
            if (f < 0f) f = 0f;
            if (f > 1f) f = 1f;
            f = f * f * (3f - 2f * f);
            float a = Hash(i, seed), b = Hash(i + 1, seed);
            return a + (b - a) * f;
        }

        private static float RidgeHeight(float x, int seed, int octaves)
        {
            float sum = 0f, amp = 1f, freq = 1f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                float n = Noise(x * freq, seed + o * 17);
                // заострённые пики
                float r = 1f - Math.Abs(2f * n - 1f);
                r = r * r;
                sum += r * amp;
                norm += amp;
                amp *= 0.5f; freq *= 2.07f;
            }
            return sum / norm;
        }

        // ================== Статическая отрисовка ==================
        private void RenderStatic(Graphics g)
        {
            if (_style == "aurora") { RenderAuroraStatic(g); return; }
            if (_style == "grid") { RenderGridStatic(g); return; }
            if (_style == "minimal") { RenderMinimalStatic(g); return; }
            if (_style == "waves") { RenderWavesStatic(g); return; }
            if (_style == "cosmos") { RenderCosmosStatic(g); return; }
            RenderMountainsStatic(g);
        }

        private void FillSky(Graphics g)
        {
            float W = _w, H = _h;
            using (LinearGradientBrush sky = new LinearGradientBrush(new RectangleF(0, -1, W, H + 2), _t.SkyTop, _t.SkyBottom, 90f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Colors = new Color[] { _t.SkyTop, Ui.Mix(_t.SkyTop, _t.SkyBottom, 0.38f), _t.SkyBottom, Ui.Darken(_t.SkyBottom, 0.55f) };
                cb.Positions = new float[] { 0f, 0.42f, 0.72f, 1f };
                sky.InterpolationColors = cb;
                g.FillRectangle(sky, 0f, 0f, W, H);
            }
        }

        private void DrawStars(Graphics g, float maxY, int count, int seed)
        {
            float W = _w, H = _h;
            Random rnd = new Random(seed);
            Color sc = _t.Star;
            using (SolidBrush sb = new SolidBrush(sc))
            {
                for (int i = 0; i < count; i++)
                {
                    float x = (float)rnd.NextDouble() * W;
                    float y = (float)Math.Pow(rnd.NextDouble(), 1.5) * maxY;
                    float size = (float)rnd.NextDouble();
                    float alpha = 0.18f + 0.7f * (float)rnd.NextDouble();
                    // звёзды слабее у горизонта
                    float fade = 1f - y / (maxY * 1.15f);
                    if (fade < 0f) fade = 0f;
                    sb.Color = Ui.A(sc, (int)(alpha * fade * 220));
                    if (size > 0.9f)
                    {
                        // крупная звезда с лучиками
                        float r = 1.5f;
                        g.FillEllipse(sb, x - r, y - r, r * 2, r * 2);
                        sb.Color = Ui.A(sc, (int)(alpha * fade * 90));
                        g.FillRectangle(sb, x - 3.4f, y - 0.5f, 6.8f, 1f);
                        g.FillRectangle(sb, x - 0.5f, y - 3.4f, 1f, 6.8f);
                        sb.Color = Ui.A(sc, (int)(alpha * fade * 220));
                    }
                    else
                    {
                        float r = 0.45f + size * 0.8f;
                        g.FillEllipse(sb, x - r, y - r, r * 2, r * 2);
                    }
                }
            }
        }

        // ---------- Стиль «Горы» ----------
        private void RenderMountainsStatic(Graphics g)
        {
            float W = _w, H = _h;
            FillSky(g);
            DrawStars(g, H * 0.62f, 150, _t.Key.GetHashCode() ^ 0x5EED);

            // луна с мягким ореолом
            float mx = W * 0.80f, my = H * 0.17f, mr = 30f;
            Ui.Glow(g, mx, my, 190f, _t.Star, 34);
            using (SolidBrush mb = new SolidBrush(Ui.A(Ui.Mix(_t.Star, _t.SkyTop, 0.42f), 215)))
                g.FillEllipse(mb, mx - mr, my - mr, mr * 2f, mr * 2f);
            using (SolidBrush crater = new SolidBrush(Ui.A(_t.SkyTop, 38)))
            {
                g.FillEllipse(crater, mx - 12f, my - 12f, 14f, 14f);
                g.FillEllipse(crater, mx + 4f, my + 2f, 10f, 10f);
                g.FillEllipse(crater, mx - 6f, my + 9f, 7f, 7f);
            }
            using (Pen rim = new Pen(Ui.A(_t.Star, 60), 1.1f)) g.DrawEllipse(rim, mx - mr, my - mr, mr * 2f, mr * 2f);

            // ----- «зебра»: диагональные полосы -----
            if (_t.Key == "zebra")
            {
                GraphicsState st = g.Save();
                g.SetClip(new RectangleF(0, 0, W, H * 0.75f));
                g.TranslateTransform(W * 0.5f, H * 0.3f);
                g.RotateTransform(-24f);
                using (LinearGradientBrush sb2 = new LinearGradientBrush(new RectangleF(-W, -H, W * 2, H * 2), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), 0f))
                {
                    sb2.SetSigmaBellShape(0.5f);
                    for (int i = -5; i <= 5; i++)
                    {
                        g.FillRectangle(sb2, i * 128f - 30f, -H * 2, 58f, H * 4);
                    }
                }
                g.Restore(st);
            }

            // ----- горные хребты -----
            DrawRidge(g, H * 0.60f, 190f, _t.RidgeFar, _t.RidgeRim, 44, 7, 6);
            // дымка между хребтами
            using (LinearGradientBrush mist = new LinearGradientBrush(new RectangleF(0, H * 0.52f, W, H * 0.22f), Color.FromArgb(0, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B), Color.FromArgb(22, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B), 90f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(0, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B), Color.FromArgb(20, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B), Color.FromArgb(0, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B) };
                cb.Positions = new float[] { 0f, 0.55f, 1f };
                mist.InterpolationColors = cb;
                g.FillRectangle(mist, 0f, H * 0.52f, W, H * 0.22f);
            }
            DrawRidge(g, H * 0.73f, 175f, _t.RidgeMid, _t.RidgeRim, 64, 9, 7);
            DrawRidge(g, H * 0.92f, 150f, _t.RidgeNear, _t.RidgeRim, 88, 11, 8);

            // лёгкое затемнение нижней части
            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.72f, W, H * 0.28f + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(120, 0, 0, 0), 90f))
                g.FillRectangle(bot, 0, H * 0.72f, W, H * 0.28f + 2);
        }

        private void DrawRidge(Graphics g, float baseY, float amp, Color fill, Color rim, int seed, float noiseScale, int octaves)
        {
            float W = _w, H = _h;
            float step = 8f;
            int count = (int)(W / step) + 2;
            PointF[] top = new PointF[count + 2];
            for (int i = 0; i < count; i++)
            {
                float x = i * step;
                float n = RidgeHeight(x / (noiseScale * step) * 0.55f, seed, octaves);
                // большие плавные волны + детализация
                float wave = 0.62f + 0.38f * (float)Math.Sin(x / (W * 0.13f) + seed * 1.7);
                if (float.IsNaN(n) || float.IsInfinity(n)) n = 0.5f;
                float y = baseY - amp * n * (0.45f + 0.55f * wave);
                if (float.IsNaN(y) || float.IsInfinity(y)) y = baseY;
                top[i] = new PointF(x, y);
            }
            top[count] = new PointF(W + step, H + 10f);
            top[count + 1] = new PointF(-step, H + 10f);

            // градиентная заливка хребта (сверху — светлее от дымки)
            Color topC = Ui.Mix(fill, _t.SkyBottom, 0.30f);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, baseY - amp - 20f, W, amp + 80f + (H - baseY)), topC, fill, 90f))
            using (GraphicsPath path = new GraphicsPath())
            {
                PointF[] poly = new PointF[count + 2];
                Array.Copy(top, poly, count + 2);
                path.AddPolygon(poly);
                g.FillPath(bg, path);
            }

            // подсветка кромки
            using (GraphicsPath edge = new GraphicsPath())
            {
                PointF[] line = new PointF[count];
                Array.Copy(top, line, count);
                edge.AddLines(line);
                // Сплошное перо: градиентное перо на длинных открытых путях вызывает OverflowException в GDI+
                using (Pen pen = new Pen(Ui.A(rim, 52), 1.25f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, edge);
                }
            }
        }

        // ---------- Стиль «Сияние» ----------
        private static Color WithAlpha(Color c, int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }

        /// <summary>Полупрозрачная «штора» сияния: вертикальный градиент с яркой нижней кромкой.</summary>
        private void AddRibbon(Graphics g, float baseY, float amp, float thick, Color c, float phase, float freq, int peak)
        {
            float W = _w;
            int steps = 56;
            PointF[] top = new PointF[steps + 1];
            PointF[] bot = new PointF[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float x = W * i / steps;
                float t = x / W;
                float y = baseY + amp * (float)Math.Sin(t * freq * Math.PI * 2f + phase)
                    + amp * 0.34f * (float)Math.Sin(t * freq * 3.1f * Math.PI * 2f + phase * 1.7f);
                float hh = thick * (0.55f + 0.45f * (float)Math.Sin(t * 5.3f + phase * 0.7f));
                top[i] = new PointF(x, y);
                bot[i] = new PointF(x, y + hh);
            }
            RectangleF bounds = new RectangleF(0, baseY - amp - 8f, W, amp * 2f + thick + 40f);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddLines(top);
                Array.Reverse(bot);
                p.AddLines(bot);
                p.CloseFigure();
                using (LinearGradientBrush b = new LinearGradientBrush(bounds, WithAlpha(c, 0), c, 90f))
                {
                    ColorBlend cb = new ColorBlend(5);
                    cb.Colors = new Color[] { WithAlpha(c, 0), WithAlpha(c, peak / 4), WithAlpha(c, peak / 2), WithAlpha(c, peak), WithAlpha(c, peak / 3) };
                    cb.Positions = new float[] { 0f, 0.34f, 0.72f, 0.93f, 1f };
                    b.InterpolationColors = cb;
                    g.FillPath(b, p);
                }
            }
        }

        private void RenderAuroraStatic(Graphics g)
        {
            float W = _w, H = _h;
            using (LinearGradientBrush sky = new LinearGradientBrush(new RectangleF(0, -1, W, H + 2), Ui.Darken(_t.SkyTop, 0.16f), _t.SkyBottom, 90f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Colors = new Color[] { Ui.Darken(_t.SkyTop, 0.22f), _t.SkyTop, Ui.Mix(_t.SkyBottom, _t.Glow1, 0.16f), Ui.Darken(_t.SkyBottom, 0.5f) };
                cb.Positions = new float[] { 0f, 0.34f, 0.76f, 1f };
                sky.InterpolationColors = cb;
                g.FillRectangle(sky, 0f, 0f, W, H);
            }
            DrawStars(g, H * 0.72f, 230, (_t.Key.GetHashCode() * 3) ^ 0x0A17);

            // полярные сияния: несколько полупрозрачных полос-«штор»
            Color c1 = _t.Glow2, c2 = _t.Glow1, c3 = _t.Glow3;
            AddRibbon(g, H * 0.26f, 44f, 170f, c2, 0.4f, 0.85f, 58);
            AddRibbon(g, H * 0.34f, 52f, 185f, c1, 1.9f, 0.65f, 66);
            AddRibbon(g, H * 0.44f, 38f, 140f, c3, 3.3f, 1.05f, 46);
            AddRibbon(g, H * 0.21f, 34f, 120f, c3, 4.6f, 0.78f, 36);

            // лёгкая дымка у горизонта
            using (LinearGradientBrush mist = new LinearGradientBrush(new RectangleF(0, H * 0.58f, W, H * 0.2f), Color.FromArgb(0, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B), Color.FromArgb(34, _t.Glow1.R, _t.Glow1.G, _t.Glow1.B), 90f))
                g.FillRectangle(mist, 0f, H * 0.58f, W, H * 0.2f);

            // тёмный силуэт гор у нижнего края
            DrawRidge(g, H * 0.86f, 120f, _t.RidgeMid, _t.RidgeRim, 64, 9, 7);
            DrawRidge(g, H * 0.97f, 96f, _t.RidgeNear, _t.RidgeRim, 88, 11, 8);
            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.8f, W, H * 0.2f + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(110, 0, 0, 0), 90f))
                g.FillRectangle(bot, 0, H * 0.8f, W, H * 0.2f + 2);
        }

        // ---------- Стиль «Сетка» (ретро-волна) ----------
        private void RenderGridStatic(Graphics g)
        {
            float W = _w, H = _h;
            float horizon = H * 0.60f;
            // небо
            using (LinearGradientBrush sky = new LinearGradientBrush(new RectangleF(0, -1, W, horizon + 2), Ui.Darken(_t.SkyTop, 0.2f), _t.SkyBottom, 90f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Colors = new Color[] { Ui.Darken(_t.SkyTop, 0.25f), _t.SkyTop, Ui.Mix(_t.SkyBottom, _t.Glow2, 0.28f), Ui.Mix(_t.SkyBottom, _t.Glow2, 0.5f) };
                cb.Positions = new float[] { 0f, 0.38f, 0.82f, 1f };
                sky.InterpolationColors = cb;
                g.FillRectangle(sky, 0f, 0f, W, horizon + 1f);
            }
            DrawStars(g, horizon * 0.92f, 130, _t.Key.GetHashCode() ^ 0x6C1D);

            // солнце с полосами
            float sx = W * 0.5f, sy = horizon - 74f, sr = 128f;
            Ui.Glow(g, sx, sy, 460f, _t.Glow2, 44);
            Color sunTop = Ui.Mix(_t.Warning, Color.White, 0.35f);
            Color sunBot = Ui.Mix(_t.Accent2, Color.FromArgb(244, 63, 142), 0.55f);
            int bandH = 2;
            int total = (int)(sr * 2f);
            for (int y = 0; y < total; y += bandH)
            {
                float fy = y / (float)total;
                float gapT = (fy - 0.46f) / 0.54f;
                if (gapT > 0f)
                {
                    float period = 16f + 20f * gapT;
                    float gap = 1.5f + 7.5f * gapT;
                    float local = y % period;
                    if (local < gap) continue;
                }
                float yy = sy - sr + y;
                float dy = yy - sy;
                float sq = sr * sr - dy * dy;
                if (sq <= 0f) continue;
                float half = (float)Math.Sqrt(sq);
                Color c = Ui.Mix(sunTop, sunBot, fy);
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, sx - half, yy, half * 2f, bandH + 0.6f);
            }

            // земля
            using (LinearGradientBrush ground = new LinearGradientBrush(new RectangleF(0, horizon, W, H - horizon + 1), Ui.Mix(_t.BgTop, _t.Glow2, 0.14f), Ui.Darken(_t.BgBottom, 0.35f), 90f))
                g.FillRectangle(ground, 0f, horizon, W, H - horizon + 1f);

            // перспективные линии сетки
            Color grid = _t.Accent;
            float vx = W * 0.5f;
            // горизонтали
            int lines = 16;
            for (int i = 1; i <= lines; i++)
            {
                float t = i / (float)lines;
                float y = horizon + (H - horizon) * (float)Math.Pow(t, 2.15);
                int alpha = (int)(18 + 120 * t);
                using (Pen p = new Pen(WithAlpha(grid, alpha), 0.9f + t * 1.1f)) g.DrawLine(p, 0f, y, W, y);
            }
            // вертикали, сходящиеся к точке на горизонте
            GraphicsState st = g.Save();
            g.SetClip(new RectangleF(0, horizon, W, H - horizon));
            for (int k = -14; k <= 14; k++)
            {
                float xb = vx + k * (W * 0.062f);
                using (Pen p = new Pen(WithAlpha(grid, k == 0 ? 150 : 84), 1f)) g.DrawLine(p, vx, horizon, xb, H);
            }
            g.Restore(st);

            // светящаяся линия горизонта
            using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(0, horizon - 3f, W, 7f), WithAlpha(_t.Glow2, 0), _t.Glow2, 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { WithAlpha(_t.Glow2, 0), WithAlpha(_t.Glow2, 190), WithAlpha(_t.Glow2, 0) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                hb.InterpolationColors = cb;
                g.FillRectangle(hb, 0f, horizon - 2.5f, W, 6f);
            }
            using (LinearGradientBrush hb2 = new LinearGradientBrush(new RectangleF(0, horizon - 2f, W, 4f), WithAlpha(_t.Accent, 0), _t.Accent, 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { WithAlpha(_t.Accent, 0), WithAlpha(_t.Accent, 210), WithAlpha(_t.Accent, 0) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                hb2.InterpolationColors = cb;
                g.FillRectangle(hb2, 0f, horizon - 1f, W, 2.4f);
            }

            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.78f, W, H * 0.22f + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(110, 0, 0, 0), 90f))
                g.FillRectangle(bot, 0, H * 0.78f, W, H * 0.22f + 2);
        }

        // ---------- Стиль «Минимал» ----------
        private void RenderMinimalStatic(Graphics g)
        {
            float W = _w, H = _h;
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, -1, W, H + 2), _t.BgTop, _t.BgBottom, 90f))
                g.FillRectangle(bg, 0f, 0f, W, H);
            // большие мягкие цветовые пятна
            Ui.Glow(g, W * 0.82f, H * 0.08f, 560f, _t.Glow1, 46);
            Ui.Glow(g, W * 0.18f, H * 0.96f, 540f, _t.Glow2, 36);
            Ui.Glow(g, W * 0.98f, H * 0.62f, 420f, _t.Glow3, 32);
            Ui.Glow(g, W * 0.32f, H * 0.02f, 380f, _t.Accent, 22);
            // деликатная точечная сетка
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
            {
                for (float y = 16f; y < H; y += 26f)
                    for (float x = 14f; x < W; x += 26f)
                        g.FillEllipse(dot, x, y, 1.6f, 1.6f);
            }
            // тонкие диагональные лучи света
            using (LinearGradientBrush beam = new LinearGradientBrush(new RectangleF(W * 0.55f, -H * 0.3f, W * 0.8f, H * 1.6f), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(16, 255, 255, 255), 0f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                beam.InterpolationColors = cb;
                g.FillRectangle(beam, W * 0.55f, -H * 0.3f, W * 0.8f, H * 1.6f);
            }
            // лёгкое затемнение углов
            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.7f, W, H * 0.3f + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(96, 0, 0, 0), 90f))
                g.FillRectangle(bot, 0, H * 0.7f, W, H * 0.3f + 2);
        }

        // ---------- Стиль «Волны» (ночной океан) ----------
        private static float WaveY(float x, float W, float baseY, float amp, float freq, float phase, float detail)
        {
            float t = x / W;
            return baseY
                + amp * (float)Math.Sin(t * freq * Math.PI * 2f + phase)
                + amp * 0.36f * (float)Math.Sin(t * freq * 3.3f * Math.PI * 2f + phase * 1.6f)
                + amp * 0.16f * detail * (float)Math.Sin(t * freq * 7.1f * Math.PI * 2f + phase * 0.7f);
        }

        private void DrawWaveBand(Graphics g, float baseY, float amp, float freq, float phase, Color fill, Color crest, int crestAlpha, float depthDarken)
        {
            float W = _w, H = _h;
            float step = 8f;
            int count = (int)(W / step) + 2;
            PointF[] line = new PointF[count];
            PointF[] poly = new PointF[count + 2];
            for (int i = 0; i < count; i++)
            {
                float x = i * step;
                float y = WaveY(x, W, baseY, amp, freq, phase, 1f);
                if (float.IsNaN(y) || float.IsInfinity(y)) y = baseY;
                line[i] = new PointF(x, y);
                poly[i] = line[i];
            }
            poly[count] = new PointF(W + step, H + 10f);
            poly[count + 1] = new PointF(-step, H + 10f);
            Color top = Ui.Mix(fill, _t.Glow1, 0.26f);
            Color bot = Ui.Darken(fill, depthDarken);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, baseY - amp - 10f, W, Math.Max(20f, H - baseY + amp + 20f)), top, bot, 90f))
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(poly);
                g.FillPath(bg, path);
            }
            using (GraphicsPath edge = new GraphicsPath())
            {
                edge.AddLines(line);
                using (Pen pen = new Pen(WithAlpha(crest, crestAlpha), 1.35f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, edge);
                }
            }
        }

        private void RenderWavesStatic(Graphics g)
        {
            float W = _w, H = _h;
            float horizon = H * 0.46f;
            // небо
            using (LinearGradientBrush sky = new LinearGradientBrush(new RectangleF(0, -1, W, horizon + 2), Ui.Darken(_t.SkyTop, 0.18f), _t.SkyBottom, 90f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Colors = new Color[] { Ui.Darken(_t.SkyTop, 0.3f), _t.SkyTop, Ui.Mix(_t.SkyBottom, _t.Glow1, 0.22f), Ui.Mix(_t.SkyBottom, _t.Glow2, 0.32f) };
                cb.Positions = new float[] { 0f, 0.36f, 0.78f, 1f };
                sky.InterpolationColors = cb;
                g.FillRectangle(sky, 0f, 0f, W, horizon + 1f);
            }
            DrawStars(g, horizon * 0.94f, 170, _t.Key.GetHashCode() ^ 0x7A5E);

            // луна и её дорожка на воде
            float mx = W * 0.77f, my = H * 0.17f, mr = 28f;
            Ui.Glow(g, mx, my, 200f, _t.Star, 38);
            using (SolidBrush mb = new SolidBrush(Ui.A(Ui.Mix(_t.Star, _t.SkyTop, 0.38f), 220)))
                g.FillEllipse(mb, mx - mr, my - mr, mr * 2f, mr * 2f);
            using (Pen rim = new Pen(Ui.A(_t.Star, 70), 1.1f)) g.DrawEllipse(rim, mx - mr, my - mr, mr * 2f, mr * 2f);

            // свечение у горизонта
            using (LinearGradientBrush hz = new LinearGradientBrush(new RectangleF(0, horizon - 90f, W, 92f), WithAlpha(_t.Glow1, 0), _t.Glow1, 90f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { WithAlpha(_t.Glow1, 0), WithAlpha(_t.Glow1, 34), WithAlpha(_t.Glow2, 96) };
                cb.Positions = new float[] { 0f, 0.62f, 1f };
                hz.InterpolationColors = cb;
                g.FillRectangle(hz, 0f, horizon - 90f, W, 92f);
            }
            Ui.Glow(g, W * 0.5f, horizon, 720f, _t.Glow2, 40);

            // море: база
            using (LinearGradientBrush sea = new LinearGradientBrush(new RectangleF(0, horizon, W, H - horizon + 1), Ui.Mix(_t.SkyBottom, _t.Glow1, 0.24f), Ui.Darken(_t.BgBottom, 0.28f), 90f))
                g.FillRectangle(sea, 0f, horizon, W, H - horizon + 1f);

            // лунная дорожка
            using (LinearGradientBrush path = new LinearGradientBrush(new RectangleF(mx - 70f, horizon, 140f, H - horizon), WithAlpha(_t.Star, 56), WithAlpha(_t.Star, 0), 90f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { WithAlpha(_t.Star, 100), WithAlpha(_t.Star, 30), WithAlpha(_t.Star, 0) };
                cb.Positions = new float[] { 0f, 0.45f, 1f };
                path.InterpolationColors = cb;
                g.FillRectangle(path, mx - 70f, horizon, 140f, H - horizon);
            }

            // слои волн (от дальних к ближним)
            Color cFar = Ui.Mix(_t.RidgeFar, _t.Glow1, 0.16f);
            Color cMid = Ui.Mix(_t.RidgeMid, _t.Glow1, 0.10f);
            Color cNear = Ui.Darken(_t.RidgeNear, 0.05f);
            DrawWaveBand(g, horizon + 10f, 5f, 2.2f, 0.4f, cFar, _t.Glow1, 110, 0.10f);
            DrawWaveBand(g, horizon + 34f, 8f, 1.7f, 2.1f, cFar, _t.Glow2, 90, 0.22f);
            DrawWaveBand(g, horizon + 76f, 11f, 1.45f, 4.0f, cMid, _t.Glow1, 100, 0.25f);
            DrawWaveBand(g, H * 0.70f, 15f, 1.25f, 1.2f, cMid, _t.RidgeRim, 92, 0.30f);
            DrawWaveBand(g, H * 0.81f, 18f, 1.05f, 3.1f, cNear, _t.Glow1, 86, 0.35f);
            DrawWaveBand(g, H * 0.93f, 22f, 0.9f, 5.2f, Ui.Darken(_t.RidgeNear, 0.22f), _t.RidgeRim, 74, 0.40f);

            // блики-искры на гребнях
            Random rnd = new Random(_t.Key.GetHashCode() ^ 0x51A7);
            using (SolidBrush sp = new SolidBrush(WithAlpha(_t.Star, 130)))
            {
                for (int i = 0; i < 26; i++)
                {
                    float x = (float)rnd.NextDouble() * W;
                    float t = (float)rnd.NextDouble();
                    float y = horizon + 20f + t * (H - horizon - 40f);
                    float len = 2f + (float)rnd.NextDouble() * 7f;
                    g.FillEllipse(sp, x, y, len, 1.4f);
                }
            }
            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.78f, W, H * 0.22f + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(104, 0, 0, 0), 90f))
                g.FillRectangle(bot, 0, H * 0.78f, W, H * 0.22f + 2);
        }

        // ---------- Стиль «Космос» (туманности и планета) ----------
        private void RenderCosmosStatic(Graphics g)
        {
            float W = _w, H = _h;
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, -1, W, H + 2), Ui.Darken(_t.BgTop, 0.28f), _t.BgBottom, 90f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Colors = new Color[] { Ui.Darken(_t.BgTop, 0.34f), _t.BgTop, Ui.Mix(_t.SkyBottom, _t.Glow3, 0.24f), Ui.Darken(_t.BgBottom, 0.30f) };
                cb.Positions = new float[] { 0f, 0.34f, 0.72f, 1f };
                bg.InterpolationColors = cb;
                g.FillRectangle(bg, 0f, 0f, W, H);
            }

            // туманности
            Ui.Glow(g, W * 0.22f, H * 0.32f, 620f, _t.Glow2, 66);
            Ui.Glow(g, W * 0.64f, H * 0.16f, 520f, _t.Glow1, 58);
            Ui.Glow(g, W * 0.88f, H * 0.66f, 560f, _t.Glow3, 54);
            Ui.Glow(g, W * 0.42f, H * 0.82f, 460f, _t.Accent2, 34);
            Ui.Glow(g, W * 0.08f, H * 0.78f, 380f, _t.Accent, 24);

            // полоса млечного пути
            GraphicsState mw = g.Save();
            g.TranslateTransform(W * 0.5f, H * 0.5f);
            g.RotateTransform(-22f);
            using (LinearGradientBrush band = new LinearGradientBrush(new RectangleF(-W, -110f, W * 2f, 220f), WithAlpha(_t.Star, 0), WithAlpha(_t.Glow1, 26), 90f))
            {
                ColorBlend cb = new ColorBlend(5);
                cb.Colors = new Color[] { WithAlpha(_t.Glow1, 0), WithAlpha(_t.Glow2, 24), WithAlpha(_t.Star, 42), WithAlpha(_t.Glow1, 22), WithAlpha(_t.Glow1, 0) };
                cb.Positions = new float[] { 0f, 0.28f, 0.5f, 0.72f, 1f };
                band.InterpolationColors = cb;
                g.FillRectangle(band, -W, -110f, W * 2f, 220f);
            }
            g.Restore(mw);

            DrawStars(g, H * 0.98f, 320, _t.Key.GetHashCode() ^ 0xC05);

            // планета с кольцом
            float px = W * 0.79f, py = H * 0.27f, pr = 64f;
            Ui.Glow(g, px, py, 330f, _t.Accent, 56);
            // кольцо (задняя половина)
            GraphicsState rs = g.Save();
            g.TranslateTransform(px, py);
            g.RotateTransform(-20f);
            using (Pen ringBack = new Pen(WithAlpha(_t.RidgeRim, 92), 7f))
            {
                ringBack.StartCap = LineCap.Round; ringBack.EndCap = LineCap.Round;
                g.DrawArc(ringBack, -pr * 1.72f, -pr * 0.44f, pr * 3.44f, pr * 0.88f, 182f, 176f);
            }
            g.Restore(rs);
            // тело планеты
            using (LinearGradientBrush pb = new LinearGradientBrush(new RectangleF(px - pr - 2f, py - pr - 2f, pr * 2f + 4f, pr * 2f + 4f), Ui.Mix(_t.Glow1, Color.White, 0.30f), Ui.Darken(_t.Glow3, 0.45f), 128f))
                g.FillEllipse(pb, px - pr, py - pr, pr * 2f, pr * 2f);
            // тень с правого края
            using (LinearGradientBrush shade = new LinearGradientBrush(new RectangleF(px - pr, py - pr, pr * 2f, pr * 2f), WithAlpha(_t.BgTop, 0), WithAlpha(Ui.Darken(_t.BgTop, 0.4f), 190), 0f))
            {
                ColorBlend sb = new ColorBlend(3);
                sb.Colors = new Color[] { WithAlpha(_t.BgTop, 0), WithAlpha(_t.BgTop, 60), WithAlpha(Ui.Darken(_t.BgTop, 0.4f), 200) };
                sb.Positions = new float[] { 0f, 0.52f, 1f };
                shade.InterpolationColors = sb;
                using (GraphicsPath clip = new GraphicsPath()) { clip.AddEllipse(px - pr, py - pr, pr * 2f, pr * 2f); g.SetClip(clip, CombineMode.Intersect); g.FillEllipse(shade, px - pr, py - pr, pr * 2f, pr * 2f); g.ResetClip(); }
            }
            // кольцо (передняя половина)
            rs = g.Save();
            g.TranslateTransform(px, py);
            g.RotateTransform(-20f);
            using (Pen ringFront = new Pen(WithAlpha(_t.RidgeRim, 150), 7f))
            {
                ringFront.StartCap = LineCap.Round; ringFront.EndCap = LineCap.Round;
                g.DrawArc(ringFront, -pr * 1.72f, -pr * 0.44f, pr * 3.44f, pr * 0.88f, 2f, 176f);
            }
            using (Pen ringThin = new Pen(WithAlpha(_t.Glow2, 120), 2f))
                g.DrawArc(ringThin, -pr * 1.98f, -pr * 0.54f, pr * 3.96f, pr * 1.08f, 0f, 360f);
            g.Restore(rs);
            using (Pen rim = new Pen(WithAlpha(_t.Star, 90), 1.3f)) g.DrawEllipse(rim, px - pr, py - pr, pr * 2f, pr * 2f);

            // маленькая дальняя планета
            float sx = W * 0.16f, sy = H * 0.68f, sr = 17f;
            Ui.Glow(g, sx, sy, 120f, _t.Glow2, 54);
            using (LinearGradientBrush sp = new LinearGradientBrush(new RectangleF(sx - sr - 1f, sy - sr - 1f, sr * 2f + 2f, sr * 2f + 2f), Ui.Mix(_t.Glow2, Color.White, 0.22f), Ui.Darken(_t.SkyBottom, 0.42f), 130f))
                g.FillEllipse(sp, sx - sr, sy - sr, sr * 2f, sr * 2f);

            using (LinearGradientBrush bot = new LinearGradientBrush(new RectangleF(0, H * 0.76f, W, H * 0.24f + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(126, 0, 0, 0), 90f))
                g.FillRectangle(bot, 0, H * 0.76f, W, H * 0.24f + 2);
        }

        // ================== Динамика ==================
        public void Draw(Graphics g, double time)
        {
            if (_disposed) return;
            float W = _w, H = _h;
            g.DrawImage(_staticBmp, new RectangleF(0, 0, W, H));
            if (!_animated) time = 0.0;
            if (_customBmp != null)
            {
                // собственный фон пользователя: только мягкое дыхание цветного свечения темы
                float pcx = W * 0.74f + 46f * (float)Math.Sin(time * 0.08);
                float pcy = H * 0.10f + 18f * (float)Math.Cos(time * 0.07);
                DrawGlow(g, _glows[0], pcx, pcy, 580f, 0.5f);
                float pcx2 = W * 0.20f + 34f * (float)Math.Cos(time * 0.06);
                float pcy2 = H * 0.92f + 16f * (float)Math.Sin(time * 0.09);
                DrawGlow(g, _glows[1], pcx2, pcy2, 520f, 0.4f);
                return;
            }
            if (_style == "minimal")
            {
                // едва заметное «дыхание» фона
                float p1 = W * 0.82f + 26f * (float)Math.Sin(time * 0.08);
                float p2 = H * 0.08f + 16f * (float)Math.Cos(time * 0.07);
                DrawGlow(g, _glows[0], p1, p2, 640f, 0.55f);
                return;
            }
            if (_style == "aurora")
            {
                float ax1 = W * 0.34f + 60f * (float)Math.Sin(time * 0.09);
                float ay1 = H * 0.30f + 22f * (float)Math.Cos(time * 0.07);
                DrawGlow(g, _glows[1], ax1, ay1, 640f, 0.75f);
                float ax2 = W * 0.72f + 50f * (float)Math.Cos(time * 0.06 + 1.1);
                float ay2 = H * 0.36f + 26f * (float)Math.Sin(time * 0.08 + 0.4);
                DrawGlow(g, _glows[0], ax2, ay2, 580f, 0.62f);
                float ax3 = W * 0.52f + 40f * (float)Math.Sin(time * 0.11 + 2.0);
                float ay3 = H * 0.18f + 18f * (float)Math.Cos(time * 0.05);
                DrawGlow(g, _glows[2], ax3, ay3, 460f, 0.45f);
                // медленно колышущиеся полупрозрачные полосы поверх статики
                AddRibbon(g, H * 0.30f + 14f * (float)Math.Sin(time * 0.22), 56f, 150f, _t.Glow2, 1.1f + (float)(time * 0.12), 0.8f, 34);
                AddRibbon(g, H * 0.40f + 10f * (float)Math.Cos(time * 0.17), 42f, 120f, _t.Glow1, 2.8f + (float)(time * 0.09), 0.95f, 26);
                return;
            }
            if (_style == "grid")
            {
                float horizon = H * 0.60f;
                float gx = W * 0.5f + 24f * (float)Math.Sin(time * 0.07);
                DrawGlow(g, _glows[1], gx, horizon - 80f, 640f, 0.72f + 0.08f * (float)Math.Sin(time * 0.9));
                DrawGlow(g, _glows[0], W * 0.12f + 30f * (float)Math.Cos(time * 0.08), H * 0.86f, 520f, 0.5f);
                DrawGlow(g, _glows[2], W * 0.9f + 24f * (float)Math.Sin(time * 0.1), H * 0.74f, 460f, 0.45f);
                return;
            }
            if (_style == "waves")
            {
                float horizon = H * 0.46f;
                float wx = W * 0.5f + 70f * (float)Math.Sin(time * 0.06);
                DrawGlow(g, _glows[1], wx, horizon - 10f, 760f, 0.5f + 0.07f * (float)Math.Sin(time * 0.8));
                DrawGlow(g, _glows[0], W * 0.78f + 30f * (float)Math.Cos(time * 0.07), H * 0.18f, 520f, 0.5f);
                DrawGlow(g, _glows[2], W * 0.18f + 36f * (float)Math.Sin(time * 0.08), H * 0.84f, 460f, 0.35f);
                // медленно бегущие блики по воде
                float shimmerY = horizon + 30f + 26f * (float)((Math.Sin(time * 0.5) + 1.0) * 0.5);
                DrawGlow(g, _glows[1], W * 0.76f + 26f * (float)Math.Sin(time * 0.3), shimmerY, 420f, 0.38f);
                return;
            }
            if (_style == "cosmos")
            {
                float nx1 = W * 0.22f + 48f * (float)Math.Sin(time * 0.06);
                float ny1 = H * 0.32f + 26f * (float)Math.Cos(time * 0.05);
                DrawGlow(g, _glows[1], nx1, ny1, 660f, 0.62f + 0.1f * (float)Math.Sin(time * 0.4));
                float nx2 = W * 0.64f + 40f * (float)Math.Cos(time * 0.045 + 0.8);
                float ny2 = H * 0.16f + 22f * (float)Math.Sin(time * 0.06 + 0.3);
                DrawGlow(g, _glows[0], nx2, ny2, 580f, 0.56f);
                float nx3 = W * 0.88f + 34f * (float)Math.Sin(time * 0.05 + 1.7);
                float ny3 = H * 0.66f + 26f * (float)Math.Cos(time * 0.055);
                DrawGlow(g, _glows[2], nx3, ny3, 560f, 0.5f);
                // мягкое пульсирующее сияние планеты
                float pk = 0.42f + 0.12f * (float)Math.Sin(time * 0.55);
                DrawGlow(g, _glows[0], W * 0.79f, H * 0.27f, 360f, pk);
                return;
            }
            // «Горы»: медленно дрейфующие свечения
            float x1 = W * 0.70f + 46f * (float)Math.Sin(time * 0.11);
            float y1 = H * 0.13f + 22f * (float)Math.Cos(time * 0.09);
            DrawGlow(g, _glows[0], x1, y1, 600f, 1f);

            float x2 = W * 0.28f + 40f * (float)Math.Cos(time * 0.07);
            float y2 = H * 0.84f + 20f * (float)Math.Sin(time * 0.1);
            DrawGlow(g, _glows[1], x2, y2, 520f, 1f);

            float x3 = W * 0.96f + 20f * (float)Math.Sin(time * 0.12 + 1.3);
            float y3 = H * 0.66f + 26f * (float)Math.Cos(time * 0.08 + 0.6);
            DrawGlow(g, _glows[2], x3, y3, 430f, 1f);

            // лёгкая пульсация яркости
            int pulse = (int)(6 + 6 * Math.Sin(time * 0.6));
            if (pulse > 0)
            {
                GraphicsState st = g.Save();
                g.SetClip(new RectangleF(0, 0, W, H * 0.7f));
                DrawGlow(g, _glows[0], x1, y1, 380f + pulse * 4f, 1f);
                g.Restore(st);
            }
        }

        private void DrawGlow(Graphics g, Bitmap sprite, float cx, float cy, float diameter, float alphaMul)
        {
            float k = _glowK * alphaMul;
            if (k <= 0.035f) return;
            if (k > 2f) k = 2f;
            RectangleF dest = new RectangleF(cx - diameter / 2f, cy - diameter / 2f, diameter, diameter);
            if (k > 0.98f && k < 1.02f) { g.DrawImage(sprite, dest); return; }
            _matrix.Matrix33 = k;
            _ia.SetColorMatrix(_matrix);
            Rectangle rd = new Rectangle((int)Math.Round(dest.X), (int)Math.Round(dest.Y), (int)Math.Round(dest.Width), (int)Math.Round(dest.Height));
            g.DrawImage(sprite, rd, 0, 0, sprite.Width, sprite.Height, GraphicsUnit.Pixel, _ia);
        }

        public void DrawDim(Graphics g)
        {
            if (_dimAlpha <= 0) return;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(_dimAlpha, 0, 0, 0)))
                g.FillRectangle(b, 0f, 0f, _w, _h);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _staticBmp.Dispose(); } catch { }
            if (_customBmp != null) { try { _customBmp.Dispose(); } catch { } _customBmp = null; }
            for (int i = 0; i < _glows.Length; i++) { try { _glows[i].Dispose(); } catch { } }
            try { _ia.Dispose(); } catch { }
        }
    }
}
